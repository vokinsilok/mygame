using System;
using System.IO;
using System.Diagnostics;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using DevGame.V01.GameplayTransport;
using Newtonsoft.Json.Linq;
using UnityEditor;

namespace DevGame.V01.QA.GameplayTransport
{
    public static class GameplayTransportProbe
    {
        private static Task running;
        private static string output;
        public static void Run()
        {
            output=Environment.GetEnvironmentVariable("DEVGAME_TRANSPORT_OUT");
            running=Execute();EditorApplication.update+=Tick;
        }
        private static void Tick()
        {
            if(!running.IsCompleted)return;EditorApplication.update-=Tick;
            if(running.IsFaulted)File.WriteAllText(Path.Combine(output,"probe-error.json"),new JObject { ["error"]=running.Exception.Flatten().ToString() }.ToString());
            EditorApplication.Exit(running.IsCompletedSuccessfully?0:1);
        }
        private static JObject config,result;
        private static WalletActorContext actor;
        private static ServerWalletTransport Create(bool fault=false,int deadline=4000,int capacity=2,string pin=null,string ca=null,string endpoint=null)
        {
            var identity=new X509Certificate2(File.ReadAllBytes((string)config["pfx"]),(string)config["pfx_password"],X509KeyStorageFlags.EphemeralKeySet);
            var root=new X509Certificate2(File.ReadAllBytes(ca??(string)config["ca"]));
            try { return new ServerWalletTransport(new Uri(endpoint??(fault?"https://localhost:18978/":(string)config["endpoint"])),identity,root,pin??(string)config["pin"],capacity,16384,deadline); }
            catch { identity.Dispose();root.Dispose();throw; }
        }
        private static async Task Execute()
        {
            config=JObject.Parse(File.ReadAllText(Path.Combine(output,"probe-config.json")));result=new JObject();
            var b=JObject.Parse((string)config["open"]);var r=(JObject)b["runtime_binding"];
            actor=new WalletActorContext((string)b["environment"],(string)b["server_id"],new WalletRuntimeBinding(Guid.Parse((string)r["runtime_id"]),Guid.Parse((string)r["runtime_lease_id"]),(long)r["deployment_generation"],(long)r["runtime_epoch"],(string)r["runtime_release_id"],(string)r["profile_lock_revision"]),Guid.Parse((string)b["connection_id"]),Guid.Parse((string)b["character_session_id"]),(long)b["character_epoch"]);
            var opened=new WalletOpenRequest(actor,Guid.NewGuid(),Guid.NewGuid());var balance=new WalletBalanceRequest(actor,Guid.NewGuid());
            var transfer=new WalletTransferRequest(actor,Guid.NewGuid(),Guid.NewGuid(),"RP-"+new string('2',32),25);
            var client=Create();
            try
            {
                var state=await client.OpenAsync(opened).ConfigureAwait(false);Check(state.Balance==100 && state.Revision==1,"OPEN_FUNDED_STATE");
                File.WriteAllText(Path.Combine(output,"commit-delay-once"),"delay response body after durable receipt");
                var shortDeadline=Create(deadline:300);
                try
                {
                    var unknown=await Expect(()=>AsState(shortDeadline.TransferAsync(transfer)),"DEADLINE_EXCEEDED").ConfigureAwait(false);
                    Check(unknown.Outcome=="unknown" && ReferenceEquals(unknown.OriginalRequest,transfer),"COMMIT_UNKNOWN_ORIGINAL");
                    result["commit_response_unknown"]=true;
                }
                finally { await shortDeadline.CloseAsync().ConfigureAwait(false); }
                var first=await client.TransferAsync(transfer).ConfigureAwait(false);var repeat=await client.TransferAsync(transfer).ConfigureAwait(false);
                Check(first.Succeeded && first.Balance==75 && first.Revision==2 && first.Entry.SignedAmount==-25 && repeat.OperationId==first.OperationId && repeat.Balance==first.Balance && repeat.Revision==first.Revision,"EXACT_RETRY");
                var latest=await client.BalanceAsync(balance).ConfigureAwait(false);Check(latest.Balance==75 && latest.Revision==2,"BALANCE_AFTER_TRANSFER");
                var rejected=await client.TransferAsync(new WalletTransferRequest(actor,Guid.NewGuid(),Guid.NewGuid(),transfer.RecipientRpUid,999)).ConfigureAwait(false);
                Check(!rejected.Succeeded && rejected.Code=="INSUFFICIENT_FUNDS" && rejected.Entry==null && rejected.Balance==75,"DOMAIN_REJECTION");result["domain_rejected"]=true;
                result["real_transfer"]=new JObject { ["operation_id"]=transfer.OperationId.ToString(),["prepared_json"]=transfer.PreparedJson,["balance"]=latest.Balance,["revision"]=latest.Revision,["exact_retry"]=true };
                foreach(var variant in new[]{"pin","ca","name"})
                {
                    var negative=Create(pin:variant=="pin"?new string('0',64):null,ca:variant=="ca"?(string)config["wrong_ca"]:null,endpoint:variant=="name"?"https://127.0.0.1:18962/":null);
                    try { var error=await Expect(()=>negative.BalanceAsync(balance),"TRANSPORT_FAILED").ConfigureAwait(false);result["wrong_"+variant]=error.Code; }
                    finally { await negative.CloseAsync().ConfigureAwait(false); }
                }
            }
            finally { await client.CloseAsync().ConfigureAwait(false); }
            result["numeric"]=await WalletNumericChecks.Run(output,actor,transfer,()=>Create(true)).ConfigureAwait(false);
            try
            {
                foreach(var mode in new[]{"duplicate","unknown","float","bool","depth","scope","correlation","malformed","trailing","singlequote","oversize","contenttype","charset","invalidutf8","currency","safeinteger","negative","missing","rootarray","comments","statuscode","receipt","remote503"})
                {
                    File.WriteAllText(Path.Combine(output,"fault-mode"),mode);var fault=Create(true);
                    try
                    {
                        var error=await Expect(()=>mode=="receipt"?AsState(fault.TransferAsync(transfer)):fault.BalanceAsync(balance),mode=="remote503"?"ECONOMY_UNAVAILABLE":mode=="oversize"?"PROTOCOL_BODY_TOO_LARGE":(mode=="contenttype" || mode=="charset")?"PROTOCOL_CONTENT_TYPE":"PROTOCOL_INVALID").ConfigureAwait(false);
                        Check(mode!="remote503" || (error.HttpStatus==503 && error.Outcome=="unknown" && error.Retryable==true && error.CorrelationId.HasValue && error.Kind==WalletFailureKind.Remote),"REMOTE_FIELDS");
                        result[mode]=new JObject { ["code"]=error.Code,["outcome"]=error.Outcome,["status"]=error.HttpStatus };
                    }
                    finally { await fault.CloseAsync().ConfigureAwait(false); }
                }
                foreach(var phase in new[]{"headers","body"})
                {
                    File.Delete(Path.Combine(output,"fault-seen"));File.WriteAllText(Path.Combine(output,"fault-mode"),"delay_"+phase);var fault=Create(true);using(var cancel=new CancellationTokenSource())
                    {
                        try { var pending=fault.TransferAsync(transfer,cancel.Token);await WaitSeen().ConfigureAwait(false);cancel.Cancel();var error=await Expect(()=>AsState(pending),"CANCELLED").ConfigureAwait(false);Check(error.Outcome=="unknown" && ReferenceEquals(error.OriginalRequest,transfer),"CANCEL_UNKNOWN");result["cancel_"+phase]=true; }
                        finally { await fault.CloseAsync().ConfigureAwait(false); }
                    }
                    File.Delete(Path.Combine(output,"fault-seen"));File.WriteAllText(Path.Combine(output,"fault-mode"),"delay_"+phase);fault=Create(true,deadline:250);
                    try { var error=await Expect(()=>AsState(fault.TransferAsync(transfer)),"DEADLINE_EXCEEDED").ConfigureAwait(false);Check(error.Outcome=="unknown","TIMEOUT_UNKNOWN");result["deadline_"+phase]=true; }
                    finally { await fault.CloseAsync().ConfigureAwait(false); }
                }
                File.Delete(Path.Combine(output,"fault-seen"));File.WriteAllText(Path.Combine(output,"fault-mode"),"delay_body");var bounded=Create(true,capacity:1);
                var inFlight=bounded.TransferAsync(transfer);await WaitSeen().ConfigureAwait(false);
                await Expect(()=>bounded.BalanceAsync(balance),"TRANSPORT_BUSY").ConfigureAwait(false);
                var timer=Stopwatch.StartNew();var close1=bounded.CloseAsync();var close2=bounded.CloseAsync();Check(ReferenceEquals(close1,close2),"IDEMPOTENT_CLOSE");
                await Expect(()=>AsState(inFlight),"TRANSPORT_CLOSING").ConfigureAwait(false);await Task.WhenAll(close1,close2).ConfigureAwait(false);
                await Expect(()=>bounded.BalanceAsync(balance),"TRANSPORT_CLOSED").ConfigureAwait(false);Check(timer.ElapsedMilliseconds<2000,"BOUNDED_CLOSE");result["close_ms"]=timer.ElapsedMilliseconds;
            }
            finally { File.WriteAllText(Path.Combine(output,"probe-result.json"),result.ToString()); }
        }
        private static async Task<WalletState> AsState(Task<WalletTransferReceipt> task)=>await task.ConfigureAwait(false);
        private static async Task WaitSeen()
        {
            var timer=Stopwatch.StartNew();while(!File.Exists(Path.Combine(output,"fault-seen"))) { if(timer.ElapsedMilliseconds>2000)throw new Exception("FAULT_NOT_SEEN");await Task.Delay(10).ConfigureAwait(false); }
            File.Delete(Path.Combine(output,"fault-seen"));
        }
        private static async Task<WalletException> Expect(Func<Task<WalletState>> call,string code)
        {
            try { await call().ConfigureAwait(false);throw new Exception("EXPECTED_ERROR_"+code); }
            catch(WalletException e) { Check(e.Code==code,"ERROR_"+code+"_GOT_"+e.Code);return e; }
        }
        private static void Check(bool value,string code) { if(!value)throw new Exception(code); }
    }
}
