using System.Security.Cryptography;
using System.Text.Json;
namespace DevGame.Launcher;

internal sealed record LifeAccountScope(Guid AccountId, string Environment, string ServerId, Guid CharacterId, string BaseUrl);
internal sealed record LifePending(int Version, LifeAccountScope Binding, Guid OperationId, byte[] Bytes, string Sha256);
internal sealed class LifePendingStore
{
    internal const int MaxStoreEntries = 256;
    internal const long MaxStoreBytes = 4 * 1024 * 1024;
    internal const int MaxRecordBytes = 32768;
    internal const int TerminalRetention = 64;
    internal const int MaxScanEntries = 2048;
    internal const long MaxScanReadBytes = 8 * 1024 * 1024;
    private readonly string root;
    internal LifePendingStore(string root) { this.root = Path.GetFullPath(root); }
    private IDisposable Lock()
    {
        try { InstallDisk.CreatePrivate(root); return InstallDisk.RootLock(root); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InstallException) { throw new CharacterException("LIFE_STORE_UNAVAILABLE"); }
    }
    private string PathFor(LifeAccountScope binding) => Path.Combine(root, Convert.ToHexStringLower(SHA256.HashData(GameplayClient.Serialize(new { binding.AccountId, binding.Environment, binding.ServerId, binding.CharacterId }))) + ".pending.json");
    internal LifePending? Read(LifeAccountScope binding)
    {
        using var held = Lock(); return ReadLocked(binding);
    }
    private LifePending? ReadLocked(LifeAccountScope binding)
    {
        var path = PathFor(binding);
        try
        {
            InstallDisk.Guard(path);
            if (!File.Exists(path)) return null;
            var bytes = InstallDisk.ReadBounded(path, 32768);
            using var document = ReleaseVerifier.Parse(bytes);
            var value = document.RootElement.Deserialize<LifePending>(GameplayClient.Json) ?? throw new JsonException();
            Validate(value, binding); return value;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InstallException or ArgumentException or NullReferenceException) { throw new CharacterException("LIFE_PENDING_CORRUPT"); }
    }
    internal LifePending Save(LifeAccountScope binding, LifeRespawnRequest request)
    {
        using var held = Lock();
        if (ReadLocked(binding) is not null) throw new CharacterException("LIFE_OPERATION_PENDING");
        var bytes = GameplayClient.Serialize(request);
        var value = new LifePending(1, binding, request.OperationId, bytes, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        Validate(value, binding);
        try
        {
            var record = GameplayClient.Serialize(value);
            if (record.Length > MaxRecordBytes) throw new CharacterException("LIFE_STORE_FULL");
            ReserveForSave(record.Length);
            InstallDisk.AtomicWrite(PathFor(binding), record);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InstallException) { throw new CharacterException("LIFE_STORE_UNAVAILABLE"); }
        return value;
    }
    internal void Complete(LifePending value)
    {
        try { CompleteStored(value); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InstallException or JsonException)
        { throw new CharacterException("LIFE_STORE_UNAVAILABLE"); }
    }
    private void CompleteStored(LifePending value)
    {
        // Сначала подтверждение + актуальный status; архив сохраняет ID и исходные bytes для разбора.
        using var held = Lock();
        var current = ReadLocked(value.Binding);
        if (current is null || current.OperationId != value.OperationId)
        {
            var archived = Path.Combine(root, value.OperationId.ToString("D") + ".resolved.json");
            if (File.Exists(archived))
            {
                using var doc = ReleaseVerifier.Parse(InstallDisk.ReadBounded(archived, 32768));
                var resolved = doc.RootElement.Deserialize<LifePending>(GameplayClient.Json);
                if (resolved is not null)
                {
                    Validate(resolved, value.Binding);
                    if (resolved.OperationId == value.OperationId && resolved.Sha256 == value.Sha256) return;
                }
            }
            throw new CharacterException("LIFE_PENDING_CHANGED");
        }
        if (current.Sha256 != value.Sha256) throw new CharacterException("LIFE_PENDING_CHANGED");
        try
        {
            var destination = Path.Combine(root, value.OperationId.ToString("D") + ".resolved.json");
            InstallDisk.Guard(destination);
            if (File.Exists(destination) || Directory.Exists(destination)) throw new CharacterException("LIFE_PENDING_CHANGED");
            // Rename не добавляет payload/entry: завершение возможно даже при полном store.
            InstallDisk.Move(PathFor(value.Binding), destination);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InstallException) { throw new CharacterException("LIFE_STORE_UNAVAILABLE"); }
    }
    private void ReserveForSave(int recordBytes)
    {
        var entries = Directory.EnumerateFileSystemEntries(root).Take(MaxScanEntries + 1).ToArray();
        if (entries.Length > MaxScanEntries) throw new CharacterException("LIFE_STORE_FULL");
        long totalBytes = 0, readBytes = 0;
        var archives = new List<(string Path, long Length, DateTime Written, string Digest)>();
        foreach (var path in entries)
        {
            // Не следуем ссылкам и не сканируем чужие подкаталоги ради вычисления размера.
            var attributes = File.GetAttributes(path);
            if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
                throw new CharacterException("LIFE_STORE_FULL");
            var info = new FileInfo(path);
            try { totalBytes = checked(totalBytes + info.Length); }
            catch (OverflowException) { throw new CharacterException("LIFE_STORE_FULL"); }
            if (!path.EndsWith(".resolved.json", StringComparison.Ordinal) || info.Length > MaxRecordBytes) continue;
            var stem = Path.GetFileName(path)[..^".resolved.json".Length];
            if (!Guid.TryParseExact(stem, "D", out var operation) || operation.ToString("D") != stem) continue;
            var bytes = BudgetRead(path, info.Length, ref readBytes);
            try
            {
                using var document = ReleaseVerifier.Parse(bytes);
                var value = document.RootElement.Deserialize<LifePending>(GameplayClient.Json) ?? throw new JsonException();
                Validate(value, value.Binding);
                var binding = value.Binding;
                new ServerProfile(binding.ServerId, "", binding.Environment, 1, binding.BaseUrl, null, false).Validate();
                if (value.OperationId != operation) continue;
                archives.Add((path, info.Length, info.LastWriteTimeUtc, Convert.ToHexStringLower(SHA256.HashData(bytes))));
            }
            catch (Exception error) when (error is JsonException or InstallException or CharacterException or ArgumentException or NullReferenceException)
            { /* Невалидное/неизвестное содержимое сохраняется и продолжает занимать бюджет. */ }
        }
        int count = entries.Length, retained = archives.Count;
        foreach (var archive in archives.OrderBy(a => a.Written).ThenBy(a => a.Path, StringComparer.Ordinal))
        {
            if (retained < TerminalRetention && Fits()) break;
            // Повторная проверка исключает удаление подменённого/повреждённого файла.
            var bytes = BudgetRead(archive.Path, archive.Length, ref readBytes);
            if (Convert.ToHexStringLower(SHA256.HashData(bytes)) != archive.Digest)
                throw new CharacterException("LIFE_STORE_FULL");
            File.Delete(archive.Path);
            InstallDisk.FlushDirectory(root);
            count--; retained--; totalBytes -= archive.Length;
        }
        if (!Fits()) throw new CharacterException("LIFE_STORE_FULL");
        bool Fits() => count + 2 <= MaxStoreEntries && totalBytes <= MaxStoreBytes - recordBytes - MaxRecordBytes;
    }
    private static byte[] BudgetRead(string path, long length, ref long readBytes)
    {
        if (length < 0 || length > MaxRecordBytes || readBytes > MaxScanReadBytes - length)
            throw new CharacterException("LIFE_STORE_FULL");
        readBytes += length;
        return InstallDisk.ReadBounded(path, (int)length);
    }
    private static void Validate(LifePending value, LifeAccountScope binding)
    {
        if (value.Version != 1 || value.Binding != binding || binding.AccountId == Guid.Empty || binding.CharacterId == Guid.Empty || value.OperationId == Guid.Empty || value.Bytes.Length > 16384 || value.Sha256 != Convert.ToHexStringLower(SHA256.HashData(value.Bytes))) throw new JsonException();
        using var document = ReleaseVerifier.Parse(value.Bytes);
        var request = document.RootElement.Deserialize<LifeRespawnRequest>(GameplayClient.Json) ?? throw new JsonException();
        if (request.Type != "character_life_respawn" || request.SchemaVersion != 1 || request.Scope != new LifeScope(binding.Environment, binding.ServerId) || request.OperationId != value.OperationId || !LifeWire.Reference(request.Life) || !LifeWire.Counter(request.ExpectedLifeRevision, true) || request.DeathId == Guid.Empty) throw new JsonException();
    }
}
