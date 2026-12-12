using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using DevGame.World.Population;
using DevGame.S1.Zone;
using DevGame.S1;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S4.Editor
{
    [InitializeOnLoad]
    public static class S4StartupNavigationProbe72
    {
        const string Key="DevGame.S4.StartupNavigation72.State";
        const string ScenePath="Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity";
        const string RuntimePath="Assets/DevGame/S4/OriginalWorld/original-002/Repairs/territory-height-070/manifest-runtime.json";
        const string SceneSha="0cc571b75250d6521c80c53744671168ea56c185638dc462e1d03832e1e7fd0e";
        const string RuntimeSha="c81e949b990822a98f232df67305647d3ac93f44737579e8626e6c4fae73bc6a";
        [Serializable]sealed class Entry{public string Path;public bool Enabled;}
        [Serializable]sealed class OpenScene{public string Path;public bool Loaded,Active;}
        [Serializable]sealed class Pin{public string Path,Sha;}
        [Serializable]sealed class State
        {
            public string Output,Mode,Phase="enter",Error="",AuthoredPath,PersistentScene,World,SurfaceFailure,FailureScenePath,NavigationError,ExpectedGuardLog;
            public long Deadline,ExitDeadline;public int FirstStartFrame=-1,MeasuredFrame,BuildSceneCount;public bool OptionsEnabled;public int Options;
            public Entry[] BuildEntries;public OpenScene[] OpenScenes;public Pin[] Pins;
            public bool SettingsSnapshotReady,RuntimeStart,NetworkNotListening,Initialized,PropsInitiallyInactive,PropsRead,ExpectedNegative,NavigationSucceeded,DensValidated,LeasesReleased,ShutdownComplete,SettingsRestored,InputsExact;
            public int PropCount,ProfileCount,DenCount,MigrationPointCount,PathCount,PeakResidentScenes,ResidentAtTaskEnd,ResidentAtShutdown,PinsAtStart,PinsAtTaskEnd,PinsAtShutdown,ExpectedGuardLogCount;
            public List<string> RuntimeErrors=new List<string>();
        }
        const string ExpectedFailure="S4_WORLD_PROP_STATIC_COLLISION_DUPLICATE";
        static State state;
        static Task navigationTask;
        static CancellationTokenSource navigationCancellation;
        static IReadOnlyDictionary<string,PopulationProfile> profiles;
        static bool drainStarted;
        static string Project=>Path.GetFullPath(Path.Combine(Application.dataPath,".."));
        static string Repo=>Path.GetFullPath(Path.Combine(Application.dataPath,"../../../.."));
        static string Full(string path)=>Path.Combine(Project,path);
        static string Hash(string path){using(var h=SHA256.Create())using(var f=File.OpenRead(path))return BitConverter.ToString(h.ComputeHash(f)).Replace("-","").ToLowerInvariant();}
        static void Require(bool value,string reason){if(!value)throw new InvalidOperationException(reason);}
        static void NewJson(string path,object value){using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write))using(var w=new StreamWriter(f))w.Write(JsonUtility.ToJson(value,true));}
        static S4StartupNavigationProbe72(){EditorApplication.delayCall+=Resume;}
        static void Resume()
        {
            string json=SessionState.GetString(Key,"");if(string.IsNullOrEmpty(json))return;state=JsonUtility.FromJson<State>(json);Attach();
        }
        static void Attach(){EditorApplication.update-=Tick;EditorApplication.update+=Tick;Application.logMessageReceived-=Log;Application.logMessageReceived+=Log;}
        static void Save(){SessionState.SetString(Key,JsonUtility.ToJson(state));}
        public static void Run()
        {
            try{RunOwned();}
            catch(Exception error)
            {
                if(state!=null&&state.SettingsSnapshotReady){Fail(error);return;}
                // Entry failures must also terminate batch mode; the driver retains its raw snapshots.
                try
                {
                    string output=Environment.GetEnvironmentVariable("DEVGAME_S4_NAVIGATION_PROBE72_OUTPUT");
                    string owned=Path.Combine(Repo,"work/s4-integration/navigation-play72")+Path.DirectorySeparatorChar;
                    if(!string.IsNullOrEmpty(output)&&Path.GetFullPath(output).StartsWith(owned,StringComparison.Ordinal)&&Directory.Exists(output))
                        NewJson(Path.Combine(output,"FAIL.json"),new State{Error=error.ToString(),Phase="ENTRY_FAIL"});
                }
                finally{EditorApplication.Exit(1);}
            }
        }
        static void RunOwned()
        {
            Require(Application.unityVersion=="6000.3.27f1","NAV72_EDITOR_VERSION");var args=Environment.GetCommandLineArgs();
            Require(args.Contains("--s4-world")&&!args.Contains("--s1-server")&&!args.Contains("--s1-client")&&!args.Contains("-quit")&&!args.Contains("--quit"),"NAV72_NO_LOGIN_NO_QUIT_FLAGS");
            Require(!EditorApplication.isPlayingOrWillChangePlaymode&&string.IsNullOrEmpty(SessionState.GetString(Key,"")),"NAV72_ALREADY_ACTIVE");
            for(int i=0;i<SceneManager.sceneCount;i++)Require(!SceneManager.GetSceneAt(i).isDirty,"NAV72_DIRTY_ENTRY_SCENE");
            string output=Path.GetFullPath(Environment.GetEnvironmentVariable("DEVGAME_S4_NAVIGATION_PROBE72_OUTPUT")??"");string owned=Path.Combine(Repo,"work/s4-integration/navigation-play72")+Path.DirectorySeparatorChar;
            Require(output.StartsWith(owned,StringComparison.Ordinal)&&Directory.Exists(output)&&!File.Exists(Path.Combine(output,"RUN.json"))&&!File.Exists(Path.Combine(output,"PROOF.json"))&&!File.Exists(Path.Combine(output,"FAIL.json")),"NAV72_NEW_OWNED_OUTPUT");
            state=new State{Output=output,Mode=Environment.GetEnvironmentVariable("DEVGAME_S4_NAVIGATION_PROBE72_MODE"),Deadline=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()+230000,OptionsEnabled=EditorSettings.enterPlayModeOptionsEnabled,Options=(int)EditorSettings.enterPlayModeOptions,
                BuildEntries=EditorBuildSettings.scenes.Select(s=>new Entry{Path=s.path,Enabled=s.enabled}).ToArray(),OpenScenes=EditorSceneManager.GetSceneManagerSetup().Select(s=>new OpenScene{Path=s.path,Loaded=s.isLoaded,Active=s.isActive}).ToArray()};
            Require(state.Mode=="negative"||state.Mode=="positive","NAV72_MODE_REQUIRED");
            state.Pins=InputPins();foreach(var pin in state.Pins)Require(Hash(Full(pin.Path))==pin.Sha,"NAV72_INPUT_PIN:"+pin.Path);
            foreach(string file in new[]{"EditorBuildSettings.asset","EditorSettings.asset"})File.Copy(Full("ProjectSettings/"+file),Path.Combine(output,file+".before.bytes"));
            state.SettingsSnapshotReady=true;NewJson(Path.Combine(output,"RUN.json"),state);Save();Attach();
            try
            {
                var manifest=JsonUtility.FromJson<S4BootstrapManifest>(File.ReadAllText(Full(RuntimePath)));Require(manifest.BuildScenes.Length==2049&&manifest.BuildScenes.Contains(ScenePath),"NAV72_BUILD_SCENES2049");
                EditorSettings.enterPlayModeOptionsEnabled=false;EditorSettings.enterPlayModeOptions=EnterPlayModeOptions.None;
                EditorBuildSettings.scenes=manifest.BuildScenes.Select(p=>new EditorBuildSettingsScene(p,true)).ToArray();state.BuildSceneCount=manifest.BuildScenes.Length;
                EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);Save();EditorApplication.EnterPlaymode();
            }
            catch(Exception error){Fail(error);}
        }
        static Pin[] InputPins()=>new[]{
            new Pin{Path="Assets/DefaultNetworkPrefabs.asset",Sha="983818c6dbd0429ee97f4a8fdf3c7d888d747819e49100511cb32cf9ff6a2689"},
            new Pin{Path="Assets/DefaultNetworkPrefabs.asset.meta",Sha="8cffb4a09e77ce8205bc873811c36b92afe75d507f8b7d0d715fd6acc97a8959"},
            new Pin{Path="Assets/DevGame/S1/Runtime/S1Game.cs",Sha="1807ddb731b80a3729c1cb49175ca73b514f1baabe9cf88e3a32666a26b612c1"},
            new Pin{Path="Assets/DevGame/S1/Runtime/S1Game.cs.meta",Sha="fdc6b8b3c3c5f9e3428b0d386c3e78926034d5a326e018026c6f2e4cc231a31c"},
            new Pin{Path="Assets/DevGame/S1/Runtime/S4Climate.cs",Sha="202c2346ba35cb38c2455093350c113f2d87cc7d21f4f52f024e5db46e1dbda5"},
            new Pin{Path="Assets/DevGame/S1/Runtime/S4Climate.cs.meta",Sha="7d2160a4251d381e74235ae3194053a396535ee3477f4dc4d385df7216f00a78"},
            new Pin{Path="Assets/DevGame/S1/Runtime/S4PhysicsSpaces.cs",Sha="6b272c599a3f9978f551c5db1bcce1904bd16535c8051d9d479c975169d91dfb"},
            new Pin{Path="Assets/DevGame/S1/Runtime/S4PhysicsSpaces.cs.meta",Sha="693a764dda9760e418118f21deec462a02085b0f5fb6f77dc73bb4cec8d77bb2"},
            new Pin{Path="Assets/DevGame/S1/Runtime/S4PopulationContent.cs",Sha="7ba20eec46fd36a463aef8ba7a1faa65f699d264e7e324c2bc429a6edd7b7bb7"},
            new Pin{Path="Assets/DevGame/S1/Runtime/S4PopulationContent.cs.meta",Sha="4f4641c14feb23e5c7be2ef95827b1b017d02d6148ea7209e659e318c017efaf"},
            new Pin{Path="Assets/DevGame/S1/Runtime/S4SurfaceStreaming.cs",Sha="7028261f7e8729afc0b38e3780303162a553f5076d7dfd2e1ace84e5b9f640dc"},
            new Pin{Path="Assets/DevGame/S1/Runtime/S4SurfaceStreaming.cs.meta",Sha="8ac58d1092722d415aeb27dc9cf42e5c27701ef233e0eb6d341df2129b5bd055"},
            new Pin{Path="Assets/DevGame/S1/Runtime/S4SurfaceTileContent.cs",Sha="ce6c07e999808a084e0d110e0fabf68a54b6c58640df7df7728a8fac3a2e1a9a"},
            new Pin{Path="Assets/DevGame/S1/Runtime/S4SurfaceTileContent.cs.meta",Sha="07705abf43e61501e693eefe0720fca69b81194a78badc538a4c6e9b548cd8c0"},
            new Pin{Path="Assets/DevGame/S1/Runtime/S4WorldBootstrap.cs",Sha="e70cbd6658ba14f66d7e26b4a46a6a3ca090556563a22b22163ee55481a30452"},
            new Pin{Path="Assets/DevGame/S1/Runtime/S4WorldBootstrap.cs.meta",Sha="42164160c54b94e967db4f95ce109ed67eb50e3ca522cee1bd9870266d16b406"},
            new Pin{Path="Assets/DevGame/S1/Runtime/S4WorldPropContent.cs",Sha="5b4730dab5c427402de074a42d0bdd45fd81d757441deaf008594ce52a56f45f"},
            new Pin{Path="Assets/DevGame/S1/Runtime/S4WorldPropContent.cs.meta",Sha="179022a5a5228aae3145cd35c2569a06f1a8ec55c1b3ac77d99b4aa4efa5d212"},
            new Pin{Path="Assets/DevGame/S1/Runtime/S4WorldServicesContent.cs",Sha="acc2ca61d27b14b690e62f237ffd7f3a94417f5119c4f7f970dcdf23260f6fc9"},
            new Pin{Path="Assets/DevGame/S1/Runtime/S4WorldServicesContent.cs.meta",Sha="232e4aba57a3cfd6acca07b01c180131578e48b3d91c6065a674f90a28075842"},
            new Pin{Path="Assets/DevGame/S1/Runtime/S4ZoneHostContent.cs",Sha="b715c611d2865fe1f452861dc2b5f33dab5cd86f7d128b5dab09ab691cdb1688"},
            new Pin{Path="Assets/DevGame/S1/Runtime/S4ZoneHostContent.cs.meta",Sha="4c4e2b65a4ba9ffd488d6060ab831fa74d7f4c8de3de996bee0c2e2cdf8242ce"},
            new Pin{Path="Assets/DevGame/S1/Runtime/ZonePopulationProfiles.cs",Sha="ba2d223c83714d25fdd3b2e596c3ea647ccff59e1facda982e6b6667de2e3a82"},
            new Pin{Path="Assets/DevGame/S1/Runtime/ZonePopulationProfiles.cs.meta",Sha="b5c2b4d48b7fc923d28ef25c7bfe7a31e22c70e6f0a906f7cb2af851e126a10c"},
            new Pin{Path="Assets/DevGame/S1/Server/S1Dedicated.cs",Sha="bdeee5b3c4deadb91054445d7a67ed76f0842abe95bcf7f777e805fa91aef68d"},
            new Pin{Path="Assets/DevGame/S1/Server/S1Dedicated.cs.meta",Sha="e640dff14713bfdb14f94eccda6d247e5d66ea3d62a079d2c1654c0d39f01eae"},
            new Pin{Path="Assets/DevGame/S2/Scenes/ZastavaSurvival.unity",Sha="75257f5c3748f0e65d5def9be809868f886a774d3b480af787e5ebde87bec7a0"},
            new Pin{Path="Assets/DevGame/S2/Scenes/ZastavaSurvival.unity.meta",Sha="d6564fd7e04a80a56207c98bba3e494fbe2e9e78b8964f5f84f3b316c0d6a322"},
            new Pin{Path="Assets/DevGame/S3/Scenes/S3_Meshy.unity",Sha="bf8329b3a8de0e90afb46b41d377d3a52db8e2892f30fcbf7958b5504bee702a"},
            new Pin{Path="Assets/DevGame/S3/Scenes/S3_Meshy.unity.meta",Sha="a8490b230d2f1ac0bcf71da9e89373b407ec0f88f4d6c0b278deca60f8e6180b"},
            new Pin{Path="Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity",Sha="f2e2aea7a6d90bffd0c0c5a016cf9e5bcc09bbe5b38ae9f1a9f347c6cd1c3bc4"},
            new Pin{Path="Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity.meta",Sha="a995196935e57cc0507a25095fbc9cd5fec4bc2ff3bcba81885776df18d42a77"},
            new Pin{Path="Assets/DevGame/S3/Scenes/ZastavaRoleplay.unity",Sha="0d2eaf00cf3451bf08b81b353257f4e99d7dd9f84b798c9b1cebf586be3c7cbe"},
            new Pin{Path="Assets/DevGame/S3/Scenes/ZastavaRoleplay.unity.meta",Sha="e56694a3db5c9bb620dcb9971d6aaccadb6907417f1bd97656f3132a7f5adc2b"},
            new Pin{Path="Assets/DevGame/S3/Scenes/ZastavaRoleplay_VIS_v1.unity",Sha="68cef0668429bd41ff4fd651ffb4347bef9ca89be71b8d69becbe32290c1ea52"},
            new Pin{Path="Assets/DevGame/S3/Scenes/ZastavaRoleplay_VIS_v1.unity.meta",Sha="34c7dcec0f21b4d34e1effe15e1f7924ca9a4b422305f2fb83c8aa685f895ead"},
            new Pin{Path="Assets/DevGame/S4/Editor/DevGame.S4.Editor.asmdef",Sha="d941b3b171650c0714940fefb93aa3840490ad8d6c8ac06389ee192c4fe38a3c"},
            new Pin{Path="Assets/DevGame/S4/Editor/DevGame.S4.Editor.asmdef.meta",Sha="fbbcc00745a3f98af8af4fea7261279df45ea5eced0b23d84de365471f3b0ebe"},
            new Pin{Path="Assets/DevGame/S4/HostBindings/host-072/COMPLETE.json",Sha="5621187f2bee5e6620f96e4f978fdd3ab19f24a908042b26d22343a680e197c5"},
            new Pin{Path="Assets/DevGame/S4/HostBindings/host-072/COMPLETE.json.meta",Sha="3899ec5b8aeb85b703c92c274fa3a00deff4478aab63105090f040e722247520"},
            new Pin{Path="Assets/DevGame/S4/HostContent/host-071/BindingsPlan.json",Sha="68c20f222d8b9631cc179cd8cfe7f25a4f2c7e14d45e285c10db48c5da5d121a"},
            new Pin{Path="Assets/DevGame/S4/HostContent/host-071/BindingsPlan.json.meta",Sha="772131f0b8c04daa0fee9169dcc1d7b32ec31b3c67f4bed638398e018103722a"},
            new Pin{Path="Assets/DevGame/S4/HostContent/host-071/ClimateProfile.json",Sha="c2c7ff76a0535803425754b2dc3c9f0d52a94d66877d2e9c4d182bf554805f56"},
            new Pin{Path="Assets/DevGame/S4/HostContent/host-071/ClimateProfile.json.meta",Sha="45c48234c699a068641c5e36a379de7bf7ca73e6cbe6284eb05062eb93f6c5d4"},
            new Pin{Path="Assets/DevGame/S4/HostContent/host-071/ZoneDefinition.json",Sha="1cac441b52db409399815d01700b328ecae843ceb8bdf9b6fd71302b54459e95"},
            new Pin{Path="Assets/DevGame/S4/HostContent/host-071/ZoneDefinition.json.meta",Sha="75bb0fac1df0f940909edad12ec05cda1b882835ea421cf19d76dd138cfddf7e"},
            new Pin{Path="Assets/DevGame/S4/OriginalWorld/original-002/Repairs/territory-height-070/manifest-runtime.json",Sha="c81e949b990822a98f232df67305647d3ac93f44737579e8626e6c4fae73bc6a"},
            new Pin{Path="Assets/DevGame/S4/OriginalWorld/original-002/Repairs/territory-height-070/manifest-runtime.json.meta",Sha="f97185360e620054c4016ade0b70697abcb14824214463c83c19515cb45a9a45"},
            new Pin{Path="Assets/DevGame/S4/SceneBinding/Editor/S4ZoneHostBindings71.cs",Sha="d5e11aa8e70c8e3d0d2fd64999632c6534045dc1b0c79d5917f706f6ef2da9c5"},
            new Pin{Path="Assets/DevGame/S4/SceneBinding/Editor/S4ZoneHostBindings71.cs.meta",Sha="0c102e93cad7a480d6466ec8a796fde217646ed1a228682bb26ce0b9f82a1c2f"},
            new Pin{Path="Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity",Sha="0cc571b75250d6521c80c53744671168ea56c185638dc462e1d03832e1e7fd0e"},
            new Pin{Path="Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity.meta",Sha="6c82a5b2d6f7798f58d2b6e82f9ebe58ae28ceede05309fec73970c8f7a3f8bd"},
            new Pin{Path="Packages/manifest.json",Sha="c32b3d03e189784db3a3827d1cbd86d6745dc047e506d2680d6162534cc5ba2a"},
            new Pin{Path="Packages/packages-lock.json",Sha="ed094ca22fc9f59f19c668bfd570c7066a2490dfd0463a27f0789e2fd699b68a"}};
        static S1Game Game()=>Resources.FindObjectsOfTypeAll<S1Game>().SingleOrDefault(g=>g!=null&&g.gameObject.scene.IsValid()&&g.gameObject.scene.isLoaded&&g.gameObject.activeInHierarchy);
        static int PinCount(S4SurfaceStreaming surface)
        {
            var field=typeof(S4SurfaceStreaming).GetField("pins",BindingFlags.Instance|BindingFlags.NonPublic);
            Require(field!=null,"NAV72_PIN_COUNTER_FIELD");return ((System.Collections.IDictionary)field.GetValue(surface)).Count;
        }
        static bool PropsInactive()
        {
            var field=typeof(S4WorldPropContent).GetField("active",BindingFlags.Static|BindingFlags.NonPublic);
            Require(field!=null,"NAV72_PROPS_ACTIVE_FIELD");return (S4WorldPropContent)field.GetValue(null)==null;
        }
        static string FailurePath(S4SurfaceStreaming surface)
        {
            var property=typeof(S4SurfaceStreaming).GetProperty("FailureScenePath",BindingFlags.Instance|BindingFlags.Public);
            Require(property!=null,"NAV72_ROOT_FAILURE_PATH_DIAGNOSTIC_REQUIRED");return (string)property.GetValue(surface)??"";
        }
        static void NetworkOff(S1Game game)
        {Require(game!=null&&!game.IsDedicated&&game.S4WorldProfile&&game.Network!=null&&!game.Network.IsListening&&!game.Network.IsClient&&!game.Network.IsServer,"NAV72_NETWORK_MUST_REMAIN_OFF");state.NetworkNotListening=true;}
        static void StartNavigation(S1Game game)
        {
            NetworkOff(game);
            var pipe=typeof(S1Game).GetField("pipeStarted",BindingFlags.Instance|BindingFlags.NonPublic);Require(pipe!=null&&!(bool)pipe.GetValue(game),"NAV72_NO_LAUNCHER_PIPE");
            var bootstrap=game.GetComponent<S4WorldBootstrap>();Require(bootstrap!=null&&!bootstrap.Initialized,"NAV72_AUTHORED_BOOTSTRAP");
            var capture=typeof(S4WorldBootstrap).GetField("authoredScene",BindingFlags.Instance|BindingFlags.NonPublic);Require(capture!=null,"NAV72_CAPTURE_FIELD");var authored=(Scene)capture.GetValue(bootstrap);
            Require(authored.IsValid()&&authored.isLoaded&&authored.path==ScenePath&&game.gameObject.scene.name=="DontDestroyOnLoad","NAV72_ACTUAL_START_CAPTURE_DDOL");
            Require(AssetDatabase.GetAssetPath(bootstrap.OriginalManifest)==RuntimePath&&bootstrap.ExpectedManifestSha256==RuntimeSha,"NAV72_RUNTIME_BINDING");
            state.RuntimeStart=true;state.AuthoredPath=authored.path;state.PersistentScene=game.gameObject.scene.name;state.MeasuredFrame=Time.frameCount;
            Require(PropsInactive(),"NAV72_FRESH_PROCESS_PROPS_ALREADY_PREPARED");state.PropsInitiallyInactive=true;
            var manifest=JsonUtility.FromJson<S4BootstrapManifest>(bootstrap.OriginalManifest.text);var world=Guid.Parse(manifest.Surface.WorldId);state.World=world.ToString("D");
            bootstrap.Initialize(world,true);Require(bootstrap.Initialized&&bootstrap.WorldId==world,"NAV72_BOOTSTRAP_INITIALIZE");state.Initialized=true;
            profiles=ZonePopulationProfiles.Create();state.ProfileCount=profiles.Count;Require(state.ProfileCount==16,"NAV72_ALL16_PROFILES");
            if(state.Mode=="positive")
            {
                var props=game.GetComponent<S4WorldPropContent>();Require(props!=null,"NAV72_PROPS_COMPONENT");state.PropCount=props.Read(game.Network).Count;
                Require(state.PropCount>0&&!PropsInactive(),"NAV72_ACTUAL_PROPS_READ");state.PropsRead=true;
            }
            else Require(PropsInactive(),"NAV72_NEGATIVE_MUST_NOT_READ_PROPS");
            var population=game.GetComponent<S4PopulationContent>();Require(population!=null,"NAV72_POPULATION_COMPONENT");
            state.PinsAtStart=PinCount(bootstrap.Surface);Require(state.PinsAtStart==0,"NAV72_NO_FOREIGN_PINS");
            Require(SynchronizationContext.Current!=null,"NAV72_MAIN_UNITY_CONTEXT_REQUIRED");
            navigationCancellation=new CancellationTokenSource(TimeSpan.FromSeconds(185));state.Phase="navigation";Save();
            // No Task.Run, no fake ready/failure. This is the runtime preflight and its real finally leases.
            navigationTask=population.PrepareNavigationAsync(bootstrap,profiles,navigationCancellation.Token);
        }
        static void Tick()
        {
            if(state==null)return;
            try
            {
                if(state.Phase=="exit"&&!EditorApplication.isPlaying&&!EditorApplication.isPlayingOrWillChangePlaymode){Finish();return;}
                if(state.Phase=="exit")
                {
                    if(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()>state.ExitDeadline){state.Error+="\nNAV72_EXIT_DEADLINE";EditorApplication.update-=Tick;Save();try{NewJson(Path.Combine(state.Output,"FAIL.json"),state);}finally{EditorApplication.Exit(1);}}return;
                }
                if(state.Phase=="drain")
                {
                    var owner=Game();var draining=owner?.GetComponent<S4WorldBootstrap>();
                    if(draining!=null&&(navigationTask==null||navigationTask.IsCompleted)&&draining.IsShutdownComplete)
                    {
                        var loaded=draining.Surface;state.ResidentAtShutdown=loaded==null?0:loaded.ResidentScenes;
                        state.PinsAtShutdown=loaded==null?0:PinCount(loaded);
                        Require(state.ResidentAtShutdown==0&&state.PinsAtShutdown==0,"NAV72_SURFACE_DRAIN_EXACT");state.ShutdownComplete=true;RequestExit();return;
                    }
                    if(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()>state.Deadline){state.Error+="\nNAV72_DRAIN_DEADLINE_INCOMPLETE";RequestExit();}return;
                }
                if(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()>state.Deadline)throw new TimeoutException("NAV72_MAIN_DEADLINE230S");
                if(state.RuntimeErrors.Count>0)throw new InvalidOperationException("NAV72_RUNTIME_ERROR:"+state.RuntimeErrors[0]);
                if(!EditorApplication.isPlaying)return;
                var game=Game();if(game==null||game.Network==null)return;NetworkOff(game);
                if(state.FirstStartFrame<0){state.FirstStartFrame=Time.frameCount;state.Phase="start";Save();return;}
                if(state.Phase=="start"&&Time.frameCount>=state.FirstStartFrame+2)StartNavigation(game);
                var bootstrap=game.GetComponent<S4WorldBootstrap>();var surface=bootstrap?.Surface;
                if(surface!=null)state.PeakResidentScenes=Math.Max(state.PeakResidentScenes,surface.ResidentScenes);
                if(state.Phase=="navigation")
                {
                    Require(navigationTask!=null,"NAV72_UNEXPECTED_DOMAIN_RELOAD_DURING_TASK");
                    if(!navigationTask.IsCompleted)return;
                    Exception failure=null;try{navigationTask.GetAwaiter().GetResult();}catch(Exception error){failure=error;}
                    state.NavigationError=failure?.ToString()??"";state.SurfaceFailure=surface.Failure??"";state.FailureScenePath=FailurePath(surface);
                    state.ResidentAtTaskEnd=surface.ResidentScenes;state.PinsAtTaskEnd=PinCount(surface);state.LeasesReleased=state.PinsAtTaskEnd==state.PinsAtStart;
                    Require(state.LeasesReleased&&state.PeakResidentScenes>0,"NAV72_REAL_STREAMING_AND_LEASE_FINALLY");
                    if(state.Mode=="negative")
                    {
                        Require(failure is InvalidOperationException&&failure.Message=="S4_POPULATION_NAVIGATION_TILE_FAILED"&&state.SurfaceFailure==ExpectedFailure,"NAV72_EXPECTED_ACTUAL_NEGATIVE_GUARD");
                        var scene=SceneManager.GetSceneByPath(state.FailureScenePath);
                        Require(!string.IsNullOrEmpty(state.FailureScenePath)&&scene.IsValid()&&scene.isLoaded&&scene.GetRootGameObjects().Any(r=>r.GetComponentsInChildren<S4SurfaceTileContent>(true).Any(m=>m.Role==S4SurfaceTileRole.Collision)),"NAV72_NEGATIVE_ACTUAL_COLLISION_SCENE");
                        Require(state.ExpectedGuardLogCount==1&&PropsInactive()&&!state.PropsRead,"NAV72_NEGATIVE_LOG_AND_PROPS_GUARD");state.ExpectedNegative=true;
                    }
                    else
                    {
                        Require(failure==null&&state.SurfaceFailure==""&&state.FailureScenePath=="","NAV72_POSITIVE_NAVIGATION_FAILED:"+state.NavigationError);
                        var dens=game.GetComponent<S4PopulationContent>().ReadDens(profiles);state.DenCount=dens.Count;state.MigrationPointCount=dens.Sum(d=>d.Migration.Count);state.PathCount=dens.Sum(d=>d.Migration.Count+(d.Migration.Count>1?1:0));
                        Require(state.DenCount==16&&dens.Select(d=>d.Profile).Distinct().Count()==16&&state.PathCount>0,"NAV72_DENS_AND_COMPLETE_ROUTES");state.DensValidated=true;state.NavigationSucceeded=true;
                    }
                    BeginDrain(game);
                }
            }
            catch(Exception error){Fail(error);}
        }
        static void BeginDrain(S1Game game)
        {
            if(!drainStarted){drainStarted=true;navigationCancellation?.Cancel();game?.GetComponent<S4WorldBootstrap>()?.BeginShutdown();game?.BeginShutdown();}
            state.Phase="drain";Save();
        }
        static void Log(string message,string stack,LogType type)
        {
            if(state==null||type!=LogType.Error&&type!=LogType.Exception&&type!=LogType.Assert)return;
            // Exact Root first-failure diagnostic only; every other error remains fatal.
            var surface=Game()?.GetComponent<S4WorldBootstrap>()?.Surface;
            if(state.Mode=="negative"&&type==LogType.Error&&surface!=null&&surface.Failure==ExpectedFailure)
            {
                string path=FailurePath(surface);
                if(!string.IsNullOrEmpty(path)&&message==ExpectedFailure+" scene="+path&&state.ExpectedGuardLogCount==0){state.ExpectedGuardLogCount++;state.ExpectedGuardLog=message;Save();return;}
            }
            if(state.RuntimeErrors.Count<8)state.RuntimeErrors.Add((message+"\n"+stack).Substring(0,Math.Min(4096,(message+"\n"+stack).Length)));Save();
        }
        static void Fail(Exception error)
        {
            if(state==null){EditorApplication.Exit(1);return;}if(string.IsNullOrEmpty(state.Error))state.Error=error.ToString();
            navigationCancellation?.Cancel();
            if(EditorApplication.isPlaying){BeginDrain(Game());if(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()>state.Deadline)RequestExit();}
            else RequestExit();
        }
        static void RequestExit()
        {
            state.Phase="exit";state.ExitDeadline=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()+10000;Save();
            if(EditorApplication.isPlaying)EditorApplication.ExitPlaymode();else if(!EditorApplication.isPlayingOrWillChangePlaymode)Finish();
        }
        static void Finish()
        {
            EditorApplication.update-=Tick;Application.logMessageReceived-=Log;navigationCancellation?.Dispose();
            try
            {
                EditorBuildSettings.scenes=state.BuildEntries.Select(e=>new EditorBuildSettingsScene(e.Path,e.Enabled)).ToArray();EditorSettings.enterPlayModeOptions= (EnterPlayModeOptions)state.Options;EditorSettings.enterPlayModeOptionsEnabled=state.OptionsEnabled;
                if(state.OpenScenes.Length>0&&state.OpenScenes.All(s=>!string.IsNullOrEmpty(s.Path)))EditorSceneManager.RestoreSceneManagerSetup(state.OpenScenes.Select(s=>new SceneSetup{path=s.Path,isLoaded=s.Loaded,isActive=s.Active}).ToArray());
                else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                foreach(string file in new[]{"EditorBuildSettings.asset","EditorSettings.asset"})File.WriteAllBytes(Full("ProjectSettings/"+file),File.ReadAllBytes(Path.Combine(state.Output,file+".before.bytes")));
                state.SettingsRestored=EditorBuildSettings.scenes.Select(e=>e.path+"|"+e.enabled).SequenceEqual(state.BuildEntries.Select(e=>e.Path+"|"+e.Enabled))&&EditorSettings.enterPlayModeOptionsEnabled==state.OptionsEnabled&&(int)EditorSettings.enterPlayModeOptions==state.Options;
                Require(state.SettingsRestored,"NAV72_SETTINGS_MEMORY_RESTORE");
                foreach(string file in new[]{"EditorBuildSettings.asset","EditorSettings.asset"})Require(Hash(Full("ProjectSettings/"+file))==Hash(Path.Combine(state.Output,file+".before.bytes")),"NAV72_SETTINGS_RAW_RESTORE");
                foreach(var pin in state.Pins)Require(Hash(Full(pin.Path))==pin.Sha,"NAV72_INPUT_AFTER:"+pin.Path);state.InputsExact=true;
            }
            catch(Exception error){state.Error+="\nRESTORE:"+error;}
            if(state.RuntimeErrors.Count>0)state.Error+="\nRuntime errors retained";
            bool outcome=state.Mode=="negative"?state.ExpectedNegative&&!state.NavigationSucceeded&&!state.PropsRead:state.NavigationSucceeded&&state.DensValidated&&state.PropsRead;
            bool ok=string.IsNullOrEmpty(state.Error)&&state.RuntimeStart&&state.NetworkNotListening&&state.Initialized&&state.PropsInitiallyInactive&&outcome&&state.LeasesReleased&&state.ShutdownComplete&&state.SettingsRestored&&state.InputsExact;
            state.Phase=ok?"FOCUSED_PLAY_NAVIGATION_PROOF_NOT_GAME_PASS":"FAIL";Save();
            try{NewJson(Path.Combine(state.Output,ok?"PROOF.json":"FAIL.json"),state);}catch(Exception){ok=false;}
            SessionState.EraseString(Key);EditorApplication.Exit(ok?0:1);
        }
    }
}
