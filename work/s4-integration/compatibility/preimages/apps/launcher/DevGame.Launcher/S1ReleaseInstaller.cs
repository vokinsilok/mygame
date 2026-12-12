using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace DevGame.Launcher;

internal sealed record S1ReleaseDescriptor(string ReleaseId,string PayloadSha256,long Sequence,ReleaseCompatibility Compatibility);
internal sealed record S1DevelopmentTrust(string Channel,Dictionary<string,string> Keys,string[] Revoked,long TrustUntil,long MinimumSequence);
internal sealed class S1ReleaseInstaller(Uri origin)
{
    internal async Task<VerifiedInstallHandle> Install(CancellationToken cancellation,Action<string> progress)
    {
        // Доверие закреплено локально; полученный по HTTP descriptor не добавляет signing keys.
        var trustPath=Environment.GetEnvironmentVariable("DEVGAME_RELEASE_TRUST") ?? throw new InvalidOperationException("Для dev-релиза требуется локальный DEVGAME_RELEASE_TRUST");
        InstallDisk.Guard(trustPath);
        var trust=JsonSerializer.Deserialize<S1DevelopmentTrust>(InstallDisk.ReadBounded(trustPath),S1PlatformClient.Json) ?? throw new InvalidOperationException("Некорректное доверие dev-релиза");
        InstallCheck.Require(trust.Channel=="TEST_ONLY" && trust.Keys.Count>0,"DEV_TRUST_REQUIRED");
        using var http=new HttpClient(new SocketsHttpHandler {AllowAutoRedirect=false,UseProxy=false}) {BaseAddress=origin,Timeout=TimeSpan.FromSeconds(10),MaxResponseContentBufferSize=65536};
        var descriptor=await http.GetFromJsonAsync<S1ReleaseDescriptor>("s1/v1/releases/current",S1PlatformClient.Json,cancellation) ?? throw new InvalidOperationException("Релиз недоступен");
        InstallCheck.Require(descriptor.Compatibility.Protocol=="s1-v1" && descriptor.Compatibility.ProfileId=="s3" && descriptor.Compatibility.ProfileRevision=="s3.0.0-dev" && descriptor.Compatibility.ProfileSha256=="fbee582889c3872ac082a4d5416a62d04199d45f51f969b5d4903f1f18128d11","PROFILE_INCOMPATIBLE");
        var os=OperatingSystem.IsMacOS()?"macos":OperatingSystem.IsWindows()?"windows":"linux";
        var arch=RuntimeInformation.ProcessArchitecture switch {Architecture.Arm64=>"arm64",Architecture.X64=>"x86_64",_=>throw new InvalidOperationException("Архитектура клиента не поддерживается")};
        var context=new ReleaseContext(descriptor.ReleaseId,descriptor.PayloadSha256,descriptor.Compatibility,new ReleaseTarget(os,arch),trust.Keys,trust.Revoked,trust.TrustUntil,DateTimeOffset.UtcNow.ToUnixTimeSeconds(),Math.Max(trust.MinimumSequence,descriptor.Sequence),origin,environment:"test",allowDevelopmentLoopback:true);
        var data=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var isolatedRoot=Environment.GetEnvironmentVariable("DEVGAME_LAUNCHER_DATA_ROOT");
        if(!string.IsNullOrWhiteSpace(isolatedRoot)&&!Path.IsPathFullyQualified(isolatedRoot))throw new InvalidOperationException("LAUNCHER_DATA_ROOT_ABSOLUTE_REQUIRED");
        var root=string.IsNullOrWhiteSpace(isolatedRoot)?Path.Combine(data,"DevGame","S1"):Path.GetFullPath(isolatedRoot);
        // Создаём только собственные закрытые каталоги, не меняя разрешения чужих родителей.
        if(string.IsNullOrWhiteSpace(isolatedRoot)){InstallDisk.Guard(Path.Combine(data,"DevGame"));Directory.CreateDirectory(Path.Combine(data,"DevGame"));}
        InstallDisk.Guard(root);InstallDisk.CreatePrivate(root);
        var store=new InstallStore(Path.Combine(root,"installed-client"),()=>context,diskBudget:32L*1024*1024*1024);
        progress("Проверка подписи и файлов, установка / восстановление…");
        return await store.InstallAsync(context,cancellation,stage=>progress(stage switch {"download_verified"=>"Загрузка проверена","staging_verified"=>"Файлы проверены; активация…","activation_complete"=>"Подписанный клиент установлен",_=>"Установка проверенного клиента…"}));
    }
}
