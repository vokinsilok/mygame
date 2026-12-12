using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Newtonsoft.Json.Linq;
using Unity.Collections;
using Unity.Networking.Transport;
using Unity.Networking.Transport.TLS;
using Unity.Networking.Transport.Utilities;
using UnityEngine;

namespace DevGame.LaunchHandoffRnd
{
    // Только собственная сцена и явный test mode; не регистрируется в обычной игре.
    public sealed class HandoffProbe : MonoBehaviour
    {
        public const int Limit = 16384;
        readonly ConcurrentQueue<Action> pending = new ConcurrentQueue<Action>();
        NetworkDriver driver;
        NetworkPipeline pipeline;
        NetworkConnection connection;
        Stream input;
        bool server, connected, sent, finished;
        byte[] frame;
        long expires;
        float started, finishAt;
        string output;
        readonly object reportGate = new object();
        string Arg(string key) { var a=Environment.GetCommandLineArgs(); int i=Array.IndexOf(a,key); return i>=0&&i+1<a.Length?a[i+1]:null; }
        void Report(string code, int length=0, string hash="")
        {
            lock(reportGate) File.AppendAllText(output, new JObject { ["code"]=code,["length"]=length,["sha256"]=hash,["ms"]=(long)((DateTime.UtcNow-startUtc).TotalMilliseconds),["playerObjects"]=UnityEngine.Object.FindObjectsByType<Unity.Netcode.NetworkObject>(FindObjectsSortMode.None).Length }.ToString(Newtonsoft.Json.Formatting.None)+"\n");
        }
        DateTime startUtc;
        void Start()
        {
            if(Arg("--lhr-test")!="1") { Application.Quit(64); return; }
            startUtc=DateTime.UtcNow; started=Time.realtimeSinceStartup; output=Arg("--lhr-output");
            try
            {
                server=Arg("--lhr-role")=="server";
                var settings=new NetworkSettings();
                try
                {
                    settings.WithNetworkConfigParameters(connectTimeoutMS:250,maxConnectAttempts:8,disconnectTimeoutMS:4000);
                    settings.WithFragmentationStageParameters(payloadCapacity:Limit);
                    settings.WithReliableStageParameters(windowSize:64);
                    if(server) settings.WithSecureServerParameters(File.ReadAllText(Arg("--lhr-cert")),File.ReadAllText(Arg("--lhr-key")));
                    else settings.WithSecureClientParameters(File.ReadAllText(Arg("--lhr-ca")),Arg("--lhr-name"));
                    driver=NetworkDriver.Create(settings);
                }
                finally { settings.Dispose(); }
                pipeline=driver.CreatePipeline(typeof(FragmentationPipelineStage),typeof(ReliableSequencedPipelineStage));
                var endpoint=NetworkEndpoint.LoopbackIpv4.WithPort(ushort.Parse(Arg("--lhr-port")));
                if(server) { if(driver.Bind(endpoint)!=0||driver.Listen()!=0) throw new InvalidOperationException(); }
                else connection=driver.Connect(endpoint);
                Report("READY");
                if(server)
                {
                    input=Console.OpenStandardInput();
                    new Thread(ReadServerControl) { IsBackground=true,Name="LHR-server-control" }.Start();
                }
                else { input=Console.OpenStandardInput(); var reader=new Thread(ReadFrames) { IsBackground=true,Name="LHR-bounded-stdin" }; reader.Start(); }
            }
            catch(Exception e) { Report("START_FAILED_"+e.GetType().Name); Finish(); }
        }
        void ReadServerControl()
        {
            try { while(input.ReadByte()>=0) {} pending.Enqueue(()=> { Report("CONTROL_EOF"); Finish(); }); }
            catch(ObjectDisposedException) { /* Поток закрывается при уничтожении test scene. */ }
            catch(IOException) { pending.Enqueue(()=> { Report("CONTROL_IO_FAILED"); Finish(); }); }
        }
        void ReadExact(byte[] bytes)
        {
            int n=0;
            while(n<bytes.Length) { int got=input.Read(bytes,n,bytes.Length-n); if(got==0) throw new EndOfStreamException(); n+=got; }
        }
        void ReadFrames()
        {
            byte[] bytes=null;
            try
            {
                var h=new byte[4]; ReadExact(h);
                uint size=((uint)h[0]<<24)|((uint)h[1]<<16)|((uint)h[2]<<8)|h[3];
                if(size==0||size>Limit) { pending.Enqueue(()=>{ Report("FRAME_SIZE"); Finish(); }); return; }
                bytes=new byte[size]; ReadExact(bytes);
                string text=new UTF8Encoding(false,true).GetString(bytes);
                var json=JObject.Parse(text, new Newtonsoft.Json.Linq.JsonLoadSettings { DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error });
                string[] fields={"type","schema_version","expires_unix_ms","ticket"};
                if(!json.Properties().Select(p=>p.Name).OrderBy(s=>s).SequenceEqual(fields.OrderBy(s=>s)) || (string)json["type"]!="lhr.ticket" || json["schema_version"].Type!=JTokenType.Integer || (int)json["schema_version"]!=1 || json["expires_unix_ms"].Type!=JTokenType.Integer || json["ticket"].Type!=JTokenType.String || string.IsNullOrEmpty((string)json["ticket"])) throw new FormatException();
                long deadline=(long)json["expires_unix_ms"]; byte[] accepted=bytes; bytes=null;
                pending.Enqueue(()=> { frame=accepted; expires=deadline; Report("FRAME_ACCEPTED",frame.Length); });
                // Второй frame никогда не является повторным admission.
                int extra=input.ReadByte();
                if(extra>=0) pending.Enqueue(()=>{ Report("DUPLICATE_FRAME"); Finish(); });
            }
            catch(EndOfStreamException) { pending.Enqueue(()=>{ Report("IPC_EOF"); Finish(); }); }
            catch(DecoderFallbackException) { pending.Enqueue(()=>{ Report("UTF8_INVALID"); Finish(); }); }
            catch(Exception e) when(e is Newtonsoft.Json.JsonException || e is FormatException || e is InvalidCastException || e is OverflowException || e is ArgumentException)
            { pending.Enqueue(()=>{ Report("SCHEMA_INVALID"); Finish(); }); }
            catch(Exception e) { string code="IPC_FAILED_"+e.GetType().Name; pending.Enqueue(()=>{ Report(code); Finish(); }); }
            finally { if(bytes!=null) Array.Clear(bytes,0,bytes.Length); }
        }
        void Pump()
        {
            driver.ScheduleUpdate().Complete();
            if(server) { var accepted=driver.Accept(); if(accepted.IsCreated) { connection=accepted; connected=true; Report("DTLS_CONNECTED"); } }
            Unity.Networking.Transport.NetworkEvent.Type kind;
            while((kind=driver.PopEvent(out var peer,out var data))!=Unity.Networking.Transport.NetworkEvent.Type.Empty)
            {
                if(kind==Unity.Networking.Transport.NetworkEvent.Type.Connect) { connected=true; Report("DTLS_CONNECTED"); }
                if(kind==Unity.Networking.Transport.NetworkEvent.Type.Data)
                {
                    if(server)
                    {
                        if(data.Length>Limit||sent) { Report("NETWORK_REJECT"); Finish(); return; }
                        sent=true; var received=new byte[data.Length]; for(int i=0;i<received.Length;i++) received[i]=data.ReadByte();
                        string hash; using(var sha=SHA256.Create()) hash=BitConverter.ToString(sha.ComputeHash(received)).Replace("-","").ToLowerInvariant();
                        Report("ENCRYPTED_RECEIVED",received.Length,hash); Array.Clear(received,0,received.Length);
                        if(!Send(Encoding.ASCII.GetBytes("ACK"))) return;
                    }
                    else { Report("ACK_RECEIVED"); finishAt=Time.realtimeSinceStartup+.2f; }
                }
                if(kind==Unity.Networking.Transport.NetworkEvent.Type.Disconnect) { Report("DISCONNECTED"); Finish(); return; }
            }
        }
        bool Send(byte[] bytes)
        {
            int code=driver.BeginSend(pipeline,connection,out var writer);
            if(code!=0) { Report("SEND_FAILED"); Finish(); return false; }
            for(int i=0;i<bytes.Length;i++) writer.WriteByte(bytes[i]);
            if(driver.EndSend(writer)<0) { Report("SEND_FAILED"); Finish(); return false; }
            return true;
        }
        void Update()
        {
            while(pending.TryDequeue(out var action)) action();
            if(finished) return;
            if(driver.IsCreated) Pump();
            if(finished) return;
            if(frame!=null&&!sent)
            {
                long now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                if(expires<=now||expires>now+60000) { Report("TICKET_EXPIRED_OR_UNBOUNDED"); Finish(); }
                else if(connected) { sent=true; if(!Send(frame)) return; Report("ENCRYPTED_SENT",frame.Length); Array.Clear(frame,0,frame.Length); frame=null; }
            }

            if(finishAt>0&&Time.realtimeSinceStartup>=finishAt) Finish();
            if(Time.realtimeSinceStartup-started>10) { Report("DEADLINE"); Finish(); }
        }
        void Finish() { if(finished)return; finished=true; if(frame!=null) { Array.Clear(frame,0,frame.Length);frame=null; } if(driver.IsCreated) driver.Dispose(); Report("EXIT"); Application.Quit(0); }
        void OnDestroy() { input?.Dispose(); if(!finished&&driver.IsCreated) driver.Dispose(); }
    }
}
