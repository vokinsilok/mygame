using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
namespace DevGame.V01.Admission
{
    // Заимствованный inherited handle не закрывается scene teardown: только OS exit.
    public sealed class BootstrapUseLease
    {
        static BootstrapUseLease held;
        readonly IntPtr handle;
        public long Device {get;private set;}
        public ulong Inode {get;private set;}
        public static BootstrapUseLease Hold(string value)
        {
            if(held!=null||!long.TryParse(value,out long number)||number<3)throw new FormatException("BOOTSTRAP_LEASE_HANDLE");
            held=new BootstrapUseLease(new IntPtr(number));return held;
        }
        BootstrapUseLease(IntPtr value)
        {
            handle=value;
            if(RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                if(!Information(handle,out var info)||info.Links!=1)throw new IOException("BOOTSTRAP_LEASE_IDENTITY");
                Device=info.Volume;Inode=((ulong)info.IndexHigh<<32)|info.IndexLow;
            }
            else if(RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                IntPtr info=Marshal.AllocHGlobal(512);
                try
                {
                    int result=RuntimeInformation.ProcessArchitecture==Architecture.X64?Stat64(handle.ToInt32(),info):Stat(handle.ToInt32(),info);
                    if(result!=0||(ushort)Marshal.ReadInt16(info,6)!=1)throw new IOException("BOOTSTRAP_LEASE_IDENTITY");
                    Device=Marshal.ReadInt32(info);Inode=unchecked((ulong)Marshal.ReadInt64(info,8));
                }
                finally{Marshal.FreeHGlobal(info);}
            }
            else throw new PlatformNotSupportedException("BOOTSTRAP_LEASE_PLATFORM");
            if(Inode==0)throw new IOException("BOOTSTRAP_LEASE_IDENTITY");
        }
        public static string ExecutablePath()
        {
            if(RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                uint size=1024;var bytes=new byte[size];if(Executable(bytes,ref size)!=0){if(size>32768)throw new IOException("BOOTSTRAP_EXECUTABLE_PATH");bytes=new byte[size];if(Executable(bytes,ref size)!=0)throw new IOException("BOOTSTRAP_EXECUTABLE_PATH");}
                int end=Array.IndexOf(bytes,(byte)0);return Path.GetFullPath(new UTF8Encoding(false,true).GetString(bytes,0,end>=0?end:bytes.Length));
            }
            if(RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {var path=new StringBuilder(32768);uint count=ModulePath(IntPtr.Zero,path,path.Capacity);if(count==0||count>=path.Capacity)throw new IOException("BOOTSTRAP_EXECUTABLE_PATH");return Path.GetFullPath(path.ToString());}
            throw new PlatformNotSupportedException("BOOTSTRAP_EXECUTABLE_PLATFORM");
        }
        [DllImport("libc",EntryPoint="fstat",SetLastError=true)]static extern int Stat(int fd,IntPtr info);
        [DllImport("libc",EntryPoint="fstat$INODE64",SetLastError=true)]static extern int Stat64(int fd,IntPtr info);
        [DllImport("libc",EntryPoint="_NSGetExecutablePath")]static extern int Executable(byte[] path,ref uint size);
        [StructLayout(LayoutKind.Sequential)]struct HandleInfo {public uint Attributes;public System.Runtime.InteropServices.ComTypes.FILETIME Created,Accessed,Written;public uint Volume,SizeHigh,SizeLow,Links,IndexHigh,IndexLow;}
        [DllImport("kernel32.dll",EntryPoint="GetFileInformationByHandle",SetLastError=true)]static extern bool Information(IntPtr handle,out HandleInfo info);
        [DllImport("kernel32.dll",EntryPoint="GetModuleFileNameW",CharSet=CharSet.Unicode,SetLastError=true)]static extern uint ModulePath(IntPtr module,StringBuilder path,int size);
    }
}
