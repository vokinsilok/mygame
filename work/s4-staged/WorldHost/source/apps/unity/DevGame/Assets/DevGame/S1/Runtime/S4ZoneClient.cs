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
        string ownerId="",selected="",parent="";
        int slot;
        Vector2 scroll;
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
            frame=null;admission=Guid.Empty;selected=parent="";
            if(zonePresentation!=null)zonePresentation.enabled=false;
            if(climatePresentation!=null)climatePresentation.enabled=false;
        }
        void Receive(JObject message)
        {
            if((string)message["type"]!="zone-state"||Game?.LocalPlayer==null||!Game.LocalPlayer.IsOwner)return;
            if(!ReferenceEquals(owner,Game.LocalPlayer)){ResetScope();owner=Game.LocalPlayer;ownerId=owner.PublicId.Value.ToString();}
            var incoming=message["zone"]?.ToObject<S4ZonePublicFrame>();var climate=message["climate"]?.ToObject<S4ClimateFrame>();
            if(incoming==null||climate==null||incoming.ServerId!=climate.ServerId||incoming.AdmissionId==Guid.Empty||incoming.RunningMilliseconds!=climate.RunningMilliseconds)return;
            if(frame!=null&&incoming.AdmissionId==admission&&incoming.TickSequence<=frame.TickSequence)return;
            if(admission!=incoming.AdmissionId)
            {
                admission=incoming.AdmissionId;
                GetComponent<S3WorldPresentation>()?.ConfigureS4RoomScope(incoming.ServerId,roomGeometryGeneration);
                if(zonePresentation!=null){zonePresentation.enabled=true;zonePresentation.Bind(incoming.ServerId,admission);}
                if(climatePresentation!=null){climatePresentation.enabled=true;climatePresentation.Bind(incoming.ServerId,admission);}
            }
            frame=incoming;zonePresentation?.Receive(incoming);climatePresentation?.Receive(admission,climate);
        }
        static string Name(S1ItemTemplate t)=>S1InventoryCatalog.IsZoneEquipment(t)?S1InventoryCatalog.ZoneEquipmentName(t):t==S1ItemTemplate.Artifact?"Артефакт":t==S1ItemTemplate.ArtifactCase?"Контейнер артефакта":t==S1ItemTemplate.Battery?"Батарея":t.ToString();
        void Send(string action,JObject args)
        {if(frame!=null&&Game?.LocalPlayer!=null&&Game.LocalPlayer.IsOwner)hud?.Request(action,args);}
        public void ToggleDetector()=>Send("zone-detector",new JObject{["enabled"]=frame!=null&&!frame.DetectorWorking,["boltOffhand"]=true});
        public void ThrowBolt()
        {
            var camera=Game?.LocalPlayer?.GetComponentInChildren<Camera>();if(camera==null)return;
            var aim=camera.transform.forward;Send("zone-bolt",new JObject{["aim"]=new JArray(aim.x,aim.y,aim.z)});
        }
        void OnGUI()
        {
            if(frame==null||Game==null||Game.IsDedicated||!Game.S4WorldProfile||Game.LocalPlayer==null)return;
            if(frame.Symptoms)GUI.Label(new Rect(24,Screen.height-104,500,50),$"Радиация {frame.Radiation:F0} · пси {frame.Psi:F0}"+(frame.Impairment?" · действия замедлены":""));
            if(frame.WarningDistance>=0)GUI.Label(new Rect(24,Screen.height-54,500,30),"Опасность аномалии рядом");
            if(Cursor.lockState==CursorLockMode.Locked)return;
            GUILayout.BeginArea(new Rect(Mathf.Max(24,Screen.width-440),100,416,Mathf.Max(250,Screen.height-220)),GUI.skin.box);
            GUILayout.Label("Зона · экипировка и поиск");scroll=GUILayout.BeginScrollView(scroll);
            if(GUILayout.Button(frame.DetectorWorking?"Убрать детектор":"Включить детектор (в руках)"))ToggleDetector();
            if(GUILayout.Button("Бросить болт по направлению взгляда"))ThrowBolt();
            foreach(var artifact in frame.PhysicalArtifacts)
                if(GUILayout.Button("Подобрать проявленный артефакт"))Send("zone-pickup",new JObject{["item"]=artifact.ItemUid.ToString("D")});
            if(frame.DetectorSignals.Count>0)GUILayout.Label("Сигнал детектора: "+frame.DetectorSignals.Min(s=>s.DistanceMeters).ToString("F1")+" м");
            var items=new List<S2ItemView>();foreach(var item in Game.LocalPlayer.Items)items.Add(item);
            foreach(var item in items.Where(i=>S1InventoryCatalog.IsZoneEquipment((S1ItemTemplate)i.Template)||(S1ItemTemplate)i.Template==S1ItemTemplate.Artifact||(S1ItemTemplate)i.Template==S1ItemTemplate.ArtifactCase||(S1ItemTemplate)i.Template==S1ItemTemplate.Battery))
                if(GUILayout.Button((item.Id.ToString()==selected?"✓ ":"")+Name((S1ItemTemplate)item.Template)+" · "+item.Charge.ToString("F0")))selected=item.Id.ToString();
            var chosen=items.FirstOrDefault(i=>i.Id.ToString()==selected);var template=(S1ItemTemplate)chosen.Template;
            if(selected.Length>0)
            {
                if(template==S1ItemTemplate.ArtifactBelt||template==S1ItemTemplate.EmissionProtection||template==S1ItemTemplate.PsiProtection)
                {
                    if(GUILayout.Button("Надеть"))Send("zone-equip",new JObject{["item"]=selected,["enabled"]=true,["protection"]=template!=S1ItemTemplate.ArtifactBelt});
                    if(GUILayout.Button("Снять"))Send("zone-equip",new JObject{["item"]=selected,["enabled"]=false,["protection"]=template!=S1ItemTemplate.ArtifactBelt});
                }
                if(template==S1ItemTemplate.RadiationMedicine||template==S1ItemTemplate.PsiMedicine)
                    if(GUILayout.Button("Принять выбранный препарат из рук"))Send("zone-medicine",new JObject{["item"]=selected,["psi"]=template==S1ItemTemplate.PsiMedicine});
                if(template==S1ItemTemplate.Battery&&GUILayout.Button("Заряжать батарею из рук у станции"))Send("zone-recharge",new JObject{["item"]=selected});
                if(template==S1ItemTemplate.Artifact)
                {
                    foreach(var holder in items.Where(i=>(S1ItemTemplate)i.Template==S1ItemTemplate.ArtifactBelt||(S1ItemTemplate)i.Template==S1ItemTemplate.ArtifactCase))
                        if(GUILayout.Button((holder.Id.ToString()==parent?"✓ ":"")+"Крепление: "+Name((S1ItemTemplate)holder.Template)))parent=holder.Id.ToString();
                    if(GUILayout.Button("Место пояса: "+(slot+1)))slot=(slot+1)%6;
                    if(parent.Length>0&&GUILayout.Button("Закрепить / поместить в контейнер"))Send("zone-artifact",new JObject{["item"]=selected,["parent"]=parent,["index"]=slot});
                    if(GUILayout.Button("Убрать артефакт в инвентарь"))Send("zone-artifact",new JObject{["item"]=selected,["index"]=0});
                }
            }
            GUILayout.Label(hud?.LastMessage??"");GUILayout.EndScrollView();GUILayout.EndArea();
        }
    }
}
