#if UNITY_EDITOR || UNITY_SERVER
using System;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using DevGame.Checkpoints;
using DevGame.CheckpointRecovery;
using Newtonsoft.Json.Linq;

namespace DevGame.V01.Admission.Dedicated
{
    public sealed class CheckpointSaveReceipt
    {
        public long Revision { get; internal set; }
        public long StateSequence { get; internal set; }
    }
    public sealed partial class CharacterRuntimeClient
    {
        static long Counter(JObject value,string name,long minimum=0)
        {
            string text=CharacterWire.Text(value,name);
            if(!Regex.IsMatch(text,"\\A(?:0|[1-9][0-9]{0,18})\\z")||
                !long.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out var n)||n<minimum)
                throw new CharacterRuntimeException("CHECKPOINT_COUNTER","unknown");
            return n;
        }
        static void CheckpointError(int status,JObject value,int version)
        {
            if(status==200)return;
            if(status<400||status>599)throw new CharacterRuntimeException("CHECKPOINT_STATUS","unknown");
            if(version==2){CharacterWire.Fields(value,"type","schema_version","code","outcome");CharacterWire.Header(value,"life_cycle_error");}
            else
            {
                CharacterWire.Fields(value,"type","schema_version","code","outcome","retryable","correlation_id");
                CharacterWire.Header(value,"character_checkpoint_error");CharacterWire.Id(value,"correlation_id");
                if(value["retryable"].Type!=JTokenType.Boolean)throw new CharacterRuntimeException("CHECKPOINT_ERROR","unknown");
            }
            string outcome=CharacterWire.Text(value,"outcome");
            if(outcome!="unknown"&&outcome!="rejected")throw new CharacterRuntimeException("CHECKPOINT_ERROR","unknown");
            throw new CharacterRuntimeException(CharacterWire.Text(value,"code"),outcome);
        }
        public async Task<CheckpointSaveReceipt> SendPreparedCheckpointAsync(CheckpointCodec codec,PendingCheckpoint pending,CancellationToken token=default)
        {
            ValidatePendingCapture(codec,pending);
            if(pending.Environment!=expected.Environment||pending.ServerId!=expected.ServerId)throw new CharacterRuntimeException("CHECKPOINT_SCOPE","not_sent");
            byte[] body=pending.GetBytes();
            try
            {
                return await ExecuteAsync("runtime/v"+pending.SchemaVersion+"/characters/"+pending.CharacterId.ToString("D")+"/checkpoint:save",body,(status,raw)=>
                {
                    var response=CharacterWire.Parse(raw);CheckpointError(status,response,pending.SchemaVersion);
                    CharacterWire.Fields(response,pending.SchemaVersion==1?new[]{"type","schema_version","operation_id","character_id","revision","state_sequence","checksum"}:
                        new[]{"type","schema_version","operation_id","character_id","revision","state_sequence","checksum","life"});
                    if(CharacterWire.Text(response,"type")!="character_checkpoint_saved"||CharacterWire.Integer(response,"schema_version")!=pending.SchemaVersion||
                        CharacterWire.Id(response,"operation_id")!=pending.OperationId||CharacterWire.Id(response,"character_id")!=pending.CharacterId||
                        Counter(response,"revision",1)!=pending.ExpectedRevision+1||Counter(response,"state_sequence",1)!=pending.StateSequence||
                        CharacterWire.Text(response,"checksum")!=pending.Checksum)throw new CharacterRuntimeException("CHECKPOINT_RECEIPT_BINDING","unknown");
                    if(pending.SchemaVersion==2)
                    {
                        var life=response["life"] as JObject;if(life==null)throw new CharacterRuntimeException("CHECKPOINT_RECEIPT_LIFE","unknown");
                        CharacterWire.Fields(life,"life_id","life_epoch");
                        if(CharacterWire.Id(life,"life_id")!=pending.LifeId||Counter(life,"life_epoch",1)!=pending.LifeEpoch)throw new CharacterRuntimeException("CHECKPOINT_RECEIPT_LIFE","unknown");
                    }
                    return new CheckpointSaveReceipt{Revision=pending.ExpectedRevision+1,StateSequence=pending.StateSequence};
                },token,pending.SchemaVersion==1?16384:32768);
            }
            finally{Array.Clear(body,0,body.Length);}
        }
    }
}
#endif
