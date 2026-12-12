using System.Runtime.InteropServices;
using System.Text;

namespace DevGame.Launcher;

public interface IRefreshStore
{
    Task<string?> ReadAsync(CancellationToken token);
    Task<string?> ReadForLogoutAsync(CancellationToken token) => ReadAsync(token);
    void Invalidate() { }
    Task WriteAsync(string refresh, CancellationToken token);
    Task DeleteAsync(CancellationToken token);
}

public sealed class OsRefreshStore : IRefreshStore
{
    private readonly string name;
    private readonly SemaphoreSlim gate = new(1, 1);
    public OsRefreshStore(LauncherConfiguration config)
    { config.Validate(); name = $"org.devgame.launcher/{config.Environment}/{config.InstallationId}"; }
    public Task<string?> ReadAsync(CancellationToken token) => RunAsync(() => OperatingSystem.IsMacOS() ? Apple.Read(name) : OperatingSystem.IsWindows() ? Windows.Read(name) : throw new LoginException("SECURE_STORE_UNAVAILABLE"), token);
    public async Task WriteAsync(string refresh, CancellationToken token) => await RunAsync(() =>
    {
        if (OperatingSystem.IsMacOS()) Apple.Write(name, refresh);
        else if (OperatingSystem.IsWindows()) Windows.Write(name, refresh);
        else throw new LoginException("SECURE_STORE_UNAVAILABLE");
        return true;
    }, token);
    public async Task DeleteAsync(CancellationToken token) => await RunAsync(() =>
    {
        if (OperatingSystem.IsMacOS()) Apple.Delete(name);
        else if (OperatingSystem.IsWindows()) Windows.Delete(name);
        else throw new LoginException("SECURE_STORE_UNAVAILABLE");
        return true;
    }, token);
    private async Task<T> RunAsync<T>(Func<T> action, CancellationToken token)
    {
        await gate.WaitAsync(token);
        try { token.ThrowIfCancellationRequested(); return await Task.Run(action, CancellationToken.None); }
        finally { gate.Release(); }
    }
    private static class Windows
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct Credential
        {
            public uint Flags, Type; public string TargetName; public string? Comment; public long LastWritten;
            public uint BlobSize; public IntPtr Blob; public uint Persist, AttributeCount;
            public IntPtr Attributes; public string? TargetAlias; public string UserName;
        }
        [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CredWrite(ref Credential value, uint flags);
        [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CredRead(string target, uint type, uint flags, out IntPtr value);
        [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CredDelete(string target, uint type, uint flags);
        [DllImport("advapi32.dll")] private static extern void CredFree(IntPtr value);
        public static string? Read(string name)
        {
            if (!CredRead(name, 1, 0, out var ptr))
            { if (Marshal.GetLastWin32Error() == 1168) return null; throw new LoginException("SECURE_STORE_READ_FAILED"); }
            try
            {
                var value = Marshal.PtrToStructure<Credential>(ptr);
                if (value.BlobSize > 1024) throw new LoginException("SECURE_STORE_INVALID");
                var bytes = new byte[value.BlobSize]; Marshal.Copy(value.Blob, bytes, 0, bytes.Length);
                try { return Encoding.UTF8.GetString(bytes); } finally { Array.Clear(bytes); }
            }
            finally { CredFree(ptr); }
        }
        public static void Write(string name, string refresh)
        {
            var bytes = Encoding.UTF8.GetBytes(refresh); var ptr = Marshal.AllocHGlobal(bytes.Length);
            try
            {
                Marshal.Copy(bytes, 0, ptr, bytes.Length);
                var value = new Credential { Type = 1, TargetName = name, BlobSize = (uint)bytes.Length, Blob = ptr, Persist = 2, UserName = "platform-refresh" };
                if (!CredWrite(ref value, 0)) throw new LoginException("SECURE_STORE_WRITE_FAILED");
            }
            finally { Marshal.Copy(new byte[bytes.Length], 0, ptr, bytes.Length); Marshal.FreeHGlobal(ptr); Array.Clear(bytes); }
        }
        public static void Delete(string name)
        { if (!CredDelete(name, 1, 0) && Marshal.GetLastWin32Error() != 1168) throw new LoginException("SECURE_STORE_DELETE_FAILED"); }
    }
    private static class Apple
    {
        private const string Security = "/System/Library/Frameworks/Security.framework/Security";
        private const string Core = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
        [DllImport(Security)] private static extern int SecKeychainFindGenericPassword(IntPtr keychain, uint sl, byte[] service, uint al, byte[] account, out uint length, out IntPtr data, out IntPtr item);
        [DllImport(Security)] private static extern int SecKeychainAddGenericPassword(IntPtr keychain, uint sl, byte[] service, uint al, byte[] account, uint length, byte[] data, out IntPtr item);
        [DllImport(Security)] private static extern int SecKeychainItemModifyAttributesAndData(IntPtr item, IntPtr attributes, uint length, byte[] data);
        [DllImport(Security)] private static extern int SecKeychainItemDelete(IntPtr item);
        [DllImport(Security)] private static extern int SecKeychainItemFreeContent(IntPtr attrs, IntPtr data);
        [DllImport(Core)] private static extern void CFRelease(IntPtr value);
        private static (int Status, IntPtr Item, string? Value) Find(string name)
        {
            var service = Encoding.UTF8.GetBytes(name); var account = Encoding.UTF8.GetBytes("platform-refresh");
            var status = SecKeychainFindGenericPassword(IntPtr.Zero, (uint)service.Length, service, (uint)account.Length, account, out var size, out var data, out var item);
            try
            {
                if (status == -25300) return (status, IntPtr.Zero, null);
                if (status != 0 || size > 1024) throw new LoginException("SECURE_STORE_READ_FAILED");
                var bytes = new byte[size]; Marshal.Copy(data, bytes, 0, bytes.Length);
                try { return (0, item, Encoding.UTF8.GetString(bytes)); } finally { Array.Clear(bytes); }
            }
            catch { if (item != IntPtr.Zero) CFRelease(item); throw; }
            finally { if (data != IntPtr.Zero) SecKeychainItemFreeContent(IntPtr.Zero, data); }
        }
        public static string? Read(string name)
        { var found = Find(name); try { return found.Value; } finally { if (found.Item != IntPtr.Zero) CFRelease(found.Item); } }
        public static void Write(string name, string refresh)
        {
            var found = Find(name); var bytes = Encoding.UTF8.GetBytes(refresh);
            try
            {
                int status;
                if (found.Item != IntPtr.Zero) status = SecKeychainItemModifyAttributesAndData(found.Item, IntPtr.Zero, (uint)bytes.Length, bytes);
                else
                {
                    var service = Encoding.UTF8.GetBytes(name); var account = Encoding.UTF8.GetBytes("platform-refresh");
                    status = SecKeychainAddGenericPassword(IntPtr.Zero, (uint)service.Length, service, (uint)account.Length, account, (uint)bytes.Length, bytes, out var added);
                    if (added != IntPtr.Zero) CFRelease(added);
                }
                if (status != 0) throw new LoginException("SECURE_STORE_WRITE_FAILED");
            }
            finally { Array.Clear(bytes); if (found.Item != IntPtr.Zero) CFRelease(found.Item); }
        }
        public static void Delete(string name)
        { var found = Find(name); try { if (found.Item != IntPtr.Zero && SecKeychainItemDelete(found.Item) != 0) throw new LoginException("SECURE_STORE_DELETE_FAILED"); } finally { if (found.Item != IntPtr.Zero) CFRelease(found.Item); } }
    }
}
