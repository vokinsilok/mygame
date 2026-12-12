using System;
using System.Collections.Generic;
using DevGame.Prototype.Core;
using UnityEngine;

namespace DevGame.S2.Content
{
    /// <summary>Локальная проекция durable corpse id/position. Не хранит inventory, сроки или права лута.</summary>
    public sealed class S2CorpseVisuals : MonoBehaviour
    {
        public GameObject RenderTemplate;
        sealed class Entry { public GameObject Root; public int Appearance,Skin,Hair; public readonly List<Mesh> Meshes=new List<Mesh>(); }
        readonly Dictionary<string,Entry> entries=new Dictionary<string,Entry>(StringComparer.Ordinal);
        public int Count => entries.Count;
        public void Configure(GameObject renderTemplate)
        {
            if(RenderTemplate==renderTemplate)return;
            Clear();RenderTemplate=renderTemplate;
        }
        public void Upsert(string id,Vector3 position,float yaw,int appearance,int skinTone,int hair)
        {
            if(string.IsNullOrWhiteSpace(id))throw new ArgumentException("Corpse id обязателен",nameof(id));
            if(RenderTemplate==null)throw new InvalidOperationException("S2 corpse: renderTemplate не назначен");
            if(!Finite(position.x)||!Finite(position.y)||!Finite(position.z)||!Finite(yaw))throw new ArgumentException("Некорректная позиция тела");
            if(entries.TryGetValue(id,out var old) && (old.Appearance!=appearance||old.Skin!=skinTone||old.Hair!=hair))Remove(id);
            if(!entries.TryGetValue(id,out var entry))
            {
                entry=new Entry{Root=new GameObject("S2 corpse "+id),Appearance=appearance,Skin=skinTone,Hair=hair};entry.Root.transform.SetParent(transform,false);
                var body=S2RenderClone.Create(RenderTemplate,entry.Root.transform);
                // Отдельная явная лежачая поза: восстановить bind pose, опустить руки и развести ноги; не кадр бега.
                S2RenderClone.RestoreBindPose(body);S2RenderClone.MakeRestPose(body,entry.Root.transform);
                S2AvatarCosmetics.ApplyToAvatar(body,appearance,skinTone,hair);
                // Corpse inventory не проецируется: только прежний base outfit.
                EquippedClothingVisibility.Apply(body.GetComponentsInChildren<Renderer>(true),0);
                foreach(var skin in body.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    var baked=new Mesh{name="S2 corpse baked render mesh"};skin.BakeMesh(baked,false);entry.Meshes.Add(baked);
                    var target=new GameObject("Baked corpse surface");target.transform.SetParent(skin.transform,false);target.layer=skin.gameObject.layer;target.AddComponent<MeshFilter>().sharedMesh=baked;
                    var renderer=target.AddComponent<MeshRenderer>();renderer.sharedMaterials=skin.sharedMaterials;renderer.enabled=skin.enabled;
                    for(int slot=0;slot<skin.sharedMaterials.Length;slot++){var block=new MaterialPropertyBlock();skin.GetPropertyBlock(block,slot);renderer.SetPropertyBlock(block,slot);}
                    skin.enabled=false;Destroy(skin);
                }
                Vector3 forward=S2AvatarCosmetics.FaceForward(body);
                body.transform.rotation=Quaternion.FromToRotation(forward,Vector3.forward)*body.transform.rotation;
                body.transform.localRotation=Quaternion.Euler(-90,0,0)*body.transform.localRotation;
                var bounds=S2RenderClone.Bounds(body);body.transform.position+=Vector3.up*(entry.Root.transform.position.y+.025f-bounds.min.y);
                entries.Add(id,entry);
            }
            entry.Root.transform.SetPositionAndRotation(position,Quaternion.Euler(0,yaw,0));
        }
        static bool Finite(float value)=>!float.IsNaN(value)&&!float.IsInfinity(value);
        public void Remove(string id)
        {
            if(id==null||!entries.TryGetValue(id,out var entry))return;
            entry.Root.SetActive(false);Destroy(entry.Root);foreach(var mesh in entry.Meshes)Destroy(mesh);entries.Remove(id);
        }
        public void Expire(string id) { Remove(id); }
        public void Retain(ISet<string> ids)
        {
            var remove=new List<string>();foreach(var id in entries.Keys)if(ids==null||!ids.Contains(id))remove.Add(id);
            foreach(var id in remove)Remove(id);
        }
        public void Clear(){var ids=new List<string>(entries.Keys);foreach(var id in ids)Remove(id);}
        void OnDestroy(){Clear();}
    }
}
