using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DevGame.Checkpoints;
using Newtonsoft.Json.Linq;

namespace DevGame.CheckpointRecovery
{
    public sealed class StoredLifeIntent
    {
        public LifeIntent Intent { get; }
        public bool HasReceipt { get; }
        public LifeIntentResolution Resolution { get; }
        public bool HasTerminal=>HasReceipt||Resolution!=null;
        internal StoredLifeIntent(LifeIntent intent,bool receipt,LifeIntentResolution resolution=null){Intent=intent;HasReceipt=receipt;Resolution=resolution;}
    }
    /// <summary>Отдельный sibling store. Старое unknown намерение не пересылается новой authority без producer proof.</summary>
    public sealed class DurableLifeIntentStore
    {
        const int MaxEntries=64,MaxFiles=129,MaxFileBytes=196608;
        const long MaxBytes=8388608;
        readonly string root,environment,server;
        readonly CheckpointCodec codec;
        readonly BlockingCollection<Action> queue=new BlockingCollection<Action>(4);
        readonly object gate=new object();
        readonly Dictionary<Guid,StoredLifeIntent> entries=new Dictionary<Guid,StoredLifeIntent>();
        readonly TaskCompletionSource<bool> stopped=Completion<bool>();
        PrivatePosixDirectory storage;
        volatile bool closing,faulted,atCapacity;
        long bytes;int files;
        internal Action<string> DurabilityBoundary {get;set;}
        public bool IsReady=>storage!=null&&!faulted&&!closing&&!atCapacity;
        static TaskCompletionSource<T> Completion<T>()=>new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        DurableLifeIntentStore(string directory,string env,string serverId,CheckpointCodec captureCodec)
        {
            if(captureCodec==null)throw new ArgumentNullException(nameof(captureCodec));
            RecoveryWire.Require(env=="test"||env=="staging"||env=="production");RecoveryWire.Id(new JValue(serverId));
            root=directory;environment=env;server=serverId;codec=captureCodec;
            new Thread(Run){IsBackground=true,Name="life-intent-io"}.Start();
        }
        public static async Task<DurableLifeIntentStore> OpenAsync(string directory,string environment,string serverId,CheckpointCodec codec,TimeSpan deadline,CancellationToken token=default(CancellationToken))
        {
            var store=new DurableLifeIntentStore(directory,environment,serverId,codec);
            try{await store.Enqueue(()=>{store.Initialize();return true;},deadline,token).ConfigureAwait(false);return store;}
            catch{lock(store.gate){store.closing=true;store.queue.CompleteAdding();}await store.stopped.Task.ConfigureAwait(false);throw;}
        }
        void Run()
        {
            try{foreach(var action in queue.GetConsumingEnumerable())action();}
            finally{faulted=true;storage?.Dispose();storage=null;queue.Dispose();stopped.TrySetResult(true);}
        }
        Task<T> Enqueue<T>(Func<T> operation,TimeSpan deadline,CancellationToken token)
        {
            if(deadline<=TimeSpan.Zero||deadline>TimeSpan.FromSeconds(30))throw new ArgumentOutOfRangeException(nameof(deadline));
            var done=Completion<T>();var timer=Stopwatch.StartNew();
            lock(gate)
            {
                if(closing||faulted){done.SetException(new RecoveryException("LIFE_STORE_NOT_READY"));return done.Task;}
                if(!queue.TryAdd(()=>
                {
                    try
                    {
                        Check();if(faulted)throw new RecoveryException("LIFE_STORE_NOT_READY");
                        T result=operation();Check();done.TrySetResult(result);
                    }
                    catch(Exception e){done.TrySetException(e);}
                    void Check(){token.ThrowIfCancellationRequested();if(timer.Elapsed>=deadline)throw new RecoveryException("LIFE_STORE_DEADLINE");}
                }))done.SetException(new RecoveryException("LIFE_STORE_QUEUE_FULL"));
            }
            return done.Task;
        }
        void Scope(LifeIntent intent)=>RecoveryWire.Require(intent.Environment==environment&&intent.ServerId==server,"LIFE_STORE_SCOPE");
        public Task<IReadOnlyList<StoredLifeIntent>> SnapshotAsync(TimeSpan deadline,CancellationToken token=default(CancellationToken))=>
            Enqueue<IReadOnlyList<StoredLifeIntent>>(()=>Array.AsReadOnly(entries.Values.OrderBy(e=>e.Intent.OperationId).ToArray()),deadline,token);
        public Task PersistAsync(LifeIntent intent,TimeSpan deadline,CancellationToken token=default(CancellationToken))=>Enqueue(()=>
        {
            if(intent==null)throw new ArgumentNullException(nameof(intent));Scope(intent);
            if(entries.TryGetValue(intent.OperationId,out var prior))
            {RecoveryWire.Require(prior.Intent.RequestSha256==intent.RequestSha256&&prior.Intent.CharacterId==intent.CharacterId,"LIFE_INTENT_CONFLICT");return true;}
            RecoveryWire.Require(entries.Count<MaxEntries&&!entries.Values.Any(e=>e.Intent.CharacterId==intent.CharacterId),"LIFE_STORE_CAPACITY");
            byte[] packet=Packet(new JObject{["kind"]="intent",["intent"]=intent.Envelope()});Capacity(packet.Length,added:intent);
            Mutate(()=>Publish(intent.OperationId,".intent",packet));entries.Add(intent.OperationId,new StoredLifeIntent(intent,false));RefreshCapacity();return true;
        },deadline,token);
        public Task<LifeIntentReceipt> RecordReceiptAsync(Guid operation,int status,byte[] response,TimeSpan deadline,CancellationToken token=default(CancellationToken))
        {
            RecoveryWire.Require(response!=null&&response.Length<=32768);var copy=(byte[])response.Clone();
            return Enqueue(()=>
            {
                RecoveryWire.Require(entries.TryGetValue(operation,out var entry),"LIFE_INTENT_MISSING");
                var receipt=entry.Intent.DecodeReceipt(status,copy);if(!receipt.IsTerminal||entry.HasReceipt)return receipt;
                if(entry.Resolution!=null)
                {RecoveryWire.Require(entry.Resolution.Disposition==LifeIntentDisposition.Committed&&entry.Resolution.GetOriginalReceiptBytes().SequenceEqual(copy),"LIFE_TERMINAL_CONFLICT");return receipt;}
                byte[] packet=Packet(new JObject{["kind"]="receipt",["intent"]=entry.Intent.Envelope(),["response_base64"]=Convert.ToBase64String(copy)});Capacity(packet.Length,completed:operation);
                Mutate(()=>Publish(operation,".receipt",packet));entries[operation]=new StoredLifeIntent(entry.Intent,true);RefreshCapacity();return receipt;
            },deadline,token);
        }
        public Task<LifeIntentResolution> RecordResolutionAsync(Guid operation,byte[] response,TimeSpan deadline,CancellationToken token=default(CancellationToken))
        {
            RecoveryWire.Require(response!=null&&response.Length<=65536);var copy=(byte[])response.Clone();
            return Enqueue(()=>
            {
                RecoveryWire.Require(entries.TryGetValue(operation,out var entry),"LIFE_INTENT_MISSING");var resolution=LifeIntentResolution.Decode(entry.Intent,copy);
                if(entry.Resolution!=null)
                {RecoveryWire.Require(entry.Resolution.GetBytes().SequenceEqual(copy),"LIFE_TERMINAL_CONFLICT");return entry.Resolution;}
                RecoveryWire.Require(!entry.HasReceipt,"LIFE_TERMINAL_CONFLICT");
                byte[] packet=Packet(new JObject{["kind"]="resolution",["intent"]=entry.Intent.Envelope(),["response_base64"]=Convert.ToBase64String(copy)});Capacity(packet.Length,completed:operation);
                Mutate(()=>Publish(operation,".resolution",packet));entries[operation]=new StoredLifeIntent(entry.Intent,false,resolution);RefreshCapacity();return resolution;
            },deadline,token);
        }
        public Task<LocalLifeIntentRecord> ReadLocalRecordAsync(Guid operation,TimeSpan deadline,CancellationToken token=default(CancellationToken))=>Enqueue(()=>
        {
            RecoveryWire.Require(entries.TryGetValue(operation,out var entry)&&!entry.HasTerminal,"LIFE_LOCAL_INTENT_REQUIRED");
            string path=PathFor(operation,".intent");var stored=Read(path);RecoveryWire.Members(stored,"kind intent");RecoveryWire.Require(RecoveryWire.Text(stored["kind"])=="intent");
            var intent=LifeIntent.Read(codec,RecoveryWire.Object(stored["intent"]));RecoveryWire.Require(intent.OperationId==operation&&intent.CharacterId==entry.Intent.CharacterId&&intent.RequestSha256==entry.Intent.RequestSha256,"LIFE_STORE_CORRUPT");
            return new LocalLifeIntentRecord(intent,RecoveryWire.Digest(File.ReadAllBytes(path)));
        },deadline,token);
        public Task CleanupAsync(Guid operation,TimeSpan deadline,CancellationToken token=default(CancellationToken))=>Enqueue(()=>
        {
            RecoveryWire.Require(entries.TryGetValue(operation,out var entry)&&entry.HasTerminal,"LIFE_RECEIPT_REQUIRED");
            Mutate(()=>{Delete(operation,".intent");DurabilityBoundary?.Invoke("intent-deleted");Delete(operation,".receipt");DurabilityBoundary?.Invoke("receipt-deleted");Delete(operation,".resolution");DurabilityBoundary?.Invoke("resolution-deleted");});entries.Remove(operation);RefreshCapacity();return true;
        },deadline,token);
        public async Task ShutdownAsync(TimeSpan deadline,CancellationToken token=default(CancellationToken))
        {
            if(deadline<=TimeSpan.Zero||deadline>TimeSpan.FromSeconds(30))throw new ArgumentOutOfRangeException(nameof(deadline));
            lock(gate){if(!closing){closing=true;queue.CompleteAdding();}}
            if(await Task.WhenAny(stopped.Task,Task.Delay(deadline,token)).ConfigureAwait(false)!=stopped.Task)
            {token.ThrowIfCancellationRequested();throw new RecoveryException("LIFE_STORE_SHUTDOWN_PENDING");}
            await stopped.Task.ConfigureAwait(false);
        }
        static int TerminalReserve(LifeIntent intent)
        {
            // Base64 не требует JSON escaping. Резерв включает полный envelope именно этой original записи.
            return checked(Packet(new JObject{["kind"]="resolution",["intent"]=intent.Envelope(),["response_base64"]=""}).Length+((65536+2)/3)*4);
        }
        long ReservedBytes(Guid? completed=null)=>entries.Values.Where(e=>!e.HasTerminal&&e.Intent.OperationId!=completed).Sum(e=>(long)TerminalReserve(e.Intent));
        int ReservedFiles(Guid? completed=null)=>entries.Values.Count(e=>!e.HasTerminal&&e.Intent.OperationId!=completed);
        void RefreshCapacity()=>atCapacity=entries.Count>=MaxEntries||bytes+ReservedBytes()>=MaxBytes||files+ReservedFiles()>=MaxFiles;
        void Capacity(int extra,Guid? completed=null,LifeIntent added=null)
        {
            long before=bytes+ReservedBytes(),after=bytes+extra+ReservedBytes(completed)+(added==null?0:TerminalReserve(added));
            // Старый v1 store мог быть overcommitted. Он не принимает новые intents, но может безопасно
            // дренировать по одному terminal+cleanup без роста obligation и без расширения actual quota.
            bool historicalDrain=completed.HasValue&&before>MaxBytes&&after<=before;
            int futureFiles=files+1+ReservedFiles(completed)+(added==null?0:1);
            if(extra>MaxFileBytes||bytes+extra>MaxBytes||(after>MaxBytes&&!historicalDrain)||futureFiles>MaxFiles)
            {atCapacity=true;throw new RecoveryException("LIFE_STORE_CAPACITY");}
        }
        void Mutate(Action operation){try{operation();}catch{faulted=true;throw;}}
        string PathFor(Guid id,string suffix)=>Path.Combine(root,id.ToString("D")+suffix);
        void Publish(Guid id,string suffix,byte[] packet)
        {
            string final=PathFor(id,suffix),tmp=final+".tmp";storage.WriteNew(tmp,packet);DurabilityBoundary?.Invoke(suffix+"-flushed");
            storage.Publish(tmp,final);bytes+=packet.Length;files++;DurabilityBoundary?.Invoke(suffix+"-published");
        }
        void Delete(Guid id,string suffix)
        {
            string path=PathFor(id,suffix);if(!File.Exists(path))return;storage.ValidateFile(path);long size=new FileInfo(path).Length;
            File.Delete(path);storage.SyncDirectory();bytes-=size;files--;
        }
        static byte[] Packet(JObject value)
        {
            byte[] raw=RecoveryWire.Encode(value),header=RecoveryWire.Utf8.GetBytes(RecoveryWire.Digest(raw)+"\n");
            var result=new byte[raw.Length+header.Length];Buffer.BlockCopy(header,0,result,0,header.Length);Buffer.BlockCopy(raw,0,result,header.Length,raw.Length);return result;
        }
        JObject Read(string path)
        {
            storage.ValidateFile(path);long size=new FileInfo(path).Length;
            RecoveryWire.Require(size>65&&size<=MaxFileBytes,"LIFE_STORE_CORRUPT");var packet=File.ReadAllBytes(path);
            RecoveryWire.Require(packet.Length==size&&packet[64]==10,"LIFE_STORE_CORRUPT");var raw=new byte[packet.Length-65];Buffer.BlockCopy(packet,65,raw,0,raw.Length);
            RecoveryWire.Require(RecoveryWire.Utf8.GetString(packet,0,64)==RecoveryWire.Digest(raw),"LIFE_STORE_CORRUPT");return RecoveryWire.Parse(raw,MaxFileBytes);
        }
        void Initialize()
        {
            storage=new PrivatePosixDirectory(root);var names=new Dictionary<string,byte[]>();
            foreach(string path in Directory.EnumerateFileSystemEntries(root))
            {
                RecoveryWire.Require(++files<=MaxFiles,"LIFE_STORE_CAPACITY");storage.ValidateFile(path);long size=new FileInfo(path).Length;
                bytes+=size;RecoveryWire.Require(size<=MaxFileBytes&&bytes<=MaxBytes,"LIFE_STORE_CAPACITY");
                string name=Path.GetFileName(path);if(name=="owner.lock"){RecoveryWire.Require(size==0,"LIFE_STORE_CORRUPT");continue;}
                string final=name.EndsWith(".tmp",StringComparison.Ordinal)?name.Substring(0,name.Length-4):name;
                bool resolved=final.EndsWith(".resolution",StringComparison.Ordinal),receipt=final.EndsWith(".receipt",StringComparison.Ordinal),terminal=resolved||receipt;
                string suffix=resolved?".resolution":receipt?".receipt":".intent";
                RecoveryWire.Require(final.EndsWith(suffix,StringComparison.Ordinal)&&final.Length==36+suffix.Length,"LIFE_STORE_CORRUPT");
                Guid id=RecoveryWire.Uuid(new JValue(final.Substring(0,36)));var record=Read(path);
                RecoveryWire.Members(record,terminal?"kind intent response_base64":"kind intent");
                RecoveryWire.Require(RecoveryWire.Text(record["kind"])==(resolved?"resolution":receipt?"receipt":"intent"));
                var intent=LifeIntent.Read(codec,RecoveryWire.Object(record["intent"]));Scope(intent);RecoveryWire.Require(id==intent.OperationId,"LIFE_STORE_CORRUPT");
                LifeIntentResolution resolution=resolved?LifeIntentResolution.Decode(intent,RecoveryWire.Base64(record["response_base64"],65536)):null;
                if(receipt)RecoveryWire.Require(intent.DecodeReceipt(200,RecoveryWire.Base64(record["response_base64"],32768)).IsTerminal,"LIFE_STORE_CORRUPT");
                if(entries.TryGetValue(id,out var prior))
                {
                    RecoveryWire.Require(prior.Intent.CharacterId==intent.CharacterId&&prior.Intent.RequestSha256==intent.RequestSha256&&!(receipt&&prior.Resolution!=null)&&!(resolved&&prior.HasReceipt),"LIFE_STORE_CORRUPT");
                    if(resolution!=null&&prior.Resolution!=null)RecoveryWire.Require(resolution.GetBytes().SequenceEqual(prior.Resolution.GetBytes()),"LIFE_STORE_CORRUPT");
                    receipt|=prior.HasReceipt;resolution=resolution??prior.Resolution;
                }
                else RecoveryWire.Require(entries.Count<MaxEntries&&!entries.Values.Any(e=>e.Intent.CharacterId==intent.CharacterId),"LIFE_STORE_CORRUPT");
                entries[id]=new StoredLifeIntent(intent,receipt,resolution);
                byte[] raw=File.ReadAllBytes(path);if(names.TryGetValue(final,out var duplicate))RecoveryWire.Require(raw.SequenceEqual(duplicate),"LIFE_STORE_CORRUPT");else names.Add(final,raw);
            }
            foreach(string tmp in Directory.EnumerateFiles(root,"*.tmp"))
            {string final=tmp.Substring(0,tmp.Length-4);if(File.Exists(final)){bytes-=new FileInfo(tmp).Length;files--;File.Delete(tmp);storage.SyncDirectory();}else storage.Publish(tmp,final);}
            RefreshCapacity();
        }
    }
}
