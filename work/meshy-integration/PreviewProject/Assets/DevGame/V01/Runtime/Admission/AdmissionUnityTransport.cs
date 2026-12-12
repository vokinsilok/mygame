using System;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
namespace DevGame.V01.Admission
{
    // Применяется только клиентом: отмена проверяется на actual NGO enqueue, а не по Update.
    public sealed class AdmissionUnityTransport : UnityTransport
    {
        public AdmissionPipe Admission { get; set; }
        public bool SendSuppressed { get; private set; }
        public override void Send(ulong id,ArraySegment<byte> payload,NetworkDelivery delivery)
        {
            if(Admission!=null&&!Admission.Enqueue(()=>base.Send(id,payload,delivery))) { SendSuppressed=true;return; }
            if(Admission==null)base.Send(id,payload,delivery);
        }
    }
}
