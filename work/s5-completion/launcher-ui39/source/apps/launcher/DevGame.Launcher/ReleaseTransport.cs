using System.Net;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace DevGame.Launcher;

internal sealed class ReleaseTransport : IDisposable
{
    private readonly HttpClient http;
    internal ReleaseTransport(ReleaseContext context)
    {
        var handler=new SocketsHttpHandler{AllowAutoRedirect=false,UseProxy=false,ConnectTimeout=TimeSpan.FromSeconds(5),MaxConnectionsPerServer=1,MaxResponseHeadersLength=16};
        if(context.TestCaPem is not null)
        {
            var pem=context.TestCaPem;
            handler.SslOptions.RemoteCertificateValidationCallback=(_,certificate,_,errors)=>
            {
                if(certificate is null||(errors&(SslPolicyErrors.RemoteCertificateNameMismatch|SslPolicyErrors.RemoteCertificateNotAvailable))!=0)return false;
                using var root=X509Certificate2.CreateFromPem(pem);using var chain=new X509Chain();using var leaf=new X509Certificate2(certificate);
                chain.ChainPolicy.TrustMode=X509ChainTrustMode.CustomRootTrust;chain.ChainPolicy.CustomTrustStore.Add(root);chain.ChainPolicy.RevocationMode=X509RevocationMode.NoCheck;
                chain.ChainPolicy.ApplicationPolicy.Add(new System.Security.Cryptography.Oid("1.3.6.1.5.5.7.3.1"));
                return chain.Build(leaf)&&CryptographicOperations.FixedTimeEquals(chain.ChainElements[^1].Certificate.GetCertHash(HashAlgorithmName.SHA256),root.GetCertHash(HashAlgorithmName.SHA256));
            };
        }
        http=new(handler){BaseAddress=context.Origin,Timeout=Timeout.InfiniteTimeSpan};
    }
    private static string PathFor(string release,string name)=>"releases/"+Uri.EscapeDataString(release)+"/"+Uri.EscapeDataString(name);
    internal async Task<byte[]> ManifestAsync(ReleaseContext context,CancellationToken token)
    {
        using var request=new HttpRequestMessage(HttpMethod.Get,PathFor(context.ReleaseId,"manifest.json"));
        using var response=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token);
        InstallCheck.Require(response.StatusCode==HttpStatusCode.OK&&response.Content.Headers.ContentLength is >0 and <=ReleaseVerifier.MaxManifest,"MANIFEST_HTTP");
        var expected=response.Content.Headers.ContentLength!.Value;
        InstallCheck.Require(response.Content.Headers.ContentType?.MediaType=="application/json","MANIFEST_CONTENT_TYPE");
        await using var stream=await response.Content.ReadAsStreamAsync(token);using var data=new MemoryStream();var buffer=new byte[65536];int n;
        while((n=await stream.ReadAsync(buffer,token))>0){InstallCheck.Require(data.Length+n<=expected,"MANIFEST_HTTP_SIZE");data.Write(buffer,0,n);}
        InstallCheck.Require(data.Length==expected,"MANIFEST_HTTP_SIZE");return data.ToArray();
    }
    private sealed record Partial(string ArtifactSha256,long Size,string? ETag);
    internal async Task<string> DownloadAsync(VerifiedRelease release,string partialRoot,Func<ReleaseContext> current,CancellationToken token)
    {
        var artifact=release.Variant.Artifact;var part=Path.Combine(partialRoot,artifact.Sha256+".part");var metadata=part+".json";
        InstallDisk.Guard(part);InstallDisk.Guard(metadata);
        Partial? prior=File.Exists(metadata)?InstallDisk.Read<Partial>(metadata):null;
        InstallCheck.Require(prior is null||(prior.ArtifactSha256==artifact.Sha256&&prior.Size==artifact.Size),"PARTIAL_IDENTITY");
        if(File.Exists(part))InstallCheck.Require(prior is not null&&new FileInfo(part).Length<=artifact.Size,"PARTIAL_IDENTITY");
        if(prior?.ETag is not null)InstallCheck.Require(ValidTag(prior.ETag),"PARTIAL_ETAG_INVALID");
        bool restarted=false;
        for(int attempt=0;attempt<3;attempt++)
        {
            _=current().Now;token.ThrowIfCancellationRequested();long offset=File.Exists(part)?new FileInfo(part).Length:0;
            if(offset==artifact.Size)break;
            try
            {
                using var request=new HttpRequestMessage(HttpMethod.Get,PathFor(release.Id,artifact.Name));
                if(offset>0){request.Headers.Range=new RangeHeaderValue(offset,null);if(prior?.ETag is not null)request.Headers.IfRange=new RangeConditionHeaderValue(EntityTagHeaderValue.Parse(prior.ETag));}
                using var response=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token);_=current().Now;
                InstallCheck.Require(response.StatusCode is HttpStatusCode.OK or HttpStatusCode.PartialContent,offset>0?"RESUME_HTTP_STATUS":"ARTIFACT_HTTP_STATUS");
                var tag=response.Headers.ETag?.ToString();
                InstallCheck.Require(response.Headers.ETag?.IsWeak!=true,"WEAK_ETAG");
                InstallCheck.Require(tag is null||ValidTag(tag),"ETAG_INVALID");
                if(offset>0&&prior?.ETag is not null)InstallCheck.Require(tag==prior.ETag,"ETAG_CHANGED");
                if(offset>0&&response.StatusCode==HttpStatusCode.OK)
                {InstallCheck.Require(!restarted,"RESUME_RESTART_LIMIT");restarted=true;offset=0;}
                else if(offset>0)
                {
                    InstallCheck.Require(response.StatusCode==HttpStatusCode.PartialContent,"RESUME_HTTP_STATUS");
                    var range=response.Content.Headers.ContentRange;
                    InstallCheck.Require(range is not null&&range.Unit=="bytes"&&range.From==offset&&range.To==artifact.Size-1&&range.Length==artifact.Size,"CONTENT_RANGE_INVALID");
                }
                else InstallCheck.Require(response.StatusCode==HttpStatusCode.OK,"ARTIFACT_HTTP_STATUS");
                InstallCheck.Require(response.Content.Headers.ContentLength==artifact.Size-offset,"CONTENT_LENGTH_INVALID");
                prior=new(artifact.Sha256,artifact.Size,tag);InstallDisk.Write(metadata,prior);
                InstallDisk.Guard(part);
                await using var output=new FileStream(part,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None,65536,FileOptions.Asynchronous|FileOptions.SequentialScan);
                InstallDisk.SingleLink(output);
                if(offset==0)output.SetLength(0);else InstallCheck.Require(output.Length==offset,"PARTIAL_CHANGED");
                output.Position=offset;await using var input=await response.Content.ReadAsStreamAsync(token);var buffer=new byte[65536];long received=0;
                try
                {
                    while(true)
                    {
                        int n;
                        try{n=await input.ReadAsync(buffer,token);}
                        catch(IOException e){throw new InstallException("NETWORK_INTERRUPTED","Загрузка прервана; частичные данные сохранены",e);}
                        _=current().Now;
                        if(n==0)break;
                        InstallCheck.Require(received+n<=artifact.Size-offset,"ARTIFACT_HTTP_EXTRA");
                        await output.WriteAsync(buffer.AsMemory(0,n),token);received+=n;
                    }
                }
                finally{output.Flush(true);}
                InstallCheck.Require(received==artifact.Size-offset,"ARTIFACT_HTTP_TRUNCATED");break;
            }
            catch(HttpRequestException) when(attempt<2){await Task.Delay(100,token);}
            catch(InstallException e) when(e.Code=="NETWORK_INTERRUPTED"&&attempt<2){await Task.Delay(100,token);}
        }
        var result=await InstallArchive.HashAsync(part,token);_=current().Now;
        InstallCheck.Require(result.Size==artifact.Size&&result.Hash==artifact.Sha256,"ARTIFACT_DIGEST");return part;
    }
    private static bool ValidTag(string value)=>value.Length<=1024&&EntityTagHeaderValue.TryParse(value,out var parsed)&&!parsed.IsWeak&&parsed.Tag!="*"&&parsed.ToString()==value;
    public void Dispose()=>http.Dispose();
}
