using System;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace DevGame.CheckpointRecovery
{
    public enum LifeIntentRecoveryAction { Register, Reconcile, Recover }
    public sealed class LifeIntentExecutor
    {
        internal readonly JObject Runtime;
        public string Environment { get; }
        public string ServerId { get; }
        public Guid RuntimeId { get; }
        public LifeIntentExecutor(string environment,string server,Guid runtime,Guid lease,long generation,long epoch,string release,string profile)
        {
            RecoveryWire.Require((environment=="test"||environment=="staging"||environment=="production")&&runtime!=Guid.Empty&&lease!=Guid.Empty);RecoveryWire.Id(new JValue(server));
            Environment=environment;ServerId=server;RuntimeId=runtime;
            Runtime=new JObject{["runtime_id"]=runtime.ToString("D"),["runtime_lease_id"]=lease.ToString("D"),["deployment_generation"]=generation,["runtime_epoch"]=epoch,["runtime_release_id"]=release,["profile_lock_revision"]=profile};RecoveryWire.Runtime(Runtime);
        }
    }
    /// <summary>Создаётся только проверенным private store; hash не заменяет current permission.</summary>
    public sealed class LocalLifeIntentRecord
    {
        public LifeIntent Intent { get; }
        public string JournalSha256 { get; }
        internal LocalLifeIntentRecord(LifeIntent intent,string digest){Intent=intent;JournalSha256=digest;}
        public LifeIntentExecutionEvidence Adopt(LifeRecoveryTarget target,Guid attestation)
        {
            RecoveryWire.Require(target!=null&&attestation!=Guid.Empty);
            return new LifeIntentExecutionEvidence(Intent,new JObject{["kind"]="LOCAL_DURABLE_ADOPTION",["journal_sha256"]=JournalSha256,["original_request_sha256"]=Intent.RequestSha256,["original_authority"]=Intent.Body["authority"].DeepClone(),["target"]=target.Data.DeepClone(),["attestation_id"]=attestation.ToString("D")});
        }
    }
    public sealed class LifeIntentExecutionEvidence
    {
        internal readonly JObject Data;
        internal readonly LifeIntent Intent;
        internal LifeIntentExecutionEvidence(LifeIntent intent,JObject data){Intent=intent;Data=data;}
        public Guid AttestationId=>RecoveryWire.Uuid(Data["attestation_id"]);
        public byte[] GetBytes()=>RecoveryWire.Encode(Data);
        public static LifeIntentExecutionEvidence Grounded(LifeIntent intent,LifeIntentExecutor executor,LifeRecoveryTarget target,long checkedAt,long expiresAt,long tick,bool grounded,LifeIntentExecutionEvidence adoption=null)
        {
            RecoveryWire.Require(intent!=null&&executor!=null&&target!=null&&intent.Kind==LifeIntentKind.Confirm&&checkedAt>=0&&expiresAt>checkedAt&&expiresAt-checkedAt<=5&&tick>=0,"LIFE_GROUND_EVIDENCE");
            LifeIntentRecoveryRequest.Scope(intent,executor);
            if(adoption!=null)RecoveryWire.Require(RecoveryWire.Text(adoption.Data["kind"])=="LOCAL_DURABLE_ADOPTION"&&adoption.Intent.OperationId==intent.OperationId&&adoption.Intent.RequestSha256==intent.RequestSha256&&JToken.DeepEquals(adoption.Data["target"],target.Data),"LIFE_ADOPTION_BINDING");
            return new LifeIntentExecutionEvidence(intent,new JObject{["kind"]="CURRENT_GROUNDED_CHECK",["attestation_id"]=Guid.NewGuid().ToString("D"),["current_runtime_binding"]=executor.Runtime.DeepClone(),["life"]=intent.Body["life"].DeepClone(),["life_revision"]=intent.ExpectedLifeRevision.ToString(CultureInfo.InvariantCulture),["request_sha256"]=intent.RequestSha256,["capture_checksum"]=intent.Body["checksum"].DeepClone(),["map_sha256"]=intent.Body["capture"]["format"]["map_sha256"].DeepClone(),["policy_sha256"]=target.PolicySha256,["simulation_tick"]=tick.ToString(CultureInfo.InvariantCulture),["checked_at"]=checkedAt,["expires_at"]=expiresAt,["grounded"]=grounded,["adoption"]=adoption==null?JValue.CreateNull():adoption.Data.DeepClone()});
        }
    }
    public sealed class LifeIntentRecoveryRequest
    {
        readonly byte[] raw;
        public LifeIntent Intent { get; }
        public LifeIntentRecoveryAction Action { get; }
        private LifeIntentRecoveryRequest(LifeIntent intent,LifeIntentExecutor executor,LifeIntentRecoveryAction action,LifeIntentReconciliation observed,LifeIntentExecutionEvidence evidence)
        {
            Scope(intent,executor);Intent=intent;Action=action;
            if(action==LifeIntentRecoveryAction.Register)RecoveryWire.Require(JToken.DeepEquals(intent.Body["authority"]["runtime_binding"],executor.Runtime),"LIFE_REGISTER_AUTHORITY");
            string name=action==LifeIntentRecoveryAction.Register?"register":action==LifeIntentRecoveryAction.Reconcile?"reconcile":"recover";
            var body=new JObject{["type"]="character_life_intent_"+name,["schema_version"]=1,["scope"]=new JObject{["environment"]=intent.Environment,["server_id"]=intent.ServerId},["current_runtime_binding"]=executor.Runtime.DeepClone(),["operation_id"]=intent.OperationId.ToString("D"),["request_sha256"]=intent.RequestSha256,["request_body_base64"]=Convert.ToBase64String(intent.GetBytes())};
            if(action==LifeIntentRecoveryAction.Recover)
            {
                RecoveryWire.Require(observed!=null&&observed.Kind==LifeIntentProofKind.FencedAbsent&&observed.Target!=null,"LIFE_RECOVERY_ABSENCE_REQUIRED");
                RecoveryWire.Require(observed.OperationId==intent.OperationId&&observed.RequestSha256==intent.RequestSha256,"LIFE_RECOVERY_BINDING");
                if(evidence!=null)
                {
                    RecoveryWire.Require(evidence.Intent.OperationId==intent.OperationId&&evidence.Intent.RequestSha256==intent.RequestSha256,"LIFE_EVIDENCE_BINDING");
                    string kind=RecoveryWire.Text(evidence.Data["kind"]);
                    if(kind=="LOCAL_DURABLE_ADOPTION")RecoveryWire.Require(JToken.DeepEquals(evidence.Data["target"],observed.Target.Data),"LIFE_EVIDENCE_TARGET");
                    else
                    {
                        RecoveryWire.Require(intent.Kind==LifeIntentKind.Confirm&&kind=="CURRENT_GROUNDED_CHECK"&&JToken.DeepEquals(evidence.Data["current_runtime_binding"],executor.Runtime)&&RecoveryWire.Text(evidence.Data["policy_sha256"])==observed.Target.PolicySha256,"LIFE_EVIDENCE_BINDING");
                        if(evidence.Data["adoption"].Type!=JTokenType.Null)RecoveryWire.Require(JToken.DeepEquals(evidence.Data["adoption"]["target"],observed.Target.Data),"LIFE_EVIDENCE_TARGET");
                    }
                }
                body["expected_target"]=observed.Target.Data.DeepClone();body["execution_evidence"]=evidence==null?JValue.CreateNull():evidence.Data.DeepClone();
            }
            raw=RecoveryWire.Encode(body);RecoveryWire.Require(raw.Length<=65536,"LIFE_RECOVERY_REQUEST_SIZE");
        }
        internal static void Scope(LifeIntent intent,LifeIntentExecutor executor)
        {RecoveryWire.Require(intent!=null&&executor!=null&&intent.Environment==executor.Environment&&intent.ServerId==executor.ServerId,"LIFE_RECOVERY_SCOPE");}
        public static LifeIntentRecoveryRequest Register(LifeIntent intent,LifeIntentExecutor executor)=>new LifeIntentRecoveryRequest(intent,executor,LifeIntentRecoveryAction.Register,null,null);
        public static LifeIntentRecoveryRequest Reconcile(LifeIntent intent,LifeIntentExecutor executor)=>new LifeIntentRecoveryRequest(intent,executor,LifeIntentRecoveryAction.Reconcile,null,null);
        public static LifeIntentRecoveryRequest Recover(LifeIntent intent,LifeIntentExecutor executor,LifeIntentReconciliation observed,LifeIntentExecutionEvidence evidence)=>new LifeIntentRecoveryRequest(intent,executor,LifeIntentRecoveryAction.Recover,observed,evidence);
        public byte[] GetBytes()=>(byte[])raw.Clone();
    }
    public sealed class LifeIntentFailure
    {
        public string Code { get; }
        public string Outcome { get; }
        private LifeIntentFailure(string code,string outcome){Code=code;Outcome=outcome;}
        public static LifeIntentFailure Decode(int status,byte[] response)
        {
            if(status==200)return null;
            RecoveryWire.Require(status>=400&&status<=599,"LIFE_RECOVERY_STATUS");var value=RecoveryWire.Parse(response,65536);
            RecoveryWire.Members(value,"type schema_version code outcome");RecoveryWire.Require(RecoveryWire.Text(value["type"])=="character_life_intent_error");RecoveryWire.Integer(value["schema_version"],1,1);
            string code=RecoveryWire.Pattern(value["code"],"[A-Z][A-Z0-9_]{0,95}"),outcome=RecoveryWire.Text(value["outcome"]);RecoveryWire.Require(outcome=="unknown"||outcome=="rejected");return new LifeIntentFailure(code,outcome);
        }
    }
}
