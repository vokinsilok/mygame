using System;
using System.Linq;
using UnityEngine;
namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        readonly float[] updateCpuMilliseconds=new float[1024],updateIntervalsMilliseconds=new float[1024];
        int measuredUpdates,metricsCount;long previousUpdateTimestamp;double nextWorldMetrics;bool observingNetworkTicks;long observedNetworkTicks;
        double networkTickLastRealtime,networkTickLastUnscaled,networkTickLastLocal,networkTickGapMaxMs;
        int networkTickFrame=-1,networkTickFrameBatch,networkTickBatchMax;
#if UNITY_SERVER
        int observedGcCollections=-1;bool gcCounterFailed,gcProgressObserved;
        void ObserveGcCollections()
        {
            if(gcCounterFailed)return;
            try
            {
                int count=GC.CollectionCount(0);
                if(count<0||(observedGcCollections>=0&&count<observedGcCollections)){gcCounterFailed=true;gcProgressObserved=false;return;}
                if(observedGcCollections>=0&&count>observedGcCollections)gcProgressObserved=true;
                observedGcCollections=count;
            }
            catch(Exception){gcCounterFailed=true;gcProgressObserved=false;}
        }
#endif
        static long ReadWorkingSetBytes()
        {
            try{using(var process=System.Diagnostics.Process.GetCurrentProcess()){long bytes=process.WorkingSet64;if(bytes>0)return bytes;}}catch(Exception){}
            try
            {
                using(var stream=new System.IO.FileStream("/proc/self/status",System.IO.FileMode.Open,System.IO.FileAccess.Read,System.IO.FileShare.ReadWrite))
                {
                    var buffer=new byte[8193];int count=0;
                    while(count<buffer.Length){int n=stream.Read(buffer,count,buffer.Length-count);if(n==0)break;count+=n;}
                    if(count==buffer.Length)return 0;
                    var lines=System.Text.Encoding.ASCII.GetString(buffer,0,count).Split('\n');if(lines.Length>128)return 0;
                    long rss=0;int matches=0;
                    foreach(string line in lines)
                    {
                        if(line.Length>512)return 0;
                        if(!line.StartsWith("VmRSS:",StringComparison.Ordinal))continue;
                        var fields=line.Substring(6).Split((char[])null,StringSplitOptions.RemoveEmptyEntries);long kb;
                        if(++matches!=1||fields.Length!=2||fields[1]!="kB"||!long.TryParse(fields[0],System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out kb)||kb<=0)return 0;
                        rss=checked(kb*1024L);
                    }
                    return rss;
                }
            }
            catch(Exception){return 0;}
        }
        void ObserveNetworkTick()
        {
            // Тот же tick counter; только paired clocks/gap/batch для диагностики фазы публикации.
            double now=Time.realtimeSinceStartupAsDouble;
            if(observedNetworkTicks>0)networkTickGapMaxMs=Math.Max(networkTickGapMaxMs,Math.Max(0,(now-networkTickLastRealtime)*1000));
            observedNetworkTicks++;networkTickLastRealtime=now;networkTickLastUnscaled=Time.unscaledTimeAsDouble;
            networkTickLastLocal=game.Network.LocalTime.Time;
            int frame=Time.frameCount;
            if(frame==networkTickFrame)networkTickFrameBatch++;else{networkTickFrame=frame;networkTickFrameBatch=1;}
            networkTickBatchMax=Math.Max(networkTickBatchMax,networkTickFrameBatch);
        }
        static float Percentile(float[] values,int count,float percentile){if(count==0)return 0;var copy=new float[count];Array.Copy(values,copy,count);Array.Sort(copy);return copy[Math.Min(count-1,(int)Math.Ceiling(percentile*count)-1)];}
        void MeasureWorldFrame(long began)
        {
            double scale=1000.0/System.Diagnostics.Stopwatch.Frequency;
            int slot=measuredUpdates%updateCpuMilliseconds.Length;
            updateCpuMilliseconds[slot]=(float)((System.Diagnostics.Stopwatch.GetTimestamp()-began)*scale);
            updateIntervalsMilliseconds[slot]=previousUpdateTimestamp==0?0:(float)((began-previousUpdateTimestamp)*scale);
            previousUpdateTimestamp=began;measuredUpdates++;metricsCount=Math.Min(metricsCount+1,updateCpuMilliseconds.Length);
            if(!observingNetworkTicks&&game.Network.NetworkTickSystem!=null){game.Network.NetworkTickSystem.Tick+=ObserveNetworkTick;observingNetworkTicks=true;}
            if(Time.realtimeSinceStartupAsDouble<nextWorldMetrics)return;nextWorldMetrics=Time.realtimeSinceStartupAsDouble+2;
            long workingSet=ReadWorkingSetBytes();
#if UNITY_SERVER
            ObserveGcCollections();
#endif
            var sample=new WorldMetrics{
                purpose=Environment.GetEnvironmentVariable("DEVGAME_S3_QA_PURPOSE")??"",run_id=Environment.GetEnvironmentVariable("DEVGAME_S3_QA_RUN_ID")??"",server_id=serverId,version=S1Game.Version,protocol=S1Game.NetworkProtocol,unix_seconds=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/1000d,managed_bytes=GC.GetTotalMemory(false),
                updates=measuredUpdates,network_ticks=observedNetworkTicks,connected_sessions=sessions.Values.Count(s=>s.State!=null&&!s.Closing&&!s.Detached),simulated_bodies=sessions.Values.Count(s=>s.State!=null&&s.Player!=null),elapsed_seconds=Time.realtimeSinceStartupAsDouble,
                update_cpu_ms_p95=Percentile(updateCpuMilliseconds,metricsCount,.95f),update_cpu_ms_p99=Percentile(updateCpuMilliseconds,metricsCount,.99f),
                frame_interval_ms_p95=Percentile(updateIntervalsMilliseconds,metricsCount,.95f),frame_interval_ms_p99=Percentile(updateIntervalsMilliseconds,metricsCount,.99f),
#if UNITY_SERVER
                gc_collections=observedGcCollections,gc_counter_readable=!gcCounterFailed&&observedGcCollections>=0,gc_progress_observed=gcProgressObserved,
#endif
                working_set_bytes=workingSet,s3=CaptureS3Timing(),
                frame_unscaled_seconds=Time.unscaledTimeAsDouble,network_tick_last_realtime_seconds=networkTickLastRealtime,
                network_tick_last_unscaled_seconds=networkTickLastUnscaled,network_tick_last_local_seconds=networkTickLastLocal,
                network_tick_gap_max_ms=networkTickGapMaxMs,network_tick_batch_max=networkTickBatchMax};
            // Прежний elapsed_seconds остаётся поздней отметкой публикации; age использует это же значение.
            sample.network_tick_age_ms=observedNetworkTicks>0?Math.Max(0,(sample.elapsed_seconds-networkTickLastRealtime)*1000):0;
            networkTickGapMaxMs=0;networkTickBatchMax=0;
            Debug.Log("S2_WORLD_METRICS "+JsonUtility.ToJson(sample));
        }
        [Serializable] sealed class WorldMetrics
        {
#if UNITY_SERVER
            public int gc_collections;public bool gc_counter_readable,gc_progress_observed;
#endif
            public S3TimingReport s3;
            public string purpose,run_id,server_id,version;public int protocol;public double unix_seconds;public long managed_bytes;
            public double elapsed_seconds;public int updates,connected_sessions,simulated_bodies;public long network_ticks,working_set_bytes;
            public double frame_unscaled_seconds,network_tick_last_realtime_seconds,network_tick_last_unscaled_seconds,network_tick_last_local_seconds,network_tick_gap_max_ms,network_tick_age_ms;
            public int network_tick_batch_max;
            public float update_cpu_ms_p95,update_cpu_ms_p99,frame_interval_ms_p95,frame_interval_ms_p99;
        }
    }
}
