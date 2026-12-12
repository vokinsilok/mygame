#if (UNITY_EDITOR || DEVELOPMENT_BUILD) && !UNITY_SERVER
using System;
using System.IO;
using System.Linq;
using DevGame.S1;
using DevGame.S2.Communication;
using UnityEngine;
using UnityEngine.Scripting;

namespace DevGame.S2.Verification
{
    [DefaultExecutionOrder(-1000)] public sealed class S2VoiceProbe : MonoBehaviour
    {
        [Serializable] sealed class Control { public int sequence; public string phase, self_public_id, peer_public_id; public bool transmit; }
        [Serializable] sealed class Sample
        {
            public bool connected, ready, arrival_selection_pending, isolated, isolation_failed, at_target, transmit, radio_active, radio_ready, audio_window;
            public string phase, owner_public_id;
            public int sequence, life, bleeding, money, radios, purchase_requests, radio_requests, frames_sent, local_updates, radio_updates, playback_sources;
            public int radio_frequency_khz,waypoint_index,waypoint_count;
            public bool focused;
            public float next_x,next_z;
            public float x,z,health_total,battery_seconds,local_gain,radio_gain,local_age,radio_age,local_rms,radio_rms;
            public bool local_playing,radio_playing;
            public bool real_microphone_authorized,microphone_enabled,microphone_attempted,microphone_stopped;
            public int microphone_frames,microphone_devices;
            public float microphone_rms_peak,microphone_peak;
        }
        S1Game game;
        string path, role, phase="observe", self="", peer="";
        bool selected, transmit, isolationFailed, audioWindow;
        int sequence, waypoint, purchaseRequests, radioRequests, framesSent, localUpdates, radioUpdates, sampleIndex;
        float pollAt, sampleAt, sendAt, intentAt, localGain, radioGain, localSeen=-1, radioSeen=-1, localRms, radioRms;
        Vector3[] waypoints=Array.Empty<Vector3>();
        readonly short[] pcm=new short[320];
        readonly float[] output=new float[512];
        S2Microphone microphone;
        bool microphoneAttempted,microphoneStopped,devicesRead;
        int microphoneFrames,microphoneDevices;
        float microphoneDeadline,microphoneRms,microphonePeak,initialHealth=-1;
        static readonly string[] Phases={"observe","purchase","open_whisper","open_normal","near_whisper","near_normal","normal_outside","shout_inside","shout_outside","wall_normal","radio_match","radio_mismatch","radio_restore","radio_off","real_prepare","real_capture","real_done","done"};
        static string Arg(string key){var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,key);return i>=0&&i+1<a.Length?a[i+1]:null;}
        static bool Enabled=>Environment.GetEnvironmentVariable("DEVGAME_SYNTHETIC_TEST")=="1"&&Environment.GetCommandLineArgs().Contains("--s2-voice-probe")&&Environment.GetCommandLineArgs().Contains("--s1-client")&&!Environment.GetCommandLineArgs().Contains("--s1-server");
        static bool RealRequested=>Environment.GetCommandLineArgs().Contains("--s2-real-microphone");
        bool RealAuthorized=>RealRequested&&role=="sender"&&audioWindow&&Environment.GetEnvironmentVariable("DEVGAME_MIC_CONSENT")=="1";
        [Preserve,RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot(){if(!Enabled||FindFirstObjectByType<S2VoiceProbe>()!=null)return;var go=new GameObject("S2VoiceProbe");DontDestroyOnLoad(go);go.AddComponent<S2VoiceProbe>();}
        void Awake()
        {
            path=Arg("--s2-voice-control");role=Arg("--s2-voice-role");
            if(!Enabled||string.IsNullOrEmpty(path)||(role!="sender"&&role!="receiver")){Destroy(this);return;}
            audioWindow=Environment.GetCommandLineArgs().Contains("--s2-voice-window")&&!Application.isBatchMode;
            Application.runInBackground=true;
        }
        static Vector3 P(float x,float z)=>new Vector3(x,.03f,z);
        void SetPhase(Control value)
        {
            bool changed=phase!=value.phase;
            sequence=value.sequence;self=value.self_public_id??"";peer=value.peer_public_id??"";
            transmit=value.transmit&&role=="sender";phase=value.phase;
            if(!changed)return;
            waypoint=0;framesSent=localUpdates=radioUpdates=0;localRms=radioRms=0;
            if(phase=="purchase")waypoints=new[]{P(role=="sender"?-1:1,6)};
            else if(phase=="open_whisper"||phase=="open_normal"||phase=="real_prepare")waypoints=role=="sender"?new[]{P(-8,2),P(-11,2),P(-11,4)}:new[]{P(-1,2),P(-8,2),P(-8,4)};
            else if(phase=="near_whisper"||phase=="near_normal")waypoints=role=="sender"?new[]{P(-11,4)}:new[]{P(-1,4)};
            else if(phase=="normal_outside"||phase=="shout_inside")waypoints=role=="sender"?new[]{P(-11,4)}:new[]{P(-8,2),P(-14,2),P(-14,34),P(-11,34)};
            else if(phase=="shout_outside")waypoints=role=="sender"?new[]{P(-11,4)}:new[]{P(-11,69)};
            else if(phase=="wall_normal")waypoints=role=="sender"?new[]{P(-11,4),P(-11,8)}:new[]{P(-1,2),P(-8,2),P(-8,8)};
            else if(phase.StartsWith("radio_",StringComparison.Ordinal))waypoints=new[]{P(role=="sender"?-11:-8,8)};
            else waypoints=Array.Empty<Vector3>();
            var current=game==null?null:game.LocalPlayer;
            if(current!=null&&waypoints.Length>0){var target=waypoints[waypoints.Length-1];var position=current.Avatar.Position.Value;
                if(Vector2.Distance(new Vector2(position.x,position.z),new Vector2(target.x,target.z))<.35f)waypoint=waypoints.Length-1;}
        }
        void ReadControl()
        {
            try{
                var file=new FileInfo(path);if(!file.Exists||file.Length>2048)return;
                var value=JsonUtility.FromJson<Control>(File.ReadAllText(path));
                if(value==null||value.sequence<=sequence||!Phases.Contains(value.phase)||(value.self_public_id??"").Length>64||(value.peer_public_id??"").Length>64)return;
                SetPhase(value);
            }catch(IOException){}catch(ArgumentException){}
        }
        bool Navigate(S1Player player)
        {
            if(waypoints.Length==0){player.Avatar.SetDiagnosticInput(Vector2.zero,0,false);return true;}
            var delta=waypoints[waypoint]-player.Avatar.Position.Value;delta.y=0;
            if(delta.magnitude<.35f&&waypoint+1<waypoints.Length){waypoint++;delta=waypoints[waypoint]-player.Avatar.Position.Value;delta.y=0;}
            bool arrived=waypoint==waypoints.Length-1&&delta.magnitude<.35f;
            player.Avatar.SetDiagnosticInput(arrived?Vector2.zero:Vector2.up,Mathf.Repeat(Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg,360),false);
            return arrived;
        }
        int DesiredFrequency=>phase=="radio_mismatch"&&role=="receiver"?30010:30000;
        bool WantsRadio=>phase=="radio_match"||phase=="radio_mismatch"||phase=="radio_restore";
        bool RadioReady(S1Player player)=>player.RadioActive.Value==WantsRadio&&(!WantsRadio||player.RadioFrequencyKhz.Value==DesiredFrequency);
        void RadioIntent(S1Player player)
        {
            if(RadioReady(player)||Time.unscaledTime<intentAt||radioRequests>=12)return;
            if(!player.ItemViews.Any(x=>(S1ItemTemplate)x.Template==S1ItemTemplate.Radio))return;
            intentAt=Time.unscaledTime+1.5f;radioRequests++;
            // Изменение частоты при active сначала штатно выключает, следующий intent включает.
            player.Request(S2Action.Radio,target:(ulong)DesiredFrequency);
        }
        void Tone(S2Communication module)
        {
            if(RealRequested)return;
            if(Time.unscaledTime<sendAt)return;sendAt=Time.unscaledTime+1f/30;
            for(int i=0;i<pcm.Length;i++){pcm[i]=(short)(9000*Math.Sin(2*Math.PI*440*sampleIndex/16000.0));sampleIndex=(sampleIndex+1)%16000;}
            var mode=phase=="open_whisper"||phase=="near_whisper"?S2SpeechMode.Whisper:phase=="shout_inside"||phase=="shout_outside"?S2SpeechMode.Shout:S2SpeechMode.Normal;
            module.SendVoice(pcm,WantsRadio,mode);framesSent=Math.Min(1000000,framesSent+1);
        }
        float OutputRms(AudioSource source)
        {
            if(!audioWindow||!source.isPlaying)return 0;
            source.GetOutputData(output,0);float sum=0;for(int i=0;i<output.Length;i++)sum+=output[i]*output[i];return Mathf.Sqrt(sum/output.Length);
        }
        void StopMicrophone(bool terminal)
        {
            if(terminal)microphoneStopped=true;
            if(microphone==null)return;
            microphone.UserEnabled=false;microphone.Vox=false;microphone.GameplayInputAllowed=false;microphone.StopCapture();
        }
        void MicrophoneFrame(short[] samples,bool radio,S2SpeechMode mode)
        {
            if(!RealAuthorized||!microphoneAttempted||microphoneStopped||Time.unscaledTime>=microphoneDeadline||samples==null||samples.Length!=320)return;
            microphoneFrames=Math.Min(1000000,microphoneFrames+1);float sum=0;
            for(int i=0;i<samples.Length;i++){float value=samples[i]/32768f;sum+=value*value;microphonePeak=Mathf.Max(microphonePeak,Mathf.Abs(value));}
            microphoneRms=Mathf.Max(microphoneRms,Mathf.Sqrt(sum/samples.Length));
        }
        void Capture(bool safe,bool at)
        {
            var current=game.Communication==null?null:game.Communication.Microphone;
            if(current!=microphone){if(microphone!=null)microphone.Frame-=MicrophoneFrame;microphone=current;if(microphone!=null)microphone.Frame+=MicrophoneFrame;}
            if(microphone==null)return;
            if(!devicesRead&&(RealAuthorized||Environment.GetCommandLineArgs().Contains("--s2-voice-list-devices"))){microphoneDevices=Math.Min(64,microphone.Devices.Length);devicesRead=true;}
            if(!RealAuthorized){StopMicrophone(false);return;}
            if(microphoneAttempted&&(!safe||!Application.isFocused||Time.unscaledTime>=microphoneDeadline||phase!="real_capture"||!transmit)){StopMicrophone(true);return;}
            if(microphoneStopped||!safe||!at||phase!="real_capture"||!transmit||!Application.isFocused){StopMicrophone(false);return;}
            if(!microphoneAttempted){
                var devices=microphone.Devices;int index=0;int.TryParse(Arg("--s2-microphone-device-index"),out index);
                if(devices.Length==0||index<0||index>=devices.Length){StopMicrophone(true);return;}
                microphone.Device=devices[index];microphoneAttempted=true;microphoneDeadline=Time.unscaledTime+15;
            }
            microphone.GameplayInputAllowed=true;microphone.Vox=true;microphone.UserEnabled=true;
        }
        void ObservePlayback(S2Communication module,out int sources,out bool localPlaying,out bool radioPlaying)
        {
            sources=0;localPlaying=radioPlaying=false;if(module==null)return;
            foreach(var playback in module.GetComponentsInChildren<S2VoicePlayback>()){
                var source=playback.GetComponent<AudioSource>();if(source==null)continue;sources++;
                bool radio=source.spatialBlend<.01f;
                if(radio){radioPlaying|=source.isPlaying;if(playback.LastReceived>radioSeen){radioSeen=playback.LastReceived;radioGain=source.volume;radioUpdates=Math.Min(1000000,radioUpdates+1);}radioRms=Mathf.Max(radioRms,OutputRms(source));}
                else if(source.spatialBlend>.99f){localPlaying|=source.isPlaying;if(playback.LastReceived>localSeen){localSeen=playback.LastReceived;localGain=source.volume;localUpdates=Math.Min(1000000,localUpdates+1);}localRms=Mathf.Max(localRms,OutputRms(source));}
                else isolationFailed=true;
            }
        }
        void Update()
        {
            if(!Enabled)return;if(game==null)game=FindFirstObjectByType<S1Game>();if(game==null)return;
            if(!selected)selected=game.TrySelectSyntheticWorld();
            if(Time.unscaledTime>=pollAt){pollAt=Time.unscaledTime+.1f;ReadControl();}
            var player=game.LocalPlayer;bool ready=player!=null&&player.IsSpawned&&player.IsOwner&&player.IsClient&&player.Avatar.Ready.Value&&player.Items.Count>0&&player.BodyHealth.Count==7&&player.BodyBleeding.Count==7&&player.PublicId.Value.Length>0;
            var others=FindObjectsByType<S1Player>(FindObjectsSortMode.None).Where(p=>p!=player&&p.IsSpawned&&p.IsClient).ToArray();
            bool isolated=ready&&!string.IsNullOrEmpty(self)&&!string.IsNullOrEmpty(peer)&&self!=peer&&player.PublicId.Value.ToString()==self&&others.Length==1&&others[0].PublicId.Value.ToString()==peer;
            if((ready&&others.Length>1)||(!string.IsNullOrEmpty(self)&&ready&&player.PublicId.Value.ToString()!=self)||(!string.IsNullOrEmpty(peer)&&others.Length>0&&(others.Length!=1||others[0].PublicId.Value.Length>0&&others[0].PublicId.Value.ToString()!=peer)))isolationFailed=true;
            bool at=false;
            float health=ready?Enumerable.Range(0,player.BodyHealth.Count).Sum(i=>player.BodyHealth[i]):0;
            if(ready&&initialHealth<0)initialHealth=health;
            bool healthy=ready&&player.Life.Value==0&&!Enumerable.Range(0,player.BodyBleeding.Count).Any(i=>player.BodyBleeding[i]!=0)&&health>=initialHealth-.01f;
            if(ready){
                if(player.ArrivalSelectionAllowed.Value&&isolated&&!isolationFailed&&healthy&&Time.unscaledTime>=intentAt){player.Avatar.SetDiagnosticInput(Vector2.zero,0,false);player.Request(S2Action.ChooseArrival,target:0);intentAt=Time.unscaledTime+1;}
                if(!isolated||isolationFailed||!healthy||player.ArrivalSelectionAllowed.Value)player.Avatar.SetDiagnosticInput(Vector2.zero,0,false);
                else{
                    at=Navigate(player);
                    if(at&&phase=="purchase"&&purchaseRequests==0&&!player.ItemViews.Any(x=>(S1ItemTemplate)x.Template==S1ItemTemplate.Radio)&&Time.unscaledTime>=intentAt){intentAt=Time.unscaledTime+2;purchaseRequests++;player.Request(S2Action.Purchase,target:(ulong)S1ItemTemplate.Radio);}
                    if(at&&phase!="observe"&&phase!="purchase")RadioIntent(player);
                    if(at&&transmit&&RadioReady(player)&&game.Communication!=null&&phase!="purchase"&&phase!="done")Tone(game.Communication);
                }
            }
            Capture(healthy&&isolated&&!isolationFailed&&!player.ArrivalSelectionAllowed.Value,at);
            ObservePlayback(game.Communication,out int sources,out bool localPlaying,out bool radioPlaying);
            if(Time.unscaledTime<sampleAt)return;sampleAt=Time.unscaledTime+.1f;
            var radios=ready?player.ItemViews.Where(x=>(S1ItemTemplate)x.Template==S1ItemTemplate.Radio).Select(x=>x.Id.ToString()).ToArray():Array.Empty<string>();
            float battery=ready?player.ItemViews.Where(x=>(S1ItemTemplate)x.Template==S1ItemTemplate.Battery&&radios.Contains(x.Parent.ToString())).Sum(x=>x.Charge):0;
            Debug.Log("S2VOICE "+JsonUtility.ToJson(new Sample{connected=game.Network!=null&&game.Network.IsConnectedClient,ready=ready,arrival_selection_pending=ready&&player.ArrivalSelectionAllowed.Value,isolated=isolated,isolation_failed=isolationFailed,at_target=at,phase=phase,sequence=sequence,owner_public_id=ready?player.PublicId.Value.ToString():"",transmit=transmit,
                life=ready?player.Life.Value:-1,bleeding=ready?Enumerable.Range(0,player.BodyBleeding.Count).Sum(i=>(int)player.BodyBleeding[i]):0,health_total=ready?Enumerable.Range(0,player.BodyHealth.Count).Sum(i=>player.BodyHealth[i]):0,money=ready?player.Money.Value:0,radios=radios.Length,battery_seconds=battery,radio_active=ready&&player.RadioActive.Value,radio_frequency_khz=ready?player.RadioFrequencyKhz.Value:0,radio_ready=ready&&RadioReady(player),
                x=ready?player.Avatar.Position.Value.x:0,z=ready?player.Avatar.Position.Value.z:0,waypoint_index=waypoint,waypoint_count=waypoints.Length,next_x=waypoints.Length>0?waypoints[waypoint].x:0,next_z=waypoints.Length>0?waypoints[waypoint].z:0,focused=Application.isFocused,purchase_requests=purchaseRequests,radio_requests=radioRequests,frames_sent=framesSent,local_updates=localUpdates,radio_updates=radioUpdates,playback_sources=sources,local_gain=localGain,radio_gain=radioGain,local_age=localSeen<0?999:Time.unscaledTime-localSeen,radio_age=radioSeen<0?999:Time.unscaledTime-radioSeen,local_rms=localRms,radio_rms=radioRms,local_playing=localPlaying,radio_playing=radioPlaying,audio_window=audioWindow,
                real_microphone_authorized=RealAuthorized,microphone_enabled=microphone!=null&&microphone.UserEnabled,microphone_attempted=microphoneAttempted,microphone_stopped=microphoneStopped,microphone_frames=microphoneFrames,microphone_devices=microphoneDevices,microphone_rms_peak=microphoneRms,microphone_peak=microphonePeak}));
        }
        void OnApplicationFocus(bool focused){if(!focused&&microphoneAttempted)StopMicrophone(true);}
        void OnDisable(){StopMicrophone(true);if(microphone!=null)microphone.Frame-=MicrophoneFrame;}
        void OnApplicationQuit()=>StopMicrophone(true);
    }
}
#endif
