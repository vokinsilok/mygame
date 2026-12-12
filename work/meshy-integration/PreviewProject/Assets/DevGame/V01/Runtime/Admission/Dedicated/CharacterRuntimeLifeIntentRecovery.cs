#if UNITY_EDITOR || UNITY_SERVER
using System;
using System.Threading;
using System.Threading.Tasks;
using DevGame.CheckpointRecovery;

namespace DevGame.V01.Admission.Dedicated
{
    public sealed partial class CharacterRuntimeClient
    {
        LifeIntentExecutor LifeExecutor(RuntimeBinding current)
        {
            if(current==null||current.RuntimeId!=expected.RuntimeId||current.Generation!=expected.Generation||current.Release!=expected.Release||current.Profile!=expected.Profile||current.Environment!=expected.Environment||current.ServerId!=expected.ServerId)
                throw new CharacterRuntimeException("LIFE_RECOVERY_EXECUTOR","not_sent");
            return new LifeIntentExecutor(current.Environment,current.ServerId,current.RuntimeId,current.LeaseId,current.Generation,current.Epoch,current.Release,current.Profile);
        }
        static void LifeIntentStatus(int status,byte[] raw)
        {
            var error=LifeIntentFailure.Decode(status,raw);
            if(error!=null)throw new CharacterRuntimeException(error.Code,error.Outcome);
        }
        async Task<T> SendLifeRecoveryAsync<T>(LifeIntentRecoveryRequest request,Func<byte[],T> decode,CancellationToken token)
        {
            string action=request.Action==LifeIntentRecoveryAction.Register?"register":request.Action==LifeIntentRecoveryAction.Reconcile?"reconcile":"recover";
            byte[] raw=request.GetBytes();
            try{return await ExecuteAsync("runtime/v1/characters/"+request.Intent.CharacterId.ToString("D")+"/life-intents:"+action,raw,(status,body)=>{LifeIntentStatus(status,body);return decode(body);},token,65536);}
            finally{Array.Clear(raw,0,raw.Length);}
        }
        public Task<LifeIntentRegistration> RegisterLifeIntentAsync(LifeIntent intent,RuntimeBinding current,CancellationToken token=default)
        {
            var request=LifeIntentRecoveryRequest.Register(intent,LifeExecutor(current));return SendLifeRecoveryAsync(request,raw=>LifeIntentRegistration.Decode(intent,raw),token);
        }
        public Task<LifeIntentReconciliation> ReconcileLifeIntentAsync(LifeIntent intent,RuntimeBinding current,CancellationToken token=default)
        {
            var request=LifeIntentRecoveryRequest.Reconcile(intent,LifeExecutor(current));return SendLifeRecoveryAsync(request,raw=>LifeIntentReconciliation.Decode(intent,raw),token);
        }
        public Task<LifeIntentResolution> RecoverLifeIntentAsync(LifeIntent intent,RuntimeBinding current,LifeIntentReconciliation observed,LifeIntentExecutionEvidence evidence,CancellationToken token=default)
        {
            var request=LifeIntentRecoveryRequest.Recover(intent,LifeExecutor(current),observed,evidence);return SendLifeRecoveryAsync(request,raw=>LifeIntentResolution.Decode(intent,raw),token);
        }
    }
}
#endif
