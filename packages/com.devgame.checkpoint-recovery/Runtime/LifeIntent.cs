using System;
using System.Linq;
using DevGame.Checkpoints;
using Newtonsoft.Json.Linq;

namespace DevGame.CheckpointRecovery
{
    public enum LifeIntentKind { Prepare, Confirm, Death }
    /// <summary>Отдельное устойчивое намерение life; не checkpoint SAVE и не разрешение spawn.</summary>
    public sealed class LifeIntent
    {
        readonly byte[] raw;
        internal readonly JObject Body;
        public Guid CharacterId { get; }
        public Guid OperationId { get; }
        public LifeIntentKind Kind { get; }
        public string RequestSha256 { get; }
        public string Environment => (string)Body["authority"]["environment"];
        public string ServerId => (string)Body["authority"]["server_id"];
        public Guid RuntimeId => RecoveryWire.Uuid(Body["authority"]["runtime_binding"]["runtime_id"]);
        public Guid? LifeId => Kind==LifeIntentKind.Prepare?(Guid?)null:RecoveryWire.Uuid(Body["life"]["life_id"]);
        public long? LifeEpoch => Kind==LifeIntentKind.Prepare?(long?)null:RecoveryWire.Long(Body["life"]["life_epoch"],1);
        public long ExpectedLifeRevision { get; }
        private LifeIntent(CheckpointCodec codec,Guid character,byte[] bytes)
        {
            if(codec==null||bytes==null)throw new ArgumentNullException();
            RecoveryWire.Require(character!=Guid.Empty);CharacterId=character;
            raw=(byte[])bytes.Clone();Body=RecoveryWire.Parse(raw,32768);
            string type=RecoveryWire.Text(Body["type"]);
            if(type=="character_life_prepare")Kind=LifeIntentKind.Prepare;
            else if(type=="character_life_spawn_confirm")Kind=LifeIntentKind.Confirm;
            else {RecoveryWire.Require(type=="character_life_death");Kind=LifeIntentKind.Death;}
            string common="type schema_version authority operation_id expected_life_revision";
            RecoveryWire.Members(Body,common+(Kind==LifeIntentKind.Prepare?"":Kind==LifeIntentKind.Confirm?
                " life spawn_point_id world_policy_revision capture checksum grounded":" life death_id cause simulation_tick terminal_capture checksum pending_checkpoints"));
            RecoveryWire.Integer(Body["schema_version"],1,1);RecoveryWire.Authority(Body["authority"]);
            OperationId=RecoveryWire.Uuid(Body["operation_id"]);
            ExpectedLifeRevision=RecoveryWire.Long(Body["expected_life_revision"]);
            RecoveryWire.Require(ExpectedLifeRevision<long.MaxValue);
            if(Kind==LifeIntentKind.Prepare)RecoveryWire.Require(ExpectedLifeRevision==0);
            else
            {
                RecoveryWire.Life(Body["life"]);RecoveryWire.Require(ExpectedLifeRevision>=1);
                string name=Kind==LifeIntentKind.Confirm?"capture":"terminal_capture";
                var capture=codec.DecodeCapture(RecoveryWire.Encode(RecoveryWire.Object(Body[name])));
                RecoveryWire.Require(codec.Checksum(capture)==RecoveryWire.Hash(Body["checksum"]),"LIFE_INTENT_CHECKSUM");
                string health=RecoveryWire.Text(Body[name]["vitals"]["snapshot"]["health"]);
                if(Kind==LifeIntentKind.Confirm)
                {
                    RecoveryWire.Id(Body["spawn_point_id"]);RecoveryWire.Long(Body["world_policy_revision"],1);
                    RecoveryWire.Require(Body["grounded"].Type==JTokenType.Boolean&&(bool)Body["grounded"]&&health!="0");
                }
                else
                {
                    RecoveryWire.Require(health=="0","LIFE_INTENT_TERMINAL_REQUIRED");
                    RecoveryWire.Uuid(Body["death_id"]);RecoveryWire.Long(Body["simulation_tick"]);
                    var cause=RecoveryWire.Object(Body["cause"]);RecoveryWire.Members(cause,"code source_entity_id");
                    string code=RecoveryWire.Text(cause["code"]);RecoveryWire.Require(code=="THREAT"||code=="ENVIRONMENT"||code=="UNKNOWN_LEGACY");
                    if(cause["source_entity_id"].Type!=JTokenType.Null)RecoveryWire.Uuid(cause["source_entity_id"]);
                    RecoveryWire.Require(Body["pending_checkpoints"] is JArray);
                    var pending=(JArray)Body["pending_checkpoints"];RecoveryWire.Require(pending.Count<=4);
                    var ids=new System.Collections.Generic.HashSet<Guid>();
                    foreach(var item in pending){var p=RecoveryWire.Object(item);RecoveryWire.Members(p,"operation_id request_sha256");RecoveryWire.Require(ids.Add(RecoveryWire.Uuid(p["operation_id"])));RecoveryWire.Hash(p["request_sha256"]);}
                }
            }
            RequestSha256=RecoveryWire.Digest(raw);
        }
        public static LifeIntent Prepare(CheckpointCodec codec,Guid character,byte[] exactBytes)=>new LifeIntent(codec,character,exactBytes);
        public byte[] GetBytes()=>(byte[])raw.Clone();
        internal JObject Envelope()=>new JObject{["version"]=1,["character_id"]=CharacterId.ToString("D"),["request_sha256"]=RequestSha256,["request_body_base64"]=Convert.ToBase64String(raw)};
        internal static LifeIntent Read(CheckpointCodec codec,JObject value)
        {
            RecoveryWire.Members(value,"version character_id request_sha256 request_body_base64");RecoveryWire.Integer(value["version"],1,1);
            var result=Prepare(codec,RecoveryWire.Uuid(value["character_id"]),RecoveryWire.Base64(value["request_body_base64"],32768));
            RecoveryWire.Require(result.RequestSha256==RecoveryWire.Hash(value["request_sha256"]));return result;
        }
        public LifeIntentReceipt DecodeReceipt(int status,byte[] rawReceipt)
        {
            var receipt=RecoveryWire.Parse(rawReceipt,32768);
            if(status!=200)
            {
                RecoveryWire.Members(receipt,"type schema_version code outcome");RecoveryWire.Integer(receipt["schema_version"],1,1);
                RecoveryWire.Require(status>=400&&status<=599&&RecoveryWire.Text(receipt["type"])=="life_cycle_error");
                string outcome=RecoveryWire.Text(receipt["outcome"]);RecoveryWire.Require(outcome=="unknown"||outcome=="rejected");
                return new LifeIntentReceipt(false,RecoveryWire.Pattern(receipt["code"],"[A-Z][A-Z0-9_]{0,63}"),Guid.Empty,0,0);
            }
            string phase=RecoveryWire.Text(receipt["phase"]);
            RecoveryWire.Members(receipt,"type schema_version operation_id life life_revision phase"+(phase=="PENDING"?" reason retry_after_seconds":Kind==LifeIntentKind.Death?" death_id pending_proofs":""));
            RecoveryWire.Require(RecoveryWire.Text(receipt["type"])=="character_life_result");RecoveryWire.Integer(receipt["schema_version"],1,1);
            RecoveryWire.Require(RecoveryWire.Uuid(receipt["operation_id"])==OperationId,"LIFE_RECEIPT_BINDING");
            RecoveryWire.Life(receipt["life"]);Guid id=RecoveryWire.Uuid(receipt["life"]["life_id"]);long epoch=RecoveryWire.Long(receipt["life"]["life_epoch"],1);
            if(Kind!=LifeIntentKind.Prepare)RecoveryWire.Require(id==LifeId&&epoch==LifeEpoch,"LIFE_RECEIPT_BINDING");
            else RecoveryWire.Require(epoch==1,"LIFE_RECEIPT_BINDING");
            long revision=RecoveryWire.Long(receipt["life_revision"],1);
            if(phase=="PENDING")
            {
                string reason=RecoveryWire.Text(receipt["reason"]);RecoveryWire.Require(reason=="CLOSE_OR_INVENTORY_PENDING"||reason=="COOLDOWN_PENDING");
                RecoveryWire.Integer(receipt["retry_after_seconds"],1,1);return new LifeIntentReceipt(false,reason,id,epoch,revision);
            }
            RecoveryWire.Require(phase==(Kind==LifeIntentKind.Prepare?"SPAWN_PENDING":Kind==LifeIntentKind.Confirm?"ALIVE":"DEAD")&&revision==ExpectedLifeRevision+1,"LIFE_RECEIPT_BINDING");
            if(Kind==LifeIntentKind.Death)
            {
                RecoveryWire.Require(JToken.DeepEquals(receipt["death_id"],Body["death_id"]));
                RecoveryWire.Require(receipt["pending_proofs"] is JArray);
                var proofs=(JArray)receipt["pending_proofs"];var pending=(JArray)Body["pending_checkpoints"];RecoveryWire.Require(proofs.Count==pending.Count);
                for(int i=0;i<proofs.Count;i++)
                {
                    var proof=RecoveryWire.Object(proofs[i]);RecoveryWire.Members(proof,"operation_id request_sha256 result life");
                    RecoveryWire.Require(JToken.DeepEquals(proof["operation_id"],pending[i]["operation_id"])&&JToken.DeepEquals(proof["request_sha256"],pending[i]["request_sha256"])&&JToken.DeepEquals(proof["life"],Body["life"]));
                    string result=RecoveryWire.Text(proof["result"]);RecoveryWire.Require(result=="COMMITTED"||result=="FENCED_ABSENT");
                }
            }
            return new LifeIntentReceipt(true,phase,id,epoch,revision);
        }
    }
    public sealed class LifeIntentReceipt
    {
        public bool IsTerminal { get; }
        public string Code { get; }
        public Guid LifeId { get; }
        public long LifeEpoch { get; }
        public long LifeRevision { get; }
        internal LifeIntentReceipt(bool terminal,string code,Guid life,long epoch,long revision)
        {IsTerminal=terminal;Code=code;LifeId=life;LifeEpoch=epoch;LifeRevision=revision;}
    }
}
