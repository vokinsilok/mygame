using System;
using System.Collections.Generic;
using UnityEngine;

namespace DevGame.S2.Content
{
    /// <summary>Только проекция публичных equipped flags. Никаких hitbox, collider, статистик или сетевых компонентов.</summary>
    public sealed class S2EquipmentPresentation : MonoBehaviour
    {
        public GameObject VestTemplate;
        public GameObject HelmetTemplate;
        sealed class Entry { public GameObject Vest,Helmet; }
        readonly Dictionary<GameObject,Entry> entries=new Dictionary<GameObject,Entry>();
        public void Configure(GameObject vest,GameObject helmet)
        {
            if(VestTemplate==vest&&HelmetTemplate==helmet)return;
            Clear();VestTemplate=vest;HelmetTemplate=helmet;
        }
        public void Apply(GameObject avatarVisualRoot,bool vest,bool helmet)
        {
            if(avatarVisualRoot==null)return;
            Prune();
            if(!entries.TryGetValue(avatarVisualRoot,out var entry)){entry=new Entry();entries.Add(avatarVisualRoot,entry);}
            if(vest&&entry.Vest==null&&VestTemplate!=null)
            {
                var bone=S2RenderClone.FindBone(avatarVisualRoot.transform,"jnt_spine_03")??S2RenderClone.FindBone(avatarVisualRoot.transform,"jnt_spine_02");
                if(bone!=null)entry.Vest=Attach(VestTemplate,bone,avatarVisualRoot,-.28f,"S2 equipment vest");
            }
            if(helmet&&entry.Helmet==null&&HelmetTemplate!=null)
            {
                var bone=S2RenderClone.FindBone(avatarVisualRoot.transform,"jnt_head");
                if(bone!=null)entry.Helmet=Attach(HelmetTemplate,bone,avatarVisualRoot,.065f,"S2 equipment helmet");
            }
            if(entry.Vest!=null)entry.Vest.SetActive(vest);
            if(entry.Helmet!=null)entry.Helmet.SetActive(helmet);
            // Только собственная procedural hair. Исходные чужие renderer не скрываются.
            var cosmetics=avatarVisualRoot.GetComponent<S2AvatarCosmetics>();
            if(cosmetics!=null)cosmetics.SetHairCovered(helmet&&entry.Helmet!=null);
        }
        static GameObject Attach(GameObject template,Transform bone,GameObject avatar,float upOffset,string label)
        {
            var item=S2RenderClone.Create(template,bone);item.name=label;
            Vector3 up=avatar.transform.up.normalized,forward=FindFaceForward(avatar,up);
            item.transform.position=bone.position+up*upOffset;
            item.transform.rotation=Quaternion.LookRotation(-forward,up); // own meshes face -Z
            Vector3 scale=bone.lossyScale;item.transform.localScale=new Vector3(1/NonZero(scale.x),1/NonZero(scale.y),1/NonZero(scale.z));
            var high=new List<Renderer>();var low=new List<Renderer>();
            foreach(var renderer in item.GetComponentsInChildren<Renderer>(true))
            {
                renderer.gameObject.layer=avatar.layer;
                if(renderer.transform.name.EndsWith("_LOD1",StringComparison.Ordinal)||HasLodParent(renderer.transform,item.transform,"_LOD1"))low.Add(renderer);else high.Add(renderer);
            }
            if(low.Count>0)
            {
                var lod=item.AddComponent<LODGroup>();lod.SetLODs(new[]{new LOD(.12f,high.ToArray()),new LOD(.018f,low.ToArray())});lod.RecalculateBounds();
            }
            return item;
        }
        static bool HasLodParent(Transform child,Transform root,string suffix)
        {
            for(var parent=child.parent;parent!=null&&parent!=root;parent=parent.parent)if(parent.name.EndsWith(suffix,StringComparison.Ordinal))return true;
            return false;
        }
        static float NonZero(float value)=>Mathf.Abs(value)<.0001f?.0001f:value;
        static Vector3 FindFaceForward(GameObject avatar,Vector3 up)
        {
            if(S2AvatarCosmetics.TryExplicitBodyForward(avatar,up,out var explicitForward))return explicitForward;
            var head=S2RenderClone.FindBone(avatar.transform,"jnt_head");
            if(head!=null)foreach(var renderer in avatar.GetComponentsInChildren<Renderer>(true))
            {
                Mesh mesh=null;
                if(renderer is SkinnedMeshRenderer skin)mesh=skin.sharedMesh;
                else {var filter=renderer.GetComponent<MeshFilter>();if(filter!=null)mesh=filter.sharedMesh;}
                if(mesh==null||!mesh.isReadable)continue;
                var materials=renderer.sharedMaterials;var indices=new HashSet<int>();
                for(int slot=0;slot<Mathf.Min(materials.Length,mesh.subMeshCount);slot++)
                    if(materials[slot]!=null&&materials[slot].name.StartsWith("MI_fac_20_00_a",StringComparison.Ordinal))foreach(int index in mesh.GetTriangles(slot))indices.Add(index);
                if(indices.Count==0)continue;
                Vector3 centre=Vector3.zero;var vertices=mesh.vertices;foreach(int index in indices)centre+=renderer.transform.TransformPoint(vertices[index]);centre/=indices.Count;
                Vector3 direction=Vector3.ProjectOnPlane(centre-head.position,up);if(direction.sqrMagnitude>.0001f)return direction.normalized;
            }
            return Vector3.ProjectOnPlane(avatar.transform.forward,up).normalized;
        }
        void Prune()
        {
            var dead=new List<GameObject>();foreach(var pair in entries)if(pair.Key==null)dead.Add(pair.Key);
            foreach(var key in dead){DestroyEntry(entries[key]);entries.Remove(key);}
        }
        static void DestroyEntry(Entry entry)
        {
            if(entry.Vest!=null){entry.Vest.SetActive(false);Destroy(entry.Vest);}
            if(entry.Helmet!=null){entry.Helmet.SetActive(false);Destroy(entry.Helmet);}
        }
        public void Clear()
        {
            foreach(var pair in entries)
            {
                if(pair.Key!=null){var cosmetics=pair.Key.GetComponent<S2AvatarCosmetics>();if(cosmetics!=null)cosmetics.SetHairCovered(false);}
                DestroyEntry(pair.Value);
            }
            entries.Clear();
        }
        void OnDestroy(){Clear();}
    }
}
