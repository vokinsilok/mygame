#if UNITY_EDITOR || UNITY_SERVER
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DevGame.Checkpoints;
using DevGame.CheckpointRecovery;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DevGame.V01.Admission.Dedicated
{
    public sealed class RuntimeLifeState
    {
        public string Phase {get;internal set;}
        public long LifeRevision {get;internal set;}
        public bool Ready {get;internal set;}
        public bool Initialized {get;internal set;}
        public Guid? InventoryRoot {get;internal set;}
    }
    public sealed class LifeCommandReply
    {
        readonly byte[] raw;
        public int Status {get;}
        public LifeIntentReceipt Receipt {get;}
        internal LifeCommandReply(int status,byte[] bytes,LifeIntentReceipt receipt){Status=status;raw=(byte[])bytes.Clone();Receipt=receipt;}
        public byte[] GetBytes()=>(byte[])raw.Clone();
    }
    public sealed partial class CharacterRuntimeClient
    {
        static Guid CheckpointUuid(JObject value,string name)
        {
            string text=CharacterWire.Text(value,name);
            if(!System.Text.RegularExpressions.Regex.IsMatch(text,"\\A[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\\z"))throw new CharacterRuntimeException("LIFE_UUID","unknown");
            return CharacterWire.Id(value,name);
        }
        static JObject LifeAuthority(CheckpointCodec codec,CheckpointBinding authority,Guid character)=>
            (JObject)JObject.Parse(Encoding.UTF8.GetString(codec.PrepareLoad(authority,character).GetBytes()))["authority"];
        public static LifeIntent PrepareFirstLife(CheckpointCodec codec,CheckpointBinding authority,Guid character,Guid operation)=>
            LifeIntent.Prepare(codec,character,Encoding.UTF8.GetBytes(new JObject{["type"]="character_life_prepare",["schema_version"]=1,
                ["authority"]=LifeAuthority(codec,authority,character),["operation_id"]=operation.ToString("D"),["expected_life_revision"]="0"}.ToString(Formatting.None)));
        public static LifeIntent PrepareConfirmLife(CheckpointCodec codec,CheckpointBinding authority,Guid character,Guid operation,CharacterLifeReference life,
            long lifeRevision,string spawnPoint,string policyRevision,CheckpointCapture capture,bool grounded)
        {
            var body=new JObject{["type"]="character_life_spawn_confirm",["schema_version"]=1,["authority"]=LifeAuthority(codec,authority,character),
                ["operation_id"]=operation.ToString("D"),["life"]=life.Json(),["expected_life_revision"]=lifeRevision.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["spawn_point_id"]=spawnPoint,["world_policy_revision"]=policyRevision,["capture"]=JObject.Parse(Encoding.UTF8.GetString(codec.EncodeCapture(capture))),
                ["checksum"]=codec.Checksum(capture),["grounded"]=grounded};
            return LifeIntent.Prepare(codec,character,Encoding.UTF8.GetBytes(body.ToString(Formatting.None)));
        }
        public static LifeIntent PrepareDeath(CheckpointCodec codec,CheckpointBinding authority,Guid character,Guid operation,CharacterLifeReference life,
            long lifeRevision,Guid deathId,string cause,Guid? source,long simulationTick,CheckpointCapture terminal,CheckpointCapture previous,IReadOnlyList<PendingCheckpoint> pending)
        {
            codec.ValidateProgress(previous,terminal);
            if(pending==null||pending.Count>4||pending.Any(p=>p.CharacterId!=character||p.LifeId!=life.Id||p.LifeEpoch!=life.Epoch))throw new ArgumentException("LIFE_PENDING_BINDING");
            var body=new JObject{["type"]="character_life_death",["schema_version"]=1,["authority"]=LifeAuthority(codec,authority,character),
                ["operation_id"]=operation.ToString("D"),["life"]=life.Json(),["expected_life_revision"]=lifeRevision.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["death_id"]=deathId.ToString("D"),["cause"]=new JObject{["code"]=cause,["source_entity_id"]=source.HasValue?(JToken)source.Value.ToString("D"):JValue.CreateNull()},
                ["simulation_tick"]=simulationTick.ToString(System.Globalization.CultureInfo.InvariantCulture),["terminal_capture"]=JObject.Parse(Encoding.UTF8.GetString(codec.EncodeCapture(terminal))),
                ["checksum"]=codec.Checksum(terminal),["pending_checkpoints"]=new JArray(pending.Select(p=>new JObject{["operation_id"]=p.OperationId.ToString("D"),["request_sha256"]=p.RequestSha256}))};
            return LifeIntent.Prepare(codec,character,Encoding.UTF8.GetBytes(body.ToString(Formatting.None)));
        }
        public async Task<LifeCommandReply> SendLifeIntentAsync(LifeIntent intent,CancellationToken token=default)
        {
            if(intent==null)throw new ArgumentNullException(nameof(intent));
            if(intent.Environment!=expected.Environment||intent.ServerId!=expected.ServerId||intent.RuntimeId!=expected.RuntimeId)throw new CharacterRuntimeException("LIFE_INTENT_AUTHORITY","not_sent");
            string action=intent.Kind==LifeIntentKind.Prepare?"prepare-first":intent.Kind==LifeIntentKind.Confirm?"confirm-spawn":"die";
            byte[] body=intent.GetBytes();
            try{return await ExecuteAsync("runtime/v1/characters/"+intent.CharacterId.ToString("D")+"/life:"+action,body,
                (status,raw)=>new LifeCommandReply(status,raw,intent.DecodeReceipt(status,raw)),token,32768);}
            finally{Array.Clear(body,0,body.Length);}
        }
        public async Task<RuntimeLifeState> RuntimeLifeStatusAsync(CheckpointCodec codec,CheckpointBinding authority,Guid character,CharacterLifeReference life,long expectedLifeRevision,CancellationToken token=default)
        {
            var scope=new JObject{["environment"]=expected.Environment,["server_id"]=expected.ServerId};
            byte[] body=Encoding.UTF8.GetBytes(new JObject{["type"]="character_runtime_life_status",["schema_version"]=1,["authority"]=LifeAuthority(codec,authority,character),["life"]=life.Json()}.ToString(Formatting.None));
            if(body.Length>4096)throw new CharacterRuntimeException("LIFE_STATUS_SIZE","not_sent");
            try
            {
                return await ExecuteAsync("runtime/v1/characters/"+character.ToString("D")+"/life:status",body,(status,raw)=>
                {
                    var response=CheckpointObject(raw);CheckpointError(status,response,2);
                    CharacterWire.Fields(response,"type","schema_version","scope","character_id","life","life_revision","phase","inventory_active","ready","inventory_receipt","inventory_outbox_sha256");
                    CharacterWire.Header(response,"character_runtime_life_state");
                    if(CheckpointUuid(response,"character_id")!=character||!JToken.DeepEquals(response["scope"],scope)||!JToken.DeepEquals(response["life"],life.Json())||Counter(response,"life_revision",1)!=expectedLifeRevision)
                        throw new CharacterRuntimeException("LIFE_STATUS_BINDING","unknown");
                    string phase=CharacterWire.Text(response,"phase");if(phase!="SPAWN_PENDING"&&phase!="ALIVE"&&phase!="DEAD")throw new CharacterRuntimeException("LIFE_STATUS_PHASE","unknown");
                    if(response["inventory_active"].Type!=JTokenType.Boolean||response["ready"].Type!=JTokenType.Boolean)throw new CharacterRuntimeException("LIFE_STATUS_FLAG","unknown");
                    bool active=(bool)response["inventory_active"],ready=(bool)response["ready"];
                    var result=new RuntimeLifeState{Phase=phase,LifeRevision=expectedLifeRevision};
                    string action=null,inventoryPhase=null;
                    if(response["inventory_receipt"].Type==JTokenType.Null)
                    {if(response["inventory_outbox_sha256"].Type!=JTokenType.Null)throw new CharacterRuntimeException("LIFE_STATUS_RECEIPT","unknown");}
                    else
                    {
                        var receipt=response["inventory_receipt"] as JObject;if(receipt==null)throw new CharacterRuntimeException("LIFE_STATUS_RECEIPT","unknown");
                        CharacterWire.Fields(receipt,"type","schema_version","scope","action","operation_id","character_id","life","request_sha256","revision","root_node_id","body_id","phase","kit_status","issued_item_ids","committed_at");
                        CharacterWire.Header(receipt,"inventory_life_receipt");
                        if(CheckpointUuid(receipt,"character_id")!=character||!JToken.DeepEquals(receipt["scope"],scope)||!JToken.DeepEquals(receipt["life"],life.Json()))throw new CharacterRuntimeException("LIFE_STATUS_RECEIPT_BINDING","unknown");
                        string digest=CharacterWire.Text(receipt,"request_sha256");
                        if(!System.Text.RegularExpressions.Regex.IsMatch(digest,"\\A[0-9a-f]{64}\\z")||CharacterWire.Text(response,"inventory_outbox_sha256")!=digest)throw new CharacterRuntimeException("LIFE_STATUS_RECEIPT_DIGEST","unknown");
                        CheckpointUuid(receipt,"operation_id");Counter(receipt,"revision",1);CharacterWire.Integer(receipt,"committed_at",0,long.MaxValue);result.InventoryRoot=CheckpointUuid(receipt,"root_node_id");
                        if(receipt["body_id"].Type!=JTokenType.Null)CheckpointUuid(receipt,"body_id");
                        action=CharacterWire.Text(receipt,"action");inventoryPhase=CharacterWire.Text(receipt,"phase");string kit=CharacterWire.Text(receipt,"kit_status");
                        if(!new[]{"INITIALIZE","RESPAWN","ACTIVATE","DEATH"}.Contains(action)||!new[]{"PREPARED","ACTIVE","DEAD","FENCED"}.Contains(inventoryPhase)||!new[]{"NOT_REQUESTED","GRANTED","EXHAUSTED"}.Contains(kit))throw new CharacterRuntimeException("LIFE_STATUS_RECEIPT_ENUM","unknown");
                        if(!(receipt["issued_item_ids"] is JArray items)||items.Count>64)throw new CharacterRuntimeException("LIFE_STATUS_ITEMS","unknown");
                        var ids=new HashSet<Guid>();foreach(var item in items)if(item.Type!=JTokenType.String||!System.Text.RegularExpressions.Regex.IsMatch((string)item,"\\A[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\\z")||!Guid.TryParseExact((string)item,"D",out var id)||!ids.Add(id))throw new CharacterRuntimeException("LIFE_STATUS_ITEMS","unknown");
                        result.Initialized=(action=="INITIALIZE"||action=="RESPAWN")&&inventoryPhase=="PREPARED";
                    }
                    bool computed=phase=="ALIVE"&&active&&action=="ACTIVATE"&&inventoryPhase=="ACTIVE";
                    if(ready!=computed||(active&&!computed))throw new CharacterRuntimeException("LIFE_STATUS_NOT_PROVEN","unknown");
                    result.Ready=computed;return result;
                },token,32768);
            }
            finally{Array.Clear(body,0,body.Length);}
        }
    }
}
#endif
