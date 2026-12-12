using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using DevGame.S1;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace DevGame.S4.Editor
{
    [InitializeOnLoad]
    public static class S4BootstrapRuntimeProbe70
    {
        const string Key="DevGame.S4.BootstrapPlay70.State";
        const string ScenePath="Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity";
        const string RuntimePath="Assets/DevGame/S4/OriginalWorld/original-002/Repairs/territory-height-070/manifest-runtime.json";
        const string SceneSha="0cc571b75250d6521c80c53744671168ea56c185638dc462e1d03832e1e7fd0e";
        const string RuntimeSha="c81e949b990822a98f232df67305647d3ac93f44737579e8626e6c4fae73bc6a";
        [Serializable]sealed class Entry{public string Path;public bool Enabled;}
        [Serializable]sealed class OpenScene{public string Path;public bool Loaded,Active;}
        [Serializable]sealed class Pin{public string Path,Sha;}
        [Serializable]sealed class State
        {
            public string Output,Phase="enter",Error="",ActorName,NegativeName,AuthoredPath,PersistentScene,ManifestSha,World;
            public long Deadline,ExitDeadline;public bool SettingsSnapshotReady;public int FirstStartFrame=-1,MeasuredFrame,BuildSceneCount;public bool OptionsEnabled;public int Options;
            public Entry[] BuildEntries;public OpenScene[] OpenScenes;public Pin[] Pins;
            public bool RuntimeStart,NetworkNotListening,NegativeRejected,Initialized,SurfacePhysicsDefault,ActorTransformPreserved,ControllerEnabledPreserved,ActorInSpace,ActorReleased,ShutdownComplete,SettingsRestored,InputsExact;
            public bool HostContentValid,ClimateContentValid,ServicesContentValid,PropsContentValid,PopulationContentValid;
            public int AnomalyCount,ArtifactFieldCount,ChargerCount,ExposureCount,ServiceCount,PropCount,PopulationRoleCount;
            public List<string> RuntimeErrors=new List<string>();
        }
        static State state;
        static string Project=>Path.GetFullPath(Path.Combine(Application.dataPath,".."));
        static string Repo=>Path.GetFullPath(Path.Combine(Application.dataPath,"../../../.."));
        static string Full(string path)=>Path.Combine(Project,path);
        static string Hash(string path){using(var h=SHA256.Create())using(var f=File.OpenRead(path))return BitConverter.ToString(h.ComputeHash(f)).Replace("-","").ToLowerInvariant();}
        static void Require(bool value,string reason){if(!value)throw new InvalidOperationException(reason);}
        static void NewJson(string path,object value){using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write))using(var w=new StreamWriter(f))w.Write(JsonUtility.ToJson(value,true));}
        static S4BootstrapRuntimeProbe70(){EditorApplication.delayCall+=Resume;}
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
                    string output=Environment.GetEnvironmentVariable("DEVGAME_S4_BOOTSTRAP_PROBE70_OUTPUT");
                    string owned=Path.Combine(Repo,"work/s4-integration/bootstrap-play70")+Path.DirectorySeparatorChar;
                    if(!string.IsNullOrEmpty(output)&&Path.GetFullPath(output).StartsWith(owned,StringComparison.Ordinal)&&Directory.Exists(output))
                        NewJson(Path.Combine(output,"FAIL.json"),new State{Error=error.ToString(),Phase="ENTRY_FAIL"});
                }
                finally{EditorApplication.Exit(1);}
            }
        }
        static void RunOwned()
        {
            Require(Application.unityVersion=="6000.3.27f1","PROBE70_EDITOR_VERSION");var args=Environment.GetCommandLineArgs();
            Require(args.Contains("--s4-world")&&!args.Contains("--s1-server")&&!args.Contains("--s1-client")&&!args.Contains("-quit")&&!args.Contains("--quit"),"PROBE70_NO_LOGIN_NO_QUIT_FLAGS");
            Require(!EditorApplication.isPlayingOrWillChangePlaymode&&string.IsNullOrEmpty(SessionState.GetString(Key,"")),"PROBE70_ALREADY_ACTIVE");
            for(int i=0;i<SceneManager.sceneCount;i++)Require(!SceneManager.GetSceneAt(i).isDirty,"PROBE70_DIRTY_ENTRY_SCENE");
            string output=Path.GetFullPath(Environment.GetEnvironmentVariable("DEVGAME_S4_BOOTSTRAP_PROBE70_OUTPUT")??"");string owned=Path.Combine(Repo,"work/s4-integration/bootstrap-play70")+Path.DirectorySeparatorChar;
            Require(output.StartsWith(owned,StringComparison.Ordinal)&&Directory.Exists(output)&&!File.Exists(Path.Combine(output,"RUN.json"))&&!File.Exists(Path.Combine(output,"PROOF.json"))&&!File.Exists(Path.Combine(output,"FAIL.json")),"PROBE70_NEW_OWNED_OUTPUT");
            state=new State{Output=output,Deadline=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()+60000,OptionsEnabled=EditorSettings.enterPlayModeOptionsEnabled,Options=(int)EditorSettings.enterPlayModeOptions,
                BuildEntries=EditorBuildSettings.scenes.Select(s=>new Entry{Path=s.path,Enabled=s.enabled}).ToArray(),OpenScenes=EditorSceneManager.GetSceneManagerSetup().Select(s=>new OpenScene{Path=s.path,Loaded=s.isLoaded,Active=s.isActive}).ToArray()};
            state.ActorName="S4Probe70_actor_"+Guid.NewGuid().ToString("N");state.NegativeName="S4Probe70_negative_"+Guid.NewGuid().ToString("N");
            state.Pins=InputPins();foreach(var pin in state.Pins)Require(Hash(Full(pin.Path))==pin.Sha,"PROBE70_INPUT_PIN:"+pin.Path);
            foreach(string file in new[]{"EditorBuildSettings.asset","EditorSettings.asset"})File.Copy(Full("ProjectSettings/"+file),Path.Combine(output,file+".before.bytes"));
            state.SettingsSnapshotReady=true;NewJson(Path.Combine(output,"RUN.json"),state);Save();Attach();
            try
            {
                var manifest=JsonUtility.FromJson<S4BootstrapManifest>(File.ReadAllText(Full(RuntimePath)));Require(manifest.BuildScenes.Length==2049&&manifest.BuildScenes.Contains(ScenePath),"PROBE70_BUILD_SCENES2049");
                EditorSettings.enterPlayModeOptionsEnabled=false;EditorSettings.enterPlayModeOptions=EnterPlayModeOptions.None;
                EditorBuildSettings.scenes=manifest.BuildScenes.Select(p=>new EditorBuildSettingsScene(p,true)).ToArray();state.BuildSceneCount=manifest.BuildScenes.Length;
                EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);Save();EditorApplication.EnterPlaymode();
            }
            catch(Exception error){Fail(error);}
        }
        static Pin[] InputPins()=>new[]{
            new Pin{Path="Assets/DefaultNetworkPrefabs.asset",Sha="983818c6dbd0429ee97f4a8fdf3c7d888d747819e49100511cb32cf9ff6a2689"},
            new Pin{Path="Assets/DevGame/S2/Scenes/ZastavaSurvival.unity",Sha="75257f5c3748f0e65d5def9be809868f886a774d3b480af787e5ebde87bec7a0"},
            new Pin{Path="Assets/DevGame/S3/Scenes/S3_Meshy.unity",Sha="bf8329b3a8de0e90afb46b41d377d3a52db8e2892f30fcbf7958b5504bee702a"},
            new Pin{Path="Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity",Sha="f2e2aea7a6d90bffd0c0c5a016cf9e5bcc09bbe5b38ae9f1a9f347c6cd1c3bc4"},
            new Pin{Path="Assets/DevGame/S3/Scenes/ZastavaRoleplay.unity",Sha="0d2eaf00cf3451bf08b81b353257f4e99d7dd9f84b798c9b1cebf586be3c7cbe"},
            new Pin{Path="Assets/DevGame/S3/Scenes/ZastavaRoleplay_VIS_v1.unity",Sha="68cef0668429bd41ff4fd651ffb4347bef9ca89be71b8d69becbe32290c1ea52"},
            new Pin{Path=ScenePath,Sha=SceneSha},new Pin{Path=RuntimePath,Sha=RuntimeSha},
            new Pin{Path="Assets/DevGame/S1/Runtime/S1Game.cs",Sha="1807ddb731b80a3729c1cb49175ca73b514f1baabe9cf88e3a32666a26b612c1"},
            new Pin{Path="Assets/DevGame/S1/Runtime/S4WorldBootstrap.cs",Sha="e70cbd6658ba14f66d7e26b4a46a6a3ca090556563a22b22163ee55481a30452"},
            new Pin{Path="Assets/DevGame/S1/Runtime/S4PhysicsSpaces.cs",Sha="6b272c599a3f9978f551c5db1bcce1904bd16535c8051d9d479c975169d91dfb"},
            new Pin{Path="Assets/DevGame/S1/Runtime/S4SurfaceStreaming.cs",Sha="7bb309045a8ae103d5d83733d48073bdd78b9166ecf3da57580a668725d29305"},
            new Pin{Path="Assets/DevGame/S4/Editor/DevGame.S4.Editor.asmdef",Sha="d941b3b171650c0714940fefb93aa3840490ad8d6c8ac06389ee192c4fe38a3c"}};
        static S1Game Game()=>Resources.FindObjectsOfTypeAll<S1Game>().SingleOrDefault(g=>g!=null&&g.gameObject.scene.IsValid()&&g.gameObject.scene.isLoaded&&g.gameObject.activeInHierarchy);
        static void Tick()
        {
            if(state==null)return;
            try
            {
                if(state.Phase=="exit"&&!EditorApplication.isPlaying&&!EditorApplication.isPlayingOrWillChangePlaymode){Finish();return;}
                if(state.Phase=="exit")
                {
                    if(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()>state.ExitDeadline)
                    {
                        state.Error+="\nPROBE70_EXIT_PLAYMODE_DEADLINE10S";
                        EditorApplication.update-=Tick;Save();
                        try{NewJson(Path.Combine(state.Output,"FAIL.json"),state);}
                        finally{EditorApplication.Exit(1);}
                    }
                    return;
                }
                if(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()>state.Deadline)throw new TimeoutException("PROBE70_PLAY_DEADLINE60S");
                if(state.RuntimeErrors.Count>0)throw new InvalidOperationException("PROBE70_RUNTIME_LOG_ERROR:"+state.RuntimeErrors[0]);
                if(!EditorApplication.isPlaying)return;
                var game=Game();if(game==null||game.Network==null)return;
                if(state.FirstStartFrame<0){state.FirstStartFrame=Time.frameCount;state.Phase="start";Save();return;}
                if(state.Phase=="start"&&Time.frameCount>=state.FirstStartFrame+2){Measure(game);state.Phase="drain";Save();}
                if(state.Phase=="drain")
                {
                    var bootstrap=game.GetComponent<S4WorldBootstrap>();if(!bootstrap.IsShutdownComplete)return;
                    state.ShutdownComplete=true;RequestExit();
                }
            }
            catch(Exception error){Fail(error);}
        }
        static void Measure(S1Game game)
        {
            Require(!game.IsDedicated&&game.S4WorldProfile&&!game.Network.IsListening&&!game.Network.IsClient&&!game.Network.IsServer,"PROBE70_NETWORK_MUST_REMAIN_OFF");
            var pipe=typeof(S1Game).GetField("pipeStarted",BindingFlags.Instance|BindingFlags.NonPublic);Require(pipe!=null&&!(bool)pipe.GetValue(game),"PROBE70_LAUNCHER_PIPE_NOT_STARTED");
            var bootstrap=game.GetComponent<S4WorldBootstrap>();Require(bootstrap!=null&&!bootstrap.Initialized,"PROBE70_REAL_UNINITIALIZED_BOOTSTRAP");
            var field=typeof(S4WorldBootstrap).GetField("authoredScene",BindingFlags.Instance|BindingFlags.NonPublic);Require(field!=null,"PROBE70_CAPTURE_FIELD");var authored=(Scene)field.GetValue(bootstrap);
            Require(authored.IsValid()&&authored.isLoaded&&authored.path==ScenePath,"PROBE70_ACTUAL_START_CAPTURE");Require(game.gameObject.scene.IsValid()&&game.gameObject.scene.isLoaded&&game.gameObject.scene.name=="DontDestroyOnLoad"&&game.gameObject.scene.path!=ScenePath,"PROBE70_NGO_PERSISTENT_ROOT");
            Require(AssetDatabase.GetAssetPath(bootstrap.OriginalManifest)==RuntimePath&&bootstrap.ExpectedManifestSha256==RuntimeSha,"PROBE70_AUTHORED_RUNTIME_BINDING");
            state.RuntimeStart=true;state.NetworkNotListening=true;state.AuthoredPath=authored.path;state.PersistentScene=game.gameObject.scene.name;state.MeasuredFrame=Time.frameCount;state.ManifestSha=bootstrap.ExpectedManifestSha256;
            var manifest=JsonUtility.FromJson<S4BootstrapManifest>(bootstrap.OriginalManifest.text);var world=Guid.Parse(manifest.Surface.WorldId);state.World=world.ToString("D");
            var negative=new GameObject(state.NegativeName);negative.transform.SetParent(game.transform,false);negative.AddComponent<BoxCollider>();
            try{bootstrap.Initialize(world,false);throw new InvalidOperationException("PROBE70_NEGATIVE_COLLIDER_NOT_REJECTED");}
            catch(InvalidOperationException error){Require(error.Message=="S4_LEGACY_BOOTSTRAP_COLLISION_PRESENT","PROBE70_WRONG_NEGATIVE_RESULT:"+error.Message);state.NegativeRejected=true;}
            finally{Object.DestroyImmediate(negative);}
            Require(!bootstrap.Initialized,"PROBE70_NEGATIVE_PARTIAL_INITIALIZATION");bootstrap.Initialize(world,false);Require(bootstrap.Initialized&&bootstrap.WorldId==world,"PROBE70_POSITIVE_REAL_INITIALIZE");state.Initialized=true;
            ValidateContent(game,bootstrap,world);
            var spaces=bootstrap.PhysicsSpaces;Require(spaces!=null&&spaces.ForSpace(S4InterestIndex.Surface)==Physics.defaultPhysicsScene,"PROBE70_SURFACE_DEFAULT_PHYSICS");state.SurfacePhysicsDefault=true;
            var actor=new GameObject(state.ActorName);var controller=actor.AddComponent<CharacterController>();actor.transform.position=game.transform.position+new Vector3(.125f,2.25f,.375f);actor.transform.rotation=Quaternion.Euler(0,13,0);
            var position=actor.transform.position;var rotation=actor.transform.rotation;var scale=actor.transform.localScale;
            try
            {
                spaces.BindActor(actor,S4InterestIndex.Surface,false);
                Require(actor.transform.position==position&&Quaternion.Angle(actor.transform.rotation,rotation)<.001f&&actor.transform.localScale==scale,"PROBE70_ACTOR_TRANSFORM_CHANGED");state.ActorTransformPreserved=true;
                Require(controller.enabled,"PROBE70_ENABLED_CONTROLLER_CHANGED");controller.enabled=false;spaces.BindActor(actor,S4InterestIndex.Surface,false);Require(!controller.enabled,"PROBE70_DISABLED_CONTROLLER_CHANGED");state.ControllerEnabledPreserved=true;
                Require(spaces.ActorInSpace(actor,S4InterestIndex.Surface)&&actor.scene==game.gameObject.scene,"PROBE70_ACTOR_SPACE");state.ActorInSpace=true;
                spaces.ReleaseActor(actor);Require(!spaces.ActorInSpace(actor,S4InterestIndex.Surface),"PROBE70_RELEASE_ACTOR");state.ActorReleased=true;
            }
            finally{spaces.ReleaseActor(actor);Object.DestroyImmediate(actor);}
            bootstrap.BeginShutdown();game.BeginShutdown();Require(!game.Network.IsListening,"PROBE70_NO_NETWORK_LISTEN_AFTER_INITIALIZE");
        }
        static void ValidateContent(S1Game game,S4WorldBootstrap bootstrap,Guid world)
        {
            var host=game.GetComponent<S4ZoneHostContent>();Require(host!=null,"CONTENT71_HOST_COMPONENT");
            var definition=host.ReadDefinition();var zone=host.CreateZone(world,1u,0);zone.Validate();
            Require(definition.Fields.All(f=>f.Items!=null&&f.Items.Count==0),"CONTENT71_NO_AUTHORED_ITEM_STOCKS");
            state.AnomalyCount=definition.Anomalies.Length;state.ArtifactFieldCount=definition.Fields.Length;
            Require(host.PoweredChargers!=null&&host.PoweredChargers.Length>0&&host.ExposureVolumes!=null&&host.ExposureVolumes.Length>0,"CONTENT71_AUTHORED_CHARGERS_EXPOSURES");
            foreach(var collider in host.PoweredChargers)
                Require(collider!=null&&collider.enabled&&collider.isTrigger&&collider.gameObject.activeInHierarchy&&collider.gameObject.scene.GetPhysicsScene()==Physics.defaultPhysicsScene,"CONTENT71_CHARGER_BINDING");
            foreach(var volume in host.ExposureVolumes)
                Require(volume!=null&&volume.Volume!=null&&volume.Volume.enabled&&volume.Volume.isTrigger&&volume.Volume.gameObject.activeInHierarchy&&volume.Volume.gameObject.scene.GetPhysicsScene()==Physics.defaultPhysicsScene&&
                    float.IsFinite(volume.RadiationPerSecond)&&volume.RadiationPerSecond>=0&&float.IsFinite(volume.PsiPerSecond)&&volume.PsiPerSecond>=0&&volume.RadiationPerSecond+volume.PsiPerSecond>0,"CONTENT71_EXPOSURE_BINDING");
            state.ChargerCount=host.PoweredChargers.Length;state.ExposureCount=host.ExposureVolumes.Length;state.HostContentValid=true;
            var climateSettings=host.ReadClimate();var climate=S4ClimateRules.Create(world,1u,climateSettings);S4ClimateRules.Sample(climate,climateSettings,0,0,0);state.ClimateContentValid=true;
            var services=game.GetComponent<S4WorldServicesContent>();Require(services!=null,"CONTENT71_SERVICES_COMPONENT");services.Prepare(bootstrap);
            state.ServiceCount=services.ReadServices().Count;Require(state.ServiceCount==18&&services.ReadTerritories().Count==6&&services.ReadArrivals().Count==3,"CONTENT71_SERVICES_COUNTS");state.ServicesContentValid=true;
            var props=game.GetComponent<S4WorldPropContent>();Require(props!=null,"CONTENT71_PROPS_COMPONENT");state.PropCount=props.Read(game.Network).Count;Require(state.PropCount>0,"CONTENT71_PROPS_COUNT");state.PropsContentValid=true;
            var population=game.GetComponent<S4PopulationContent>();Require(population!=null,"CONTENT71_POPULATION_COMPONENT");state.PopulationRoleCount=population.ReadRoles(DevGame.S1.Zone.ZonePopulationProfiles.Create(),game.Network).Count;
            Require(state.PopulationRoleCount==16&&!game.Network.IsListening&&!game.Network.IsClient&&!game.Network.IsServer,"CONTENT71_ROLES_NETWORK_OFF");state.PopulationContentValid=true;
        }
        static void Log(string message,string stack,LogType type)
        {
            if(state==null||type!=LogType.Error&&type!=LogType.Exception&&type!=LogType.Assert||state.RuntimeErrors.Count>=8)return;
            state.RuntimeErrors.Add((message+"\n"+stack).Substring(0,Math.Min(4096,(message+"\n"+stack).Length)));Save();
        }
        static void Fail(Exception error)
        {
            if(state==null){EditorApplication.Exit(1);return;}if(string.IsNullOrEmpty(state.Error))state.Error=error.ToString();
            try
            {
                var game=Game();var bootstrap=game==null?null:game.GetComponent<S4WorldBootstrap>();
                foreach(var go in Resources.FindObjectsOfTypeAll<GameObject>().Where(g=>g!=null&&g.scene.IsValid()&&(g.name==state.ActorName||g.name==state.NegativeName)).ToArray())
                {bootstrap?.PhysicsSpaces?.ReleaseActor(go);Object.DestroyImmediate(go);}
                bootstrap?.BeginShutdown();game?.BeginShutdown();
            }
            catch(Exception cleanup){state.Error+="\nCLEANUP:"+cleanup;}
            RequestExit();
        }
        static void RequestExit()
        {
            state.Phase="exit";state.ExitDeadline=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()+10000;Save();
            if(EditorApplication.isPlaying)EditorApplication.ExitPlaymode();else if(!EditorApplication.isPlayingOrWillChangePlaymode)Finish();
        }
        static void Finish()
        {
            EditorApplication.update-=Tick;Application.logMessageReceived-=Log;
            try
            {
                EditorBuildSettings.scenes=state.BuildEntries.Select(e=>new EditorBuildSettingsScene(e.Path,e.Enabled)).ToArray();EditorSettings.enterPlayModeOptions= (EnterPlayModeOptions)state.Options;EditorSettings.enterPlayModeOptionsEnabled=state.OptionsEnabled;
                if(state.OpenScenes.Length>0&&state.OpenScenes.All(s=>!string.IsNullOrEmpty(s.Path)))EditorSceneManager.RestoreSceneManagerSetup(state.OpenScenes.Select(s=>new SceneSetup{path=s.Path,isLoaded=s.Loaded,isActive=s.Active}).ToArray());
                else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                foreach(string file in new[]{"EditorBuildSettings.asset","EditorSettings.asset"})File.WriteAllBytes(Full("ProjectSettings/"+file),File.ReadAllBytes(Path.Combine(state.Output,file+".before.bytes")));
                state.SettingsRestored=EditorBuildSettings.scenes.Select(e=>e.path+"|"+e.enabled).SequenceEqual(state.BuildEntries.Select(e=>e.Path+"|"+e.Enabled))&&EditorSettings.enterPlayModeOptionsEnabled==state.OptionsEnabled&&(int)EditorSettings.enterPlayModeOptions==state.Options;
                Require(state.SettingsRestored,"PROBE70_SETTINGS_MEMORY_RESTORE");
                foreach(string file in new[]{"EditorBuildSettings.asset","EditorSettings.asset"})Require(Hash(Full("ProjectSettings/"+file))==Hash(Path.Combine(state.Output,file+".before.bytes")),"PROBE70_SETTINGS_RAW_RESTORE");
                foreach(var pin in state.Pins)Require(Hash(Full(pin.Path))==pin.Sha,"PROBE70_INPUT_AFTER:"+pin.Path);state.InputsExact=true;
            }
            catch(Exception error){state.Error+="\nRESTORE:"+error;}
            if(state.RuntimeErrors.Count>0)state.Error+="\nRuntime errors retained";
            bool ok=string.IsNullOrEmpty(state.Error)&&state.RuntimeStart&&state.NetworkNotListening&&state.NegativeRejected&&state.Initialized&&state.SurfacePhysicsDefault&&state.ActorTransformPreserved&&state.ControllerEnabledPreserved&&state.ActorInSpace&&state.ActorReleased&&state.ShutdownComplete&&state.SettingsRestored&&state.InputsExact&&state.HostContentValid&&state.ClimateContentValid&&state.ServicesContentValid&&state.PropsContentValid&&state.PopulationContentValid;
            state.Phase=ok?"FOCUSED_PLAY_BOOTSTRAP_PROOF_NOT_GAME_PASS":"FAIL";Save();
            try{NewJson(Path.Combine(state.Output,ok?"PROOF.json":"FAIL.json"),state);}catch(Exception){ok=false;}
            SessionState.EraseString(Key);EditorApplication.Exit(ok?0:1);
        }
    }
}
