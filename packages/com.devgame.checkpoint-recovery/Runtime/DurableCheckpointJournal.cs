using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace DevGame.CheckpointRecovery
{
    public sealed class JournalOptions
    {
        public string DirectoryPath { get; }
        public string Environment { get; }
        public string ServerId { get; }
        public int MaximumEntries { get; }
        public long MaximumBytes { get; }
        public int MaximumFiles { get; }
        public int QueueCapacity { get; }
        internal Action<string> DurabilityBoundary { get; set; }
        public JournalOptions(string directoryPath, string environment, string serverId,
            int maximumEntries = 256, long maximumBytes = 67108864, int maximumFiles = 1025, int queueCapacity = 8)
        {
            RecoveryWire.Require(!string.IsNullOrEmpty(directoryPath) && maximumEntries >= 1 && maximumEntries <= 1024 &&
                maximumBytes >= 1024 && maximumBytes <= 268435456 && maximumFiles >= 2 && maximumFiles <= 4097 &&
                queueCapacity >= 1 && queueCapacity <= 64, "RECOVERY_OPTIONS_INVALID");
            RecoveryWire.Require(environment == "test" || environment == "staging" || environment == "production");
            RecoveryWire.Id(new JValue(serverId));
            DirectoryPath = directoryPath; Environment = environment; ServerId = serverId;
            MaximumEntries = maximumEntries; MaximumBytes = maximumBytes; MaximumFiles = maximumFiles; QueueCapacity = queueCapacity;
        }
    }
    public sealed class JournalEntry
    {
        public PendingCheckpoint Pending { get; }
        public bool HasTerminalProof { get; }
        internal JournalEntry(PendingCheckpoint pending, bool terminal) { Pending = pending; HasTerminalProof = terminal; }
    }
    public sealed class JournalSnapshot
    {
        public IReadOnlyList<JournalEntry> Entries { get; }
        public bool CapacityExhausted { get; }
        internal JournalSnapshot(JournalEntry[] entries, bool exhausted) { Entries = Array.AsReadOnly(entries); CapacityExhausted = exhausted; }
        public bool CanAdmit(Guid characterId) => !CapacityExhausted && Entries.All(e => e.Pending.CharacterId != characterId);
    }

    /// <summary>Владеет одним каталогом и одним I/O worker. Первый send допустим только после успешного PersistAsync.</summary>
    public sealed class DurableCheckpointJournal
    {
        private const int MaximumFileBytes = 196608;
        private readonly JournalOptions options;
        private readonly BlockingCollection<Action> queue;
        private readonly object lifecycle = new object();
        private readonly Dictionary<Guid, JournalEntry> entries = new Dictionary<Guid, JournalEntry>();
        private readonly ReconciliationCodec codec = new ReconciliationCodec();
        private readonly TaskCompletionSource<bool> stopped = Completion<bool>();
        private PrivatePosixDirectory storage;
        private volatile bool faulted;
        private volatile bool capacityExhausted;
        private volatile bool closing;
        private long bytes;
        private int files;
        public bool IsReady => !faulted && storage != null && !closing && !capacityExhausted;
        private static TaskCompletionSource<T> Completion<T>() => new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        private DurableCheckpointJournal(JournalOptions configuration) { options = configuration; queue = new BlockingCollection<Action>(configuration.QueueCapacity); }
        public static Task<DurableCheckpointJournal> OpenAsync(JournalOptions options, TimeSpan timeout, CancellationToken cancellation = default(CancellationToken))
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            ValidateTimeout(timeout);
            var journal = new DurableCheckpointJournal(options);
            var opened = Completion<DurableCheckpointJournal>();
            var clock = Stopwatch.StartNew();
            var worker = new Thread(() => journal.Run(opened, clock, timeout, cancellation))
            { IsBackground = true, Name = "checkpoint-journal-io" };
            worker.Start(); return opened.Task;
        }
        private void Run(TaskCompletionSource<DurableCheckpointJournal> opened, Stopwatch clock, TimeSpan timeout, CancellationToken cancellation)
        {
            try
            {
                CheckDeadline(clock, timeout, cancellation); Initialize();
                // При превышении startup deadline readiness не публикуется, lock освобождается в finally.
                CheckDeadline(clock, timeout, cancellation); opened.TrySetResult(this);
                foreach (var action in queue.GetConsumingEnumerable()) action();
            }
            catch (Exception e) { faulted = true; opened.TrySetException(e); }
            finally
            {
                faulted = true; storage?.Dispose(); storage = null;
                queue.Dispose(); stopped.TrySetResult(true);
            }
        }
        private static void ValidateTimeout(TimeSpan timeout)
        { if (timeout <= TimeSpan.Zero || timeout > TimeSpan.FromSeconds(30)) throw new ArgumentOutOfRangeException(nameof(timeout)); }
        private static void CheckDeadline(Stopwatch clock, TimeSpan timeout, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            if (clock.Elapsed >= timeout) throw new RecoveryException("RECOVERY_DEADLINE");
        }
        private Task<T> Enqueue<T>(Func<T> action, TimeSpan timeout, CancellationToken cancellation)
        {
            ValidateTimeout(timeout);
            var result = Completion<T>(); var clock = Stopwatch.StartNew();
            lock (lifecycle)
            {
                if (closing || faulted) { result.SetException(new RecoveryException("RECOVERY_NOT_READY")); return result.Task; }
                if (!queue.TryAdd(() =>
                {
                    try
                    {
                        CheckDeadline(clock, timeout, cancellation);
                        if (faulted) throw new RecoveryException("RECOVERY_NOT_READY");
                        // Native fsync нельзя безопасно прервать. Поздний результат остаётся в журнале,
                        // но caller не получает разрешение first-send после своего deadline/cancellation.
                        T value = action();
                        CheckDeadline(clock, timeout, cancellation);
                        result.TrySetResult(value);
                    }
                    catch (Exception e) { result.TrySetException(e); }
                })) result.SetException(new RecoveryException("RECOVERY_QUEUE_FULL"));
            }
            return result.Task;
        }
        public Task<JournalSnapshot> SnapshotAsync(TimeSpan timeout, CancellationToken cancellation = default(CancellationToken)) =>
            Enqueue(() => new JournalSnapshot(entries.Values.OrderBy(e => e.Pending.OperationId).ToArray(),
                capacityExhausted), timeout, cancellation);
        public Task PersistAsync(PendingCheckpoint pending, TimeSpan timeout, CancellationToken cancellation = default(CancellationToken)) =>
            Enqueue(() =>
            {
                if (pending == null) throw new ArgumentNullException(nameof(pending));
                ValidateScope(pending);
                if (entries.TryGetValue(pending.OperationId, out var existing))
                {
                    RecoveryWire.Require(existing.Pending.CharacterId == pending.CharacterId && existing.Pending.RequestSha256 == pending.RequestSha256,
                        "RECOVERY_OPERATION_CONFLICT"); return true;
                }
                RecoveryWire.Require(entries.Count < options.MaximumEntries, "RECOVERY_CAPACITY");
                RecoveryWire.Require(!entries.Values.Any(e => e.Pending.CharacterId == pending.CharacterId), "RECOVERY_CHARACTER_PENDING");
                var packet = Packet(new JObject { ["kind"] = "pending", ["entry"] = pending.Envelope() });
                Capacity(packet.Length, 1);
                Mutate(() => Publish(pending.OperationId, ".pending", packet));
                entries.Add(pending.OperationId, new JournalEntry(pending, false)); UpdateCapacity();
                return true;
            }, timeout, cancellation);
        public Task<ReconciliationObservation> RecordProofAsync(Guid operationId, int status, byte[] response,
            TimeSpan timeout, CancellationToken cancellation = default(CancellationToken))
        {
            if (response == null || response.Length > ReconciliationCodec.MaximumEnvelopeBytes) throw new RecoveryException("RECOVERY_WIRE_INVALID");
            var copy = (byte[])response.Clone();
            return Enqueue(() =>
            {
                RecoveryWire.Require(entries.TryGetValue(operationId, out var entry), "RECOVERY_ENTRY_MISSING");
                var observation = codec.Decode(entry.Pending, status, copy);
                if (!observation.IsTerminal || entry.HasTerminalProof) return observation;
                var packet = Packet(new JObject
                {
                    ["kind"] = "terminal", ["entry"] = entry.Pending.Envelope(), ["response_base64"] = Convert.ToBase64String(copy)
                });
                Capacity(packet.Length, 1);
                Mutate(() => Publish(operationId, ".terminal", packet));
                entries[operationId] = new JournalEntry(entry.Pending, true); UpdateCapacity();
                return observation;
            }, timeout, cancellation);
        }
        public Task CleanupAsync(Guid operationId, TimeSpan timeout, CancellationToken cancellation = default(CancellationToken)) =>
            Enqueue(() =>
            {
                RecoveryWire.Require(entries.TryGetValue(operationId, out var entry) && entry.HasTerminalProof, "RECOVERY_TERMINAL_REQUIRED");
                Mutate(() =>
                {
                    Delete(operationId, ".pending"); Boundary("pending-deleted");
                    Delete(operationId, ".terminal"); Boundary("terminal-deleted");
                });
                entries.Remove(operationId); UpdateCapacity(); return true;
            }, timeout, cancellation);
        public async Task ShutdownAsync(TimeSpan timeout, CancellationToken cancellation = default(CancellationToken))
        {
            ValidateTimeout(timeout);
            lock (lifecycle) { if (!closing) { closing = true; queue.CompleteAdding(); } }
            var delay = Task.Delay(timeout, cancellation);
            if (await Task.WhenAny(stopped.Task, delay).ConfigureAwait(false) != stopped.Task)
            {
                cancellation.ThrowIfCancellationRequested(); throw new RecoveryException("RECOVERY_SHUTDOWN_PENDING");
            }
            await stopped.Task.ConfigureAwait(false);
        }
        private void ValidateScope(PendingCheckpoint pending) => RecoveryWire.Require(
            pending.Environment == options.Environment && pending.ServerId == options.ServerId, "RECOVERY_SCOPE_MISMATCH");
        private void UpdateCapacity() => capacityExhausted = entries.Count >= options.MaximumEntries ||
            bytes >= options.MaximumBytes || files >= options.MaximumFiles;
        private void Capacity(int extraBytes, int extraFiles)
        {
            // Tmp и final не существуют одновременно как разные копии; rename сохраняет число/размер файлов.
            if (extraBytes > MaximumFileBytes || bytes + extraBytes > options.MaximumBytes || files + extraFiles > options.MaximumFiles)
            {
                capacityExhausted = true;
                throw new RecoveryException("RECOVERY_CAPACITY");
            }
        }
        private string PathFor(Guid operation, string suffix) => Path.Combine(options.DirectoryPath, operation.ToString("D") + suffix);
        private void Boundary(string phase) => options.DurabilityBoundary?.Invoke(phase);
        private void Mutate(Action action)
        {
            try { action(); }
            catch { faulted = true; throw; }
        }
        private void Publish(Guid operation, string suffix, byte[] packet)
        {
            string final = PathFor(operation, suffix), temporary = final + ".tmp";
            storage.WriteNew(temporary, packet); Boundary(suffix + "-flushed");
            storage.Publish(temporary, final);
            bytes += packet.Length; files++; Boundary(suffix + "-published");
        }
        private void Delete(Guid operation, string suffix)
        {
            string path = PathFor(operation, suffix);
            if (!File.Exists(path)) return;
            storage.ValidateFile(path); long length = new FileInfo(path).Length;
            File.Delete(path); storage.SyncDirectory(); bytes -= length; files--;
        }
        private static byte[] Packet(JObject value)
        {
            byte[] body = RecoveryWire.Encode(value);
            byte[] header = RecoveryWire.Utf8.GetBytes(RecoveryWire.Digest(body) + "\n");
            var packet = new byte[header.Length + body.Length];
            Buffer.BlockCopy(header, 0, packet, 0, header.Length); Buffer.BlockCopy(body, 0, packet, header.Length, body.Length);
            return packet;
        }
        private JObject ReadPacket(string path)
        {
            storage.ValidateFile(path);
            long length = new FileInfo(path).Length;
            RecoveryWire.Require(length > 65 && length <= MaximumFileBytes, "RECOVERY_STORE_CORRUPT");
            byte[] packet = File.ReadAllBytes(path);
            RecoveryWire.Require(packet.Length == length && packet[64] == (byte)'\n', "RECOVERY_STORE_CORRUPT");
            var body = new byte[packet.Length - 65]; Buffer.BlockCopy(packet, 65, body, 0, body.Length);
            RecoveryWire.Require(RecoveryWire.Utf8.GetString(packet, 0, 64) == RecoveryWire.Digest(body), "RECOVERY_STORE_CORRUPT");
            return RecoveryWire.Parse(body, MaximumFileBytes);
        }
        private void Initialize()
        {
            storage = new PrivatePosixDirectory(options.DirectoryPath);
            var found = new Dictionary<string, Tuple<string, byte[]>>();
            // Перечисление ограничено счётчиком; неожиданный файл/каталог не игнорируется.
            foreach (string path in Directory.EnumerateFileSystemEntries(options.DirectoryPath))
            {
                files++; RecoveryWire.Require(files <= options.MaximumFiles, "RECOVERY_CAPACITY");
                string name = Path.GetFileName(path);
                storage.ValidateFile(path);
                long length = new FileInfo(path).Length;
                RecoveryWire.Require(length <= MaximumFileBytes, "RECOVERY_CAPACITY"); bytes += length;
                RecoveryWire.Require(bytes <= options.MaximumBytes, "RECOVERY_CAPACITY");
                if (name == "owner.lock") { RecoveryWire.Require(length == 0, "RECOVERY_STORE_CORRUPT"); continue; }
                string baseName = name.EndsWith(".tmp", StringComparison.Ordinal) ? name.Substring(0, name.Length - 4) : name;
                string suffix = baseName.EndsWith(".pending", StringComparison.Ordinal) ? ".pending" :
                    baseName.EndsWith(".terminal", StringComparison.Ordinal) ? ".terminal" : null;
                RecoveryWire.Require(suffix != null && baseName.Length == 36 + suffix.Length, "RECOVERY_STORE_CORRUPT");
                Guid id = RecoveryWire.Uuid(new JValue(baseName.Substring(0, 36)));
                var packet = ReadPacket(path);
                bool terminal = suffix == ".terminal";
                RecoveryWire.Members(packet, terminal ? "kind entry response_base64" : "kind entry");
                RecoveryWire.Require(RecoveryWire.Text(packet["kind"]) == (terminal ? "terminal" : "pending"), "RECOVERY_STORE_CORRUPT");
                var pending = PendingCheckpoint.FromEnvelope(RecoveryWire.Object(packet["entry"]));
                ValidateScope(pending); RecoveryWire.Require(id == pending.OperationId, "RECOVERY_STORE_CORRUPT");
                if (terminal) RecoveryWire.Require(codec.Decode(pending, 200, RecoveryWire.Base64(packet["response_base64"],
                    ReconciliationCodec.MaximumEnvelopeBytes)).IsTerminal, "RECOVERY_STORE_CORRUPT");
                if (entries.TryGetValue(id, out var prior))
                {
                    RecoveryWire.Require(prior.Pending.CharacterId == pending.CharacterId && prior.Pending.RequestSha256 == pending.RequestSha256,
                        "RECOVERY_STORE_CORRUPT"); terminal |= prior.HasTerminalProof;
                }
                else RecoveryWire.Require(entries.Count < options.MaximumEntries && !entries.Values.Any(e => e.Pending.CharacterId == pending.CharacterId), "RECOVERY_CAPACITY");
                entries[id] = new JournalEntry(pending, terminal);
                byte[] raw = File.ReadAllBytes(path);
                if (found.TryGetValue(baseName, out var duplicate))
                    RecoveryWire.Require(raw.SequenceEqual(duplicate.Item2), "RECOVERY_STORE_CORRUPT");
                else found.Add(baseName, Tuple.Create(path, raw));
            }
            foreach (string temporary in Directory.EnumerateFiles(options.DirectoryPath, "*.tmp"))
            {
                string final = temporary.Substring(0, temporary.Length - 4);
                if (File.Exists(final)) { long length = new FileInfo(temporary).Length; File.Delete(temporary); bytes -= length; files--; }
                else storage.Publish(temporary, final);
                storage.SyncDirectory();
            }
            UpdateCapacity();
        }
    }
}
