using System;
using System.IO;
using System.Threading;
namespace DevGame.V01.Admission
{
    public enum DeliveryPhase { Waiting,Pending,Enqueued,CancelledBeforeSend,CancelledUnknown,Closed }
    // Reader и Unity transport используют один fence; EOF полного frame также отменяет pending send.
    public sealed class AdmissionPipe : IDisposable
    {
        readonly object gate=new object();readonly Stream input;readonly Thread reader;
        byte[] pending;AdmissionEnvelope envelope;DeliveryPhase phase;string error;
        readonly BootstrapControl control;readonly BootstrapUseLease useLease;readonly string executable,assembly;
        BootstrapContext context;Guid delivery;bool admissionReported;
        public BootstrapContext Context {get{lock(gate)return context;}}
        public DeliveryPhase Phase { get { lock(gate)return phase; } }
        public string Error { get { lock(gate)return error; } }
        public AdmissionPipe(Stream stream) { input=stream;reader=new Thread(Read) { IsBackground=true,Name="Admission-bounded-stdin" };reader.Start(); }
        public AdmissionPipe(Stream stream,BootstrapControl bootstrapControl,BootstrapUseLease bootstrapLease,string executablePath,string assemblyPath)
        {input=stream;control=bootstrapControl;useLease=bootstrapLease;executable=executablePath;assembly=assemblyPath;reader=new Thread(Read){IsBackground=true,Name="Bootstrap-bounded-stdin"};reader.Start();}
        byte[] Frame()
        {
            var header=new byte[4];Exact(header);uint size=((uint)header[0]<<24)|((uint)header[1]<<16)|((uint)header[2]<<8)|header[3];
            if(size==0||size>AdmissionEnvelope.MaximumBytes)throw new FormatException("FRAME_SIZE");var body=new byte[size];
            try{Exact(body);return body;}catch{Array.Clear(body,0,body.Length);throw;}
        }
        void Exact(byte[] target) { int at=0;while(at<target.Length) { int count=input.Read(target,at,target.Length-at);if(count==0)throw new EndOfStreamException();at+=count; } }
        void Read()
        {
            byte[] body=null;
            try
            {
                body=Frame();
                if(control!=null)
                {
                    var captured=new BootstrapContext(body,useLease,executable,assembly);Array.Clear(body,0,body.Length);body=null;
                    lock(gate){if(phase!=DeliveryPhase.Waiting)return;context=captured;}
                    byte[] outer=Frame();try{body=captured.ReadDelivery(outer,control.ReadyNonce,out delivery);}finally{Array.Clear(outer,0,outer.Length);}
                }
                var parsed=new AdmissionEnvelope(body);
                lock(gate) { if(phase==DeliveryPhase.Waiting) { pending=body;body=null;envelope=parsed;phase=DeliveryPhase.Pending; } }
                int extra=input.ReadByte();Cancel(extra<0?"PARENT_EOF":"DUPLICATE_FRAME");
            }
            catch(Exception e) { Cancel(e is FormatException?e.Message:e is EndOfStreamException?"IPC_EOF":"IPC_"+e.GetType().Name); }
            finally { if(body!=null)Array.Clear(body,0,body.Length); }
        }
        public bool PublishBootstrapReady(int pid)
        {
            lock(gate)
            {
                if(control==null||context==null||phase!=DeliveryPhase.Waiting||control.ReadyNonce!=null)return false;
                control.Ready(context,pid);return true;
            }
        }
        public bool TrySnapshot(out byte[] bytes,out AdmissionEnvelope parsed)
        { lock(gate) { parsed=envelope;bytes=phase==DeliveryPhase.Pending?(byte[])pending.Clone():null;return bytes!=null; } }
        public bool Enqueue(Action send)
        {
            lock(gate)
            {
                if(phase!=DeliveryPhase.Pending&&phase!=DeliveryPhase.Enqueued)return false;
                if(phase==DeliveryPhase.Pending&&(envelope.ExpiresUnixMilliseconds<=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()||envelope.ExpiresUnixMilliseconds>DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()+60000)) { Cancel("EXPIRED");return false; }
                // После передачи в очередь transport неизвестно, дошёл ли grant: только disconnect/close.
                bool first=phase==DeliveryPhase.Pending;phase=DeliveryPhase.Enqueued;send();
                if(first&&control!=null)try{control.Progress("enqueued",delivery);}catch(IOException){Cancel("BOOTSTRAP_CONTROL_WRITE");return false;}
                return true;
            }
        }
        public void MarkAdmitted()
        {
            lock(gate) { if(phase!=DeliveryPhase.Enqueued||admissionReported)return;admissionReported=true;
                if(control!=null)try{control.Progress("admitted",delivery);}catch(IOException){Cancel("BOOTSTRAP_CONTROL_WRITE");return;}
                if(pending!=null) { Array.Clear(pending,0,pending.Length);pending=null; }envelope=null; }
        }
        public void Cancel(string reason)
        {
            lock(gate)
            {
                if(phase==DeliveryPhase.Closed)return;
                phase=phase==DeliveryPhase.Enqueued||phase==DeliveryPhase.CancelledUnknown?DeliveryPhase.CancelledUnknown:DeliveryPhase.CancelledBeforeSend;
                error=reason;if(pending!=null) { Array.Clear(pending,0,pending.Length);pending=null; }envelope=null;
            }
        }
        public void Dispose()
        {
            lock(gate)
            {
                if(phase==DeliveryPhase.Closed)return;
                if(control!=null&&admissionReported)try{control.Progress("closed",delivery);}catch(IOException){error="BOOTSTRAP_CONTROL_WRITE";}
                Cancel("CLOSED");phase=DeliveryPhase.Closed;
            }
            input.Dispose();reader.Join(100);
            // useLease намеренно не освобождается: inherited kernel handle живёт до OS exit.
        }
    }
}
