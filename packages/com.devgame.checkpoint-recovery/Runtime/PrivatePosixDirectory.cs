using System;
using System.IO;
using System.Runtime.InteropServices;

namespace DevGame.CheckpointRecovery
{
    /// <summary>Минимальная POSIX граница. Неподдерживаемая ABI закрывает readiness до другого проверенного адаптера.</summary>
    internal sealed class PrivatePosixDirectory : IDisposable
    {
        private readonly bool mac;
        private readonly string root;
        private int directory = -1, owner = -1;
        private const int LockExclusiveNonBlocking = 6;
        [DllImport("libc", SetLastError = true)] private static extern int open(string path, int flags);
        [DllImport("libc", SetLastError = true)] private static extern int fchmod(int fd, uint mode);
        [DllImport("libc", SetLastError = true)] private static extern int mkdir(string path, uint mode);
        [DllImport("libc", SetLastError = true)] private static extern int fstat(int fd, IntPtr buffer);
        [DllImport("libc", SetLastError = true)] private static extern uint getuid();
        [DllImport("libc", SetLastError = true)] private static extern int flock(int fd, int operation);
        [DllImport("libc", SetLastError = true)] private static extern int fsync(int fd);
        [DllImport("libc", SetLastError = true)] private static extern int close(int fd);
        [DllImport("libc", SetLastError = true)] private static extern int rename(string source, string destination);
        private int NoFollow => mac ? 0x100 : 0x20000;
        private int DirectoryFlag => mac ? 0x100000 : 0x10000;
        internal PrivatePosixDirectory(string path)
        {
            mac = RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
            RecoveryWire.Require(mac || RuntimeInformation.IsOSPlatform(OSPlatform.Linux), "RECOVERY_PLATFORM_UNSUPPORTED");
            RecoveryWire.Require(IntPtr.Size == 8 && (mac || RuntimeInformation.ProcessArchitecture == Architecture.X64), "RECOVERY_ABI_UNSUPPORTED");
            root = Path.GetFullPath(path);
            RecoveryWire.Require(Path.IsPathRooted(path) && root == path && root != Path.GetPathRoot(root), "RECOVERY_PATH_INVALID");
            string parent = Path.GetDirectoryName(root);
            CheckAncestors(parent);
            bool created = mkdir(root, 448) == 0;
            if (!created && Marshal.GetLastWin32Error() != 17) throw Native("RECOVERY_DIRECTORY_CREATE");
            try
            {
                CheckAncestors(root);
                directory = open(root, NoFollow | DirectoryFlag);
                if (directory < 0) throw Native("RECOVERY_DIRECTORY_OPEN");
                ValidateDescriptor(directory, true);
                if (created)
                {
                    int parentFd = open(parent, NoFollow | DirectoryFlag);
                    if (parentFd < 0) throw Native("RECOVERY_PARENT_OPEN");
                    try { Sync(parentFd); } finally { close(parentFd); }
                }
                string lockPath = Path.Combine(root, "owner.lock");
                if (!File.Exists(lockPath))
                {
                    try { WriteNew(lockPath, new byte[0]); }
                    catch (IOException) when (File.Exists(lockPath)) { }
                }
                owner = open(lockPath, 2 | NoFollow);
                if (owner < 0) throw Native("RECOVERY_OWNER_OPEN");
                ValidateDescriptor(owner, false);
                if (flock(owner, LockExclusiveNonBlocking) != 0) throw Native("RECOVERY_STORE_OWNED");
                Sync(owner); Sync(directory);
            }
            catch { Dispose(); throw; }
        }
        private static RecoveryException Native(string code) => new RecoveryException(code + "_" + Marshal.GetLastWin32Error());
        private static void CheckAncestors(string path)
        {
            for (string current = path; current != null; current = Path.GetDirectoryName(current))
            {
                RecoveryWire.Require(Directory.Exists(current) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) == 0,
                    "RECOVERY_PATH_UNSAFE");
                if (current == Path.GetPathRoot(current)) break;
            }
        }
        private void ValidateDescriptor(int fd, bool isDirectory)
        {
            IntPtr memory = Marshal.AllocHGlobal(256);
            try
            {
                if (fstat(fd, memory) != 0) throw Native("RECOVERY_STAT");
                uint mode = mac ? (uint)(ushort)Marshal.ReadInt16(memory, 4) : (uint)Marshal.ReadInt32(memory, 24);
                uint uid = (uint)Marshal.ReadInt32(memory, mac ? 16 : 28);
                ulong links = mac ? (ulong)(ushort)Marshal.ReadInt16(memory, 6) : (ulong)Marshal.ReadInt64(memory, 16);
                RecoveryWire.Require(uid == getuid() && (mode & 4095) == (isDirectory ? 448u : 384u) &&
                    (mode & 61440) == (isDirectory ? 16384u : 32768u) && (isDirectory || links == 1), "RECOVERY_PERMISSIONS_UNSAFE");
            }
            finally { Marshal.FreeHGlobal(memory); }
        }
        internal void ValidateFile(string path)
        {
            int fd = open(path, NoFollow | (mac ? 4 : 0x800));
            if (fd < 0) throw Native("RECOVERY_FILE_OPEN");
            try { ValidateDescriptor(fd, false); } finally { close(fd); }
        }
        internal void Publish(string source, string destination)
        {
            RecoveryWire.Require(!File.Exists(destination), "RECOVERY_FILE_CONFLICT");
            if (rename(source, destination) != 0) throw Native("RECOVERY_RENAME");
            SyncDirectory();
        }
        internal void SyncDirectory() => Sync(directory);
        private static void Sync(int fd) { if (fsync(fd) != 0) throw Native("RECOVERY_FSYNC"); }
        internal void WriteNew(string path, byte[] bytes)
        {
            // CreateNew атомарно отвергает существующий файл, включая symlink. Каталог уже private0700.
            // POSIX open с variadic mode нельзя вызывать как fixed P/Invoke на Darwin ARM64.
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                int fd = stream.SafeFileHandle.DangerousGetHandle().ToInt32();
                if (fchmod(fd, 384) != 0) throw Native("RECOVERY_CHMOD");
                ValidateDescriptor(fd, false);
                stream.Write(bytes, 0, bytes.Length); stream.Flush(true); Sync(fd);
            }
        }

        public void Dispose()
        {
            if (owner >= 0) { close(owner); owner = -1; }
            if (directory >= 0) { close(directory); directory = -1; }
        }
    }
}
