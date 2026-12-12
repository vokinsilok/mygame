using System.Security.Cryptography;
using System.Text;

namespace DevGame.Launcher;

internal static class InstallArchive
{
    private static byte[] Header(ReleaseFile row)
    {
        var header=new byte[512];var name=row.Path;var prefix="";
        if(name.Length>100)
        {
            // Publisher Python USTAR выбирает первый подходящий split слева, не последний.
            var split=name.IndexOf('/');
            while(split>=0 && (split>155||name.Length-split-1>100))split=name.IndexOf('/',split+1);
            InstallCheck.Require(split>0,"USTAR_PATH");prefix=name[..split];name=name[(split+1)..];
        }
        static void Text(byte[] h,int offset,string value)=>Encoding.ASCII.GetBytes(value).CopyTo(h,offset);
        static void Octal(byte[] h,int offset,int size,long value)
        {var s=Convert.ToString(value,8);InstallCheck.Require(s.Length<size,"TAR_NUMBER");Text(h,offset,s.PadLeft(size-1,'0'));}
        Text(header,0,name);Octal(header,100,8,row.Mode);Octal(header,108,8,0);Octal(header,116,8,0);Octal(header,124,12,row.Size);Octal(header,136,12,0);
        Array.Fill(header,(byte)' ',148,8);header[156]=(byte)'0';Text(header,257,"ustar\0"+"00");Text(header,345,prefix);
        Text(header,148,Convert.ToString(header.Sum(x=>(long)x),8).PadLeft(6,'0')+"\0 ");return header;
    }
    internal static async Task<(long Size,string Hash)> HashAsync(string path,CancellationToken token)
    {
        InstallDisk.Guard(path);using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.Asynchronous|FileOptions.SequentialScan);
        InstallDisk.SingleLink(file);
        var buffer=new byte[65536];long size=0;int n;
        while((n=await file.ReadAsync(buffer,token))!=0){size+=n;hash.AppendData(buffer.AsSpan(0,n));}
        return(size,Convert.ToHexStringLower(hash.GetHashAndReset()));
    }
    internal static async Task ExtractAsync(string archive,string tree,ReleaseVariant variant,CancellationToken token)
    {
        InstallDisk.Guard(archive);InstallDisk.Guard(tree);Directory.CreateDirectory(tree);
        var verified=await HashAsync(archive,token);InstallCheck.Require(verified.Size==variant.Artifact.Size&&verified.Hash==variant.Artifact.Sha256,"ARTIFACT_DIGEST");
        await using var file=new FileStream(archive,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.Asynchronous|FileOptions.SequentialScan);
        var header=new byte[512];var buffer=new byte[65536];long dataEnd=0;
        foreach(var row in variant.Files)
        {
            token.ThrowIfCancellationRequested();await Exact(file,header,token);
            InstallCheck.Require(header[156]==(byte)'0',"TAR_TYPE"); // Проверяется до чтения любого declared extension body.
            InstallCheck.Require(header.SequenceEqual(Header(row)),"TAR_HEADER");
            var target=InstallDisk.Below(tree,row.Path);Directory.CreateDirectory(Path.GetDirectoryName(target)!);InstallDisk.Guard(target);
            using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,FileOptions.Asynchronous|FileOptions.SequentialScan))
            {
                long remaining=row.Size;
                while(remaining>0){int n=(int)Math.Min(buffer.Length,remaining);await Exact(file,buffer.AsMemory(0,n),token);hash.AppendData(buffer.AsSpan(0,n));await output.WriteAsync(buffer.AsMemory(0,n),token);remaining-=n;}
                if(!OperatingSystem.IsWindows())File.SetUnixFileMode(target,(UnixFileMode)row.Mode);
                await output.FlushAsync(token);output.Flush(true);
            }
            InstallCheck.Require(Convert.ToHexStringLower(hash.GetHashAndReset())==row.Sha256,"FILE_DIGEST");
            var padding=(int)((512-row.Size%512)%512);await Exact(file,buffer.AsMemory(0,padding),token);InstallCheck.Require(buffer.AsSpan(0,padding).IndexOfAnyExcept((byte)0)<0,"TAR_PADDING");
            dataEnd+=512+row.Size+padding;
        }
        var expectedSize=((dataEnd+1024+10239)/10240)*10240;var trailer=variant.Artifact.Size-dataEnd;
        InstallCheck.Require(variant.Artifact.Size==expectedSize&&trailer is >=1024 and <=10752,"TAR_SIZE");
        await Exact(file,buffer.AsMemory(0,(int)trailer),token);InstallCheck.Require(buffer.AsSpan(0,(int)trailer).IndexOfAnyExcept((byte)0)<0,"TAR_TRAILER");
        InstallCheck.Require(await file.ReadAsync(buffer.AsMemory(0,1),token)==0,"TAR_EXTRA");
        // Persist имена и mode перед тем, как staging становится кандидатом activation.
        foreach(var directory in Directories(tree).OrderByDescending(x=>x.Length))InstallDisk.FlushDirectory(directory);
        InstallDisk.FlushDirectory(tree);
    }
    private static async Task Exact(Stream stream,Memory<byte> buffer,CancellationToken token)
    {
        try{await stream.ReadExactlyAsync(buffer,token);}
        catch(EndOfStreamException e){throw new InstallException("TAR_TRUNCATED","Архив оборван",e);}
    }
    private static List<string> Directories(string root)
    {
        var result=new List<string>();var pending=new Stack<string>();pending.Push(root);
        while(pending.Count>0)
        {
            var directory=pending.Pop();InstallDisk.Guard(directory);
            foreach(var item in Directory.EnumerateFileSystemEntries(directory))
            {InstallDisk.Guard(item);if(Directory.Exists(item)){result.Add(item);pending.Push(item);}}
        }
        return result;
    }
    internal static async Task VerifyTreeAsync(string tree,ReleaseVariant variant,CancellationToken token)
    {
        InstallDisk.Guard(tree);InstallCheck.Require(Directory.Exists(tree),"INSTALL_MISSING");
        var signed=variant.Files.Select(f=>f.Path).Order(StringComparer.Ordinal).ToArray();
        var actual=new HashSet<string>(StringComparer.Ordinal);var pending=new Stack<string>();pending.Push(tree);
        while(pending.Count>0)
        {
            var directory=pending.Pop();InstallDisk.Guard(directory);
            foreach(var p in Directory.EnumerateFileSystemEntries(directory))
            {
                token.ThrowIfCancellationRequested();InstallDisk.Guard(p);
                var relative=Path.GetRelativePath(tree,p).Replace(Path.DirectorySeparatorChar,'/');
                if(Directory.Exists(p))
                {
                    var prefix=relative+"/";var index=Array.BinarySearch(signed,prefix,StringComparer.Ordinal);if(index<0)index=~index;
                    InstallCheck.Require(index<signed.Length&&signed[index].StartsWith(prefix,StringComparison.Ordinal),"INSTALLED_INVENTORY");pending.Push(p);
                }
                else{InstallCheck.Require(actual.Count<signed.Length,"INSTALLED_INVENTORY");actual.Add(relative);}
            }
        }
        InstallCheck.Require(actual.SetEquals(variant.Files.Select(f=>f.Path)),"INSTALLED_INVENTORY");
        foreach(var row in variant.Files)
        {
            var path=InstallDisk.Below(tree,row.Path);var result=await HashAsync(path,token);
            InstallCheck.Require(result.Size==row.Size&&result.Hash==row.Sha256,"INSTALLED_DIGEST");
            if(!OperatingSystem.IsWindows())InstallCheck.Require((int)File.GetUnixFileMode(path)==row.Mode,"INSTALLED_MODE");
        }
    }
}
