using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace DevGame.Launcher;

internal static class InstallDisk
{
    internal static void Guard(string path)
    {
        var full=Path.GetFullPath(path);var current=full;
        while(current is not null)
        {
            if(File.Exists(current)||Directory.Exists(current))
                InstallCheck.Require((File.GetAttributes(current)&FileAttributes.ReparsePoint)==0 && new FileInfo(current).LinkTarget is null,"INSTALL_SYMLINK");
            else InstallCheck.Require(new FileInfo(current).LinkTarget is null,"INSTALL_SYMLINK");
            current=Path.GetDirectoryName(current);
        }
    }
    internal static string Below(string root,string relative)
    {
        ReleasePath.Validate(relative,false);var path=Path.GetFullPath(Path.Combine(root,relative.Replace('/',Path.DirectorySeparatorChar)));
        InstallCheck.Require(path.StartsWith(Path.GetFullPath(root)+Path.DirectorySeparatorChar,StringComparison.Ordinal),"PATH_ESCAPE");Guard(path);return path;
    }
    internal static void CreatePrivate(string path)
    {
        Guard(path);
        if(!OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(path,UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute);
            InstallCheck.Require(File.GetUnixFileMode(path)==(UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute),"INSTALL_ROOT_NOT_PRIVATE");
        }
        else
        {
            Directory.CreateDirectory(path);
            var security=new DirectorySecurity();security.SetAccessRuleProtection(true,false);
            security.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!,FileSystemRights.FullControl,InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));
            new DirectoryInfo(path).SetAccessControl(security);
        }
    }
    internal static FileStream RootLock(string root)
    {
        Guard(root);var path=Path.Combine(root,"root.lock");Guard(path);
        try
        {
            var file=new FileStream(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None,1,FileOptions.None);
            try{SingleLink(file);return file;}catch{file.Dispose();throw;}
        }
        catch(IOException e){throw new InstallException("INSTALL_BUSY","Другой установщик использует эту папку",e);}
    }
    internal static void SingleLink(FileStream file)
    {
        if(OperatingSystem.IsWindows())
        {
            if(!Information(file.SafeFileHandle,out var info))throw new IOException("Не удалось проверить владение файлом",new Win32Exception(Marshal.GetLastPInvokeError()));
            InstallCheck.Require(info.Links==1,"INSTALL_HARDLINK");return;
        }
        InstallCheck.Require(OperatingSystem.IsMacOS(),"INSTALL_PLATFORM_UNSUPPORTED");
        var buffer=Marshal.AllocHGlobal(512);
        try
        {
            // Darwin SDK sys/stat.h: stat64 начинается с dev32/mode16/nlink16.
            var result=RuntimeInformation.ProcessArchitecture==Architecture.X64?FStatInode64(file.SafeFileHandle.DangerousGetHandle().ToInt32(),buffer):FStat(file.SafeFileHandle.DangerousGetHandle().ToInt32(),buffer);
            if(result!=0)throw new IOException("Не удалось проверить inode",new Win32Exception(Marshal.GetLastPInvokeError()));
            InstallCheck.Require((ushort)Marshal.ReadInt16(buffer,6)==1,"INSTALL_HARDLINK");
        }
        finally{Marshal.FreeHGlobal(buffer);}
    }
    internal static void FlushDirectory(string path)
    {
        if(OperatingSystem.IsWindows())return; // На Windows metadata move использует WRITE_THROUGH; power-cut требует native QA.
        var fd=Open(path,0);
        if(fd<0)throw new IOException("Не удалось открыть каталог для fsync",new Win32Exception(Marshal.GetLastPInvokeError()));
        try{if(Fsync(fd)!=0)throw new IOException("Не удалось выполнить fsync каталога",new Win32Exception(Marshal.GetLastPInvokeError()));}
        finally{_ = Close(fd);}
    }
    internal static void Move(string source,string destination,bool directory=false)
    {
        Guard(source);Guard(destination);
        if(OperatingSystem.IsWindows())
        {
            if(!MoveFileEx(source,destination,8u|(directory?0u:1u)))throw new IOException("Атомарное перемещение не выполнено",new Win32Exception(Marshal.GetLastPInvokeError()));
        }
        else if(directory)Directory.Move(source,destination);
        else File.Move(source,destination,true);
        FlushDirectory(Path.GetDirectoryName(source)!);FlushDirectory(Path.GetDirectoryName(destination)!);
    }
    internal static void AtomicWrite(string path,byte[] bytes)
    {
        Guard(path);var temp=path+".tmp-"+Guid.NewGuid().ToString("N");
        using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        {file.Write(bytes);file.Flush(true);}
        Move(temp,path);
    }
    internal static byte[] ReadBounded(string path,int limit=ReleaseVerifier.MaxManifest)
    {
        Guard(path);using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);SingleLink(file);
        InstallCheck.Require(file.Length<=limit,"LOCAL_METADATA_LIMIT");var bytes=new byte[(int)file.Length];file.ReadExactly(bytes);InstallCheck.Require(file.ReadByte()==-1,"LOCAL_METADATA_CHANGED");return bytes;
    }
    internal static T Read<T>(string path)
    {
        using var doc=ReleaseVerifier.Parse(ReadBounded(path));
        try{return doc.RootElement.Deserialize<T>(Json)??throw new InstallException("LOCAL_METADATA_INVALID","Повреждены локальные метаданные");}
        catch(JsonException e){throw new InstallException("LOCAL_METADATA_INVALID","Повреждены локальные метаданные",e);}
    }
    internal static readonly JsonSerializerOptions Json=new(){UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true,MaxDepth=16};
    internal static void Write<T>(string path,T value)=>AtomicWrite(path,JsonSerializer.SerializeToUtf8Bytes(value,Json));
    [DllImport("libc",EntryPoint="open",SetLastError=true)]private static extern int Open([MarshalAs(UnmanagedType.LPUTF8Str)]string path,int flags);
    [DllImport("libc",EntryPoint="fsync",SetLastError=true)]private static extern int Fsync(int fd);
    [DllImport("libc",EntryPoint="close",SetLastError=true)]private static extern int Close(int fd);
    [DllImport("libc",EntryPoint="fstat",SetLastError=true)]private static extern int FStat(int fd,IntPtr buffer);
    [DllImport("libc",EntryPoint="fstat$INODE64",SetLastError=true)]private static extern int FStatInode64(int fd,IntPtr buffer);
    [StructLayout(LayoutKind.Sequential)]private struct HandleInfo
    {
        internal uint Attributes;internal System.Runtime.InteropServices.ComTypes.FILETIME Created,Accessed,Written;
        internal uint Volume,SizeHigh,SizeLow,Links,IndexHigh,IndexLow;
    }
    [DllImport("kernel32.dll",EntryPoint="GetFileInformationByHandle",SetLastError=true)]
    [return:MarshalAs(UnmanagedType.Bool)]private static extern bool Information(SafeFileHandle handle,out HandleInfo info);
    [DllImport("kernel32.dll",EntryPoint="MoveFileExW",CharSet=CharSet.Unicode,SetLastError=true)]
    [return:MarshalAs(UnmanagedType.Bool)]private static extern bool MoveFileEx(string source,string destination,uint flags);
}
