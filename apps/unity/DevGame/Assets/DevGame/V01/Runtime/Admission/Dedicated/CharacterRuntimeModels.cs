#if UNITY_EDITOR || UNITY_SERVER
using System;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
namespace DevGame.V01.Admission.Dedicated
{
    public sealed class CharacterRuntimeException : Exception
    {
        public string Code { get; } public string Outcome { get; }
        public CharacterRuntimeException(string code,string outcome,Exception cause=null):base(code,cause) { Code=code;Outcome=outcome; }
    }
    public sealed class RuntimeBinding
    {
        public RuntimeBinding() { }
        public RuntimeBinding(Guid runtimeId,long generation,string release,string profile,string environment,string serverId) { RuntimeId=runtimeId;Generation=generation;Release=release;Profile=profile;Environment=environment;ServerId=serverId; }
        public string Environment { get; internal set; } public string ServerId { get; internal set; }
        public Guid RuntimeId { get; internal set; } public Guid LeaseId { get; internal set; }
        public long Epoch { get; internal set; } public long Generation { get; internal set; }
        public string Release { get; internal set; } public string Profile { get; internal set; }
    }
    public sealed class RuntimeLeaseState
    { public RuntimeBinding Binding { get; internal set; } public string State { get; internal set; } public long ExpiresAt { get; internal set; } }
    public sealed class ActorConnectionState
    {
        public Guid ConnectionId { get; internal set; } public Guid CharacterId { get; internal set; } public Guid CharacterSessionId { get; internal set; }
        public Guid LeaseId { get; internal set; } public long Epoch { get; internal set; } public string State { get; internal set; } public long ExpiresAt { get; internal set; }
    }
    public sealed class CloseTransition
    { public Guid OperationId { get; internal set; } public string State { get; internal set; } public int RetryAfterSeconds { get; internal set; } }
    static class CharacterWire
    {
        public static JObject Parse(byte[] raw)
        {
            try { string text=new UTF8Encoding(false,true).GetString(raw);StrictAdmissionJson.Validate(text);return JObject.Parse(text,new JsonLoadSettings { DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error }); }
            catch(Exception e) { throw new CharacterRuntimeException("PROTOCOL_INVALID","unknown",e); }
        }
        public static void Fields(JObject value,params string[] names)
        { if(!value.Properties().Select(p=>p.Name).OrderBy(n=>n).SequenceEqual(names.OrderBy(n=>n)))throw new CharacterRuntimeException("PROTOCOL_FIELDS","unknown"); }
        public static string Text(JObject value,string name) { if(value[name]?.Type!=JTokenType.String)throw new CharacterRuntimeException("PROTOCOL_STRING","unknown");return (string)value[name]; }
        public static long Integer(JObject value,string name,long minimum=1,long maximum=9007199254740991)
        { if(value[name]?.Type!=JTokenType.Integer)throw new CharacterRuntimeException("PROTOCOL_INTEGER","unknown");long n;try{n=(long)value[name];}catch(Exception e){throw new CharacterRuntimeException("PROTOCOL_INTEGER","unknown",e);}if(n<minimum||n>maximum)throw new CharacterRuntimeException("PROTOCOL_RANGE","unknown");return n; }
        public static Guid Id(JObject value,string name) { if(!Guid.TryParseExact(Text(value,name),"D",out var id)||id==Guid.Empty)throw new CharacterRuntimeException("PROTOCOL_UUID","unknown");return id; }
        public static string State(JObject value)
        { string state=Text(value,"state");if(!new[]{"PREPARING","ACTIVE","CLOSING","CLOSED","BLOCKED"}.Contains(state))throw new CharacterRuntimeException("PROTOCOL_STATE","unknown");return state; }
        public static void Header(JObject value,string type) { if(Text(value,"type")!=type||Integer(value,"schema_version")!=1)throw new CharacterRuntimeException("PROTOCOL_TYPE","unknown"); }
        public static RuntimeLeaseState Lease(JObject json,RuntimeBinding expected)
        {
            Fields(json,"type","schema_version","runtime_binding","state","expires_at","writer_set_revision");Header(json,"runtime_lease_state");Integer(json,"writer_set_revision");
            var binding=json["runtime_binding"] as JObject;if(binding==null)throw new CharacterRuntimeException("PROTOCOL_BINDING","unknown");
            Fields(binding,"runtime_id","runtime_lease_id","deployment_generation","runtime_epoch","runtime_release_id","profile_lock_revision");
            var b=new RuntimeBinding { Environment=expected.Environment,ServerId=expected.ServerId,RuntimeId=Id(binding,"runtime_id"),LeaseId=Id(binding,"runtime_lease_id"),Generation=Integer(binding,"deployment_generation"),Epoch=Integer(binding,"runtime_epoch"),Release=Text(binding,"runtime_release_id"),Profile=Text(binding,"profile_lock_revision") };
            if(b.RuntimeId!=expected.RuntimeId||b.Generation!=expected.Generation||b.Release!=expected.Release||b.Profile!=expected.Profile||(expected.LeaseId!=Guid.Empty&&b.LeaseId!=expected.LeaseId)||(expected.Epoch!=0&&b.Epoch!=expected.Epoch))throw new CharacterRuntimeException("PROTOCOL_TUPLE","unknown");
            return new RuntimeLeaseState { Binding=b,State=State(json),ExpiresAt=Integer(json,"expires_at",0) };
        }
        public static ActorConnectionState Connection(JObject json,Guid connection,Guid lease,ActorConnectionState expected=null)
        {
            Fields(json,"type","schema_version","connection_id","character_id","character_session_id","character_epoch","runtime_lease_id","state","expires_at");Header(json,"connection_state");
            var s=new ActorConnectionState { ConnectionId=Id(json,"connection_id"),CharacterId=Id(json,"character_id"),CharacterSessionId=Id(json,"character_session_id"),Epoch=Integer(json,"character_epoch"),LeaseId=Id(json,"runtime_lease_id"),State=State(json),ExpiresAt=Integer(json,"expires_at",0) };
            if(s.ConnectionId!=connection||s.LeaseId!=lease||(expected!=null&&(s.CharacterId!=expected.CharacterId||s.CharacterSessionId!=expected.CharacterSessionId||s.Epoch!=expected.Epoch)))throw new CharacterRuntimeException("PROTOCOL_TUPLE","unknown");return s;
        }
    }
}
#endif
