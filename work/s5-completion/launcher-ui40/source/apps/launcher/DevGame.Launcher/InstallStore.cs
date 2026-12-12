using System.Security.Cryptography;
using System.Text;

namespace DevGame.Launcher;

internal sealed record InstallState(string ReleaseId,string PayloadSha256,long Sequence,string Version,string ArtifactSha256,string ManifestSha256);
internal sealed record InstallIdentity(string ReleaseId,string PayloadSha256,long Sequence,string KeyId);
internal sealed class InstallStore
{
    private readonly string root;
    private readonly Func<ReleaseContext> trustSource;
    private readonly long diskBudget;
    private long trustFloor;
    internal InstallStore(string root,Func<ReleaseContext> trustedCurrent,long diskBudget=8L*1024*1024*1024)
    {
        this.root=Path.GetFullPath(root);trustSource=trustedCurrent;this.diskBudget=diskBudget;
        InstallDisk.CreatePrivate(this.root);
        foreach(var name in new[]{"versions","partials","staging","identities","leases"})InstallDisk.CreatePrivate(Path.Combine(this.root,name));
    }
    private ReleaseContext Current(ReleaseContext selected)
    {
        var current=trustSource();
        InstallCheck.Require(current.Environment==selected.Environment&&current.ServerId==selected.ServerId&&current.ReleaseId==selected.ReleaseId&&current.PayloadSha256==selected.PayloadSha256&&current.Compatibility==selected.Compatibility&&current.Target==selected.Target&&current.Origin==selected.Origin,"INSTALL_SELECTION_CHANGED");
        InstallCheck.Require(current.TrustRevision>=selected.TrustRevision&&current.TrustRevision>=Interlocked.Read(ref trustFloor),"TRUST_REVISION_ROLLBACK");
        Interlocked.Exchange(ref trustFloor,current.TrustRevision);_=current.Now;return current;
    }
    private string StatePath=>Path.Combine(root,"state.json");
    private string WitnessPath=>Path.Combine(root,"committed.json");
    private string InitializedPath=>Path.Combine(root,"initialized");
    private string PendingPath=>Path.Combine(root,"pending.json");
    private string ReadyPath=>Path.Combine(root,"ready.json");
    private string VersionPath(string id)
    {InstallCheck.Require(System.Text.RegularExpressions.Regex.IsMatch(id,"\\Av-[0-9a-f]{64}-[0-9a-f]{32}\\z"),"VERSION_ID_INVALID");return InstallDisk.Below(root,"versions/"+id);}
    private InstallState ReadState(string path)
    {
        var state=InstallDisk.Read<InstallState>(path);
        InstallCheck.Require(InstallCheck.Id(state.ReleaseId)&&InstallCheck.Hex(state.PayloadSha256)&&InstallCheck.Hex(state.ArtifactSha256)&&InstallCheck.Hex(state.ManifestSha256)&&state.Sequence is >=0 and <=9007199254740991,"INSTALL_DESCRIPTOR_INVALID");
        _=VersionPath(state.Version);return state;
    }
    private InstallState? State()
    {
        var state=File.Exists(StatePath)?ReadState(StatePath):null;
        var witness=File.Exists(WitnessPath)?ReadState(WitnessPath):null;
        if(!File.Exists(PendingPath))
        {
            InstallCheck.Require(state==witness,"INSTALL_STATE_INCONSISTENT");
            InstallCheck.Require(state is not null||!File.Exists(InitializedPath),"INSTALL_STATE_MISSING");
            return state;
        }
        if(state is null)return witness;
        if(witness is null)return state;
        if(state.Sequence==witness.Sequence&&state!=witness)
        {
            var pending=ReadState(PendingPath);
            // Repair меняет version directory, но не sequence/immutable payload. Journal связывает
            // новую state с прежним witness; после crash этот переход тоже должен завершиться.
            InstallCheck.Require((state==pending||witness==pending)&&state.ReleaseId==witness.ReleaseId&&state.PayloadSha256==witness.PayloadSha256&&state.ArtifactSha256==witness.ArtifactSha256,"INSTALL_STATE_INCONSISTENT");
        }
        return state.Sequence>=witness.Sequence?state:witness;
    }
    private static void Floor(InstallState? state,VerifiedRelease release)
    {
        if(state is null)return;
        InstallCheck.Require(release.Sequence>=state.Sequence,"SEQUENCE_ROLLBACK");
        if(release.Sequence==state.Sequence)InstallCheck.Require(state.ReleaseId==release.Id&&state.PayloadSha256==release.PayloadSha256,"SEQUENCE_CONFLICT");
    }
    private async Task<VerifiedRelease> VerifyVersionAsync(InstallState state,ReleaseContext selected,CancellationToken token)
    {
        var folder=VersionPath(state.Version);InstallCheck.Require(File.Exists(Path.Combine(folder,"manifest.json")),"INSTALL_MISSING");var envelope=InstallDisk.ReadBounded(Path.Combine(folder,"manifest.json"));
        InstallCheck.Require(InstallCheck.Hash(envelope)==state.ManifestSha256,"INSTALLED_MANIFEST_CHANGED");
        var release=ReleaseVerifier.Verify(envelope,Current(selected));
        InstallCheck.Require(state.ReleaseId==release.Id&&state.PayloadSha256==release.PayloadSha256&&state.Sequence==release.Sequence&&state.ArtifactSha256==release.Variant.Artifact.Sha256,"INSTALL_DESCRIPTOR_MISMATCH");
        await InstallArchive.VerifyTreeAsync(Path.Combine(folder,"tree"),release.Variant,token);
        _=ReleaseVerifier.Verify(release.EnvelopeCopy(),Current(selected));return release;
    }
    private static bool Repairable(InstallException e)=>e.Code is "INSTALLED_DIGEST" or "INSTALLED_MODE" or "INSTALLED_INVENTORY" or "INSTALL_MISSING" or "INSTALLED_MANIFEST_CHANGED" or "LOCAL_METADATA_LIMIT";
    private async Task RecoverAsync(ReleaseContext selected,CancellationToken token)
    {
        if(!File.Exists(PendingPath))return;
        var pending=ReadState(PendingPath);
        InstallCheck.Require(pending.ReleaseId==selected.ReleaseId&&pending.PayloadSha256==selected.PayloadSha256,"RECOVERY_CONTEXT_REQUIRED");
        var release=await VerifyVersionAsync(pending,selected,token);Floor(State(),release);_=Current(selected).Now;
        using var exclusive=ActivationLease(State(),pending);
        InstallDisk.Write(StatePath,pending);InstallDisk.Write(WitnessPath,pending);InstallDisk.AtomicWrite(InitializedPath,new byte[]{1});File.Delete(PendingPath);InstallDisk.FlushDirectory(root);
    }
    private FileStream? ActivationLease(InstallState? current,InstallState next)
    {
        if(current is null||current.Version==next.Version)return null;
        _=VersionPath(current.Version);var path=InstallDisk.Below(root,"leases/"+current.Version+".lock");
        try
        {
            var file=new FileStream(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
            try{InstallDisk.SingleLink(file);return file;}catch{file.Dispose();throw;}
        }
        catch(IOException e){throw new InstallException("INSTALL_VERSION_IN_USE","Завершите работающий клиент. Проверенная версия сохранена для активации после его выхода",e);}
    }
    private void Activate(InstallState next,VerifiedRelease release,ReleaseContext selected,CancellationToken token,Action<string>? checkpoint)
    {
        Floor(State(),release);
        // Root lock удерживается от проверки lease до durable switch. Новый handle не вклинится.
        using var exclusive=ActivationLease(State(),next);
        _=ReleaseVerifier.Verify(release.EnvelopeCopy(),Current(selected));token.ThrowIfCancellationRequested();
        InstallDisk.Write(PendingPath,next);checkpoint?.Invoke("journal_flushed");
        _=ReleaseVerifier.Verify(release.EnvelopeCopy(),Current(selected));token.ThrowIfCancellationRequested();
        InstallDisk.Write(StatePath,next);checkpoint?.Invoke("state_flushed");
        InstallDisk.Write(WitnessPath,next);checkpoint?.Invoke("witness_flushed");
        InstallDisk.AtomicWrite(InitializedPath,new byte[]{1});
        File.Delete(PendingPath);InstallDisk.FlushDirectory(root);checkpoint?.Invoke("activation_complete");
    }
    // Called only under RootLock. Identities survive GC and continue enforcing immutable IDs.
    internal void CollectObsolete(CancellationToken token)
    {
        var current=State();if(current is null)return;
        var protectedVersions=new HashSet<string>(StringComparer.Ordinal);
        var protectedArtifacts=new HashSet<string>(StringComparer.Ordinal);
        foreach(var path in new[]{StatePath,WitnessPath,PendingPath,ReadyPath})
            if(File.Exists(path)){var state=ReadState(path);protectedVersions.Add(state.Version);protectedArtifacts.Add(state.ArtifactSha256);}
        var known=new List<(string Version,long Sequence,HashSet<string> Artifacts)>();
        var scanned=0;
        foreach(var folder in Directory.EnumerateDirectories(Path.Combine(root,"versions")))
        {
            token.ThrowIfCancellationRequested();InstallCheck.Require(++scanned<=4096,"INSTALL_RETENTION_LIMIT");var name=Path.GetFileName(folder);
            if(!System.Text.RegularExpressions.Regex.IsMatch(name,"\\Av-[0-9a-f]{64}-[0-9a-f]{32}\\z"))continue;
            _=VersionPath(name);var manifest=Path.Combine(folder,"manifest.json");if(!File.Exists(manifest))continue;
            // This is attribution, not launch authorization. The full payload digest must match
            // an identity written only after a verified installation; unknown debris is preserved.
            try
            {
                using var envelope=ReleaseVerifier.Parse(InstallDisk.ReadBounded(manifest));
                var encoded=ReleaseVerifier.Text(envelope.RootElement,"payload");
                var raw=Convert.FromBase64String(encoded.Replace('-','+').Replace('_','/')+new string('=',(4-encoded.Length%4)%4));
                var hash=InstallCheck.Hash(raw);if(name.Substring(2,64)!=hash)continue;
                using var payload=ReleaseVerifier.Parse(raw);var value=payload.RootElement;
                var id=ReleaseVerifier.Text(value,"release_id");if(!InstallCheck.Id(id))continue;
                var identityPath=Path.Combine(root,"identities",InstallCheck.Hash(Encoding.UTF8.GetBytes(id))+".json");
                if(!File.Exists(identityPath))continue;
                var identity=InstallDisk.Read<InstallIdentity>(identityPath);
                var sequence=value.GetProperty("sequence").GetInt64();
                if(identity.ReleaseId!=id||identity.PayloadSha256!=hash||identity.Sequence!=sequence||identity.KeyId!=ReleaseVerifier.Text(envelope.RootElement,"key_id"))continue;
                var artifacts=value.GetProperty("variants").EnumerateArray().Select(v=>ReleaseVerifier.Text(v.GetProperty("artifact"),"sha256")).ToHashSet(StringComparer.Ordinal);
                if(artifacts.Any(a=>!InstallCheck.Hex(a)))continue;
                known.Add((name,sequence,artifacts));
            }
            catch(Exception e) when(e is FormatException or KeyNotFoundException or InvalidOperationException or System.Text.Json.JsonException){continue;}
        }
        // Keep the newest attributable predecessor, including same-sequence repair copies.
        var previous=known.Where(v=>!protectedVersions.Contains(v.Version)&&v.Sequence<=current.Sequence)
            .OrderByDescending(v=>v.Sequence).ThenBy(v=>v.Version,StringComparer.Ordinal).FirstOrDefault();
        if(previous.Version is not null)protectedVersions.Add(previous.Version);
        foreach(var version in known.Where(v=>protectedVersions.Contains(v.Version)))protectedArtifacts.UnionWith(version.Artifacts);
        var removedArtifacts=new HashSet<string>(StringComparer.Ordinal);
        foreach(var version in known.Where(v=>!protectedVersions.Contains(v.Version)&&v.Sequence<=current.Sequence))
        {
            token.ThrowIfCancellationRequested();
            var leasePath=InstallDisk.Below(root,"leases/"+version.Version+".lock");FileStream lease;
            try{lease=new FileStream(leasePath,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);}
            catch(IOException){protectedArtifacts.UnionWith(version.Artifacts);continue;}
            using(lease)
            {
                InstallDisk.SingleLink(lease);var folder=VersionPath(version.Version);
                var files=new List<string>();var directories=new List<string>();var pending=new Stack<string>();pending.Push(folder);
                while(pending.Count>0)
                {
                    token.ThrowIfCancellationRequested();var directory=pending.Pop();InstallDisk.Guard(directory);directories.Add(directory);
                    foreach(var entry in Directory.EnumerateFileSystemEntries(directory))
                    {
                        InstallCheck.Require(files.Count+directories.Count+pending.Count<200000,"INSTALL_RETENTION_LIMIT");
                        InstallDisk.Guard(entry);
                        if(Directory.Exists(entry))pending.Push(entry);
                        else{using var file=new FileStream(entry,FileMode.Open,FileAccess.Read,FileShare.Read);InstallDisk.SingleLink(file);files.Add(entry);}
                    }
                }
                // Never use recursive delete: every entry has passed the no-link preflight.
                foreach(var file in files){token.ThrowIfCancellationRequested();InstallDisk.Guard(file);File.Delete(file);}
                for(var i=directories.Count-1;i>=0;i--){InstallDisk.Guard(directories[i]);Directory.Delete(directories[i]);}
                InstallDisk.FlushDirectory(Path.Combine(root,"versions"));removedArtifacts.UnionWith(version.Artifacts);
            }
        }
        // Only archives attributable to obsolete known versions; preserve unknown/resumable data.
        foreach(var artifact in removedArtifacts.Where(a=>!protectedArtifacts.Contains(a)))
            foreach(var suffix in new[]{".part",".part.json"})
            {
                token.ThrowIfCancellationRequested();var path=InstallDisk.Below(root,"partials/"+artifact+suffix);
                if(!File.Exists(path))continue;
                using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.None))InstallDisk.SingleLink(file);
                File.Delete(path);
            }
        InstallDisk.FlushDirectory(Path.Combine(root,"partials"));
    }
    private void Budget(VerifiedRelease release)
    {
        long used=0;var dirs=new Stack<string>();dirs.Push(root);
        while(dirs.Count>0)
        {
            var d=dirs.Pop();InstallDisk.Guard(d);
            foreach(var p in Directory.EnumerateFileSystemEntries(d))
            {InstallDisk.Guard(p);if(Directory.Exists(p))dirs.Push(p);else used=checked(used+new FileInfo(p).Length);}
        }
        var required=checked(release.Variant.Artifact.Size+release.Variant.Files.Sum(f=>f.Size)+16L*1024*1024);
        InstallCheck.Require(used<=diskBudget&&required<=diskBudget-used,"INSTALL_BUDGET");
        InstallCheck.Require(new DriveInfo(root).AvailableFreeSpace>=required,"INSTALL_SPACE");
    }
    internal async Task<VerifiedInstallHandle> InstallAsync(ReleaseContext selected,CancellationToken cancellation=default,Action<string>? checkpoint=null)
    {
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancellation);deadline.CancelAfter(TimeSpan.FromSeconds(300));var token=deadline.Token;
        using var gate=InstallDisk.RootLock(root);
        try
        {
            await RecoverAsync(selected,token);_=Current(selected).Now;
            using var transport=new ReleaseTransport(Current(selected));var envelope=await transport.ManifestAsync(Current(selected),token);
            var release=ReleaseVerifier.Verify(envelope,Current(selected));Floor(State(),release);
            var identityPath=Path.Combine(root,"identities",InstallCheck.Hash(Encoding.UTF8.GetBytes(release.Id))+".json");
            if(File.Exists(identityPath))
            {
                var previous=InstallDisk.Read<InstallIdentity>(identityPath);
                InstallCheck.Require(previous==new InstallIdentity(release.Id,release.PayloadSha256,release.Sequence,release.KeyId),"IMMUTABLE_RELEASE_CONFLICT");
            }
            var current=State();
            if(current?.PayloadSha256==release.PayloadSha256&&current.ReleaseId==release.Id)
            {
                try{await VerifyVersionAsync(current,selected,token);return OpenHandle(current,release,selected);}
                catch(InstallException e) when(Repairable(e)) { }
                // Только доказанное повреждение дерева ведёт к repair в новом immutable version.
            }
            if(File.Exists(ReadyPath))
            {
                var ready=ReadState(ReadyPath);
                if(ready.Version!=current?.Version&&ready.ReleaseId==release.Id&&ready.PayloadSha256==release.PayloadSha256&&ready.ArtifactSha256==release.Variant.Artifact.Sha256)
                {
                    bool valid=true;
                    try{await VerifyVersionAsync(ready,selected,token);}
                    catch(InstallException e) when(Repairable(e)){valid=false;}
                    if(valid)
                    {
                        Activate(ready,release,selected,token,checkpoint);token.ThrowIfCancellationRequested();
                        return OpenHandle(ready,release,selected);
                    }
                }
            }
            CollectObsolete(token);
            Budget(release);
            var archive=await transport.DownloadAsync(release,Path.Combine(root,"partials"),()=>Current(selected),token);
            _=ReleaseVerifier.Verify(release.EnvelopeCopy(),Current(selected));checkpoint?.Invoke("download_verified");
            var version="v-"+release.PayloadSha256+"-"+Guid.NewGuid().ToString("N");var staging=Path.Combine(root,"staging",Guid.NewGuid().ToString("N"));InstallDisk.CreatePrivate(staging);
            await InstallArchive.ExtractAsync(archive,Path.Combine(staging,"tree"),release.Variant,token);_=Current(selected).Now;
            await InstallArchive.VerifyTreeAsync(Path.Combine(staging,"tree"),release.Variant,token);_=Current(selected).Now;
            InstallDisk.AtomicWrite(Path.Combine(staging,"manifest.json"),release.EnvelopeCopy());InstallDisk.FlushDirectory(staging);checkpoint?.Invoke("staging_verified");
            InstallDisk.Move(staging,VersionPath(version),true);checkpoint?.Invoke("version_renamed");
            _=ReleaseVerifier.Verify(release.EnvelopeCopy(),Current(selected));token.ThrowIfCancellationRequested();
            InstallDisk.Write(identityPath,new InstallIdentity(release.Id,release.PayloadSha256,release.Sequence,release.KeyId));
            var next=new InstallState(release.Id,release.PayloadSha256,release.Sequence,version,release.Variant.Artifact.Sha256,InstallCheck.Hash(release.EnvelopeCopy()));
            InstallDisk.Write(ReadyPath,next);checkpoint?.Invoke("ready_flushed");
            Activate(next,release,selected,token,checkpoint);
            token.ThrowIfCancellationRequested();
            return OpenHandle(next,release,selected);
        }
        catch(OperationCanceledException){throw;}
        catch(InstallException){throw;}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or HttpRequestException)
        {throw new InstallException("INSTALL_IO_FAILED","Установка не завершена; прежний выпуск и частичные данные сохранены",e);}
    }
    private VerifiedInstallHandle OpenHandle(InstallState state,VerifiedRelease release,ReleaseContext selected)
    {
        _=ReleaseVerifier.Verify(release.EnvelopeCopy(),Current(selected));var path=Path.Combine(root,"leases",state.Version+".lock");InstallDisk.Guard(path);
        if(!File.Exists(path)){using var create=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);create.Flush(true);InstallDisk.FlushDirectory(Path.GetDirectoryName(path)!);}
        var lease=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        try{InstallDisk.SingleLink(lease);}catch{lease.Dispose();throw;}
        return new(this,state,release,selected,Path.Combine(VersionPath(state.Version),"tree"),lease);
    }
    internal async Task RevalidateAsync(InstallState state,ReleaseContext selected,CancellationToken token)
    {
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(TimeSpan.FromSeconds(300));
        using var gate=InstallDisk.RootLock(root);await RecoverAsync(selected,deadline.Token);
        var release=await VerifyVersionAsync(state,selected,deadline.Token);var current=State();
        InstallCheck.Require(current is not null,"INSTALL_STATE_MISSING");Floor(current,release);_=Current(selected).Now;
    }
}
internal sealed class VerifiedInstallHandle : IDisposable
{
    private readonly InstallStore owner;private readonly InstallState state;private readonly ReleaseContext selected;private FileStream? lease;private int invalid;
    internal string ReleaseId {get;} internal string RuntimePayloadSha256 {get;} internal ReleaseCompatibility Compatibility {get;}
    internal ReleaseTarget Target {get;}
    internal string Environment=>selected.Environment;
    internal string? ServerId=>selected.ServerId;
    private readonly string entrypoint;private readonly string tree;
    internal string Entrypoint {get{RequireValid();return entrypoint;}}
    internal string Tree {get{RequireValid();return tree;}}
    private void RequireValid()=>InstallCheck.Require(Volatile.Read(ref lease)is not null&&Volatile.Read(ref invalid)==0,"INSTALL_HANDLE_DISPOSED");
    internal VerifiedInstallHandle(InstallStore owner,InstallState state,VerifiedRelease release,ReleaseContext selected,string tree,FileStream lease)
    {this.owner=owner;this.state=state;this.selected=selected;this.lease=lease;ReleaseId=release.Id;RuntimePayloadSha256=release.PayloadSha256;Compatibility=selected.Compatibility;Target=selected.Target;this.tree=tree;entrypoint=InstallDisk.Below(tree,release.Variant.Entrypoint);}
    internal async Task RevalidateAsync(CancellationToken token=default)
    {
        RequireValid();
        try{await owner.RevalidateAsync(state,selected,token);RequireValid();}
        catch(InstallException e) when(e.Code=="INSTALL_BUSY"){throw;}
        catch{Interlocked.Exchange(ref invalid,1);throw;}
    }
    // Pin перед spawn удерживает тот же kernel handle, даже если capability отменена.
    // Владельцем pin после успешного spawn становится waiter собственного child.
    internal InstallUseLeasePin PinUseLease()
    {
        RequireValid();
        var file=Volatile.Read(ref lease)??throw new InstallException("INSTALL_HANDLE_DISPOSED","Закрыт установленный клиент");
        var pin=new InstallUseLeasePin(file.SafeFileHandle);
        try{RequireValid();return pin;}catch{pin.Dispose();throw;}
    }
    // Закрытие capability не доказывает exit дочернего клиента: use lease живёт до явного Dispose.
    public void Dispose(){Interlocked.Exchange(ref invalid,1);Interlocked.Exchange(ref lease,null)?.Dispose();}
}
