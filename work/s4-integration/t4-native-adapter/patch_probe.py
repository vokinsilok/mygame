from pathlib import Path
p=Path(__file__).resolve().parent/'proposed/apps/unity/DevGame/Assets/DevGame/S3/Verification/S3GameplayProbe.cs'
s=p.read_text()
def change(old,new):
 global s
 assert old in s,old[:90]
 s=s.replace(old,new,1)
change('        static bool Enabled()','''        static bool S4Qa=>S1Game.Version=="s4.0.0-dev"&&S1Game.NetworkProtocol==205;
        static bool SupportedQaProfile=>S4Qa||S1Game.Version=="s3.0.0-dev"&&S1Game.NetworkProtocol==204;
        static string QaCommon=>S4Qa?"http://127.0.0.1:5380":"http://127.0.0.1:5280";
        static bool Enabled()''')
change('return S3PrivateFiles.Supported && Env("DEVGAME_SYNTHETIC_TEST")','return SupportedQaProfile&&S3PrivateFiles.Supported && Env("DEVGAME_SYNTHETIC_TEST")')
change('&& Env("DEVGAME_COMMON_URL")=="http://127.0.0.1:5280" && flags.Contains("--s3-gameplay-probe")','&& Env("DEVGAME_COMMON_URL")==QaCommon && flags.Contains("--s3-gameplay-probe")\n                && (!S4Qa||flags.Contains("--s4-world")&&flags.Contains("--s4-qa-adapter"))')
change('(int?)config["common_port"]!=5280||(int?)config["world_port"]!=7977','(int?)config["common_port"]!=(S4Qa?5380:5280)||(int?)config["world_port"]!=(S4Qa?8077:7977)')
change('Text(envelope,"profile_version")!="s3.0.0-dev"\n                ||game.Network.NetworkConfig.ProtocolVersion!=204','Text(envelope,"profile_version")!=S1Game.Version\n                ||!SupportedQaProfile||game.S4WorldProfile!=S4Qa||game.Network.NetworkConfig.ProtocolVersion!=S1Game.NetworkProtocol')
change('        void Fail(string reason){failure=reason;status=reason;complete=true;stopped=true;Neutral();}','        void Fail(string reason){failure=reason;status=reason;complete=true;stopped=true;StopVehicleInput();Neutral();}')
change('        void Finish(string result){status=result;complete=true;Neutral();WriteStep();}','        void Finish(string result){status=result;complete=true;StopVehicleInput();Neutral();WriteStep();}')
change('        void Receive(JObject value)','''        bool vehicleInputOwned;
        double vehicleInputUntil;
        JObject vehicleInputEvidence;
        S4WorldBootstrap movementBootstrap;string movementManifest="";S4SurfaceManifest movementSurface;
        [Serializable]sealed class ProbeWorldBounds{public S4SurfaceManifest Surface;}
        void StopVehicleInput(){if(vehicleInputOwned){try{game?.Presentation?.StopDiagnosticVehicleInput();}finally{vehicleInputOwned=false;}}}
        bool MovementTargetInside(float x,float z)
        {
            if(!S4Qa)return Math.Abs(x)<=10000&&Math.Abs(z)<=10000;
            var bootstrap=game.GetComponent<S4WorldBootstrap>();if(bootstrap==null||!bootstrap.Initialized||bootstrap.Stopping||bootstrap.OriginalManifest==null)return false;
            if(movementBootstrap!=bootstrap||movementManifest!=bootstrap.ManifestSha256)
            {
                movementSurface=JsonUtility.FromJson<ProbeWorldBounds>(bootstrap.OriginalManifest.text)?.Surface;
                if(movementSurface==null||movementSurface.WorldId!=server||movementSurface.Columns!=32||movementSurface.Rows!=32||movementSurface.TileMeters!=640||!float.IsFinite(movementSurface.Origin.x)||!float.IsFinite(movementSurface.Origin.y))throw new IOException("S4_WORLD_BOUNDS_INVALID");
                movementBootstrap=bootstrap;movementManifest=bootstrap.ManifestSha256;
            }
            return x>=movementSurface.Origin.x&&x<movementSurface.Origin.x+movementSurface.Columns*movementSurface.TileMeters&&z>=movementSurface.Origin.y&&z<movementSurface.Origin.y+movementSurface.Rows*movementSurface.TileMeters;
        }
        float VehicleNumber(string key,float minimum,float maximum)
        {
            var token=command[key];if(token==null||token.Type!=JTokenType.Float&&token.Type!=JTokenType.Integer)throw new IOException("VEHICLE_INPUT_NUMBER_REQUIRED");float value=(float)token;if(!float.IsFinite(value)||value<minimum||value>maximum)throw new IOException("VEHICLE_INPUT_RANGE");return value;
        }
        void VehicleInputCommand(string kind)
        {
            if(!S4Qa||!Environment.GetCommandLineArgs().Contains("--s4-probe-vehicle-input")||game.Presentation==null)throw new IOException("VEHICLE_PROBE_DISABLED");
            string[] keys=kind=="vehicle-input"?new[]{"purpose","run_id","server_id","sequence","expected_owner","expires_unix_seconds","kind","throttle","steer","brake","collective","pitch","roll","seconds"}:new[]{"purpose","run_id","server_id","sequence","expected_owner","expires_unix_seconds","kind"};
            if(command.Properties().Any(p=>!keys.Contains(p.Name)))throw new IOException("VEHICLE_INPUT_FIELDS_REJECTED");
            if(kind!="vehicle-input")
            {game.Presentation.StopDiagnosticVehicleInput();vehicleInputEvidence=game.Presentation.ReadDiagnosticVehicleInput();Finish("vehicle_input_stopped");return;}
            if(!submitted)
            {
                float throttle=VehicleNumber("throttle",-1,1),steer=VehicleNumber("steer",-1,1),brake=VehicleNumber("brake",0,1),collective=VehicleNumber("collective",0,1),pitch=VehicleNumber("pitch",-1,1),roll=VehicleNumber("roll",-1,1),seconds=VehicleNumber("seconds",.01f,29);
                if(seconds>deadline-Time.realtimeSinceStartupAsDouble-.01)throw new IOException("VEHICLE_INPUT_DEADLINE");
                if(!game.Presentation.TryDiagnosticVehicleInput(throttle,steer,brake,collective,pitch,roll,seconds)){vehicleInputEvidence=game.Presentation.ReadDiagnosticVehicleInput();Finish("vehicle_input_not_granted");return;}
                vehicleInputOwned=true;submitted=true;vehicleInputUntil=Time.realtimeSinceStartupAsDouble+seconds;status="vehicle_input_queued";
            }
            var state=game.Presentation.ReadDiagnosticVehicleInput();vehicleInputEvidence=state;
            if((bool?)state["input_active"]!=true){Finish("vehicle_input_interrupted");return;}
            if(Time.realtimeSinceStartupAsDouble>=vehicleInputUntil)
            {
                game.Presentation.StopDiagnosticVehicleInput();vehicleInputEvidence=game.Presentation.ReadDiagnosticVehicleInput();
                Finish(((ulong?)vehicleInputEvidence["wire_packets_sent"]??0)>0?"vehicle_input_completed":"vehicle_input_not_sent");return;
            }
            status=((ulong?)state["wire_packets_sent"]??0)>0?"vehicle_input_wire_sent_without_ack":"vehicle_input_queued";
        }
        JObject ContentReadiness()
        {
            var bootstrap=game?.GetComponent<S4WorldBootstrap>();var result=new JObject{["profile_s4"]=S4Qa,["bootstrap_initialized"]=bootstrap?.Initialized??false};if(!S4Qa||bootstrap==null||!bootstrap.Initialized||player?.Avatar==null)return result;
            string space=player.S4WorldSpace.Value.ToString();result["space"]=space;result["revision"]=bootstrap.Revision;result["manifest_sha256"]=bootstrap.ManifestSha256;result["stopping"]=bootstrap.Stopping;result["collision_ready_at_owner"]=bootstrap.CollisionReady(space,player.Avatar.Position.Value,.5f);
            var surface=bootstrap.Surface;result["surface_resident_scenes"]=surface?.ResidentScenes??0;result["surface_failure"]=surface?.Failure??"";result["navigation_ready_at_owner"]=space==S4InterestIndex.Surface&&surface!=null&&surface.IsNavigationReady(player.Avatar.Position.Value,.5f);return result;
        }
        void Receive(JObject value)''')
change('            string kind=Text(command,"kind");\n            if(kind=="snapshot")','            string kind=Text(command,"kind");\n            if(kind=="vehicle-input"||kind=="vehicle-stop"||kind=="stop"){VehicleInputCommand(kind);return;}\n            if(kind=="snapshot")')
change('Math.Abs(x)>10000||Math.Abs(z)>10000','!MovementTargetInside(x,z)')
change('["protocol"]=204','["protocol"]=S1Game.NetworkProtocol')
change('            if(!Ready())return result;','''            if(S4Qa)
            {
                result["s4_content"]=ContentReadiness();result["vehicle_control"]=game?.Presentation?.ReadDiagnosticVehicleInput();result["vehicle_command"]=vehicleInputEvidence?.DeepClone();
            }
            if(!Ready())return result;''')
change('capture=null;operation=Guid.Empty;weaponAckProof=null;responseReceivedUnix=0;','capture=null;operation=Guid.Empty;weaponAckProof=null;responseReceivedUnix=0;vehicleInputEvidence=null;')
change('kind=="ui-button"||kind=="capture"','kind=="ui-button"||kind=="capture"||kind=="vehicle-input"||kind=="vehicle-stop"||kind=="stop"')
change('        void OnDestroy(){if(player?.Avatar!=null)','        void OnDisable(){StopVehicleInput();Neutral();}\n        void OnDestroy(){StopVehicleInput();if(player?.Avatar!=null)')
p.write_text(s)
