using System;
using System.Linq;
using UnityEngine;
namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        readonly float[] updateCpuMilliseconds=new float[1024],updateIntervalsMilliseconds=new float[1024];
        int measuredUpdates,metricsCount;long previousUpdateTimestamp;double nextWorldMetrics;bool observingNetworkTicks;long observedNetworkTicks;
        void ObserveNetworkTick(){observedNetworkTicks++;}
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
            long workingSet=0;try{using(var process=System.Diagnostics.Process.GetCurrentProcess())workingSet=process.WorkingSet64;}catch(Exception){}
            Debug.Log("S2_WORLD_METRICS "+JsonUtility.ToJson(new WorldMetrics{
                purpose=Environment.GetEnvironmentVariable("DEVGAME_S3_QA_PURPOSE")??"",run_id=Environment.GetEnvironmentVariable("DEVGAME_S3_QA_RUN_ID")??"",server_id=serverId,version=S1Game.Version,protocol=204,unix_seconds=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/1000d,managed_bytes=GC.GetTotalMemory(false),
                updates=measuredUpdates,network_ticks=observedNetworkTicks,connected_sessions=sessions.Values.Count(s=>s.State!=null&&!s.Closing&&!s.Detached),simulated_bodies=sessions.Values.Count(s=>s.State!=null&&s.Player!=null),elapsed_seconds=Time.realtimeSinceStartupAsDouble,
                update_cpu_ms_p95=Percentile(updateCpuMilliseconds,metricsCount,.95f),update_cpu_ms_p99=Percentile(updateCpuMilliseconds,metricsCount,.99f),
                frame_interval_ms_p95=Percentile(updateIntervalsMilliseconds,metricsCount,.95f),frame_interval_ms_p99=Percentile(updateIntervalsMilliseconds,metricsCount,.99f),
                working_set_bytes=workingSet}));
        }
        [Serializable] sealed class WorldMetrics
        {
            public string purpose,run_id,server_id,version;public int protocol;public double unix_seconds;public long managed_bytes;
            public double elapsed_seconds;public int updates,connected_sessions,simulated_bodies;public long network_ticks,working_set_bytes;
            public float update_cpu_ms_p95,update_cpu_ms_p99,frame_interval_ms_p95,frame_interval_ms_p99;
        }
    }
}
