using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace DevGame.Launcher;

public sealed record S1Access(Guid AccountId,string AccessToken,DateTime ExpiresAt);
public sealed record S1Server(string ServerId,string Name,string Theme,string Host,int Port,string ProtocolVersion,string ProfileVersion,bool Available,int? Online,int Capacity,string AvailabilityStatus="unknown");
public sealed record S1Catalog(S1Server[] Servers);
public sealed record S1Lease(Guid AccountId,string ServerId,Guid SessionId,long Generation,DateTime ExpiresAt,string State,string? Ticket);
public sealed record S1SnapshotView(double Health,long Money,int Ammunition,string Quest,Guid? RifleId,Guid? DetectorId,Guid? ArtifactId,int? ViewVersion=null,string? LifeState=null,double? Hunger=null,double? Thirst=null,double? Stamina=null,double? BloodMl=null,string? EquippedHandsTemplate=null,double? CarriedWeightKg=null,int? Level=null,bool? StashTaken=null);
public sealed record S1Snapshot(string ServerId,Guid AccountId,Guid CharacterId,long Revision,DateTimeOffset CapturedAt,S1SnapshotView View);
public sealed record S1Snapshots(S1Snapshot[] Snapshots);
public sealed class S1PlatformClient : IDisposable
{
    public static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower };
    private readonly HttpClient http;
    public Uri BaseUri { get; }
    public S1Access? Access { get; private set; }
    public S1PlatformClient(string address)
    {
        BaseUri = new Uri(address.TrimEnd('/')+"/");
        if(BaseUri.Scheme!="https" && !(BaseUri.Scheme=="http" && BaseUri.IsLoopback)) throw new InvalidOperationException("Общий сервер требует HTTPS");
        http=new HttpClient(new SocketsHttpHandler { AllowAutoRedirect=false }) { BaseAddress=BaseUri, Timeout=TimeSpan.FromSeconds(10),MaxResponseContentBufferSize=65536 };
    }
    public async Task Register(string login,string email,string password) => await Send<JsonElement>(HttpMethod.Post,"accounts",new {login,email,password},false);
    public async Task Login(string login,string password) => Access=await Send<S1Access>(HttpMethod.Post,"login",new {login,password},false);
    public Task<S1Lease?> Current() => Send<S1Lease?>(HttpMethod.Get,"sessions/current");
    public Task<S1Snapshots> Snapshots() => Send<S1Snapshots>(HttpMethod.Get,"snapshots");
    public Task<S1Catalog> Catalog() => Send<S1Catalog>(HttpMethod.Get,"catalog");
    public Task<S1Lease> Issue(string serverId) => Send<S1Lease>(HttpMethod.Post,"sessions/issue",new {server_id=serverId});
    public Task<S1Lease> Revoke(S1Lease lease) => Send<S1Lease>(HttpMethod.Post,"sessions/revoke",new {session_id=lease.SessionId,generation=lease.Generation});
    public async Task Logout() { if(Access is not null) { await Send<JsonElement>(HttpMethod.Post,"logout"); Access=null; } }
    private async Task<T> Send<T>(HttpMethod method,string path,object? payload=null,bool authenticated=true)
    {
        using var request=new HttpRequestMessage(method,"s1/v1/"+path);
        if(authenticated) request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",Access?.AccessToken ?? throw new InvalidOperationException("Сначала войдите"));
        if(payload is not null) request.Content=JsonContent.Create(payload,options:Json);
        using var response=await http.SendAsync(request);
        try {
            if(!response.IsSuccessStatusCode)
            {
                var fallback=response.StatusCode==System.Net.HttpStatusCode.TooManyRequests?"RATE_LIMITED":"PLATFORM_HTTP_ERROR";
                string code=fallback;
                try {
                    var error=await response.Content.ReadFromJsonAsync<JsonElement>();
                    if(error.ValueKind==JsonValueKind.Object && error.TryGetProperty("error",out var field) && field.ValueKind==JsonValueKind.String && field.GetString() is string value && System.Text.RegularExpressions.Regex.IsMatch(value,"\\A[A-Z][A-Z0-9_]{0,63}\\z"))code=value;
                } catch(JsonException) { }
                throw new InvalidOperationException(code);
            }
            if(response.StatusCode==System.Net.HttpStatusCode.NoContent) return default!;
            return await response.Content.ReadFromJsonAsync<T>(Json) ?? throw new InvalidOperationException("PLATFORM_RESPONSE_INVALID");
        } catch(JsonException) {throw new InvalidOperationException("PLATFORM_RESPONSE_INVALID");}
    }

    public void Dispose()=>http.Dispose();
}
