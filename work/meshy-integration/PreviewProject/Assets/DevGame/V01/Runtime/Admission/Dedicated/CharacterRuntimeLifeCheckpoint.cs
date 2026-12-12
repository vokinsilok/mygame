#if UNITY_EDITOR || UNITY_SERVER
using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DevGame.Checkpoints;
using DevGame.CheckpointRecovery;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DevGame.V01.Admission.Dedicated
{
    public sealed class CharacterLifeReference
    {
        public Guid Id { get; }
        public long Epoch { get; }
        public CharacterLifeReference(Guid id,long epoch)
        {if(id==Guid.Empty||epoch<1)throw new ArgumentException("LIFE_REFERENCE");Id=id;Epoch=epoch;}
        internal JObject Json()=>new JObject{["life_id"]=Id.ToString("D"),["life_epoch"]=Epoch.ToString(System.Globalization.CultureInfo.InvariantCulture)};
    }
    public sealed class LifeCheckpointLoad
    {
        public CharacterLifeReference Life { get; internal set; }
        public long LifeRevision { get; internal set; }
        public string Phase { get; internal set; }
        public long Revision { get; internal set; }
        public long StateSequence { get; internal set; }
        public CheckpointCapture Capture { get; internal set; }
        public bool Present=>Capture!=null;
    }
    public sealed partial class CharacterRuntimeClient
    {
        static JObject CheckpointObject(byte[] raw)
        {
            if(raw==null||raw.Length==0||raw.Length>32768)throw new CharacterRuntimeException("CHECKPOINT_SIZE","unknown");
            string text=new UTF8Encoding(false,true).GetString(raw);
            // У schema capture есть массивы: admission-only lexer их намеренно не принимает.
            bool quoted=false,escaped=false;
            for(int i=0;i<text.Length;i++)
            {
                char c=text[i];
                if(quoted){if(escaped)escaped=false;else if(c=='\\')escaped=true;else if(c=='"')quoted=false;}
                else if(c=='"')quoted=true;
                else if(c==','){int next=i+1;while(next<text.Length&&char.IsWhiteSpace(text[next]))next++;if(next>=text.Length||text[next]=='}'||text[next]==']')throw new CharacterRuntimeException("CHECKPOINT_JSON","unknown");}
                else if(c=='-'||(c>='0'&&c<='9'))
                {
                    int start=i;while(i+1<text.Length&&text[i+1]!=','&&text[i+1]!=']'&&text[i+1]!='}'&&text[i+1]!=' '&&text[i+1]!='\t'&&text[i+1]!='\r'&&text[i+1]!='\n')i++;
                    if(!System.Text.RegularExpressions.Regex.IsMatch(text.Substring(start,i-start+1),"\\A-?(0|[1-9][0-9]*)\\z"))throw new CharacterRuntimeException("CHECKPOINT_JSON","unknown");
                }
                else if((c>127||char.IsControl(c))&&c!=' '&&c!='\t'&&c!='\r'&&c!='\n')throw new CharacterRuntimeException("CHECKPOINT_JSON","unknown");
            }
            try
            {
                using(var scan=new JsonTextReader(new StringReader(text)){DateParseHandling=DateParseHandling.None,MaxDepth=20})
                    while(scan.Read())if(scan.TokenType==JsonToken.Comment||scan.TokenType==JsonToken.Float||scan.TokenType==JsonToken.Undefined||scan.TokenType==JsonToken.StartConstructor||
                        ((scan.TokenType==JsonToken.String||scan.TokenType==JsonToken.PropertyName)&&scan.QuoteChar!='"'))throw new CharacterRuntimeException("CHECKPOINT_JSON","unknown");
                using(var reader=new JsonTextReader(new StringReader(text)){DateParseHandling=DateParseHandling.None,MaxDepth=20})
                {var value=JObject.Load(reader,new JsonLoadSettings{DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error});if(reader.Read())throw new CharacterRuntimeException("CHECKPOINT_JSON","unknown");return value;}
            }
            catch(JsonException e){throw new CharacterRuntimeException("CHECKPOINT_JSON","unknown",e);}
        }
        public static PendingCheckpoint PrepareLifeSave(CheckpointCodec codec,CheckpointBinding authority,Guid character,CharacterLifeReference life,
            Guid operation,long revision,long sequence,CheckpointCapture capture,CheckpointCapture previous,long previousSequence)
        {
            if(life==null)throw new ArgumentNullException(nameof(life));
            // Existing public codec проверяет full capture/config/checksum/progress; original v2 bytes готовятся ровно один раз.
            var validated=codec.PrepareSave(authority,character,operation,revision,sequence,capture,previous,previousSequence);
            var body=JObject.Parse(Encoding.UTF8.GetString(validated.GetBytes()));body["schema_version"]=2;body["life"]=life.Json();
            return PendingCheckpoint.FromValidatedBytes(character,Encoding.UTF8.GetBytes(body.ToString(Formatting.None)));
        }
        public async Task<LifeCheckpointLoad> LoadLifeCheckpointAsync(CheckpointCodec codec,CheckpointRequest load,CancellationToken token=default)
        {
            if(codec==null||load==null||load.OperationId.HasValue)throw new ArgumentException("LIFE_LOAD_REQUEST");
            var request=JObject.Parse(Encoding.UTF8.GetString(load.GetBytes()));request["schema_version"]=2;
            byte[] bytes=Encoding.UTF8.GetBytes(request.ToString(Formatting.None));
            try
            {
                return await ExecuteAsync("runtime/v2/characters/"+load.CharacterId.ToString("D")+"/checkpoint:load",bytes,(status,raw)=>
                {
                    var response=CheckpointObject(raw);CheckpointError(status,response,2);
                    CharacterWire.Fields(response,"type","schema_version","character_id","format","state","revision","state_sequence","checksum","capture","initial_spawn_policy","life","life_revision","life_state");
                    if(CharacterWire.Text(response,"type")!="character_checkpoint_loaded"||CharacterWire.Integer(response,"schema_version")!=2||
                        CharacterWire.Id(response,"character_id")!=load.CharacterId||!JToken.DeepEquals(response["format"],request["format"])||
                        CharacterWire.Text(response,"initial_spawn_policy")!="dedicated-required")throw new CharacterRuntimeException("LIFE_LOAD_BINDING","unknown");
                    var life=response["life"] as JObject;if(life==null)throw new CharacterRuntimeException("LIFE_LOAD_REFERENCE","unknown");
                    CharacterWire.Fields(life,"life_id","life_epoch");
                    string phase=CharacterWire.Text(response,"life_state");if(phase!="SPAWN_PENDING"&&phase!="ALIVE"&&phase!="DEAD")throw new CharacterRuntimeException("LIFE_LOAD_PHASE","unknown");
                    var result=new LifeCheckpointLoad{Life=new CharacterLifeReference(CharacterWire.Id(life,"life_id"),Counter(life,"life_epoch",1)),LifeRevision=Counter(response,"life_revision",1),
                        Phase=phase,Revision=Counter(response,"revision"),StateSequence=Counter(response,"state_sequence")};
                    string state=CharacterWire.Text(response,"state");
                    if(state=="ABSENT")
                    {
                        if(result.Revision!=0||result.StateSequence!=0||response["capture"].Type!=JTokenType.Null||response["checksum"].Type!=JTokenType.Null||phase!="SPAWN_PENDING")throw new CharacterRuntimeException("LIFE_LOAD_ABSENT","unknown");
                    }
                    else if(state=="PRESENT")
                    {
                        result.Capture=codec.DecodeCapture(Encoding.UTF8.GetBytes(response["capture"].ToString(Formatting.None)));
                        if(codec.Checksum(result.Capture)!=CharacterWire.Text(response,"checksum")||
                            (phase!="SPAWN_PENDING"&&(result.Revision<1||result.StateSequence<1)))throw new CharacterRuntimeException("LIFE_LOAD_CHECKSUM","unknown");
                    }
                    else throw new CharacterRuntimeException("LIFE_LOAD_STATE","unknown");
                    return result;
                },token,32768);
            }
            finally{Array.Clear(bytes,0,bytes.Length);}
        }
    }
}
#endif
