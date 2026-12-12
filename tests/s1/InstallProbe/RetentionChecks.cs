using System.Text;
using System.Text.Json;
using DevGame.Launcher;

internal static class RetentionChecks
{
    [System.Runtime.InteropServices.DllImport("libc",EntryPoint="link",SetLastError=true)]
    private static extern int Link(string source,string destination);
    internal static void Run()
    {
        var root=Path.Combine(OperatingSystem.IsMacOS()?"/private/tmp":Path.GetTempPath(),"devgame-retention-"+Guid.NewGuid().ToString("N"));
        var hash=new string('a',64);var now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var context=new ReleaseContext("new",hash,new("p","s2","r",hash,hash),new("macos","arm64"),new Dictionary<string,string>(),Array.Empty<string>(),now+300,now,10,new Uri("http://127.0.0.1/"),allowDevelopmentLoopback:true);
        var store=new InstallStore(root,()=>context);var states=new List<InstallState>();var artifacts=new List<string>();int checks=0;
        void Check(bool value,string name){if(!value)throw new Exception(name);Console.WriteLine("PASS retention "+name);checks++;}
        InstallState Add(int sequence)
        {
            var artifact=sequence.ToString("x64");artifacts.Add(artifact);
            var raw=JsonSerializer.SerializeToUtf8Bytes(new{release_id="r"+sequence,sequence,variants=new[]{new{artifact=new{sha256=artifact}}}});
            var payload=InstallCheck.Hash(raw);var version="v-"+payload+"-"+Guid.NewGuid().ToString("N");
            var folder=Path.Combine(root,"versions",version);InstallDisk.CreatePrivate(folder);InstallDisk.CreatePrivate(Path.Combine(folder,"tree"));
            File.WriteAllText(Path.Combine(folder,"tree","client"),"synthetic");
            var envelope=JsonSerializer.SerializeToUtf8Bytes(new{key_id="test",payload=Convert.ToBase64String(raw).TrimEnd('=').Replace('+','-').Replace('/','_')});
            File.WriteAllBytes(Path.Combine(folder,"manifest.json"),envelope);
            InstallDisk.Write(Path.Combine(root,"identities",InstallCheck.Hash(Encoding.UTF8.GetBytes("r"+sequence))+".json"),new InstallIdentity("r"+sequence,payload,sequence,"test"));
            File.WriteAllText(Path.Combine(root,"partials",artifact+".part"),"archive");File.WriteAllText(Path.Combine(root,"partials",artifact+".part.json"),"metadata");
            var state=new InstallState("r"+sequence,payload,sequence,version,artifact,InstallCheck.Hash(envelope));states.Add(state);return state;
        }
        try
        {
            for(int i=1;i<=6;i++)Add(i);
            InstallDisk.Write(Path.Combine(root,"state.json"),states[5]);InstallDisk.Write(Path.Combine(root,"committed.json"),states[5]);InstallDisk.Write(Path.Combine(root,"ready.json"),states[3]);
            var unknown=Path.Combine(root,"versions","unknown-wip");InstallDisk.CreatePrivate(unknown);File.WriteAllText(Path.Combine(unknown,"source"),"preserve");
            var resumable=Path.Combine(root,"partials",new string('f',64)+".part");File.WriteAllText(resumable,"partial");
            var leasePath=Path.Combine(root,"leases",states[0].Version+".lock");File.WriteAllText(leasePath,"");
            using(var busy=new FileStream(leasePath,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var gate=InstallDisk.RootLock(root))store.CollectObsolete(CancellationToken.None);
            bool Exists(int i)=>Directory.Exists(Path.Combine(root,"versions",states[i].Version));
            Check(Exists(5)&&Exists(4)&&Exists(3)&&Exists(0),"current predecessor ready and leased versions retained");
            Check(!Exists(1)&&!Exists(2),"obsolete immutable versions removed");
            Check(File.Exists(Path.Combine(root,"partials",artifacts[0]+".part"))&&!File.Exists(Path.Combine(root,"partials",artifacts[1]+".part")),"leased archive preserved obsolete archive removed");
            Check(File.Exists(resumable)&&Directory.Exists(unknown),"unknown WIP and resumable archive preserved");
            Check(Directory.GetFiles(Path.Combine(root,"identities")).Length==6,"antirollback identities retained");
            var future=Add(9);
            using(var gate=InstallDisk.RootLock(root))store.CollectObsolete(CancellationToken.None);
            Check(Directory.Exists(Path.Combine(root,"versions",future.Version))&&File.Exists(Path.Combine(root,"partials",future.ArtifactSha256+".part")),"future version and its archive preserved");
            var pending=Add(3);InstallDisk.Write(Path.Combine(root,"pending.json"),pending);
            using(var gate=InstallDisk.RootLock(root))store.CollectObsolete(CancellationToken.None);
            Check(Directory.Exists(Path.Combine(root,"versions",pending.Version)),"pending version preserved");
            File.Delete(Path.Combine(root,"pending.json"));
            using(var gate=InstallDisk.RootLock(root))
            {
                try{using var duplicate=InstallDisk.RootLock(root);throw new Exception("concurrent root accepted");}
                catch(InstallException e) when(e.Code=="INSTALL_BUSY"){Check(true,"concurrent installer excluded by root lock");}
            }
            // Link traversal is rejected before any deletion in the candidate tree.
            var stale=Add(2);var outside=Path.Combine(root,"outside");File.WriteAllText(outside,"do not delete");
            File.CreateSymbolicLink(Path.Combine(root,"versions",stale.Version,"tree","link"),outside);
            try{using var gate=InstallDisk.RootLock(root);store.CollectObsolete(CancellationToken.None);throw new Exception("link accepted");}
            catch(InstallException e) when(e.Code=="INSTALL_SYMLINK"){Check(File.ReadAllText(outside)=="do not delete","symlink rejected without following target");}
            File.Delete(Path.Combine(root,"versions",stale.Version,"tree","link"));
            if(OperatingSystem.IsMacOS())
            {
                var hardlink=Path.Combine(root,"versions",stale.Version,"tree","hardlink");
                if(Link(outside,hardlink)!=0)throw new Exception("hardlink fixture failed");
                try{using var gate=InstallDisk.RootLock(root);store.CollectObsolete(CancellationToken.None);throw new Exception("hardlink accepted");}
                catch(InstallException e) when(e.Code=="INSTALL_HARDLINK"){Check(File.ReadAllText(outside)=="do not delete","hardlink rejected by complete tree preflight");}
            }
            Console.WriteLine("retention_checks="+checks);
        }
        finally{Directory.Delete(root,true);}
    }
}
