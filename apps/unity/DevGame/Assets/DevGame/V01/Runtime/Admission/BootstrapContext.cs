using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
namespace DevGame.V01.Admission
{
    public sealed class BootstrapContext
    {
        public string Nonce {get;private set;}public string Digest {get;private set;}
        public string EnvironmentName {get;private set;}public string ServerId {get;private set;}
        public long Generation {get;private set;}public string RuntimeRelease {get;private set;}public string ProfileLock {get;private set;}
        public string Host {get;private set;}public ushort Port {get;private set;}public string ServerName {get;private set;}public string CaPem {get;private set;}
        public long LeaseDevice {get;private set;}public ulong LeaseInode {get;private set;}
        public string ExecutableSha {get;private set;}public string AssemblySha {get;private set;}public string ManifestSha {get;private set;}public string ProfileSha {get;private set;}
        public static string Hex(byte[] bytes)=>BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();
        static string Hash(byte[] bytes){using(var sha=SHA256.Create())return "sha256:"+Hex(sha.ComputeHash(bytes));}
        static string FileHash(string path){using(var sha=SHA256.Create())using(var file=File.OpenRead(path))return "sha256:"+Hex(sha.ComputeHash(file));}
        static void Fields(JObject obj,params string[] names){if(obj==null||!obj.Properties().Select(p=>p.Name).OrderBy(n=>n,StringComparer.Ordinal).SequenceEqual(names.OrderBy(n=>n,StringComparer.Ordinal)))throw new FormatException("BOOTSTRAP_FIELDS");}
        static string Text(JObject obj,string name){var p=obj[name];if(p==null||p.Type!=JTokenType.String||string.IsNullOrEmpty((string)p))throw new FormatException("BOOTSTRAP_STRING");return (string)p;}
        static long Number(JObject obj,string name){var p=obj[name];if(p==null||p.Type!=JTokenType.Integer)throw new FormatException("BOOTSTRAP_INTEGER");return (long)p;}
        static bool Sha(string value)=>Regex.IsMatch(value,"\\Asha256:[0-9a-f]{64}\\z");
        static JObject Parse(byte[] bytes){if(bytes==null||bytes.Length==0||bytes.Length>16384)throw new FormatException("BOOTSTRAP_FRAME_LIMIT");string source=new UTF8Encoding(false,true).GetString(bytes);StrictAdmissionJson.Validate(source);return JObject.Parse(source,new JsonLoadSettings{DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error});}
        static string Measure(JObject obj,string actual=null)
        {
            Fields(obj,"path","sha256");string path=Text(obj,"path"),expected=Text(obj,"sha256");
            if(!Path.IsPathRooted(path)||path.Length>4096||Path.GetFullPath(path)!=path||(actual!=null&&path!=Path.GetFullPath(actual))||!Sha(expected))throw new FormatException("BOOTSTRAP_FILE_BINDING");
            string measured=FileHash(path);if(measured!=expected)throw new FormatException("BOOTSTRAP_FILE_DIGEST");return measured;
        }
        public BootstrapContext(byte[] bytes,BootstrapUseLease lease,string executable,string assembly)
        {
            var root=Parse(bytes);Fields(root,"type","schema_version","bootstrap_nonce","selection_revision","version","content_sha256","target","manifest","executable","assembly","profile","transport","lease");
            if(Text(root,"type")!="unity.bootstrap.context"||Number(root,"schema_version")!=1||Number(root,"selection_revision")<1)throw new FormatException("BOOTSTRAP_CONTEXT_TYPE");
            Nonce=Text(root,"bootstrap_nonce");if(!Regex.IsMatch(Nonce,"\\A[0-9a-f]{64}\\z"))throw new FormatException("BOOTSTRAP_NONCE");Digest=Hash(bytes);
            var version=(JObject)root["version"];Fields(version,"target","deployment_generation","profile_lock_revision","profile_lock_digest","runtime_release_id","runtime_release_digest");
            var target=(JObject)version["target"];Fields(target,"environment","server_id");EnvironmentName=Text(target,"environment");ServerId=Text(target,"server_id");Generation=Number(version,"deployment_generation");ProfileLock=Text(version,"profile_lock_revision");RuntimeRelease=Text(version,"runtime_release_id");
            if((EnvironmentName!="test"&&EnvironmentName!="production")||!Regex.IsMatch(ServerId,"\\A[a-z0-9][a-z0-9-]{0,62}\\z")||Generation<1||Generation>9007199254740991||!Sha(Text(version,"profile_lock_digest"))||!Sha(Text(version,"runtime_release_digest"))||!Sha(Text(root,"content_sha256")))throw new FormatException("BOOTSTRAP_VERSION");
            string nativeTarget=System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows)?"windows-x86_64":"macos-"+(System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture==System.Runtime.InteropServices.Architecture.Arm64?"arm64":"x86_64");if(Text(root,"target")!=nativeTarget)throw new FormatException("BOOTSTRAP_TARGET");
            var identity=(JObject)root["lease"];Fields(identity,"device","inode");LeaseDevice=Number(identity,"device");if(identity["inode"].Type!=JTokenType.Integer)throw new FormatException("BOOTSTRAP_LEASE_IDENTITY");LeaseInode=(ulong)identity["inode"];if(LeaseDevice!=lease.Device||LeaseInode!=lease.Inode)throw new FormatException("BOOTSTRAP_LEASE_IDENTITY");
            var transport=(JObject)root["transport"];Fields(transport,"kind","host","port","server_name","ca_pem");long port=Number(transport,"port");Host=Text(transport,"host");ServerName=Text(transport,"server_name");CaPem=Text(transport,"ca_pem");
            if(Text(transport,"kind")!="utp-dtls-v1"||port<1||port>65535||Host.Length>253||ServerName.Length>253||CaPem.Length>8192)throw new FormatException("BOOTSTRAP_TRANSPORT");Port=(ushort)port;
            ExecutableSha=Measure((JObject)root["executable"],executable);AssemblySha=Measure((JObject)root["assembly"],assembly);ManifestSha=Measure((JObject)root["manifest"]);ProfileSha=Measure((JObject)root["profile"]);
            if(ProfileSha!=Text(version,"profile_lock_digest"))throw new FormatException("BOOTSTRAP_PROFILE_BINDING");
            var profile=Parse(File.ReadAllBytes(Text((JObject)root["profile"],"path")));
            Fields(profile,"type","schema_version","environment","server_id","deployment_generation","runtime_release_id","profile_lock_revision","transport");
            if(Text(profile,"type")!="bootstrap.profile"||Number(profile,"schema_version")!=1||Text(profile,"environment")!=EnvironmentName||Text(profile,"server_id")!=ServerId||Number(profile,"deployment_generation")!=Generation||Text(profile,"runtime_release_id")!=RuntimeRelease||Text(profile,"profile_lock_revision")!=ProfileLock)throw new FormatException("BOOTSTRAP_PROFILE_TUPLE");
            var signedTransport=(JObject)profile["transport"];Fields(signedTransport,"kind","host","port","server_name","ca_pem");
            if(Text(signedTransport,"kind")!="utp-dtls-v1"||Text(signedTransport,"host")!=Host||Number(signedTransport,"port")!=Port||Text(signedTransport,"server_name")!=ServerName||Text(signedTransport,"ca_pem")!=CaPem)throw new FormatException("BOOTSTRAP_PROFILE_TRANSPORT");
            string manifestPath=Text((JObject)root["manifest"],"path");if(new FileInfo(manifestPath).Length>16*1024*1024)throw new FormatException("BOOTSTRAP_MANIFEST_LIMIT");
            var envelope=JObject.Parse(File.ReadAllText(manifestPath));Fields(envelope,"format","key_id","payload","signature");string payload=Text(envelope,"payload");
            byte[] raw=Convert.FromBase64String(payload.Replace('-','+').Replace('_','/')+new string('=',(4-payload.Length%4)%4));
            if(Hash(raw)!=Text(version,"runtime_release_digest"))throw new FormatException("BOOTSTRAP_PAYLOAD_BINDING");
            var metadata=JObject.Parse(new UTF8Encoding(false,true).GetString(raw));var compatibility=(JObject)metadata["compatibility"];
            if((string)metadata["release_id"]!=RuntimeRelease||(string)compatibility["profile_revision"]!=ProfileLock||"sha256:"+(string)compatibility["profile_sha256"]!=ProfileSha||"sha256:"+(string)compatibility["content_sha256"]!=Text(root,"content_sha256"))throw new FormatException("BOOTSTRAP_MANIFEST_BINDING");
        }
        public byte[] ReadDelivery(byte[] bytes,string readyNonce,out Guid delivery)
        {
            var root=Parse(bytes);Fields(root,"type","schema_version","bootstrap_nonce","ready_nonce","context_sha256","delivery_id","admission_base64");
            if(readyNonce==null||Text(root,"type")!="unity.bootstrap.delivery"||Number(root,"schema_version")!=1||Text(root,"bootstrap_nonce")!=Nonce||Text(root,"ready_nonce")!=readyNonce||Text(root,"context_sha256")!=Digest||!Guid.TryParseExact(Text(root,"delivery_id"),"D",out delivery)||delivery==Guid.Empty)throw new FormatException("BOOTSTRAP_DELIVERY_BINDING");
            byte[] inner=Convert.FromBase64String(Text(root,"admission_base64"));
            try
            {
                if(Convert.ToBase64String(inner)!=Text(root,"admission_base64"))throw new FormatException("BOOTSTRAP_BASE64");var grant=new AdmissionEnvelope(inner);var data=grant.Data;
                if((string)data["environment"]!=EnvironmentName||(string)data["server_id"]!=ServerId||(long)data["generation"]!=Generation||(string)data["runtime_release"]!=RuntimeRelease||(string)data["profile_lock"]!=ProfileLock)throw new FormatException("BOOTSTRAP_ADMISSION_BINDING");return inner;
            }
            catch{Array.Clear(inner,0,inner.Length);throw;}
        }
    }
}
