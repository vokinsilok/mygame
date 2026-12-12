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

namespace DevGame.V01.GameplayTransport
{
    public sealed class ServerWalletTransport
    {
        private readonly object gate=new object();
        private readonly HttpClient client;
        private readonly X509Certificate2 root;
        private readonly X509Certificate2 identity;
        private readonly string serverPin;
        private readonly CancellationTokenSource shutdown=new CancellationTokenSource();
        private readonly TaskCompletionSource<bool> drained=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly int capacity,maxBody,deadlineMilliseconds;
        private int active;
        private bool closing;
        private Task closeTask;

        // После успешного constructor адаптер владеет обоими сертификатами; caller их больше не использует.
        public ServerWalletTransport(Uri endpoint,X509Certificate2 identity,X509Certificate2 root,string serverCertificateSha256,
            int maxInflight=2,int maxResponseBytes=16384,int deadlineMilliseconds=4000)
        {
            if(endpoint==null || !endpoint.IsAbsoluteUri || endpoint.Scheme!="https" || endpoint.AbsolutePath!="/" ||
                endpoint.UserInfo!="" || endpoint.Query!="" || endpoint.Fragment!="")throw new ArgumentException("HTTPS_ORIGIN_REQUIRED");
            if(identity==null || root==null || !identity.HasPrivateKey || maxInflight<1 || maxInflight>8 || maxResponseBytes<1 || maxResponseBytes>65536 || deadlineMilliseconds<1 || deadlineMilliseconds>10000)throw new ArgumentException("TRANSPORT_CONFIG_INVALID");
            WalletWire.Pattern(serverCertificateSha256,"^[0-9a-fA-F]{64}$");
            this.identity=identity;this.root=root;serverPin=serverCertificateSha256.ToLowerInvariant();capacity=maxInflight;maxBody=maxResponseBytes;this.deadlineMilliseconds=deadlineMilliseconds;
            HttpClientHandler handler=null;
            try
            {
                handler=new HttpClientHandler { AllowAutoRedirect=false,UseProxy=false,UseCookies=false,AutomaticDecompression=DecompressionMethods.None,
                    ClientCertificateOptions=ClientCertificateOption.Manual,SslProtocols=SslProtocols.Tls12,MaxConnectionsPerServer=maxInflight };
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

        public Task<WalletState> OpenAsync(WalletOpenRequest request,CancellationToken cancellation=default) => Start<WalletState>(request,cancellation);
        public Task<WalletState> BalanceAsync(WalletBalanceRequest request,CancellationToken cancellation=default) => Start<WalletState>(request,cancellation);
        public Task<WalletTransferReceipt> TransferAsync(WalletTransferRequest request,CancellationToken cancellation=default) => Start<WalletTransferReceipt>(request,cancellation);

        private Task<T> Start<T>(WalletRequest request,CancellationToken cancellation) where T:WalletState
        {
            if(request==null)throw new ArgumentNullException(nameof(request));
            if(request.Bytes.Length>8192)throw new WalletException("REQUEST_TOO_LARGE","not_sent",request);
            var completion=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock(gate)
            {
                if(closing)throw new WalletException("TRANSPORT_CLOSED","not_sent",request);
                if(cancellation.IsCancellationRequested)throw new WalletException("CANCELLED","not_sent",request);
                if(active>=capacity)throw new WalletException("TRANSPORT_BUSY","not_sent",request);
                active++;
            }
            _=Complete(request,cancellation,completion);return completion.Task;
        }
        private async Task Complete<T>(WalletRequest request,CancellationToken cancellation,TaskCompletionSource<T> completion) where T:WalletState
        {
            try { completion.TrySetResult((T)await Execute(request,cancellation).ConfigureAwait(false)); }
            catch(Exception error) { completion.TrySetException(error); }
            finally
            {
                // Caller Task уже завершён перед сигналом drain; CloseAsync не обгоняет его completion.
                lock(gate) { active--;if(closing && active==0)drained.TrySetResult(true); }
            }
        }
        private async Task<WalletState> Execute(WalletRequest request,CancellationToken cancellation)
        {
            bool sent=false;
            {
                using(var linked=CancellationTokenSource.CreateLinkedTokenSource(cancellation,shutdown.Token))
                {
                    linked.CancelAfter(deadlineMilliseconds);
                    try
                    {
                        using(var message=new HttpRequestMessage(HttpMethod.Post,request.Route))
                        {
                            message.Content=new ByteArrayContent(request.Bytes);message.Content.Headers.ContentType=new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
                            linked.Token.ThrowIfCancellationRequested();sent=true;
                            using(var response=await client.SendAsync(message,HttpCompletionOption.ResponseHeadersRead,linked.Token).ConfigureAwait(false))
                            {
                                int status=(int)response.StatusCode;
                                if(response.Content.Headers.ContentLength>maxBody)throw new WalletException("PROTOCOL_BODY_TOO_LARGE","unknown",request,status);
                                if(response.Content.Headers.ContentType?.MediaType!="application/json" ||
                                    (response.Content.Headers.ContentType.CharSet!=null && !string.Equals(response.Content.Headers.ContentType.CharSet,"utf-8",StringComparison.OrdinalIgnoreCase)))throw new WalletException("PROTOCOL_CONTENT_TYPE","unknown",request,status);
                                using(var stream=await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                                using(var abort=linked.Token.Register(stream.Dispose))
                                using(var output=new MemoryStream())
                                {
                                    var buffer=new byte[2048];int count;
                                    while((count=await stream.ReadAsync(buffer,0,buffer.Length,linked.Token).ConfigureAwait(false))!=0)
                                    {
                                        if(output.Length+count>maxBody)throw new WalletException("PROTOCOL_BODY_TOO_LARGE","unknown",request,status);
                                        output.Write(buffer,0,count);
                                    }
                                    linked.Token.ThrowIfCancellationRequested();
                                    return WalletWire.Response(output.ToArray(),status,request);
                                }
                            }
                        }
                    }
                    catch(WalletException) { throw; }
                    catch(Exception e) when(e is OperationCanceledException || e is IOException || e is HttpRequestException || e is ObjectDisposedException)
                    {
                        string code=linked.IsCancellationRequested?(shutdown.IsCancellationRequested?"TRANSPORT_CLOSING":cancellation.IsCancellationRequested?"CANCELLED":"DEADLINE_EXCEEDED"):"TRANSPORT_FAILED";
                        throw new WalletException(code,sent?"unknown":"not_sent",request,inner:e);
                    }
                }
            }
        }

        public Task CloseAsync()
        {
            TaskCompletionSource<bool> completion;
            lock(gate)
            {
                if(closeTask!=null)return closeTask;
                closing=true;completion=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);closeTask=completion.Task;
                if(active==0)drained.TrySetResult(true);
            }
            _=CloseCore(completion);return completion.Task;
        }
        private async Task CloseCore(TaskCompletionSource<bool> completion)
        {
            try
            {
                // Cancellation закрывает активное I/O; ресурсы освобождаются только после finally всех принятых операций.
                shutdown.Cancel();client.CancelPendingRequests();await drained.Task.ConfigureAwait(false);
                client.Dispose();identity.Dispose();root.Dispose();shutdown.Dispose();completion.TrySetResult(true);
            }
            catch(Exception e) { completion.TrySetException(e); }
        }
    }
}
#endif
