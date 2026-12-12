#if UNITY_EDITOR || UNITY_SERVER
using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
namespace DevGame.V01.Admission.Dedicated
{
    public sealed partial class CharacterRuntimeClient
    {
        readonly object gate=new object();readonly HttpClient client;readonly X509Certificate2 identity,root;
        readonly string serverPin;readonly CancellationTokenSource shutdown=new CancellationTokenSource();
        readonly TaskCompletionSource<bool> drained=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        readonly RuntimeBinding expected;int active;bool closing;Task closeTask;
        public CharacterRuntimeClient(Uri endpoint,X509Certificate2 identity,X509Certificate2 root,string leafSha256,RuntimeBinding expected)
        {
            if(endpoint==null||endpoint.Scheme!="https"||endpoint.AbsolutePath!="/"||endpoint.UserInfo!=""||endpoint.Query!=""||endpoint.Fragment!=""||identity==null||!identity.HasPrivateKey||root==null||expected==null||expected.RuntimeId==Guid.Empty||expected.Generation<=0||string.IsNullOrEmpty(expected.Release)||string.IsNullOrEmpty(expected.Profile)||!System.Text.RegularExpressions.Regex.IsMatch(leafSha256??"","\\A[0-9a-f]{64}\\z"))throw new ArgumentException("RUNTIME_CONFIG");
            this.identity=identity;this.root=root;this.expected=expected;serverPin=leafSha256;
            HttpClientHandler handler=null;
            try
            {
                handler=new HttpClientHandler { AllowAutoRedirect=false,UseProxy=false,UseCookies=false,AutomaticDecompression=DecompressionMethods.None,ClientCertificateOptions=ClientCertificateOption.Manual,SslProtocols=SslProtocols.Tls12,MaxConnectionsPerServer=4 };
                handler.ClientCertificates.Add(identity);handler.ServerCertificateCustomValidationCallback=ValidateServer;
                client=new HttpClient(handler) { BaseAddress=endpoint,Timeout=Timeout.InfiniteTimeSpan };
            }
            catch { handler?.Dispose();shutdown.Dispose();throw; }
        }
        private static string Digest(X509Certificate2 certificate)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(certificate.RawData)).Replace("-", "").ToLowerInvariant();
        }

        private bool ValidateServer(HttpRequestMessage request, X509Certificate2 certificate,
            X509Chain suppliedChain, SslPolicyErrors errors)
        {
            // Native TLS проверяет имя. Частный anchor проверяется локально, без OS trust и сетевого AIA.
            if (certificate == null || (errors & (SslPolicyErrors.RemoteCertificateNameMismatch |
                SslPolicyErrors.RemoteCertificateNotAvailable)) != 0 || Digest(certificate) != serverPin)
                return false;
            var now = DateTime.UtcNow;
            if (now < certificate.NotBefore.ToUniversalTime() || now >= certificate.NotAfter.ToUniversalTime() ||
                now < root.NotBefore.ToUniversalTime() || now >= root.NotAfter.ToUniversalTime()) return false;
            using (var chain = new X509Chain())
            {
                chain.ChainPolicy.ExtraStore.Add(root);
                chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
                chain.ChainPolicy.VerificationFlags = X509VerificationFlags.AllowUnknownCertificateAuthority;
                chain.ChainPolicy.UrlRetrievalTimeout = TimeSpan.Zero;
                chain.ChainPolicy.ApplicationPolicy.Add(new Oid("1.3.6.1.5.5.7.3.1"));
                if (!chain.Build(certificate) || chain.ChainElements.Count != 2 ||
                    Digest(chain.ChainElements[1].Certificate) != Digest(root)) return false;
                foreach (var status in chain.ChainStatus)
                    if (status.Status != X509ChainStatusFlags.NoError &&
                        status.Status != X509ChainStatusFlags.UntrustedRoot) return false;
                return true;
            }
        }


        public async Task<RuntimeLeaseState> AcquireAsync(Guid request,CancellationToken token=default)
        { var json=await CallAsync("runtime/v1/leases:acquire",new JObject { ["type"]="runtime_acquire_request",["schema_version"]=1,["request_id"]=request.ToString("D"),["deployment_generation"]=expected.Generation,["runtime_release_id"]=expected.Release,["profile_lock_revision"]=expected.Profile },token);return CharacterWire.Lease(json,expected); }
        public async Task<RuntimeLeaseState> LeaseAsync(RuntimeBinding binding,CancellationToken token=default)
        { return CharacterWire.Lease(await CallAsync("runtime/v1/leases/"+binding.LeaseId.ToString("D"),null,token),binding); }
        public async Task<RuntimeLeaseState> RenewLeaseAsync(RuntimeBinding binding,Guid request,CancellationToken token=default)
        { return CharacterWire.Lease(await CallAsync("runtime/v1/leases/"+binding.LeaseId.ToString("D")+":renew",new JObject { ["type"]="runtime_renew_request",["schema_version"]=1,["request_id"]=request.ToString("D"),["runtime_epoch"]=binding.Epoch },token),binding); }
        public async Task<ActorConnectionState> AdmitAsync(RuntimeBinding binding,Guid connection,AdmissionEnvelope envelope,CancellationToken token=default)
        {
            if((string)envelope.Data["environment"]!=expected.Environment||(string)envelope.Data["server_id"]!=expected.ServerId||(long)envelope.Data["generation"]!=expected.Generation||(string)envelope.Data["runtime_release"]!=expected.Release||(string)envelope.Data["profile_lock"]!=expected.Profile)throw new CharacterRuntimeException("ADMISSION_TUPLE","not_sent");
            var json=await CallAsync("runtime/v1/connections:admit",new JObject { ["type"]="connect_request",["schema_version"]=1,["admission_grant"]=envelope.Data["admission_grant"].DeepClone(),["launch_id"]=envelope.Data["launch_id"].DeepClone(),["connection_id"]=connection.ToString("D"),["runtime_lease_id"]=binding.LeaseId.ToString("D") },token);
            return CharacterWire.Connection(json,connection,binding.LeaseId);
        }
        public async Task<ActorConnectionState> ConnectionAsync(RuntimeBinding binding,Guid connection,ActorConnectionState previous=null,CancellationToken token=default)
        { return CharacterWire.Connection(await CallAsync("runtime/v1/connections/"+connection.ToString("D"),null,token),connection,binding.LeaseId,previous); }
        public async Task<ActorConnectionState> RenewConnectionAsync(RuntimeBinding binding,ActorConnectionState previous,Guid request,CancellationToken token=default)
        { return CharacterWire.Connection(await CallAsync("runtime/v1/connections/"+previous.ConnectionId.ToString("D")+":renew",new JObject { ["type"]="connection_renew_request",["schema_version"]=1,["request_id"]=request.ToString("D"),["character_epoch"]=previous.Epoch },token),previous.ConnectionId,binding.LeaseId,previous); }
        public async Task<CloseTransition> CloseConnectionAsync(Guid connection,Guid operation,CancellationToken token=default)
        {
            var json=await CallAsync("runtime/v1/connections/"+connection.ToString("D")+":close",new JObject { ["type"]="disconnect_request",["schema_version"]=1,["operation_id"]=operation.ToString("D"),["reason"]="transport_lost" },token);
            CharacterWire.Fields(json,"type","schema_version","operation_id","state","retry_after_seconds");CharacterWire.Header(json,"transition_state");
            if(CharacterWire.Id(json,"operation_id")!=operation)throw new CharacterRuntimeException("PROTOCOL_TUPLE","unknown");
            return new CloseTransition { OperationId=operation,State=CharacterWire.State(json),RetryAfterSeconds=(int)CharacterWire.Integer(json,"retry_after_seconds",0,30) };
        }
        async Task<JObject> CallAsync(string route,JObject body,CancellationToken cancellation)
        {
            byte[] bytes=body==null?null:System.Text.Encoding.UTF8.GetBytes(body.ToString(Newtonsoft.Json.Formatting.None));
            try { return await ExecuteAsync(route,bytes,DecodeAdmission,cancellation); }
            finally { if(bytes!=null)Array.Clear(bytes,0,bytes.Length); }
        }
        static JObject DecodeAdmission(int status,byte[] raw)
        {
            var json=CharacterWire.Parse(raw);
            if(status!=200&&status!=202)
            {
                CharacterWire.Fields(json,"type","schema_version","code","correlation_id","retryable","outcome");CharacterWire.Header(json,"admission_error");CharacterWire.Id(json,"correlation_id");
                if(json["retryable"].Type!=JTokenType.Boolean)throw new CharacterRuntimeException("PROTOCOL_ERROR","unknown");
                string outcome=CharacterWire.Text(json,"outcome");if(outcome!="rejected"&&outcome!="unknown"&&outcome!="pending")throw new CharacterRuntimeException("PROTOCOL_ERROR","unknown");
                throw new CharacterRuntimeException(CharacterWire.Text(json,"code"),outcome);
            }
            if((string)json["state"]=="ACTIVE"&&status!=200)throw new CharacterRuntimeException("PROTOCOL_STATUS","unknown");return json;
        }
        async Task<T> ExecuteAsync<T>(string route,byte[] body,Func<int,byte[],T> decode,CancellationToken cancellation,int maximumBytes=16384)
        {
            if(maximumBytes!=16384&&maximumBytes!=32768&&maximumBytes!=65536)throw new ArgumentOutOfRangeException(nameof(maximumBytes));
            lock(gate) { if(closing)throw new CharacterRuntimeException("CLOSED","not_sent");if(active>=4)throw new CharacterRuntimeException("BUSY","not_sent");active++; }
            bool sent=false;byte[] requestBytes=null;
            try
            {
                if(body!=null&&body.Length>maximumBytes)throw new CharacterRuntimeException("REQUEST_SIZE","not_sent");
                // Исходное тело prepared operation принадлежит вызывающему: transport очищает только свою копию.
                requestBytes=body==null?null:(byte[])body.Clone();
                using(var linked=CancellationTokenSource.CreateLinkedTokenSource(cancellation,shutdown.Token))
                {
                    linked.CancelAfter(4000);
                    try
                    {
                        using(var message=new HttpRequestMessage(body==null?HttpMethod.Get:HttpMethod.Post,route))
                        {
                            if(body!=null) { message.Content=new ByteArrayContent(requestBytes);message.Content.Headers.ContentType=new System.Net.Http.Headers.MediaTypeHeaderValue("application/json"); }
                            linked.Token.ThrowIfCancellationRequested();sent=true;
                            using(var response=await client.SendAsync(message,HttpCompletionOption.ResponseHeadersRead,linked.Token).ConfigureAwait(false))
                            {
                                if(response.Content.Headers.ContentLength>maximumBytes||response.Content.Headers.ContentType?.MediaType!="application/json"||(response.Content.Headers.ContentType.CharSet!=null&&!string.Equals(response.Content.Headers.ContentType.CharSet,"utf-8",StringComparison.OrdinalIgnoreCase)))throw new CharacterRuntimeException("PROTOCOL_HEADERS","unknown");
                                using(var stream=await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                                using(var abort=linked.Token.Register(stream.Dispose))
                                using(var output=new MemoryStream())
                                {
                                    byte[] buffer=new byte[2048];int read;
                                    while((read=await stream.ReadAsync(buffer,0,buffer.Length,linked.Token).ConfigureAwait(false))!=0) { if(output.Length+read>maximumBytes)throw new CharacterRuntimeException("PROTOCOL_SIZE","unknown");output.Write(buffer,0,read); }
                                    linked.Token.ThrowIfCancellationRequested();return decode((int)response.StatusCode,output.ToArray());
                                }
                            }
                        }
                    }
                    catch(CharacterRuntimeException) { throw; }
                    catch(Exception e) when(e is OperationCanceledException||e is IOException||e is HttpRequestException||e is ObjectDisposedException)
                    { throw new CharacterRuntimeException(linked.IsCancellationRequested?(cancellation.IsCancellationRequested?"CANCELLED":"DEADLINE"):"TRANSPORT_FAILED",sent?"unknown":"not_sent",e); }
                }
            }
            finally { if(requestBytes!=null)Array.Clear(requestBytes,0,requestBytes.Length);lock(gate) { active--;if(closing&&active==0)drained.TrySetResult(true); } }
        }
        public Task CloseAsync()
        {
            TaskCompletionSource<bool> completion;
            lock(gate) { if(closeTask!=null)return closeTask;closing=true;completion=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);closeTask=completion.Task;if(active==0)drained.TrySetResult(true); }
            _=CloseCore(completion);return closeTask;
        }
        async Task CloseCore(TaskCompletionSource<bool> completion)
        { try { shutdown.Cancel();client.CancelPendingRequests();await drained.Task.ConfigureAwait(false);client.Dispose();identity.Dispose();root.Dispose();shutdown.Dispose();completion.TrySetResult(true); }catch(Exception e){completion.TrySetException(e);} }
    }
}
#endif
