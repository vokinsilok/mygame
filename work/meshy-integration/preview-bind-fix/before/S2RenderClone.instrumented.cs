using System.Collections.Generic;
using UnityEngine;

namespace DevGame.S2.Content
{
    /// <summary>Копирует только геометрию и кости. Исходные скрипты, Animator, collider и сетевые компоненты не создаются даже на один кадр.</summary>
    public static class S2RenderClone
    {
        public static GameObject Create(GameObject template, Transform parent = null)
        {
            if (template == null) throw new System.ArgumentNullException(nameof(template));
            var map = new Dictionary<Transform, Transform>();
            Transform Copy(Transform source, Transform destination)
            {
                var target = new GameObject(source.name).transform;
                target.SetParent(destination, false); target.localPosition = source.localPosition;
                target.localRotation = source.localRotation; target.localScale = source.localScale;
                map.Add(source,target);
                foreach (Transform child in source) Copy(child,target);
                return target;
            }
            var root = Copy(template.transform,parent);
            foreach (var pair in map)
            {
                var source = pair.Key; var destination = pair.Value.gameObject;
                var filter = source.GetComponent<MeshFilter>();
                var meshRenderer = source.GetComponent<MeshRenderer>();
                if (filter != null && meshRenderer != null)
                {
                    destination.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                    var renderer = destination.AddComponent<MeshRenderer>(); renderer.sharedMaterials = meshRenderer.sharedMaterials;
                }
                var skin = source.GetComponent<SkinnedMeshRenderer>();
                if (skin != null)
                {
                    var renderer = destination.AddComponent<SkinnedMeshRenderer>(); Debug.Log("PREVIEW_BIND_PHASE "+source.name+" sharedMesh"); renderer.sharedMesh = skin.sharedMesh;
                    Debug.Log("PREVIEW_BIND_PHASE "+source.name+" materials/localBounds"); renderer.sharedMaterials = skin.sharedMaterials; renderer.localBounds = skin.localBounds;
                    renderer.quality = skin.quality; Debug.Log("PREVIEW_BIND_PHASE "+source.name+" updateWhenOffscreen"); renderer.updateWhenOffscreen = true; Debug.Log("PREVIEW_BIND_PHASE "+source.name+" bones");
                    var bones = new Transform[skin.bones.Length];
                    for (int i=0;i<bones.Length;i++) if (skin.bones[i] != null && map.TryGetValue(skin.bones[i],out var bone)) bones[i]=bone;
                    renderer.bones=bones; Debug.Log("PREVIEW_BIND_PHASE "+source.name+" rootBone");
                    if (skin.rootBone != null && map.TryGetValue(skin.rootBone,out var rootBone)) renderer.rootBone=rootBone;
                    for (int i=0;i<skin.sharedMesh.blendShapeCount;i++) renderer.SetBlendShapeWeight(i,skin.GetBlendShapeWeight(i));
                }
            }
            return root.gameObject;
        }
        public static Transform FindBone(Transform root,string name)
        {
            foreach (var item in root.GetComponentsInChildren<Transform>(true)) if (item.name == name) return item;
            return null;
        }
        public static void RestoreBindPose(GameObject body)
        {
            var skin=body.GetComponentInChildren<SkinnedMeshRenderer>();if(skin==null||skin.sharedMesh==null)return;
            var bones=skin.bones;var binds=skin.sharedMesh.bindposes;var poses=new Dictionary<Transform,Matrix4x4>();
            for(int i=0;i<Mathf.Min(bones.Length,binds.Length);i++)if(bones[i]!=null)poses[bones[i]]=skin.transform.localToWorldMatrix*binds[i].inverse;
            // Родители восстанавливаются раньше детей; bind world matrices остаются неизменными в словаре.
            var ordered=new List<Transform>(poses.Keys);ordered.Sort((a,b)=>Depth(a).CompareTo(Depth(b)));
            foreach(var bone in ordered)
            {
                Matrix4x4 matrix=(bone.parent==null?Matrix4x4.identity:bone.parent.worldToLocalMatrix)*poses[bone];
                bone.localPosition=matrix.GetColumn(3);bone.localRotation=matrix.rotation;bone.localScale=matrix.lossyScale;
            }
        }
        static int Depth(Transform bone){int depth=0;while(bone.parent!=null){depth++;bone=bone.parent;}return depth;}
        public static void MakeRestPose(GameObject body,Transform frame)
        {
            foreach(string side in new[]{"r","l"})
            {
                float sign=side=="r"?1:-1;
                Aim(body,"jnt_"+side+"_arm","jnt_"+side+"_fore_arm",frame.TransformDirection(new Vector3(sign*.25f,-1,.08f)));
                Aim(body,"jnt_"+side+"_fore_arm","jnt_"+side+"_hand",frame.TransformDirection(new Vector3(-sign*.08f,-1,.15f)));
                Aim(body,"jnt_"+side+"_up_leg","jnt_"+side+"_leg",frame.TransformDirection(new Vector3(sign*.09f,-1,0)));
                Aim(body,"jnt_"+side+"_leg","jnt_"+side+"_foot",frame.TransformDirection(new Vector3(sign*.04f,-1,.08f)));
            }
        }
        static void Aim(GameObject root,string boneName,string childName,Vector3 direction)
        {
            var bone=S2RenderClone.FindBone(root.transform,boneName);var child=S2RenderClone.FindBone(root.transform,childName);
            if(bone!=null&&child!=null&&(child.position-bone.position).sqrMagnitude>.000001f)bone.rotation=Quaternion.FromToRotation(child.position-bone.position,direction)*bone.rotation;
        }
        public static Bounds Bounds(GameObject root)
        {
            var renderers=root.GetComponentsInChildren<Renderer>(true);
            var result=new Bounds(root.transform.position,Vector3.zero); bool first=true;
            foreach(var renderer in renderers) { if(!renderer.enabled || !renderer.gameObject.activeInHierarchy)continue; if(first){result=renderer.bounds;first=false;}else result.Encapsulate(renderer.bounds); }
            return result;
        }
    }
}
