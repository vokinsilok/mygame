from pathlib import Path
p=Path(__file__).resolve().parent/'proposed/apps/unity/DevGame/Assets/DevGame'
def edit(name,old,new):
 f=p/name;s=f.read_text();assert old in s,name+': missing replacement';f.write_text(s.replace(old,new,1))
condition='(DEVELOPMENT_BUILD || UNITY_EDITOR) && !UNITY_SERVER'
edit('S1/Runtime/S3PresentationContract.cs','        void CloseAll();','''        void CloseAll();
#if (DEVELOPMENT_BUILD || UNITY_EDITOR) && !UNITY_SERVER
        bool TryDiagnosticVehicleInput(float throttle,float steer,float brake,float collective,float pitch,float roll,float seconds);
        void StopDiagnosticVehicleInput();
        Newtonsoft.Json.Linq.JObject ReadDiagnosticVehicleInput();
#endif''')
edit('S3/Presentation/S3GameplayPresentationAdapter.cs','        public bool IsActive =>','''#if (DEVELOPMENT_BUILD || UNITY_EDITOR) && !UNITY_SERVER
        public bool TryDiagnosticVehicleInput(float throttle,float steer,float brake,float collective,float pitch,float roll,float seconds)
            => vehicleBridge!=null&&vehicleBridge.TryDiagnosticInput(throttle,steer,brake,collective,pitch,roll,seconds);
        public void StopDiagnosticVehicleInput()=>vehicleBridge?.StopDiagnosticInput();
        public JObject ReadDiagnosticVehicleInput()=>vehicleBridge!=null?vehicleBridge.ReadDiagnosticInput():new JObject{["available"]=false};
#endif
        public bool IsActive =>''')
edit('S3/Presentation/S4VehicleClientBridge.cs','        void Update()\n        {','''        void Update()
        {''')
edit('S3/Presentation/S4VehicleClientBridge.cs','            BindHud();\n            DrainNeutral();','''#if (DEVELOPMENT_BUILD || UNITY_EDITOR) && !UNITY_SERVER
            if(diagnosticActive&&DiagnosticLossReason() is string diagnosticLoss)EndDiagnostic(diagnosticLoss);
#endif
            BindHud();
            DrainNeutral();''')
edit('S3/Presentation/S4VehicleClientBridge.cs','&& !game.VerificationOwnsGameplayInput\n                && !S2SettingsPanel','&& (!game.VerificationOwnsGameplayInput || DiagnosticOwnsInput)\n                && !S2SettingsPanel')
edit('S3/Presentation/S4VehicleClientBridge.cs','        void Drive()\n        {','''        bool DiagnosticOwnsInput
        {
            get
            {
#if (DEVELOPMENT_BUILD || UNITY_EDITOR) && !UNITY_SERVER
                return diagnosticActive&&DiagnosticLossReason()==null;
#else
                return false;
#endif
            }
        }
#if (DEVELOPMENT_BUILD || UNITY_EDITOR) && !UNITY_SERVER
        bool diagnosticActive,diagnosticNeutralRequested;
        Grant diagnosticGrant;
        double diagnosticDeadline;
        float diagnosticThrottle,diagnosticSteer,diagnosticBrake,diagnosticCollective,diagnosticPitch,diagnosticRoll;
        ulong diagnosticPackets,diagnosticNeutralPackets,diagnosticLastSequence;
        string diagnosticReason="not_started";
        static bool DiagnosticAuthorization()
        {
            var flags=Environment.GetCommandLineArgs();
            return Environment.GetEnvironmentVariable("DEVGAME_SYNTHETIC_TEST")=="1"&&Environment.GetEnvironmentVariable("DEVGAME_S3_QA_PURPOSE")=="devgame-s3-qa-v1"&&
                Environment.GetEnvironmentVariable("DEVGAME_COMMON_URL")=="http://127.0.0.1:5380"&&S1Game.Version=="s4.0.0-dev"&&S1Game.NetworkProtocol==205&&
                flags.Contains("--s1-client")&&flags.Contains("--s3-gameplay-probe")&&flags.Contains("--s4-qa-adapter")&&flags.Contains("--s4-probe-vehicle-input")&&flags.Contains("--s4-world")&&
                !flags.Any(f=>f=="--s1-server"||f=="--s3-synthetic-driver"||f.StartsWith("--s2-",StringComparison.Ordinal));
        }
        bool DiagnosticBodyCurrent(Grant value)=>value!=null&&owner!=null&&Guid.TryParse(owner.PopulationOwner.Value.Body.ToString(),out var body)&&body==value.Body;
        string DiagnosticLossReason()
        {
            if(!DiagnosticAuthorization())return "authorization_lost";
            if(!initialized||game==null||!game.S4WorldProfile||game.IsDedicated||!GrantTransportCurrent(grant)||!ReferenceEquals(grant,diagnosticGrant)||!DiagnosticBodyCurrent(grant)||!DriverConfirmed(grant.Vehicle)||!Live(owner))return "owner_grant_context_lost";
            double now=Time.realtimeSinceStartupAsDouble;if(now>=diagnosticDeadline)return "deadline_neutral";
            if(now<lastControlTime||now-lastControlTime>grant.Deadman)return "deadman_neutral";
            if(!Application.isFocused)return "focus_lost";
            if(IsOpen||(game.Presentation?.BlocksInput??false)||Cursor.lockState!=CursorLockMode.Locked||S2SettingsPanel.IsCapturing||(game.CommunicationOverlay?.IsCapturing??false))return "input_blocked";
            return null;
        }
        public bool TryDiagnosticInput(float throttle,float steer,float brake,float lift,float pitch,float roll,float seconds)
        {
            bool finite=new[]{throttle,steer,brake,lift,pitch,roll,seconds}.All(float.IsFinite);
            if(!finite||Math.Abs(throttle)>1||Math.Abs(steer)>1||brake<0||brake>1||lift<0||lift>1||Math.Abs(pitch)>1||Math.Abs(roll)>1||seconds<=0||seconds>29)
            {StopDiagnosticInput();return false;}
            if(!DiagnosticAuthorization()||diagnosticActive||!initialized||game==null||!game.S4WorldProfile||!armed||!GrantTransportCurrent(grant)||!DiagnosticBodyCurrent(grant)||!DriverConfirmed(grant.Vehicle)||!Live(owner)||IsOpen||(game.Presentation?.BlocksInput??false)||!Application.isFocused||Cursor.lockState!=CursorLockMode.Locked||S2SettingsPanel.IsCapturing||(game.CommunicationOverlay?.IsCapturing??false))return false;
            // Grant and armed state were obtained by the ordinary UI/control-view flow. This entry point cannot create/replace either.
            diagnosticGrant=grant;diagnosticDeadline=Time.realtimeSinceStartupAsDouble+seconds;diagnosticThrottle=throttle;diagnosticSteer=steer;diagnosticBrake=brake;diagnosticCollective=lift;diagnosticPitch=pitch;diagnosticRoll=roll;
            diagnosticPackets=diagnosticNeutralPackets=diagnosticLastSequence=0;diagnosticReason="input_queued";diagnosticNeutralRequested=false;diagnosticActive=true;return true;
        }
        void ClearDiagnostic(string reason){diagnosticActive=false;diagnosticReason=reason;diagnosticThrottle=diagnosticSteer=diagnosticCollective=diagnosticPitch=diagnosticRoll=0;diagnosticBrake=1;diagnosticNeutralRequested=true;}
        void EndDiagnostic(string reason)
        {
            bool currentBody=DiagnosticBodyCurrent(grant);ClearDiagnostic(reason);
            if(!currentBody&&ReferenceEquals(closingGrant,diagnosticGrant))closingGrant=null;
            CloseGrant(currentBody);
        }
        public void StopDiagnosticInput()
        {
            if(diagnosticActive){EndDiagnostic("explicit_stop_neutral");return;}
            if(DiagnosticAuthorization()&&GrantTransportCurrent(grant)&&DiagnosticBodyCurrent(grant))
            {diagnosticGrant=grant;ClearDiagnostic("explicit_stop_neutral");CloseGrant(true);}
        }
        public JObject ReadDiagnosticInput()
        {
            var result=new JObject{["available"]=initialized,["authorized"]=DiagnosticAuthorization(),["input_active"]=diagnosticActive,["reason"]=diagnosticReason,["neutral_requested"]=diagnosticNeutralRequested,
                ["wire_packets_sent"]=diagnosticPackets,["neutral_wire_packets_sent"]=diagnosticNeutralPackets,["last_wire_sequence"]=diagnosticLastSequence,["server_accepted_sequence"]=JValue.CreateNull(),["server_ack_observed"]=false,["motion_is_control_ack"]=false};
            if(!initialized||game==null||!SameContext()||owner!=game.LocalPlayer)return result;
            result["ordinary_grant_current"]=GrantTransportCurrent(grant)&&DiagnosticBodyCurrent(grant)&&DriverConfirmed(grant.Vehicle);result["ordinary_input_armed"]=armed;
            if(seated!=null&&seated.IsSpawned&&ownSeat>=0)
            {
                var motion=seated.Motion.Value;JObject Vec(Vector3 v)=>new JObject{["x"]=v.x,["y"]=v.y,["z"]=v.z};
                result["vehicle"]=new JObject{["uid"]=Uid(seated),["seat"]=ownSeat,["replica_stale"]=seated.ReplicaStale,["source"]="owner_relative_existing_public_replica",["motion"]=new JObject{["sequence"]=motion.Sequence,["simulation_milliseconds"]=motion.SimulationMilliseconds,["pose_revision"]=motion.PoseRevision,["position"]=Vec(motion.Position),["linear_velocity"]=Vec(motion.LinearVelocity),["angular_velocity"]=Vec(motion.AngularVelocity),["rotation"]=new JObject{["x"]=motion.Rotation.x,["y"]=motion.Rotation.y,["z"]=motion.Rotation.z,["w"]=motion.Rotation.w},["engine_on"]=motion.EngineOn,["wreck"]=motion.Wreck}};
            }
            return result; // Never expose grant epoch/generation, token, private control-view payload or other vehicle inventory.
        }
#endif
        void Drive()
        {''')
edit('S3/Presentation/S4VehicleClientBridge.cs','            var movement = S2Controls.Current.Movement;','''#if (DEVELOPMENT_BUILD || UNITY_EDITOR) && !UNITY_SERVER
            if(diagnosticActive)
            {
                string loss=DiagnosticLossReason();if(loss!=null){EndDiagnostic(loss);return;}
                if(Time.unscaledTime>=nextControl)SendControl(diagnosticThrottle,diagnosticSteer,diagnosticBrake,diagnosticPitch,diagnosticRoll,diagnosticCollective);
                return;
            }
#endif
            var movement = S2Controls.Current.Movement;''')
edit('S3/Presentation/S4VehicleClientBridge.cs','                    value.Network.CustomMessagingManager.SendNamedMessage("s4-vehicle-control", NetworkManager.ServerClientId, writer, NetworkDelivery.UnreliableSequenced);','''                    value.Network.CustomMessagingManager.SendNamedMessage("s4-vehicle-control", NetworkManager.ServerClientId, writer, NetworkDelivery.UnreliableSequenced);
#if (DEVELOPMENT_BUILD || UNITY_EDITOR) && !UNITY_SERVER
                    if(ReferenceEquals(value,diagnosticGrant))
                    {diagnosticPackets++;diagnosticLastSequence=value.Sequence;if(throttle==0&&steer==0&&brake==1&&pitch==0&&roll==0&&lift==0)diagnosticNeutralPackets++;if(diagnosticActive)diagnosticReason="wire_input_sent_without_ack";}
#endif''')
edit('S3/Presentation/S4VehicleClientBridge.cs','            catch (Exception) { grant = null; armed = false; collective = 0; }','''            catch (Exception)
            {
#if (DEVELOPMENT_BUILD || UNITY_EDITOR) && !UNITY_SERVER
                if(diagnosticActive){ClearDiagnostic("transport_exception_neutral");if(DiagnosticBodyCurrent(value)){closingGrant=value;neutralUntil=Time.unscaledTime+.2f;nextNeutral=Time.unscaledTime+SendSeconds;}}
#endif
                grant=null;armed=false;collective=0;
            }''')
edit('S3/Presentation/S4VehicleClientBridge.cs','        void CloseGrant(bool neutral)\n        {','''        void CloseGrant(bool neutral)
        {
#if (DEVELOPMENT_BUILD || UNITY_EDITOR) && !UNITY_SERVER
            if(diagnosticActive){if(!DiagnosticBodyCurrent(grant))neutral=false;ClearDiagnostic("grant_closed_neutral");}
#endif''')
edit('S3/Presentation/S4VehicleClientBridge.cs','            if (closingGrant == null) return;','''            if (closingGrant == null) return;
#if (DEVELOPMENT_BUILD || UNITY_EDITOR) && !UNITY_SERVER
            if(ReferenceEquals(closingGrant,diagnosticGrant)&&!DiagnosticBodyCurrent(closingGrant)){closingGrant=null;return;}
#endif''')
