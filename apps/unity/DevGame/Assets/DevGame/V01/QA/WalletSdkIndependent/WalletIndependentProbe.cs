using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DevGame.V01.GameplayTransport;
using Newtonsoft.Json.Linq;
using UnityEditor;

namespace DevGame.V01.QA.WalletSdkIndependent
{
    public static class WalletIndependentProbe
    {
        private static Task pending;
        private static string output;
        private static JObject config;
        private static readonly JObject checks=new JObject();
        private static readonly JArray errors=new JArray();
        public static void Run()
        {
            output=Environment.GetEnvironmentVariable("DEVGAME_WALLET_QA_OUT");
            pending=Exercise();EditorApplication.update+=Poll;
        }
        private static void Poll()
        {
            if(!pending.IsCompleted)return;EditorApplication.update-=Poll;
            if(pending.IsFaulted)File.WriteAllText(Path.Combine(output,"probe-error.txt"),pending.Exception.Flatten().ToString());
            EditorApplication.Exit(pending.IsCompletedSuccessfully?0:1);
        }
        private static void Check(string id,bool condition)
        {
            checks[id]=condition;
            if(!condition)throw new Exception("QA_ASSERT_"+id);
        }
        private static ServerWalletTransport Create(bool fault=false,int deadline=4000,int capacity=2)
        {
            var identity=new X509Certificate2(File.ReadAllBytes((string)config["pfx"]),(string)config["pfx_password"],X509KeyStorageFlags.EphemeralKeySet);
            var root=new X509Certificate2(File.ReadAllBytes((string)config["ca"]));
            try{return new ServerWalletTransport(new Uri(fault?"https://localhost:19128/":"https://localhost:19122/"),identity,root,(string)config["pin"],capacity,16384,deadline);}
            catch{identity.Dispose();root.Dispose();throw;}
        }
        private static void Mode(string mode)=>File.WriteAllText(Path.Combine(output,"fault-mode"),mode);
        private static async Task WaitFile(string name)
        {
            var timer=Stopwatch.StartNew();
            while(!File.Exists(Path.Combine(output,name)))
            {if(timer.ElapsedMilliseconds>2500)throw new Exception("QA_MARKER_TIMEOUT_"+name);await Task.Delay(10).ConfigureAwait(false);}
        }
        private static async Task<WalletException> Failure(Func<Task> action,string code,WalletRequest original,string outcome="unknown")
        {
            try{await action().ConfigureAwait(false);throw new Exception("QA_EXPECTED_"+code);}
            catch(WalletException e)
            {
                Check("error_"+errors.Count,e.Code==code && e.Outcome==outcome && ReferenceEquals(e.OriginalRequest,original));
                errors.Add(new JObject{["expected_code"]=code,["code"]=e.Code,["outcome"]=e.Outcome,["operation_id"]=original.OperationId?.ToString(),["request_id"]=original.RequestId.ToString(),["original_bytes"]=Convert.ToBase64String(e.OriginalRequest.GetPreparedBytes())});
                return e;
            }
        }
        private static async Task Exercise()
        {
            try
            {
                config=JObject.Parse(File.ReadAllText(Path.Combine(output,"probe-config.json")));
                var raw=JObject.Parse((string)config["open"]);var bind=(JObject)raw["runtime_binding"];
                var actor=new WalletActorContext("test","v01-zone",new WalletRuntimeBinding(Guid.Parse((string)bind["runtime_id"]),Guid.Parse((string)bind["runtime_lease_id"]),3,2,"runtime.v01.3","profile.v01.1"),Guid.Parse((string)raw["connection_id"]),Guid.Parse((string)raw["character_session_id"]),2);
                var transfer=new WalletTransferRequest(actor,Guid.NewGuid(),Guid.NewGuid(),"RP-22222222222222222222222222222222",25);
                var bytes=transfer.GetPreparedBytes();var clone=transfer.GetPreparedBytes();clone[0]=0;
                Check("prepared_copy_isolated",Convert.ToBase64String(bytes)==Convert.ToBase64String(transfer.GetPreparedBytes()));
                File.WriteAllText(Path.Combine(output,"prepared-transfer.json"),transfer.PreparedJson);
                var real=Create();
                try
                {
                    var state=await real.OpenAsync(new WalletOpenRequest(actor,Guid.NewGuid(),Guid.NewGuid())).ConfigureAwait(false);
                    Check("real_open_funded",state.Balance==100 && state.Revision==1);
                    File.WriteAllText(Path.Combine(output,"commit-delay-once"),"QA response barrier after durable receipt");
                    var shortClient=Create(deadline:400);
                    try
                    {
                        await Failure(()=>shortClient.TransferAsync(transfer),"DEADLINE_EXCEEDED",transfer).ConfigureAwait(false);
                        File.WriteAllText(Path.Combine(output,"timeout-observed.json"),"{\"unknown\":true}");
                    }
                    finally{await shortClient.CloseAsync().ConfigureAwait(false);}
                    await WaitFile("postcommit-sql.json").ConfigureAwait(false);
                    var first=await real.TransferAsync(transfer).ConfigureAwait(false);
                    var second=await real.TransferAsync(transfer).ConfigureAwait(false);
                    Check("real_exact_retry_receipt",first.Succeeded && first.OperationId==transfer.OperationId && first.Balance==75 && first.Revision==2 && first.Entry.SignedAmount==-25 && second.OperationId==first.OperationId && second.Balance==75 && second.Revision==2);
                    var balance=await real.BalanceAsync(new WalletBalanceRequest(actor,Guid.NewGuid())).ConfigureAwait(false);
                    Check("real_balance",balance.Balance==75 && balance.Revision==2);
                    var reject=await real.TransferAsync(new WalletTransferRequest(actor,Guid.NewGuid(),Guid.NewGuid(),transfer.RecipientRpUid,999)).ConfigureAwait(false);
                    Check("real_reject",!reject.Succeeded && reject.Code=="INSUFFICIENT_FUNDS" && reject.Entry==null && reject.Balance==75);
                }
                finally{await real.CloseAsync().ConfigureAwait(false);}
                var protocol=Create(true);
                try
                {
                    foreach(string mode in new[]{"hex","HEX","octal","zeros","plus","decimal","exponent","negative_octal","revision_hex","amount_octal","signed_octal","schema_hex","line_zero","unsafe"})
                    {
                        Mode(mode);await Failure(()=>protocol.TransferAsync(transfer),"PROTOCOL_INVALID",transfer).ConfigureAwait(false);
                        Check("bytes_"+mode,Convert.ToBase64String(bytes)==Convert.ToBase64String(transfer.GetPreparedBytes()));
                    }
                    foreach(string mode in new[]{"valid_zero","valid_minus_zero","valid_max"})
                    {
                        Mode(mode);var state=await protocol.BalanceAsync(new WalletBalanceRequest(actor,Guid.NewGuid())).ConfigureAwait(false);
                        Check(mode,state.Balance==(mode=="valid_max"?9007199254740991:0) && state.Revision==(mode=="valid_max"?9007199254740991:0));
                    }
                    foreach(string mode in new[]{"valid_debit","valid_escape"})
                    {Mode(mode);var receipt=await protocol.TransferAsync(transfer).ConfigureAwait(false);Check(mode,receipt.Succeeded && receipt.Entry.SignedAmount==-25);}
                    Mode("valid_debit");var max=new WalletTransferRequest(actor,Guid.NewGuid(),Guid.NewGuid(),transfer.RecipientRpUid,9007199254740991);
                    Check("valid_signed_max",(await protocol.TransferAsync(max).ConfigureAwait(false)).Entry.SignedAmount==-9007199254740991);
                    string text="quote\" 010 0x20 +7 1e2 \\ tail";
                    string json=new JObject{["control"]=text}.ToString();
                    var wire=typeof(ServerWalletTransport).Assembly.GetType("DevGame.V01.GameplayTransport.WalletWire");
                    var parsed=(JObject)wire.GetMethod("Parse",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{Encoding.UTF8.GetBytes(json)});
                    Check("isolated_quoted_string_parser_control",(string)parsed["control"]==text);
                }
                finally{await protocol.CloseAsync().ConfigureAwait(false);}
                foreach(string phase in new[]{"headers","body"})
                {
                    Mode("delay_"+phase);var command=new WalletBalanceRequest(actor,Guid.NewGuid());var cancellation= new CancellationTokenSource();var client=Create(true);
                    try
                    {
                        var io=client.BalanceAsync(command,cancellation.Token);await WaitFile("seen-"+command.RequestId).ConfigureAwait(false);
                        cancellation.Cancel();await Failure(()=>io,"CANCELLED",command).ConfigureAwait(false);
                    }
                    finally{await client.CloseAsync().ConfigureAwait(false);cancellation.Dispose();}
                    Mode("delay_"+phase);command=new WalletBalanceRequest(actor,Guid.NewGuid());client=Create(true,deadline:500);
                    try{await Failure(()=>client.BalanceAsync(command),"DEADLINE_EXCEEDED",command).ConfigureAwait(false);}
                    finally{await client.CloseAsync().ConfigureAwait(false);}
                }
                Mode("delay_body");var blocked=Create(true,capacity:1);var accepted=new WalletBalanceRequest(actor,Guid.NewGuid());
                var pendingIO=blocked.BalanceAsync(accepted);await WaitFile("seen-"+accepted.RequestId).ConfigureAwait(false);
                var extra=new WalletBalanceRequest(actor,Guid.NewGuid());await Failure(()=>blocked.BalanceAsync(extra),"TRANSPORT_BUSY",extra,"not_sent").ConfigureAwait(false);
                var timer=Stopwatch.StartNew();
                using(var barrier=new Barrier(2))
                {
                    Func<Task> close=()=>{if(!barrier.SignalAndWait(2000))throw new Exception("QA_CLOSE_BARRIER");return blocked.CloseAsync();};
                    var a=Task.Factory.StartNew(close);var b=Task.Factory.StartNew(close);
                    await Task.WhenAll(a,b).ConfigureAwait(false);Check("same_concurrent_close_task",ReferenceEquals(a.Result,b.Result));
                    await Task.WhenAll(a.Result,b.Result).ConfigureAwait(false);
                }
                Check("accepted_task_completed_before_close",pendingIO.IsCompleted);
                await Failure(()=>pendingIO,"TRANSPORT_CLOSING",accepted).ConfigureAwait(false);
                await Failure(()=>blocked.BalanceAsync(extra),"TRANSPORT_CLOSED",extra,"not_sent").ConfigureAwait(false);
                Check("bounded_close_under_2000ms",timer.ElapsedMilliseconds<2000);
                checks["close_ms"]=timer.ElapsedMilliseconds;
            }
            finally{File.WriteAllText(Path.Combine(output,"csharp-observations.json"),new JObject{["checks"]=checks,["errors"]=errors}.ToString());}
        }
    }
}
