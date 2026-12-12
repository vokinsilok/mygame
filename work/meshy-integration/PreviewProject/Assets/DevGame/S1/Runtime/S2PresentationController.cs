using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using System.Collections.Generic;
using DevGame.S2.Content;
using UnityEngine;
namespace DevGame.S1
{
    public sealed class S2PresentationController : MonoBehaviour
    {
        public S1Game Game;
        public GameObject CharacterTemplate, ArmorVest, Helmet;
        public S2EquipmentPresentation Equipment {get;private set;}
        public S2CharacterPreview Preview {get;private set;}
        S2CorpseVisuals bodies;
        void Start(){Equipment=gameObject.AddComponent<S2EquipmentPresentation>();Equipment.Configure(ArmorVest,Helmet);Preview=gameObject.AddComponent<S2CharacterPreview>();Preview.Configure(CharacterTemplate);bodies=gameObject.AddComponent<S2CorpseVisuals>();bodies.Configure(CharacterTemplate);}
        public void ReceiveCorpses(string json){
            if(bodies==null||string.IsNullOrEmpty(json)||json.Length>24000)return;
            try{var rows=JArray.Parse(json);if(rows.Count>64)return;var retained=new HashSet<string>();foreach(JObject row in rows){string id=(string)row["id"];if(!Guid.TryParse(id,out _))continue;retained.Add(id);bodies.Upsert(id,new Vector3((float)row["x"],(float)row["y"],(float)row["z"]),(float?)row["yaw"]??0,(int?)row["appearance"]??0,(int?)row["skin"]??0,(int?)row["hair"]??0);}bodies.Retain(retained);}catch(Exception){/* Невалидная проекция не меняет authoritative state. */}
        }
        public GameObject Food, Water, Bandage, Medkit, RepairKit, Radio;
        [Serializable]
        public sealed class HeldPrefabOverride
        {
            public S1ItemTemplate Template;
            public GameObject Prefab;
        }
        public HeldPrefabOverride[] HeldPrefabOverrides = Array.Empty<HeldPrefabOverride>();
        Guid shown;
        S1ItemTemplate shownTemplate;
        GameObject shownPrefab, held;
        Transform shownCamera;
        bool shownLegacyRadioPose, refreshHeld;
        S2UsePresentation motion;

        // При пересборке содержимого того же prefab ссылка может остаться прежней.
        public void RefreshHeldPresentation(){refreshHeld=true;}
        void OnValidate(){refreshHeld=true;}

        GameObject ResolveHeldPrefab(S1ItemTemplate template,out bool legacyRadioPose)
        {
            legacyRadioPose=false;
            // Эти представления уже монтирует S1Game; второй объект в руках не нужен.
            if(template==default(S1ItemTemplate)||S3WeaponCatalog.IsFirearm(template)||template==S1ItemTemplate.Detector)return null;
            if(HeldPrefabOverrides!=null)
                foreach(var entry in HeldPrefabOverrides)
                    if(entry!=null&&entry.Template==template&&entry.Prefab!=null)return entry.Prefab;
            switch(template){
                case S1ItemTemplate.Food:return Food;case S1ItemTemplate.Water:return Water;
                case S1ItemTemplate.Bandage:return Bandage;case S1ItemTemplate.RepairKit:return RepairKit;
                case S1ItemTemplate.Radio:legacyRadioPose=true;return Radio;
                case S1ItemTemplate.Medkit:case S1ItemTemplate.Saline:case S1ItemTemplate.Sedative:case S1ItemTemplate.Splint:case S1ItemTemplate.Painkiller:case S1ItemTemplate.Antiseptic:case S1ItemTemplate.Enterosorbent:case S1ItemTemplate.Antibiotic:return Medkit;
                default:return null;
            }
        }

        void Update()
        {
            var p=Game?.LocalPlayer;if(p==null)return;
            var hands=p.Hands.Value;Guid.TryParse(hands.ToString(),out var id);
            if(p.Life.Value!=(int)S2LifeState.Conscious)id=Guid.Empty;
            var template=id==Guid.Empty?default:(S1ItemTemplate)p.ItemViews.FirstOrDefault(i=>i.Id.Equals(hands)).Template;
            var prefab=ResolveHeldPrefab(template,out var legacyRadioPose);
            var camera=prefab!=null?p.GetComponentInChildren<Camera>():null;
            var cameraTransform=camera!=null?camera.transform:null;
            if(refreshHeld||id!=shown||template!=shownTemplate||prefab!=shownPrefab||legacyRadioPose!=shownLegacyRadioPose||cameraTransform!=shownCamera||(prefab!=null&&camera!=null&&held==null)){
                refreshHeld=false;shown=id;shownTemplate=template;shownPrefab=prefab;shownLegacyRadioPose=legacyRadioPose;shownCamera=cameraTransform;
                if(held!=null){held.SetActive(false);Destroy(held);}held=null;motion=null;
                if(prefab!=null&&camera!=null){held=Instantiate(prefab,camera.transform,false);held.SetActive(true);motion=held.GetComponent<S2UsePresentation>();if(legacyRadioPose){held.transform.localPosition=new Vector3(.18f,-.29f,.42f);held.transform.localRotation=Quaternion.Euler(12,-12,0);}}
            }
            if(motion!=null){float left=(float)(p.ActionEnds.Value-Game.Network.ServerTime.Time);float duration=p.ActionDuration.Value;if(left>0&&duration>0)motion.SetProgress(1-Mathf.Clamp01(left/duration));else motion.ResetPose();}
        }
        void OnDestroy(){if(held!=null)Destroy(held);}
    }
}
