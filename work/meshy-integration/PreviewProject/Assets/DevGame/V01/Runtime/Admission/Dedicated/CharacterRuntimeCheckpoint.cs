#if UNITY_EDITOR || UNITY_SERVER
using System;
using System.Threading;
using System.Threading.Tasks;
using DevGame.Checkpoints;
namespace DevGame.V01.Admission.Dedicated
{
    public sealed partial class CharacterRuntimeClient
    {
        public async Task<CheckpointResult> CheckpointAsync(CheckpointCodec codec,CheckpointRequest request,CancellationToken token=default)
        {
            if(codec==null||request==null)throw new ArgumentNullException();
            byte[] body=request.GetBytes();
            try
            {
                string route="runtime/v1/characters/"+request.CharacterId.ToString("D")+"/checkpoint:"+(request.OperationId.HasValue?"save":"load");
                return await ExecuteAsync(route,body,(status,raw)=>codec.DecodeResponse(request,status,raw),token);
            }
            finally {Array.Clear(body,0,body.Length);}
        }
    }
}
#endif
