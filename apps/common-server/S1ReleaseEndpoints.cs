using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Net.Http.Headers;
using DevGame.Compatibility;

static class S1ReleaseEndpoints
{
    public static void Map(WebApplication app)
    {
        var configured=Environment.GetEnvironmentVariable("DEVGAME_RELEASE_ROOT");
        // Доставка принадлежит common-server и не зависит от процесса/сохранений Unity.
        app.MapGet("/s1/v1/releases/current",async () => {
            if(configured is null)return Results.Json(new {error="RELEASE_UNAVAILABLE"},statusCode:503);
            var selection=Guard(configured,"selected.json");
            if(!File.Exists(selection))return Results.Json(new {error="RELEASE_UNAVAILABLE"},statusCode:503);
            var info=new FileInfo(selection);
            if(info.Length>65536) return Results.Json(new {error="RELEASE_INVALID"},statusCode:503);
            var json=await File.ReadAllBytesAsync(selection);
            using var document=JsonDocument.Parse(json);
            var selected=document.RootElement;
            var configuredProfile=GameplayProfileCompatibility.Find(Environment.GetEnvironmentVariable("DEVGAME_PROFILE_REVISION") ?? "s3.0.0-dev");
            if(!selected.TryGetProperty("compatibility",out var compatibility) || configuredProfile is null ||
                !Matches(compatibility,"protocol",GameplayProfileCompatibility.Protocol) || !Matches(compatibility,"profile_id",configuredProfile.Id) ||
                !Matches(compatibility,"profile_revision",configuredProfile.Revision) || !Matches(compatibility,"profile_sha256",configuredProfile.Sha256))
                return Results.Json(new {error="PROFILE_INCOMPATIBLE"},statusCode:503);
            return Results.Json(selected.Clone());
        });
        app.MapGet("/releases/{release}/{name}",async (string release,string name) => {
            if(configured is null || !Regex.IsMatch(release,"\\A[A-Za-z0-9][A-Za-z0-9._-]{0,79}\\z") || !(name=="manifest.json" || Regex.IsMatch(name,"\\A(macos|windows|linux)-(arm64|x86_64|universal2)-client\\.tar\\z"))) return Results.NotFound();
            var path=Guard(configured,release+"/"+name);
            if(!File.Exists(path))return Results.NotFound();
            await using var stream=File.OpenRead(path);
            var hash=Convert.ToHexStringLower(await SHA256.HashDataAsync(stream));
            return Results.File(path,name=="manifest.json" ? "application/json" : "application/octet-stream",enableRangeProcessing:true,entityTag:new EntityTagHeaderValue("\""+hash+"\""));
        });
    }
    private static bool Matches(JsonElement e,string name,string expected)=>e.ValueKind==JsonValueKind.Object && e.TryGetProperty(name,out var value) && value.ValueKind==JsonValueKind.String && value.GetString()==expected;
    private static string Guard(string root,string relative)
    {
        var fullRoot=Path.GetFullPath(root);var path=Path.GetFullPath(Path.Combine(fullRoot,relative));
        if(!path.StartsWith(fullRoot+Path.DirectorySeparatorChar,StringComparison.Ordinal))throw new InvalidOperationException("Release path escaped root");
        for(var current=path;current is not null;current=Path.GetDirectoryName(current))
            if(new FileInfo(current).LinkTarget is not null || (File.Exists(current)||Directory.Exists(current)) && (File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0) throw new InvalidOperationException("Release symlink rejected");
        return path;
    }
}
