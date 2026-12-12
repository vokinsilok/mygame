using System;
using System.Globalization;
using System.Linq;
using System.Numerics;
using DevGame.V01.Vitals;
using DevGame.V01.Runtime.Vitals;
using Newtonsoft.Json.Linq;
namespace DevGame.Checkpoints
{
    public sealed class CheckpointCodec
    {
        private const string Frame="unity-m-y-up-left-handed-v1";
        private readonly CheckpointConfiguration config;
        public CheckpointCodec(CheckpointConfiguration configuration){config=configuration??throw new ArgumentNullException(nameof(configuration));}
        public CheckpointCapture Capture(VitalsRuntimeCapture runtime,DecimalPosition position,DecimalRotation rotation)
        {
            Wire.Need(runtime!=null&&runtime.Snapshot!=null);Wire.Need(runtime.Snapshot.ConfigurationId==config.Vitals.Id,"FORMAT_MISMATCH");
            try{var capture=new CheckpointCapture(config,runtime,position,rotation);Validate(capture);return capture;}
            catch(CheckpointException){throw;}catch(ArgumentException){throw new CheckpointException("CHECKPOINT_INVALID");}
        }
        private void Validate(CheckpointCapture c)
        {
            Wire.Need(c!=null);Wire.Need(c.Data.Snapshot.ConfigurationId==config.Vitals.Id,"FORMAT_MISMATCH");
            new CharacterVitalsRuntime(config.Vitals,c.Data);
            foreach(var value in new[]{c.Position.X,c.Position.Y,c.Position.Z})Wire.Need(value>=-1000000&&value<=1000000);
            var q=new[]{c.Rotation.X,c.Rotation.Y,c.Rotation.Z,c.Rotation.W};foreach(var value in q)Wire.Need(value>=-1&&value<=1);
            // Python проверяет q² с precision96; decimal multiplication округлила бы граничный случай.
            BigInteger sum=0;foreach(var value in q){var b=decimal.GetBits(value);var coefficient=(BigInteger)(uint)b[0]+((BigInteger)(uint)b[1]<<32)+((BigInteger)(uint)b[2]<<64);var scaled=coefficient*BigInteger.Pow(10,28-((b[3]>>16)&255));sum+=scaled*scaled;}
            Wire.Need(BigInteger.Abs(sum-BigInteger.Pow(10,56))<=BigInteger.Pow(10,50));
        }
        private static JObject Treatment(TreatmentSnapshot t)=>t==null?null:new JObject{["operation_id"]=Wire.Long(t.OperationId),["ready_at_ms"]=Wire.Long(t.ReadyAtMs),["phase"]=(int)t.Phase,["heal_amount"]=Wire.Decimal(t.HealAmount),["stop_bleeding"]=t.StopBleeding,["cancel_on_damage"]=t.CancelOnDamage,["cancel_on_exertion"]=t.CancelOnExertion};
        internal JObject Object(CheckpointCapture c)
        {
            Validate(c);var s=c.Data.Snapshot;
            return new JObject{["format"]=config.Format(),["coordinate_frame"]=Frame,["position_m"]=new JObject{["x"]=Wire.Decimal(c.Position.X),["y"]=Wire.Decimal(c.Position.Y),["z"]=Wire.Decimal(c.Position.Z)},["rotation"]=new JObject{["x"]=Wire.Decimal(c.Rotation.X),["y"]=Wire.Decimal(c.Rotation.Y),["z"]=Wire.Decimal(c.Rotation.Z),["w"]=Wire.Decimal(c.Rotation.W)},["vitals"]=new JObject{["fractional_milliseconds"]=Wire.Decimal(c.Data.FractionalMilliseconds),["snapshot"]=new JObject{["version"]=s.Version,["configuration_id"]=s.ConfigurationId,["time_ms"]=Wire.Long(s.TimeMs),["last_sequence"]=Wire.Long(s.LastSequence),["last_treatment_id"]=Wire.Long(s.LastTreatmentId),["health"]=Wire.Decimal(s.Health),["stamina"]=Wire.Decimal(s.Stamina),["hunger"]=Wire.Decimal(s.Hunger),["thirst"]=Wire.Decimal(s.Thirst),["bleeding"]=new JArray(s.Bleeding.Select(b=>new JObject{["source_sequence"]=Wire.Long(b.SourceSequence),["expires_at_ms"]=Wire.Long(b.ExpiresAtMs),["damage_per_second"]=Wire.Decimal(b.DamagePerSecond)})),["treatment"]=Treatment(s.Treatment)}}};
        }
        public byte[] EncodeCapture(CheckpointCapture c){var raw=Wire.Canonical(Object(c));Wire.Need(raw.Length<=16384);return raw;}
        public string Checksum(CheckpointCapture c)=>Wire.Checksum(Object(c));
        private void Format(JToken t){var f=Wire.Obj(t);Wire.Members(f,"state_schema_version capture_version vitals_snapshot_version map_id map_revision map_sha256 vitals_configuration_id");Wire.Need(JToken.DeepEquals(f,config.Format()),"FORMAT_MISMATCH");}
        public CheckpointCapture DecodeCapture(byte[] raw)=>Decode(Wire.Parse(raw));
        private CheckpointCapture Decode(JObject o)
        {
            Wire.Members(o,"format coordinate_frame position_m rotation vitals");Format(o["format"]);Wire.Need(Wire.Text(o["coordinate_frame"])==Frame);
            var p=Wire.Obj(o["position_m"]);Wire.Members(p,"x y z");var q=Wire.Obj(o["rotation"]);Wire.Members(q,"x y z w");
            var v=Wire.Obj(o["vitals"]);Wire.Members(v,"snapshot fractional_milliseconds");decimal fraction=Wire.Decimal(v["fractional_milliseconds"]);
            var s=Wire.Obj(v["snapshot"]);Wire.Members(s,"version configuration_id time_ms last_sequence last_treatment_id health stamina hunger thirst bleeding treatment");
            Wire.Need(s["bleeding"] is JArray);var bleeding=(JArray)s["bleeding"];Wire.Need(bleeding.Count<=config.Vitals.MaxBleedingEffects);
            var snapshot=new VitalsSnapshot{Version=(int)Wire.Integer(s["version"],2,2),ConfigurationId=Wire.Text(s["configuration_id"]),TimeMs=Wire.Long(s["time_ms"]),LastSequence=Wire.Long(s["last_sequence"]),LastTreatmentId=Wire.Long(s["last_treatment_id"]),Health=Wire.Decimal(s["health"]),Stamina=Wire.Decimal(s["stamina"]),Hunger=Wire.Decimal(s["hunger"]),Thirst=Wire.Decimal(s["thirst"]),Bleeding=bleeding.Select(t=>{var b=Wire.Obj(t);Wire.Members(b,"source_sequence expires_at_ms damage_per_second");return new BleedingSnapshot{SourceSequence=Wire.Long(b["source_sequence"]),ExpiresAtMs=Wire.Long(b["expires_at_ms"]),DamagePerSecond=Wire.Decimal(b["damage_per_second"])};}).ToArray()};
            if(s["treatment"].Type!=JTokenType.Null)
            {
                var t=Wire.Obj(s["treatment"]);Wire.Members(t,"operation_id ready_at_ms phase heal_amount stop_bleeding cancel_on_damage cancel_on_exertion");
                snapshot.Treatment=new TreatmentSnapshot{OperationId=Wire.Long(t["operation_id"]),ReadyAtMs=Wire.Long(t["ready_at_ms"]),Phase=(TreatmentPhase)Wire.Integer(t["phase"],1,5),HealAmount=Wire.Decimal(t["heal_amount"]),StopBleeding=Wire.Bool(t["stop_bleeding"]),CancelOnDamage=Wire.Bool(t["cancel_on_damage"]),CancelOnExertion=Wire.Bool(t["cancel_on_exertion"])};
            }
            return Capture(new VitalsRuntimeCapture{Snapshot=snapshot,FractionalMilliseconds=fraction},new DecimalPosition(Wire.Decimal(p["x"]),Wire.Decimal(p["y"]),Wire.Decimal(p["z"])),new DecimalRotation(Wire.Decimal(q["x"]),Wire.Decimal(q["y"]),Wire.Decimal(q["z"]),Wire.Decimal(q["w"])));
        }
        public void ValidateProgress(CheckpointCapture previous,CheckpointCapture current)
        {
            Validate(previous);Validate(current);var a=previous.Data;var b=current.Data;var x=a.Snapshot;var y=b.Snapshot;
            bool valid=y.TimeMs>=x.TimeMs&&y.LastSequence>=x.LastSequence&&y.LastTreatmentId>=x.LastTreatmentId&&(y.TimeMs!=x.TimeMs||b.FractionalMilliseconds>=a.FractionalMilliseconds)&&(x.Health!=0||y.Health==0);
            if(x.Treatment!=null&&y.LastTreatmentId==x.LastTreatmentId)
            {
                var before=Treatment(x.Treatment);var after=Treatment(y.Treatment);valid&=after!=null;
                if(after!=null){if((int)x.Treatment.Phase>=3)valid&=x.Treatment.Phase==y.Treatment.Phase;before.Remove("phase");after.Remove("phase");valid&=JToken.DeepEquals(before,after);}
            }
            Wire.Need(valid,"STATE_REGRESSION");
        }
        private void Binding(CheckpointBinding binding){Wire.Need(binding!=null&&Wire.Text(binding.Data["environment"])==config.Environment&&Wire.Text(binding.Data["server_id"])==config.ServerId);}
        public CheckpointRequest PrepareLoad(CheckpointBinding binding,Guid character)
        {Binding(binding);return new CheckpointRequest(character,null,0,0,null,new JObject{["type"]="character_checkpoint_load",["schema_version"]=1,["authority"]=binding.Data.DeepClone(),["format"]=config.Format()});}
        public CheckpointRequest PrepareSave(CheckpointBinding binding,Guid character,Guid operation,long revision,long sequence,CheckpointCapture c,CheckpointCapture previous=null,long previousSequence=0)
        {
            Binding(binding);Wire.Need(revision>=0&&revision<long.MaxValue&&previousSequence>=0&&sequence>previousSequence);
            if(revision>0){Wire.Need(previous!=null&&previousSequence>=1);ValidateProgress(previous,c);}else Wire.Need(previous==null&&previousSequence==0);
            var capture=Object(c);var checksum=Wire.Checksum(capture);
            return new CheckpointRequest(character,operation,revision,sequence,checksum,new JObject{["type"]="character_checkpoint_save",["schema_version"]=1,["authority"]=binding.Data.DeepClone(),["operation_id"]=operation.ToString("D"),["expected_revision"]=Wire.Long(revision),["state_sequence"]=Wire.Long(sequence),["checksum"]=checksum,["capture"]=capture});
        }
        public CheckpointResult DecodeResponse(CheckpointRequest request,int status,byte[] raw)
        {
            try
            {
                Wire.Need(request!=null);var b=Wire.Parse(raw);
                if(status!=200)
                {
                    Wire.Members(b,"type schema_version code correlation_id retryable outcome");Wire.Need(Wire.Text(b["type"])=="character_checkpoint_error");Wire.Integer(b["schema_version"],1,1);
                    string code=Wire.Text(b["code"]),outcome=Wire.Text(b["outcome"]);Wire.Pattern(code,"[A-Z_]{1,64}");Wire.Need(outcome=="unknown"||outcome=="rejected");
                    Wire.Need(status>=400&&status<=599);
                    throw new CheckpointException(code,outcome,request,status,Wire.Bool(b["retryable"]),Wire.GuidValue(b["correlation_id"]));
                }
                Wire.Integer(b["schema_version"],1,1);Wire.Need(Wire.GuidValue(b["character_id"])==request.CharacterId);
                long revision=Wire.Long(b["revision"]),sequence=Wire.Long(b["state_sequence"]);
                if(request.OperationId.HasValue)
                {
                    Wire.Members(b,"type schema_version operation_id character_id revision state_sequence checksum");Wire.Need(Wire.Text(b["type"])=="character_checkpoint_saved"&&Wire.GuidValue(b["operation_id"])==request.OperationId&&revision==request.ExpectedRevision+1&&sequence==request.Sequence&&Wire.Text(b["checksum"])==request.Checksum);
                    return new CheckpointResult(CheckpointResultKind.Saved,revision,sequence,request.Checksum);
                }
                Wire.Members(b,"type schema_version character_id format state revision state_sequence checksum capture initial_spawn_policy");Wire.Need(Wire.Text(b["type"])=="character_checkpoint_loaded"&&Wire.Text(b["initial_spawn_policy"])=="dedicated-required");Format(b["format"]);
                string state=Wire.Text(b["state"]);
                if(state=="ABSENT"){Wire.Need(revision==0&&sequence==0&&b["capture"].Type==JTokenType.Null&&b["checksum"].Type==JTokenType.Null);return new CheckpointResult(CheckpointResultKind.Absent,0,0,null);}
                Wire.Need(state=="PRESENT"&&revision>=1&&sequence>=1);var capture=Decode(Wire.Obj(b["capture"]));string sum=Wire.Text(b["checksum"]);Wire.Hash(sum);Wire.Need(Checksum(capture)==sum,"CHECKSUM_MISMATCH");return new CheckpointResult(CheckpointResultKind.Present,revision,sequence,sum,capture);
            }
            catch(CheckpointException e){if(e.Request!=null)throw;throw new CheckpointException(e.Code,"unknown",request,status);}
            catch(Exception e) when(e is ArgumentException||e is FormatException||e is OverflowException){throw new CheckpointException("CHECKPOINT_INVALID","unknown",request,status);}
        }
    }
}
