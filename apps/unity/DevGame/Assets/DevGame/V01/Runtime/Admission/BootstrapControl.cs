using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
namespace DevGame.V01.Admission
{
    public sealed class BootstrapControl
    {
        readonly object gate=new object();readonly IntPtr handle;BootstrapContext context;string readyNonce;
        public string ReadyNonce {get{lock(gate)return readyNonce;}}
        public BootstrapControl(string value){if(!long.TryParse(value,out long number)||number<3)throw new FormatException("BOOTSTRAP_CONTROL_HANDLE");handle=new IntPtr(number);}
        public void Ready(BootstrapContext value,int pid)
        {
            lock(gate)
            {
                if(context!=null)throw new FormatException("BOOTSTRAP_READY_DUPLICATE");context=value;
                byte[] nonce=new byte[32];using(var random=RandomNumberGenerator.Create())random.GetBytes(nonce);readyNonce=BootstrapContext.Hex(nonce);
                Write(new JObject{["type"]="unity.bootstrap.ready",["schema_version"]=1,["bootstrap_nonce"]=context.Nonce,["ready_nonce"]=readyNonce,["context_sha256"]=context.Digest,["pid"]=pid,
                    ["lease"]=new JObject{["device"]=context.LeaseDevice,["inode"]=context.LeaseInode},["executable_sha256"]=context.ExecutableSha,["assembly_sha256"]=context.AssemblySha,["manifest_sha256"]=context.ManifestSha,["profile_sha256"]=context.ProfileSha});
            }
        }
        public void Progress(string state,Guid delivery)
        {
            lock(gate)
            {
                if(context==null||delivery==Guid.Empty)throw new FormatException("BOOTSTRAP_PROGRESS_NOT_READY");
                Write(new JObject{["type"]="unity.bootstrap.progress",["schema_version"]=1,["bootstrap_nonce"]=context.Nonce,["ready_nonce"]=readyNonce,["context_sha256"]=context.Digest,["delivery_id"]=delivery.ToString("D"),["state"]=state});
            }
        }
        void Write(JObject value)
        {
            byte[] body=new UTF8Encoding(false,true).GetBytes(value.ToString(Formatting.None));if(body.Length==0||body.Length>4096)throw new FormatException("BOOTSTRAP_CONTROL_LIMIT");
            byte[] frame=new byte[body.Length+4];frame[0]=(byte)(body.Length>>24);frame[1]=(byte)(body.Length>>16);frame[2]=(byte)(body.Length>>8);frame[3]=(byte)body.Length;Buffer.BlockCopy(body,0,frame,4,body.Length);
            int at=0;
            while(at<frame.Length)
            {
                byte[] tail=new byte[frame.Length-at];Buffer.BlockCopy(frame,at,tail,0,tail.Length);long count;
                if(RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) {if(!WriteFile(handle,tail,(uint)tail.Length,out uint n,IntPtr.Zero))throw new IOException("BOOTSTRAP_CONTROL_WRITE");count=n;}
                else {count=NativeWrite(handle.ToInt32(),tail,(UIntPtr)tail.Length).ToInt64();if(count<0&&Marshal.GetLastWin32Error()==4)continue;}
                if(count<=0)throw new IOException("BOOTSTRAP_CONTROL_WRITE");at+=checked((int)count);
            }
        }
        [DllImport("libc",EntryPoint="write",SetLastError=true)]static extern IntPtr NativeWrite(int fd,byte[] bytes,UIntPtr count);
        [DllImport("kernel32.dll",SetLastError=true)]static extern bool WriteFile(IntPtr file,byte[] bytes,uint length,out uint written,IntPtr overlapped);
    }
}
