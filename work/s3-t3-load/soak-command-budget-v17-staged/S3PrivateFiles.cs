#if (DEVELOPMENT_BUILD || UNITY_EDITOR) && !UNITY_SERVER
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DevGame.S3.Verification
{
    // QA IPC: существующие файлы 0600, каталоги 0700, текущий uid, без symlink/hardlink.
    // Windows намеренно fail-closed: эквивалентный ACL helper пока не реализован.
    static class S3PrivateFiles
    {
        public const int PacketLimit = 600 * 1024;
        [DllImport("libc", SetLastError=true)] static extern int open(string path, int flags, uint mode);
        [DllImport("libc", SetLastError=true)] static extern int close(int descriptor);
        [DllImport("libc", SetLastError=true)] static extern int fstat(int descriptor, IntPtr buffer);
        [DllImport("libc", EntryPoint="fstat$INODE64", SetLastError=true)] static extern int fstat64Mac(int descriptor, IntPtr buffer);
        [DllImport("libc", SetLastError=true)] static extern IntPtr read(int descriptor, byte[] buffer, UIntPtr count);
        [DllImport("libc", SetLastError=true)] static extern IntPtr write(int descriptor, IntPtr buffer, UIntPtr count);
        [DllImport("libc", SetLastError=true)] static extern int fsync(int descriptor);
        [DllImport("libc", SetLastError=true)] static extern int fchmod(int descriptor, uint mode);
        [DllImport("libc")] static extern uint geteuid();
        static bool Mac => RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
        static int NoFollow => Mac ? 0x100 : 0x20000;
        static int DirectoryFlag => Mac ? 0x100000 : 0x10000;
        public static bool Supported => RuntimeInformation.IsOSPlatform(OSPlatform.OSX) || RuntimeInformation.IsOSPlatform(OSPlatform.Linux);

        static void ValidateDescriptor(int descriptor, bool directory, bool allowUnlinked=false)
        {
            var memory=Marshal.AllocHGlobal(512);
            try
            {
                if((Mac&&RuntimeInformation.ProcessArchitecture==Architecture.X64?fstat64Mac(descriptor,memory):fstat(descriptor,memory))!=0)throw new IOException("PRIVATE_STAT_FAILED");
                // Darwin stat64; Linux glibc x86_64/aarch64. Другие ABI не допускаются.
                bool arm=RuntimeInformation.ProcessArchitecture==Architecture.Arm64;
                if(!Mac && !arm && RuntimeInformation.ProcessArchitecture!=Architecture.X64)throw new IOException("PRIVATE_ABI_UNSUPPORTED");
                int mode=Mac ? (ushort)Marshal.ReadInt16(memory,4) : Marshal.ReadInt32(memory,arm?16:24);
                uint uid=unchecked((uint)Marshal.ReadInt32(memory,Mac?16:arm?24:28));
                long links=Mac ? (ushort)Marshal.ReadInt16(memory,6) : arm ? unchecked((uint)Marshal.ReadInt32(memory,20)) : Marshal.ReadInt64(memory,16);
                if(uid!=geteuid())throw new IOException("PRIVATE_OWNER_REJECTED");
                if((mode&0xf000)!=(directory?0x4000:0x8000))throw new IOException("PRIVATE_KIND_REJECTED");
                if((mode&0x1ff)!=(directory?0x1c0:0x180))throw new IOException("PRIVATE_PERMISSIONS_REJECTED");
                if(!directory&&(links>1||links<0||links==0&&!allowUnlinked))throw new IOException("PRIVATE_LINK_COUNT_REJECTED");
            }
            finally { Marshal.FreeHGlobal(memory); }
        }

        public static void Directory(string path)
        {
            if(!Supported || !Path.IsPathRooted(path))throw new IOException("PRIVATE_PLATFORM_OR_PATH");
            string full=Path.GetFullPath(path);
            for(var next=new DirectoryInfo(full);next!=null;next=next.Parent)
                if(!next.Exists || (next.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("PRIVATE_DIRECTORY_LINK");
            int descriptor=open(full,NoFollow|DirectoryFlag,0);
            if(descriptor<0)throw new IOException("PRIVATE_DIRECTORY_OPEN");
            try { ValidateDescriptor(descriptor,true); } finally { close(descriptor); }
        }

        public static byte[] Read(string path,int maximum)
        {
            Directory(Path.GetDirectoryName(path));
            int descriptor=open(path,NoFollow,0);
            if(descriptor<0)throw new IOException("PRIVATE_FILE_OPEN");
            try
            {
                // An immutable IPC inode can be unlinked by an atomic replacement after open.
                string name=Path.GetFileName(path);bool ipc=name=="control.json"||name=="status.json"||System.Text.RegularExpressions.Regex.IsMatch(name,"^step-[0-9]{4,5}\\.json$");
                ValidateDescriptor(descriptor,false,ipc);
                using(var output=new MemoryStream())
                {
                    var chunk=new byte[8192];int retries=0;
                    while(true){int request=Math.Min(chunk.Length,maximum+1-(int)output.Length);if(request<=0)throw new IOException("PRIVATE_FILE_SIZE");long count=read(descriptor,chunk,(UIntPtr)(uint)request).ToInt64();
                        if(count<0){if(Marshal.GetLastWin32Error()==4&&++retries<5)continue;throw new IOException("PRIVATE_FILE_READ");}
                        if(count==0)break;retries=0;output.Write(chunk,0,(int)count);if(output.Length>maximum)throw new IOException("PRIVATE_FILE_SIZE");}
                    if(output.Length<2)throw new IOException("PRIVATE_FILE_SIZE");return output.ToArray();
                }
            }
            finally{close(descriptor);}
        }

        public static JObject Json(string path,int maximum)
            => JObject.Parse(Encoding.UTF8.GetString(Read(path,maximum)),new JsonLoadSettings{DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error});

        public static void Write(string path,byte[] bytes,int maximum=PacketLimit)
        {
            if(bytes.Length>maximum)throw new IOException("PRIVATE_OUTPUT_TOO_LARGE");
            Directory(Path.GetDirectoryName(path));
            if(File.Exists(path))Read(path,maximum); // Не заменять чужой/открытый ссылкой файл.
            string temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            int create=Mac ? 0x200|0x800 : 0x40|0x80; // O_CREAT|O_EXCL
            int descriptor=open(temporary,1|NoFollow|create,0x180);
            if(descriptor<0)throw new IOException("PRIVATE_OUTPUT_OPEN");
            try
            {
                IntPtr memory=Marshal.AllocHGlobal(Math.Max(1,bytes.Length));
                try
                {
                    // Darwin arm64 open(mode) is variadic: set the empty exclusive file mode through fixed ABI before writing any bytes.
                    if(fchmod(descriptor,0x180)!=0)throw new IOException("PRIVATE_OUTPUT_MODE");
                    ValidateDescriptor(descriptor,false);Marshal.Copy(bytes,0,memory,bytes.Length);int offset=0,retries=0;
                    while(offset<bytes.Length){long count=write(descriptor,IntPtr.Add(memory,offset),(UIntPtr)(uint)(bytes.Length-offset)).ToInt64();if(count<=0){if(count<0&&Marshal.GetLastWin32Error()==4&&++retries<5)continue;throw new IOException("PRIVATE_OUTPUT_WRITE");}offset+=(int)count;retries=0;}
                    if(fsync(descriptor)!=0)throw new IOException("PRIVATE_OUTPUT_SYNC");
                }
                finally{Marshal.FreeHGlobal(memory);close(descriptor);descriptor=-1;}
                if(File.Exists(path))File.Replace(temporary,path,null);else File.Move(temporary,path);
            }
            finally { if(descriptor>=0)close(descriptor);if(File.Exists(temporary))File.Delete(temporary); }
        }
        public static void Json(string path,JObject value)=>Write(path,Encoding.UTF8.GetBytes(value.ToString(Formatting.None)));
    }
}
#endif
