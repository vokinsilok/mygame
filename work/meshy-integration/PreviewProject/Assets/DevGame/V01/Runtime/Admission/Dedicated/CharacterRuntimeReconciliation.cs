#if UNITY_EDITOR || UNITY_SERVER
using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DevGame.Checkpoints;
using DevGame.CheckpointRecovery;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DevGame.V01.Admission.Dedicated
{
    public sealed class ReconciliationReply
    {
        readonly byte[] bytes;
        public int Status { get; }
        public ReconciliationObservation Observation { get; }
        internal ReconciliationReply(int status, byte[] raw, ReconciliationObservation observation)
        { Status=status;bytes=(byte[])raw.Clone();Observation=observation; }
        public byte[] GetBytes()=>(byte[])bytes.Clone();
    }
    public sealed partial class CharacterRuntimeClient
    {
        public static JObject RuntimeTuple(RuntimeBinding binding)
        {
            if(binding==null)throw new ArgumentNullException(nameof(binding));
            return new JObject{["runtime_id"]=binding.RuntimeId.ToString("D"),["runtime_lease_id"]=binding.LeaseId.ToString("D"),
                ["deployment_generation"]=binding.Generation,["runtime_epoch"]=binding.Epoch,["runtime_release_id"]=binding.Release,["profile_lock_revision"]=binding.Profile};
        }
        // Journal восстанавливает exact raw body. Экспортируем отдельно только capture для принятого public codec.
        public static CheckpointCapture ValidatePendingCapture(CheckpointCodec codec,PendingCheckpoint pending)
        {
            if(codec==null||pending==null)throw new ArgumentNullException();
            var body=JObject.Parse(new UTF8Encoding(false,true).GetString(pending.GetBytes()),new JsonLoadSettings{DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error});
            byte[] capture=Encoding.UTF8.GetBytes(body["capture"].ToString(Formatting.None));
            var result=codec.DecodeCapture(capture);
            if(codec.Checksum(result)!=pending.Checksum)throw new CharacterRuntimeException("RECOVERY_CAPTURE_CHECKSUM","not_sent");
            return result;
        }
        public async Task<ReconciliationReply> ReconcileAsync(PendingCheckpoint pending,RuntimeBinding current,CancellationToken token=default)
        {
            if(pending==null||current==null)throw new ArgumentNullException();
            if(pending.Environment!=expected.Environment||pending.ServerId!=expected.ServerId||current.RuntimeId!=expected.RuntimeId||
                current.Environment!=expected.Environment||current.ServerId!=expected.ServerId||current.Generation!=expected.Generation||
                current.Release!=expected.Release||current.Profile!=expected.Profile)throw new CharacterRuntimeException("RECONCILE_SCOPE","not_sent");
            var codec=new ReconciliationCodec();
            byte[] body=codec.Prepare(pending,Encoding.UTF8.GetBytes(RuntimeTuple(current).ToString(Formatting.None)));
            try
            {
                return await ExecuteAsync("runtime/v1/characters/"+pending.CharacterId.ToString("D")+"/checkpoint:reconcile",body,
                    (status,raw)=>new ReconciliationReply(status,raw,codec.Decode(pending,status,raw)),token,65536);
            }
            finally{Array.Clear(body,0,body.Length);}
        }
    }
}
#endif
