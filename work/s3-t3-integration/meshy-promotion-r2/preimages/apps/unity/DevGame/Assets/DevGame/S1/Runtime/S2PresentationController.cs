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
        Guid shown;
        GameObject held;
        S2UsePresentation motion;
        void Update()
        {
            var p=Game?.LocalPlayer;if(p==null)return;
            Guid.TryParse(p.Hands.Value.ToString(),out var id);
            if(p.Life.Value!=(int)S2LifeState.Conscious)id=Guid.Empty;
            if(id!=shown){
                shown=id;if(held!=null)Destroy(held);motion=null;
                var view=p.ItemViews.FirstOrDefault(i=>i.Id.ToString()==id.ToString("D"));
                GameObject prefab=null;
                switch((S1ItemTemplate)view.Template){
                    case S1ItemTemplate.Food:prefab=Food;break;case S1ItemTemplate.Water:prefab=Water;break;
                    case S1ItemTemplate.Bandage:prefab=Bandage;break;case S1ItemTemplate.RepairKit:prefab=RepairKit;break;
                    case S1ItemTemplate.Radio:prefab=Radio;break;
                    case S1ItemTemplate.Medkit:case S1ItemTemplate.Saline:case S1ItemTemplate.Sedative:case S1ItemTemplate.Splint:case S1ItemTemplate.Painkiller:case S1ItemTemplate.Antiseptic:case S1ItemTemplate.Enterosorbent:case S1ItemTemplate.Antibiotic:prefab=Medkit;break;
                }
                var camera=p.GetComponentInChildren<Camera>();
                if(prefab!=null&&camera!=null){held=Instantiate(prefab,camera.transform,false);held.SetActive(true);motion=held.GetComponent<S2UsePresentation>();if((S1ItemTemplate)view.Template==S1ItemTemplate.Radio){held.transform.localPosition=new Vector3(.18f,-.29f,.42f);held.transform.localRotation=Quaternion.Euler(12,-12,0);}}
            }
            if(motion!=null){float left=(float)(p.ActionEnds.Value-Game.Network.ServerTime.Time);float duration=p.ActionDuration.Value;if(left>0&&duration>0)motion.SetProgress(1-Mathf.Clamp01(left/duration));else motion.ResetPose();}
        }
        void OnDestroy(){if(held!=null)Destroy(held);}
    }
}
