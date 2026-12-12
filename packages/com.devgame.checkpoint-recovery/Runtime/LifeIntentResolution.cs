using System;
using Newtonsoft.Json.Linq;

namespace DevGame.CheckpointRecovery
{
    public enum LifeIntentProofKind { Committed, FencedAbsent, Unknown }
    public enum LifeIntentDisposition { Committed, NotApplied }

    /// <summary>Неизменяемый CAS target наблюдения; сам по себе не разрешает изменение.</summary>
    public sealed class LifeRecoveryTarget
    {
        internal readonly JObject Data;
        public Guid? LifeId { get; }
        public long? LifeEpoch { get; }
        public long LifeRevision { get; }
        public long CheckpointRevision { get; }
        public string Checksum { get; }
        public string PolicySha256 { get; }
        internal LifeRecoveryTarget(JToken value)
        {
            Data=(JObject)RecoveryWire.Object(value).DeepClone();
            RecoveryWire.Members(Data,"life life_revision checkpoint_revision checksum policy_sha256");
            if(Data["life"].Type!=JTokenType.Null)
            {RecoveryWire.Life(Data["life"]);LifeId=RecoveryWire.Uuid(Data["life"]["life_id"]);LifeEpoch=RecoveryWire.Long(Data["life"]["life_epoch"],1);}
            LifeRevision=RecoveryWire.Long(Data["life_revision"]);CheckpointRevision=RecoveryWire.Long(Data["checkpoint_revision"]);
            Checksum=Data["checksum"].Type==JTokenType.Null?null:RecoveryWire.Hash(Data["checksum"]);PolicySha256=RecoveryWire.Hash(Data["policy_sha256"]);
        }
        public byte[] GetBytes()=>RecoveryWire.Encode(Data);
    }
    public sealed class LifeIntentRegistration
    {
        public Guid OperationId { get; }
        private LifeIntentRegistration(Guid operation){OperationId=operation;}
        public static LifeIntentRegistration Decode(LifeIntent intent,byte[] response)
        {
            var value=RecoveryWire.Parse(response,65536);
            LifeRecoveryValidation.Envelope(intent,value,"character_life_intent_registered","intent_revision");
            RecoveryWire.Require(RecoveryWire.Text(value["intent_revision"])=="1");return new LifeIntentRegistration(intent.OperationId);
        }
    }
    public sealed class LifeIntentReconciliation
    {
        public Guid OperationId { get; private set; }
        public string RequestSha256 { get; private set; }
        public string FenceKind { get; private set; }
        public LifeIntentProofKind Kind { get; private set; }
        public LifeRecoveryTarget Target { get; private set; }
        public string IntentState { get; private set; }
        public string Reason { get; private set; }
        public LifeIntentResolution Terminal { get; private set; }
        public static LifeIntentReconciliation Decode(LifeIntent intent,byte[] response)
        {
            var value=RecoveryWire.Parse(response,65536);
            LifeRecoveryValidation.Envelope(intent,value,"character_life_intent_reconciled","original_life historical mutation_permission proof");
            LifeRecoveryValidation.Historical(value);
            RecoveryWire.Require(JToken.DeepEquals(value["original_life"],intent.Kind==LifeIntentKind.Prepare?JValue.CreateNull():intent.Body["life"]),"LIFE_RECOVERY_BINDING");
            var proof=RecoveryWire.Object(value["proof"]);string kind=RecoveryWire.Text(proof["result"]);var result=new LifeIntentReconciliation{OperationId=intent.OperationId,RequestSha256=intent.RequestSha256};
            if(kind=="COMMITTED")
            {result.Kind=LifeIntentProofKind.Committed;result.Terminal=LifeIntentResolution.Decode(intent,response);}
            else if(kind=="FENCED_ABSENT")
            {
                RecoveryWire.Members(proof,"result fence current_target intent_state");LifeRecoveryValidation.Fence(intent,proof["fence"]);
                result.FenceKind=RecoveryWire.Text(proof["fence"]["kind"]);
                result.Kind=LifeIntentProofKind.FencedAbsent;result.Target=new LifeRecoveryTarget(proof["current_target"]);
                result.IntentState=RecoveryWire.Text(proof["intent_state"]);RecoveryWire.Require(result.IntentState=="REGISTERED"||result.IntentState=="LOCAL_ONLY");
            }
            else
            {
                RecoveryWire.Require(kind=="UNKNOWN");RecoveryWire.Members(proof,"result reason retry_after_ms");
                result.Reason=RecoveryWire.Text(proof["reason"]);RecoveryWire.Require(result.Reason=="WRITER_NOT_FENCED"||result.Reason=="HISTORY_UNAVAILABLE"||result.Reason=="DEPENDENCY_PENDING");
                RecoveryWire.Integer(proof["retry_after_ms"],1000,1000);result.Kind=LifeIntentProofKind.Unknown;
            }
            return result;
        }
    }
    /// <summary>Терминальный historical исход original intent. NOT_APPLIED не является Life receipt.</summary>
    public sealed class LifeIntentResolution
    {
        readonly byte[] raw,originalReceipt,deathReceipt;
        public LifeIntentDisposition Disposition { get; }
        public string Reason { get; }
        public LifeIntentReceipt Receipt { get; }
        private LifeIntentResolution(byte[] response,LifeIntentDisposition disposition,string reason,LifeIntentReceipt receipt,byte[] original,byte[] death)
        {raw=(byte[])response.Clone();Disposition=disposition;Reason=reason;Receipt=receipt;originalReceipt=original;deathReceipt=death;}
        public byte[] GetBytes()=>(byte[])raw.Clone();
        public byte[] GetOriginalReceiptBytes()=>originalReceipt==null?null:(byte[])originalReceipt.Clone();
        public byte[] GetExistingDeathReceiptBytes()=>deathReceipt==null?null:(byte[])deathReceipt.Clone();
        public static LifeIntentResolution Decode(LifeIntent intent,byte[] response)
        {
            var value=RecoveryWire.Parse(response,65536);string type=RecoveryWire.Text(value["type"]);JObject proof;string disposition;
            if(type=="character_life_intent_reconciled")
            {
                LifeRecoveryValidation.Envelope(intent,value,type,"original_life historical mutation_permission proof");
                RecoveryWire.Require(JToken.DeepEquals(value["original_life"],intent.Kind==LifeIntentKind.Prepare?JValue.CreateNull():intent.Body["life"]),"LIFE_RECOVERY_BINDING");
                proof=RecoveryWire.Object(value["proof"]);disposition=RecoveryWire.Text(proof["result"]);RecoveryWire.Require(disposition=="COMMITTED","LIFE_RECOVERY_NOT_TERMINAL");
            }
            else
            {
                LifeRecoveryValidation.Envelope(intent,value,"character_life_intent_resolved","historical mutation_permission disposition resolution");
                proof=RecoveryWire.Object(value["resolution"]);disposition=RecoveryWire.Text(value["disposition"]);
            }
            LifeRecoveryValidation.Historical(value);
            if(disposition=="COMMITTED")
            {
                RecoveryWire.Members(proof,"result original_receipt_base64 original_receipt_sha256");RecoveryWire.Require(RecoveryWire.Text(proof["result"])=="COMMITTED");
                byte[] original=RecoveryWire.Base64(proof["original_receipt_base64"],32768);
                RecoveryWire.Require(RecoveryWire.Digest(original)==RecoveryWire.Hash(proof["original_receipt_sha256"]),"LIFE_RECOVERY_RECEIPT_DIGEST");
                var receipt=intent.DecodeReceipt(200,original);RecoveryWire.Require(receipt.IsTerminal,"LIFE_RECOVERY_NOT_TERMINAL");
                return new LifeIntentResolution(response,LifeIntentDisposition.Committed,null,receipt,original,null);
            }
            RecoveryWire.Require(disposition=="NOT_APPLIED");RecoveryWire.Members(proof,"reason life current_life death_receipt_base64 death_receipt_sha256");
            RecoveryWire.Require(intent.Kind!=LifeIntentKind.Prepare&&JToken.DeepEquals(proof["life"],intent.Body["life"]),"LIFE_RECOVERY_BINDING");RecoveryWire.Life(proof["life"]);
            if(proof["current_life"].Type!=JTokenType.Null)RecoveryWire.Life(proof["current_life"]);
            string reason=RecoveryWire.Text(proof["reason"]);byte[] death=null;
            if(reason=="CONFIRM_REPLAN_REQUIRED")
            {
                RecoveryWire.Require(intent.Kind==LifeIntentKind.Confirm&&JToken.DeepEquals(proof["current_life"],intent.Body["life"])&&proof["death_receipt_base64"].Type==JTokenType.Null&&proof["death_receipt_sha256"].Type==JTokenType.Null,"LIFE_RECOVERY_REPLAN_BINDING");
            }
            else
            {
                RecoveryWire.Require(reason=="LIFE_ALREADY_TERMINATED");
                death=RecoveryWire.Base64(proof["death_receipt_base64"],32768);RecoveryWire.Require(RecoveryWire.Digest(death)==RecoveryWire.Hash(proof["death_receipt_sha256"]),"LIFE_RECOVERY_RECEIPT_DIGEST");
                LifeRecoveryValidation.ExistingDeath(intent,RecoveryWire.Parse(death,32768));
            }
            return new LifeIntentResolution(response,LifeIntentDisposition.NotApplied,reason,null,null,death);
        }
    }
    internal static class LifeRecoveryValidation
    {
        internal static void Envelope(LifeIntent intent,JObject value,string type,string extra)
        {
            RecoveryWire.Require(intent!=null);RecoveryWire.Members(value,"type schema_version scope character_id operation_id request_sha256 original_authority "+extra);
            RecoveryWire.Require(RecoveryWire.Text(value["type"])==type);RecoveryWire.Integer(value["schema_version"],1,1);
            var scope=RecoveryWire.Object(value["scope"]);RecoveryWire.Members(scope,"environment server_id");
            RecoveryWire.Require(RecoveryWire.Text(scope["environment"])==intent.Environment&&RecoveryWire.Text(scope["server_id"])==intent.ServerId&&RecoveryWire.Uuid(value["character_id"])==intent.CharacterId&&RecoveryWire.Uuid(value["operation_id"])==intent.OperationId&&RecoveryWire.Hash(value["request_sha256"])==intent.RequestSha256&&JToken.DeepEquals(value["original_authority"],intent.Body["authority"]),"LIFE_RECOVERY_BINDING");
            RecoveryWire.Authority(value["original_authority"]);
        }
        internal static void Historical(JObject value)
        {RecoveryWire.Require(value["historical"].Type==JTokenType.Boolean&&(bool)value["historical"]&&value["mutation_permission"].Type==JTokenType.Boolean&&!(bool)value["mutation_permission"],"LIFE_RECOVERY_PERMISSION");}
        internal static void Fence(LifeIntent intent,JToken value)
        {
            var fence=RecoveryWire.Object(value);string kind=RecoveryWire.Text(fence["kind"]);
            if(kind=="LIFE_CLOSED")
            {
                RecoveryWire.Members(fence,"kind life death_id death_operation_id");RecoveryWire.Life(fence["life"]);
                RecoveryWire.Require(intent.Kind!=LifeIntentKind.Prepare&&JToken.DeepEquals(fence["life"],intent.Body["life"]),"LIFE_RECOVERY_FENCE_BINDING");RecoveryWire.Uuid(fence["death_id"]);RecoveryWire.Uuid(fence["death_operation_id"]);return;
            }
            RecoveryWire.Require(kind=="ACTOR_CLOSED"||kind=="ACTOR_RECOVERY_FENCED");
            RecoveryWire.Members(fence,"kind connection_id character_session_id character_epoch "+(kind=="ACTOR_CLOSED"?"close_transition_id":"recovery_id fence_epoch writer_proofs"));
            foreach(string field in new[]{"connection_id","character_session_id","character_epoch"})RecoveryWire.Require(JToken.DeepEquals(fence[field],intent.Body["authority"][field]),"LIFE_RECOVERY_FENCE_BINDING");
            RecoveryWire.Uuid(fence["connection_id"]);RecoveryWire.Uuid(fence["character_session_id"]);RecoveryWire.Integer(fence["character_epoch"],1,RecoveryWire.SafeInteger);
            if(kind=="ACTOR_CLOSED"){RecoveryWire.Uuid(fence["close_transition_id"]);return;}
            RecoveryWire.Uuid(fence["recovery_id"]);RecoveryWire.Integer(fence["fence_epoch"],1,RecoveryWire.SafeInteger);
            RecoveryWire.Require(fence["writer_proofs"] is JArray proofs&&proofs.Count==2);
            var writers=(JArray)fence["writer_proofs"];
            for(int i=0;i<2;i++)
            {var proof=RecoveryWire.Object(writers[i]);RecoveryWire.Members(proof,"writer fence_call_id observation_call_id");RecoveryWire.Require(RecoveryWire.Text(proof["writer"])==(i==0?"economy-service":"inventory-service"));RecoveryWire.Uuid(proof["fence_call_id"]);RecoveryWire.Uuid(proof["observation_call_id"]);}
        }
        internal static void ExistingDeath(LifeIntent intent,JObject value)
        {
            RecoveryWire.Members(value,"type schema_version operation_id life life_revision phase death_id pending_proofs");RecoveryWire.Require(RecoveryWire.Text(value["type"])=="character_life_result"&&RecoveryWire.Text(value["phase"])=="DEAD"&&JToken.DeepEquals(value["life"],intent.Body["life"]),"LIFE_RECOVERY_DEATH_BINDING");
            RecoveryWire.Integer(value["schema_version"],1,1);RecoveryWire.Uuid(value["operation_id"]);RecoveryWire.Life(value["life"]);RecoveryWire.Long(value["life_revision"],1);RecoveryWire.Uuid(value["death_id"]);
            RecoveryWire.Require(value["pending_proofs"] is JArray pending&&pending.Count<=4);var ids=new System.Collections.Generic.HashSet<Guid>();
            foreach(var item in (JArray)value["pending_proofs"])
            {var proof=RecoveryWire.Object(item);RecoveryWire.Members(proof,"operation_id request_sha256 result life");RecoveryWire.Require(ids.Add(RecoveryWire.Uuid(proof["operation_id"]))&&JToken.DeepEquals(proof["life"],intent.Body["life"]));RecoveryWire.Hash(proof["request_sha256"]);string result=RecoveryWire.Text(proof["result"]);RecoveryWire.Require(result=="COMMITTED"||result=="FENCED_ABSENT");}
        }
    }
}
