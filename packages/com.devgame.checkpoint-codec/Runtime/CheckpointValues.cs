using System;
using DevGame.V01.Vitals;
using DevGame.V01.Runtime.Vitals;
using Newtonsoft.Json.Linq;
namespace DevGame.Checkpoints
{
    public sealed class CheckpointException:Exception
    {
        public string Code {get;} public string Outcome {get;} public int? Status {get;}
        public Guid? CorrelationId {get;} public bool? Retryable {get;} public CheckpointRequest Request {get;}
        public CheckpointException(string code,string outcome="unknown",CheckpointRequest request=null,int? status=null,bool? retryable=null,Guid? correlation=null):base(code)
        {Code=code;Outcome=outcome;Request=request;Status=status;Retryable=retryable;CorrelationId=correlation;}
    }
    public readonly struct DecimalPosition
    { public readonly decimal X,Y,Z; public DecimalPosition(decimal x,decimal y,decimal z){X=x;Y=y;Z=z;} }
    public readonly struct DecimalRotation
    { public readonly decimal X,Y,Z,W; public DecimalRotation(decimal x,decimal y,decimal z,decimal w){X=x;Y=y;Z=z;W=w;} }
    public sealed class CheckpointConfiguration
    {
        public string Environment {get;} public string ServerId {get;} public string MapId {get;} public string MapRevision {get;} public string MapSha256 {get;}
        public VitalsConfiguration Vitals {get;}
        public CheckpointConfiguration(string environment,string serverId,string mapId,string mapRevision,string mapSha256,VitalsConfiguration vitals)
        {
            Wire.Need(environment=="test"||environment=="staging"||environment=="production");
            Wire.Id(serverId);Wire.Id(mapId);Wire.Id(mapRevision);Wire.Hash(mapSha256);Wire.Id(vitals?.Id);
            Environment=environment;ServerId=serverId;MapId=mapId;MapRevision=mapRevision;MapSha256=mapSha256;Vitals=vitals;
        }
        internal JObject Format()=>new JObject{["state_schema_version"]=1,["capture_version"]=1,["vitals_snapshot_version"]=2,["map_id"]=MapId,["map_revision"]=MapRevision,["map_sha256"]=MapSha256,["vitals_configuration_id"]=Vitals.Id};
    }
    public sealed class CheckpointCapture
    {
        internal readonly VitalsRuntimeCapture Data;internal readonly VitalsConfiguration Configuration;
        public DecimalPosition Position {get;} public DecimalRotation Rotation {get;}
        internal CheckpointCapture(CheckpointConfiguration config,VitalsRuntimeCapture data,DecimalPosition position,DecimalRotation rotation)
        {Configuration=config.Vitals;Data=new CharacterVitalsRuntime(Configuration,data).Capture();Position=position;Rotation=rotation;}
        // Возвращается копия; изменение DTO caller не меняет подготовленный checkpoint.
        public VitalsRuntimeCapture Restore()=>new CharacterVitalsRuntime(Configuration,Data).Capture();
    }
    /// <summary>Только ожидаемое binding, не verifier/доказательство полномочий.</summary>
    public sealed class CheckpointBinding
    {
        internal readonly JObject Data;
        public CheckpointBinding(CheckpointConfiguration config,Guid runtime,Guid lease,long generation,long runtimeEpoch,string release,string profile,Guid connection,Guid session,long characterEpoch)
        {
            Wire.Id(release);Wire.Id(profile);Wire.Need(generation>=1&&generation<=Wire.SafeInteger&&runtimeEpoch>=1&&runtimeEpoch<=Wire.SafeInteger&&characterEpoch>=1&&characterEpoch<=Wire.SafeInteger);
            Data=new JObject{["environment"]=config.Environment,["server_id"]=config.ServerId,["runtime_binding"]=new JObject{["runtime_id"]=runtime.ToString("D"),["runtime_lease_id"]=lease.ToString("D"),["deployment_generation"]=generation,["runtime_epoch"]=runtimeEpoch,["runtime_release_id"]=release,["profile_lock_revision"]=profile},["connection_id"]=connection.ToString("D"),["character_session_id"]=session.ToString("D"),["character_epoch"]=characterEpoch};
        }
    }
    public sealed class CheckpointRequest
    {
        private readonly byte[] bytes;
        public Guid CharacterId {get;} public Guid? OperationId {get;} public long ExpectedRevision {get;} public long Sequence {get;} public string Checksum {get;}
        internal CheckpointRequest(Guid character,Guid? operation,long revision,long sequence,string checksum,JObject body)
        {CharacterId=character;OperationId=operation;ExpectedRevision=revision;Sequence=sequence;Checksum=checksum;bytes=Wire.Canonical(body);Wire.Need(bytes.Length<=16384);}
        public byte[] GetBytes()=>(byte[])bytes.Clone();
    }
    public enum CheckpointResultKind {Absent,Present,Saved}
    public sealed class CheckpointResult
    {
        public CheckpointResultKind Kind {get;} public long Revision {get;} public long Sequence {get;} public string Checksum {get;} public CheckpointCapture Capture {get;}
        internal CheckpointResult(CheckpointResultKind kind,long revision,long sequence,string checksum,CheckpointCapture capture=null)
        {Kind=kind;Revision=revision;Sequence=sequence;Checksum=checksum;Capture=capture;}
    }
}
