using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DevGame.S1
{
    // Получает только проверенный actor-private s3-result. Не назначает позу, дозу, защиту или заряд.
    public sealed class S4ZoneClient : MonoBehaviour
    {
        public S1Game Game;
        S3Hud hud;
        S4ZonePresentation zonePresentation;
        S4ClimatePresentation climatePresentation;
        S4ZonePublicFrame frame;
        Guid admission;
        readonly string roomGeometryGeneration=Guid.NewGuid().ToString("N");
        S1Player owner;
        string ownerId="";
        double weatherReceived;
        string weatherAdmissionScope="",weatherBody="";
        public bool WeatherGeometryReady
        {
            get
            {
                double age=Time.realtimeSinceStartupAsDouble-weatherReceived;
                var bootstrap=Game!=null?Game.GetComponent<S4WorldBootstrap>():null;
                return frame!=null&&admission!=Guid.Empty&&frame.AdmissionId==admission&&bootstrap!=null&&bootstrap.Initialized&&
                    !bootstrap.Stopping&&frame.ServerId==bootstrap.WorldId&&ReferenceEquals(owner,Game.LocalPlayer)&&owner!=null&&owner.IsOwner&&owner.IsSpawned&&
                    Game.Network!=null&&Game.Network.IsConnectedClient&&!string.IsNullOrEmpty(weatherAdmissionScope)&&Game.S3ClientAdmissionScope==weatherAdmissionScope&&
                    owner.PopulationOwner.Value.Admission.ToString()==weatherAdmissionScope&&!string.IsNullOrEmpty(weatherBody)&&owner.PopulationOwner.Value.Body.ToString()==weatherBody&&
                    age>=0&&age<=5&&frame.WeatherGeometryReady;
            }
        }
        public bool WeatherCovered=>WeatherGeometryReady&&frame.WeatherCovered;

        void OnEnable()
        {
            hud=GetComponent<S3Hud>();zonePresentation=GetComponent<S4ZonePresentation>();climatePresentation=GetComponent<S4ClimatePresentation>();
            if(hud!=null)hud.ResponseReceived+=Receive;
        }
        void OnDisable(){if(hud!=null)hud.ResponseReceived-=Receive;ResetScope();}
        void Update()
        {
            var current=Game!=null&&Game.Network!=null&&Game.Network.IsConnectedClient?Game.LocalPlayer:null;
            string id=current?.PublicId.Value.ToString()??"";
            if(!ReferenceEquals(current,owner)||id!=ownerId){ResetScope();owner=current;ownerId=id;}
        }
        void ResetScope()
        {
            frame=null;admission=Guid.Empty;weatherReceived=0;weatherAdmissionScope=weatherBody="";
            if(zonePresentation!=null)zonePresentation.enabled=false;
            if(climatePresentation!=null)climatePresentation.enabled=false;
        }
        void Receive(JObject message)
        {
            if((string)message["type"]!="zone-state"||Game?.LocalPlayer==null||!Game.LocalPlayer.IsOwner)return;
            if(!ReferenceEquals(owner,Game.LocalPlayer)){ResetScope();owner=Game.LocalPlayer;ownerId=owner.PublicId.Value.ToString();}
            var incoming=message["zone"]?.ToObject<S4ZonePublicFrame>();var climate=message["climate"]?.ToObject<S4ClimateFrame>();
            if(incoming==null||climate==null||incoming.ServerId!=climate.ServerId||incoming.AdmissionId==Guid.Empty||incoming.RunningMilliseconds!=climate.RunningMilliseconds)return;
            if(incoming.WeatherCovered&&!incoming.WeatherGeometryReady)return;
            if(frame!=null&&incoming.AdmissionId==admission&&incoming.TickSequence<=frame.TickSequence)return;
            if(admission!=incoming.AdmissionId)
            {
                admission=incoming.AdmissionId;
                GetComponent<S3WorldPresentation>()?.ConfigureS4RoomScope(incoming.ServerId,roomGeometryGeneration);
                if(zonePresentation!=null){zonePresentation.enabled=true;zonePresentation.Bind(incoming.ServerId,admission);}
                if(climatePresentation!=null){climatePresentation.enabled=true;climatePresentation.Bind(incoming.ServerId,admission);}
            }
            frame=incoming;weatherReceived=Time.realtimeSinceStartupAsDouble;weatherAdmissionScope=Game.S3ClientAdmissionScope;weatherBody=owner.PopulationOwner.Value.Body.ToString();zonePresentation?.Receive(incoming);climatePresentation?.Receive(admission,climate);
        }
        public S4ZonePublicFrame Current => frame;
        public void ToggleDetector()
        {
            if(frame==null||Game?.LocalPlayer==null||!Game.LocalPlayer.IsOwner)return;
            hud?.Request("zone-detector",new JObject{["enabled"]=!frame.DetectorWorking,["boltOffhand"]=true});
        }
        public void ThrowBolt()
        {
            if(frame==null||Game?.LocalPlayer==null||!Game.LocalPlayer.IsOwner)return;
            var camera=Game.LocalPlayer.GetComponentInChildren<Camera>();if(camera==null)return;
            var aim=camera.transform.forward;
            hud?.Request("zone-bolt",new JObject{["aim"]=new JArray(aim.x,aim.y,aim.z)});
        }
    }
}
