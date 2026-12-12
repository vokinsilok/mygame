using System;
using System.IO;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEditor;
using DevGame.V01.GameplayTransport;
namespace DevGame.V01.QA.GameplayTransport
{
    public static class WalletSdkExpiryProbe
    {
        private static Task running;private static string output;
        public static void Run() { output=Environment.GetEnvironmentVariable("DEVGAME_TRANSPORT_OUT");running=Execute();EditorApplication.update+=Tick; }
        private static void Tick() { if(!running.IsCompleted)return;EditorApplication.update-=Tick;if(running.IsFaulted)File.WriteAllText(Path.Combine(output,"expiry-error.json"),running.Exception.ToString());EditorApplication.Exit(running.IsCompletedSuccessfully?0:1); }
        private static async Task Execute()
        {
            var c=JObject.Parse(File.ReadAllText(Path.Combine(output,"expiry-config.json")));var result=new JObject();
            var identity=new X509Certificate2(File.ReadAllBytes((string)c["pfx"]),(string)c["password"],X509KeyStorageFlags.EphemeralKeySet);
            var root=new X509Certificate2(File.ReadAllBytes((string)c["ca"]));
            using(var noKey=new X509Certificate2(File.ReadAllBytes((string)c["ca"])))
            {
                try { new ServerWalletTransport(new Uri("https://localhost:18978/"),noKey,root,(string)c["pin"]);throw new Exception("MISSING_PRIVATE_ACCEPTED"); }
                catch(ArgumentException) { if(root.RawData.Length==0 || noKey.RawData.Length==0 || !identity.HasPrivateKey)throw new Exception("CALLER_RESOURCES_LOST");result["missing_private_rejected_caller_resources_preserved"]=true; }
            }
            var client=new ServerWalletTransport(new Uri("https://localhost:18978/"),identity,root,(string)c["pin"]);
            var context=new WalletActorContext("test","v01-zone",new WalletRuntimeBinding(Guid.NewGuid(),Guid.NewGuid(),1,1,"test.v1","test.v1"),Guid.NewGuid(),Guid.NewGuid(),1);
            try
            {
                try { await client.BalanceAsync(new WalletBalanceRequest(context,Guid.NewGuid())).ConfigureAwait(false);throw new Exception("EXPIRED_SERVER_ACCEPTED"); }
                catch(WalletException error) { if(error.Code!="TRANSPORT_FAILED")throw;result["expired_server_tls_rejected"]=true;result["code"]=error.Code;result["detail"]=error.InnerException.ToString(); }
            }
            finally { await client.CloseAsync().ConfigureAwait(false);File.WriteAllText(Path.Combine(output,"expiry-result.json"),result.ToString()); }
        }
    }
}
