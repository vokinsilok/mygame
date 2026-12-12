#if UNITY_EDITOR || UNITY_SERVER
using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Text;

namespace DevGame.V01.GameplayTransport
{
    public sealed class WalletRuntimeBinding
    {
        internal readonly JObject Json;
        public WalletRuntimeBinding(Guid runtimeId, Guid leaseId, long generation, long epoch, string release, string profile)
        {
            WalletWire.Uuid(runtimeId); WalletWire.Uuid(leaseId); WalletWire.Counter(generation,1); WalletWire.Counter(epoch,1);
            WalletWire.Label(release); WalletWire.Label(profile);
            Json = new JObject { ["runtime_id"]=runtimeId.ToString(), ["runtime_lease_id"]=leaseId.ToString(),
                ["deployment_generation"]=generation, ["runtime_epoch"]=epoch, ["runtime_release_id"]=release, ["profile_lock_revision"]=profile };
        }
    }

    // Контекст задаёт trusted server caller; сам DTO не доказывает authority.
    public sealed class WalletActorContext
    {
        public string Environment { get; }
        public string ServerId { get; }
        internal readonly JObject Json;
        public WalletActorContext(string environment, string serverId, WalletRuntimeBinding runtime, Guid connection, Guid session, long epoch)
        {
            if (environment!="dev" && environment!="test" && environment!="staging" && environment!="prod") throw new ArgumentException("ENVIRONMENT_INVALID");
            WalletWire.Pattern(serverId,"^[a-z0-9][a-z0-9-]{0,62}$"); WalletWire.Uuid(connection); WalletWire.Uuid(session); WalletWire.Counter(epoch,1);
            Environment=environment;ServerId=serverId;
            Json=new JObject { ["schema_version"]=1,["environment"]=environment,["server_id"]=serverId,
                ["runtime_binding"]=(runtime??throw new ArgumentNullException(nameof(runtime))).Json.DeepClone(),
                ["connection_id"]=connection.ToString(),["character_session_id"]=session.ToString(),["character_epoch"]=epoch,["currency"]="credit.v1" };
        }
    }

    public abstract class WalletRequest
    {
        public WalletActorContext Actor { get; }
        public Guid RequestId { get; }
        public Guid? OperationId { get; }
        internal string Route { get; }
        internal byte[] Bytes { get; private set; }
        public byte[] GetPreparedBytes() => (byte[])Bytes.Clone();
        public string PreparedJson => Encoding.UTF8.GetString(Bytes);
        protected WalletRequest(WalletActorContext actor,Guid requestId,Guid? operationId,string type,string route)
        {
            Actor=actor??throw new ArgumentNullException(nameof(actor));WalletWire.Uuid(requestId);if(operationId.HasValue)WalletWire.Uuid(operationId.Value);
            RequestId=requestId;OperationId=operationId;Route=route;
            var body=(JObject)actor.Json.DeepClone();body["request_id"]=requestId.ToString();body["type"]=type;
            if(operationId.HasValue)body["operation_id"]=operationId.Value.ToString();SetBody(body);
        }
        internal void SetBody(JObject body) { Bytes=new UTF8Encoding(false,true).GetBytes(body.ToString(Formatting.None)); }
    }
    public sealed class WalletOpenRequest : WalletRequest
    {
        public WalletOpenRequest(WalletActorContext actor,Guid requestId,Guid operationId):base(actor,requestId,operationId,"wallet_open","/runtime/v1/wallet:open") { }
    }
    public sealed class WalletBalanceRequest : WalletRequest
    {
        public WalletBalanceRequest(WalletActorContext actor,Guid requestId):base(actor,requestId,null,"wallet_balance_query","/runtime/v1/wallet:balance") { }
    }
    public sealed class WalletTransferRequest : WalletRequest
    {
        public string RecipientRpUid { get; }
        public long Amount { get; }
        public WalletTransferRequest(WalletActorContext actor,Guid requestId,Guid operationId,string recipientRpUid,long amount):base(actor,requestId,operationId,"wallet_transfer_request","/runtime/v1/wallet/transfers")
        {
            WalletWire.Pattern(recipientRpUid,"^RP-[0-9a-f]{32}$");WalletWire.Counter(amount,1);RecipientRpUid=recipientRpUid;Amount=amount;
            var body=JObject.Parse(PreparedJson);body["recipient_rp_uid"]=recipientRpUid;body["amount"]=amount;SetBody(body);
        }
    }
    public class WalletState
    {
        public long Balance { get; }
        public long Revision { get; }
        internal WalletState(long balance,long revision) { Balance=balance;Revision=revision; }
    }
    public sealed class WalletLedgerEntry
    {
        public long Revision { get; }
        public long SignedAmount { get; }
        public long CreatedAt { get; }
        public int Line { get; }
        internal WalletLedgerEntry(long revision,long signedAmount,long createdAt,int line) { Revision=revision;SignedAmount=signedAmount;CreatedAt=createdAt;Line=line; }
    }
    public sealed class WalletTransferReceipt : WalletState
    {
        public Guid OperationId { get; }
        public string Code { get; }
        public bool Succeeded => Code=="TRANSFERRED";
        public WalletLedgerEntry Entry { get; }
        internal WalletTransferReceipt(long balance,long revision,Guid operationId,string code,WalletLedgerEntry entry):base(balance,revision) { OperationId=operationId;Code=code;Entry=entry; }
    }
    public enum WalletFailureKind { Local, Protocol, Transport, Remote }
    public sealed class WalletException : Exception
    {
        public WalletFailureKind Kind { get; }
        public string Code { get; }
        public string Outcome { get; }
        public int? HttpStatus { get; }
        public bool? Retryable { get; }
        public Guid? CorrelationId { get; }
        public WalletRequest OriginalRequest { get; }
        internal WalletException(string code,string outcome,WalletRequest request,int? status=null,bool? retryable=null,Guid? correlation=null,Exception inner=null):base(code,inner)
        {
            Kind=code.StartsWith("PROTOCOL_",StringComparison.Ordinal)?WalletFailureKind.Protocol:
                status.HasValue?WalletFailureKind.Remote:
                code=="REQUEST_TOO_LARGE" || code=="TRANSPORT_CLOSED" || code=="TRANSPORT_BUSY"?WalletFailureKind.Local:WalletFailureKind.Transport;
            Code=code;Outcome=outcome;OriginalRequest=request;HttpStatus=status;Retryable=retryable;CorrelationId=correlation;
        }
    }
}
#endif
