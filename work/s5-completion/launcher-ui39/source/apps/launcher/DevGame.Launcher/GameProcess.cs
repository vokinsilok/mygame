using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DevGame.Launcher;

internal sealed class InstallUseLeasePin : IDisposable
{
    private SafeFileHandle? handle;
    internal IntPtr Handle => (Volatile.Read(ref handle) ?? throw new ObjectDisposedException(nameof(InstallUseLeasePin))).DangerousGetHandle();
    internal InstallUseLeasePin(SafeFileHandle source)
    {
        bool added = false;
        try { source.DangerousAddRef(ref added); handle = source; }
        catch { if (added) source.DangerousRelease(); throw; }
    }
    internal BootstrapLeaseIdentity Identity()
    {
        if (!OperatingSystem.IsMacOS()) throw new AdmissionException("BOOTSTRAP_PLATFORM_UNSUPPORTED");
        var bytes = Marshal.AllocHGlobal(512);
        try
        {
            int result = RuntimeInformation.ProcessArchitecture == Architecture.X64 ? Stat64(Handle.ToInt32(), bytes) : Stat(Handle.ToInt32(), bytes);
            if (result != 0 || (ushort)Marshal.ReadInt16(bytes, 6) != 1) throw new AdmissionException("BOOTSTRAP_LEASE_INVALID");
            return new(Marshal.ReadInt32(bytes), unchecked((ulong)Marshal.ReadInt64(bytes, 8)));
        }
        finally { Marshal.FreeHGlobal(bytes); }
    }
    [DllImport("libc", EntryPoint="fstat", SetLastError=true)] private static extern int Stat(int fd, IntPtr buffer);
    [DllImport("libc", EntryPoint="fstat$INODE64", SetLastError=true)] private static extern int Stat64(int fd, IntPtr buffer);
    public void Dispose() => Interlocked.Exchange(ref handle, null)?.DangerousRelease();
}

// Этот adapter владеет только direct child. PID нельзя сигнализировать после waitpid/reap.
internal sealed class GameProcess
{
    internal const int LeaseDescriptor = 3;
    internal const int ControlDescriptor = 4;
    private readonly object sync = new();
    private readonly InstallUseLeasePin pin;
    private bool exited;
    private bool waitFailed;
    private readonly TaskCompletionSource<int> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int closing;
    private Task? inputClose;
    internal int Pid { get; }
    internal Stream Input { get; }
    internal Stream Control { get; }
    internal Task<int> Exit => completion.Task;
    private readonly HashSet<string> diagnostics = new(StringComparer.Ordinal);
    internal string[] DiagnosticCodes { get { lock(sync) return diagnostics.Order(StringComparer.Ordinal).ToArray(); } }
    private static readonly (byte[] Pattern,string Code)[] DiagnosticPatterns = new[] {
        ("NullReferenceException","NATIVE_NULL_REFERENCE"),("MissingReferenceException","NATIVE_MISSING_REFERENCE"),
        ("InvalidOperationException","NATIVE_INVALID_OPERATION"),("Failed to create object locally","NGO_PREFAB_CREATE_FAILED"),
        ("GlobalObjectIdHash","NGO_PREFAB_HASH_DIAGNOSTIC"),("NetworkPrefab","NGO_PREFAB_DIAGNOSTIC"),
        ("SocketException","NATIVE_SOCKET_EXCEPTION"),("JsonReaderException","NATIVE_JSON_EXCEPTION")
    }.Select(p=>(System.Text.Encoding.ASCII.GetBytes(p.Item1),p.Item2)).ToArray();
    private GameProcess(int pid, FileStream input, FileStream control, FileStream output, FileStream error, InstallUseLeasePin pin)
    {
        Pid = pid; Input = input; Control = control; this.pin = pin;
        _ = DrainAsync(output); _ = DrainAsync(error); _ = ObserveExitAsync();
    }
    private async Task DrainAsync(FileStream stream)
    {
        // Сохраняем только фиксированные allow-list codes, никогда текст/аргументы/grant.
        await using (stream)
        {
            byte[] buffer = new byte[4224]; int tail=0;
            try
            {
                int count;
                while((count=await stream.ReadAsync(buffer.AsMemory(tail,4096)))!=0)
                {
                    int size=tail+count;
                    foreach(var pattern in DiagnosticPatterns)
                        if(buffer.AsSpan(0,size).IndexOf(pattern.Pattern)>=0)lock(sync)diagnostics.Add(pattern.Code);
                    tail=Math.Min(128,size);buffer.AsSpan(size-tail,tail).CopyTo(buffer);buffer.AsSpan(tail).Clear();
                }
            }
            catch (IOException) { }
            finally { Array.Clear(buffer); }
        }
    }
    private async Task ObserveExitAsync()
    {
        // Неблокирующий reap и signal используют один lock: исключён PID-reuse race.
        for (;;)
        {
            lock (sync)
            {
                int result = Native.WaitPid(Pid, out int status, 1);
                if (result == Pid)
                {
                    exited = true; Input.Dispose(); Control.Dispose(); pin.Dispose(); completion.TrySetResult(status); return;
                }
                if (result < 0 && Marshal.GetLastPInvokeError() != 4)
                {
                    // ECHILD не считается подтверждённым exit: pin не освобождаем по ошибке.
                    waitFailed = true; completion.TrySetException(new IOException("BOOTSTRAP_WAIT_FAILED")); return;
                }
            }
            await Task.Delay(25);
        }
    }
    internal async Task CloseAsync()
    {
        if (Interlocked.Exchange(ref closing, 1) == 0)
        {
            // Один bounded I/O worker на child: EOF даёт Unity штатный NGO disconnect.
            // Не блокируем caller синхронным Dispose при незавершённом partial write.
            inputClose = Task.Factory.StartNew(() => Input.Dispose(), CancellationToken.None,
                TaskCreationOptions.LongRunning, TaskScheduler.Default);
            if (await Task.WhenAny(Exit, Task.Delay(TimeSpan.FromSeconds(3))) != Exit)
            {
                lock (sync) { if (!exited && !waitFailed) Native.Kill(Pid, 15); }
                if (await Task.WhenAny(Exit, Task.Delay(TimeSpan.FromSeconds(3))) != Exit)
                    lock (sync) { if (!exited && !waitFailed) Native.Kill(Pid, 9); }
            }
        }
        await Exit;
        if (inputClose is not null) await inputClose;
    }
    internal static GameProcess Start(string executable, IReadOnlyList<string> arguments, InstallUseLeasePin pin)
    {
        // Windows explicit HANDLE_LIST ещё не реализован; fail closed без Process.Start fallback.
        if (!OperatingSystem.IsMacOS()) { pin.Dispose(); throw new AdmissionException("BOOTSTRAP_PLATFORM_UNSUPPORTED"); }
        var allocated = new List<int>(); var unmanaged = new List<IntPtr>();
        var pipeOwners = new List<AnonymousPipeServerStream>();
        IntPtr actions = Marshal.AllocHGlobal(IntPtr.Size), attr = Marshal.AllocHGlobal(IntPtr.Size);
        bool actionsReady = false, attrReady = false, transferred = false;
        int spawned = 0; var streams = new List<FileStream>();
        int Pipe(out int write)
        {
            // BCL создаёт non-inheritable ends; собственный spawn наследует лишь dup2 targets.
            var owner = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.None);
            pipeOwners.Add(owner);
            int read = Native.DuplicateHigh(owner.SafePipeHandle.DangerousGetHandle().ToInt32()); allocated.Add(read);
            write = Native.DuplicateHigh(owner.ClientSafePipeHandle.DangerousGetHandle().ToInt32()); allocated.Add(write); return read;
        }
        try
        {
            int inputRead = Pipe(out int inputWrite), outputRead = Pipe(out int outputWrite),
                errorRead = Pipe(out int errorWrite), controlRead = Pipe(out int controlWrite);
            int lease = Native.DuplicateHigh(pin.Handle.ToInt32()); allocated.Add(lease);
            Native.Check(Native.ActionsInit(actions)); actionsReady = true;
            Native.Check(Native.AttrInit(attr)); attrReady = true;
            Native.Check(Native.AttrFlags(attr, 0x4000)); // Darwin POSIX_SPAWN_CLOEXEC_DEFAULT.
            foreach (var pair in new[] { (inputRead, 0), (outputWrite, 1), (errorWrite, 2), (lease, LeaseDescriptor), (controlWrite, ControlDescriptor) })
                Native.Check(Native.DupAction(actions, pair.Item1, pair.Item2));
            IntPtr Strings(IEnumerable<string> values)
            {
                var items = values.Select(v => { if (v.Contains('\0')) throw new ArgumentException("BOOTSTRAP_ARG_NUL"); var p = Marshal.StringToCoTaskMemUTF8(v); unmanaged.Add(p); return p; }).ToArray();
                var table = Marshal.AllocCoTaskMem((items.Length + 1) * IntPtr.Size); unmanaged.Add(table);
                for (int i = 0; i < items.Length; i++) Marshal.WriteIntPtr(table, i * IntPtr.Size, items[i]);
                Marshal.WriteIntPtr(table, items.Length * IntPtr.Size, IntPtr.Zero); return table;
            }
            var argv = Strings(new[] { executable }.Concat(arguments));
            // Unity macOS font lookup требует HOME: пустой env дал native strlen SIGSEGV.
            // Передаём только OS profile path и фиксированную locale, без app credentials.
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!Path.IsPathFullyQualified(home) || home.Contains('\0')) throw new AdmissionException("BOOTSTRAP_OS_ENV_INVALID");
            var env = Strings(new[] { "HOME=" + home, "LANG=en_US.UTF-8" });
            Native.Check(Native.Spawn(out int pid, executable, actions, attr, argv, env)); spawned = pid;
            // FileStream constructors не выполняют I/O; handles переходят waiter только здесь.
            FileStream Take(int fd, FileAccess access) { var stream = new FileStream(new SafeFileHandle((IntPtr)fd, true), access); allocated.Remove(fd); streams.Add(stream); return stream; }
            var process = new GameProcess(pid, Take(inputWrite, FileAccess.Write), Take(controlRead, FileAccess.Read),
                Take(outputRead, FileAccess.Read), Take(errorRead, FileAccess.Read), pin);
            transferred = true; return process;
        }
        finally
        {
            if (!transferred && spawned != 0)
            {
                // Даже ошибка adoption после spawn сохраняет pin до подтверждённого reap.
                Native.Kill(spawned, 9);
                int result; do { result = Native.WaitPid(spawned, out _, 0); } while (result < 0 && Marshal.GetLastPInvokeError() == 4);
                if (result != spawned) throw new IOException("BOOTSTRAP_START_CLEANUP_FAILED");
            }
            if (!transferred) foreach (var stream in streams) stream.Dispose();
            foreach (int fd in allocated) Native.Close(fd);
            foreach (var owner in pipeOwners) { owner.DisposeLocalCopyOfClientHandle(); owner.Dispose(); }
            foreach (var p in unmanaged) Marshal.FreeCoTaskMem(p);
            if (actionsReady) Native.ActionsDestroy(actions); if (attrReady) Native.AttrDestroy(attr);
            Marshal.FreeHGlobal(actions); Marshal.FreeHGlobal(attr); if (!transferred) pin.Dispose();
        }
    }
    private static class Native
    {
        internal static void Check(int result) { if (result != 0) throw new IOException("BOOTSTRAP_SPAWN_FAILED", new Win32Exception(result)); }
        private const int DarwinDuplicateCloseOnExec = 67;
        private const int FirstUnreservedDescriptor = 16;
        internal static int DuplicateHigh(int fd) { int value = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? FcntlArm64(fd, DarwinDuplicateCloseOnExec, 0, 0, 0, 0, 0, 0, FirstUnreservedDescriptor) : Fcntl(fd, DarwinDuplicateCloseOnExec, FirstUnreservedDescriptor); if (value < 0) throw new IOException("BOOTSTRAP_DUP_FAILED", new Win32Exception(Marshal.GetLastPInvokeError())); return value; }
        // Darwin arm64 variadic argument лежит на stack, после восьми register slots.
        // Обычный fixed трёхпараметрический P/Invoke даёт EINVAL (сохранённый RED).
        [DllImport("libc", EntryPoint="fcntl", SetLastError=true)] private static extern int FcntlArm64(int fd, int command, long r2, long r3, long r4, long r5, long r6, long r7, int value);
        [DllImport("libc", EntryPoint="fcntl", SetLastError=true)] private static extern int Fcntl(int fd, int command, int value);
        [DllImport("libc", EntryPoint="close")] internal static extern int Close(int fd);
        [DllImport("libc", EntryPoint="kill", SetLastError=true)] internal static extern int Kill(int pid, int signal);
        [DllImport("libc", EntryPoint="waitpid", SetLastError=true)] internal static extern int WaitPid(int pid, out int status, int options);
        [DllImport("libc", EntryPoint="posix_spawn_file_actions_init")] internal static extern int ActionsInit(IntPtr actions);
        [DllImport("libc", EntryPoint="posix_spawn_file_actions_destroy")] internal static extern int ActionsDestroy(IntPtr actions);
        [DllImport("libc", EntryPoint="posix_spawn_file_actions_adddup2")] internal static extern int DupAction(IntPtr actions, int source, int destination);
        [DllImport("libc", EntryPoint="posix_spawnattr_init")] internal static extern int AttrInit(IntPtr attr);
        [DllImport("libc", EntryPoint="posix_spawnattr_destroy")] internal static extern int AttrDestroy(IntPtr attr);
        [DllImport("libc", EntryPoint="posix_spawnattr_setflags")] internal static extern int AttrFlags(IntPtr attr, short flags);
        [DllImport("libc", EntryPoint="posix_spawn")] internal static extern int Spawn(out int pid, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, IntPtr actions, IntPtr attr, IntPtr argv, IntPtr env);
    }
}
