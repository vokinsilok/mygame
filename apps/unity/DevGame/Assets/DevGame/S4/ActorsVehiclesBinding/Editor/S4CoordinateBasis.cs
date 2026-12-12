using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace DevGame.S4.ContentAuthoring
{
    public static partial class S4ActorVehicleCreateNew
    {
        // Измерено Unity axes17/18: bakeAxisConversion сохраняет X/Y, но обращает логический Z.
        // Source FBX неизменен. Actor wrapper оставляет импортные skin/Avatar/curves целыми;
        // его отрицательная ось принадлежит только изображению, никогда Rigidbody/query collider.
        static void NormalizeCoordinateBasis(GameObject root,GameObject visual,JObject row)
        {
            if(S(row,"kind")=="actor")
            {
                RestoreMeshBindPose(visual,Key(row));
                var basis=new GameObject("FBXCoordinateBasis");basis.transform.SetParent(root.transform,false);
                visual.transform.SetParent(basis.transform,false);basis.transform.localScale=new Vector3(1,1,-1);
                return;
            }
            // Статический транспорт не имеет Avatar/curves: reflection запекается в собственные meshes
            // и локальные TRS. Все физические/механические pivots остаются с положительным scale.
            foreach(var t in visual.GetComponentsInChildren<Transform>(true))
            {
                var p=t.localPosition;t.localPosition=new Vector3(p.x,p.y,-p.z);
                var q=t.localRotation;t.localRotation=new Quaternion(-q.x,-q.y,q.z,q.w);
                if(t.localScale.x<=0||t.localScale.y<=0||t.localScale.z<=0)throw new InvalidDataException("S4_BIND_STATIC_SOURCE_NEGATIVE_SCALE:"+Key(row)+":"+t.name);
            }
            var meshes=new Dictionary<Mesh,Mesh>();int index=0;
            foreach(var filter in visual.GetComponentsInChildren<MeshFilter>(true))
            {
                if(filter.sharedMesh==null||!filter.sharedMesh.isReadable)throw new InvalidDataException("S4_BIND_STATIC_SOURCE_READABLE_MESH");
                if(!meshes.TryGetValue(filter.sharedMesh,out var copy))
                {
                    copy=Object.Instantiate(filter.sharedMesh);copy.name=filter.sharedMesh.name+"_Canonical";
                    copy.vertices=copy.vertices.Select(v=>new Vector3(v.x,v.y,-v.z)).ToArray();
                    copy.normals=copy.normals.Select(v=>new Vector3(v.x,v.y,-v.z)).ToArray();
                    copy.tangents=copy.tangents.Select(v=>new Vector4(v.x,v.y,-v.z,-v.w)).ToArray();
                    for(int sub=0;sub<copy.subMeshCount;sub++)
                    {
                        var triangles=copy.GetTriangles(sub);for(int i=0;i<triangles.Length;i+=3)(triangles[i+1],triangles[i+2])=(triangles[i+2],triangles[i+1]);copy.SetTriangles(triangles,sub,false);
                    }
                    copy.RecalculateBounds();CreateAsset(copy,Output+"/CanonicalMeshes/"+Key(row)+"-"+(index++).ToString("D3")+".asset");meshes.Add(filter.sharedMesh,copy);
                }
                filter.sharedMesh=copy;
            }
            // Empty axes в Blender были identity Z-up. Сохраняем изображение дочерних деталей,
            // а действующие seat/eye/service/wheel/rotor anchors получают логические Y-up/+Z-forward.
            var anchors=((JArray)row["anchors"]).Cast<JObject>().Select(a=>Find(visual.transform,S(a,"name"))).OrderBy(Depth).ToArray();
            foreach(var anchor in anchors)
            {
                var children=anchor.Cast<Transform>().Select(t=>new ChildPose(t)).ToArray();anchor.rotation=Quaternion.identity;
                foreach(var pose in children)pose.Restore();
            }
        }
        static int Depth(Transform t){int n=0;while(t.parent!=null){n++;t=t.parent;}return n;}
        static void RestoreMeshBindPose(GameObject visual,string key)
        {
            var skin=visual.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r=>r.name=="Body_LOD0");
            if(skin==null||skin.sharedMesh.bindposes.Length!=skin.bones.Length)throw new InvalidDataException("S4_BIND_SKIN_BINDPOSE_REQUIRED:"+key);
            var bind=skin.sharedMesh.bindposes;var world=skin.transform.localToWorldMatrix;
            // zombie22 доказал расхождение двух FBX default transforms с настоящими skin cluster bind matrices.
            // Восстанавливается реальный rest skeleton, а не растягивается модель под ожидаемые габариты.
            foreach(var item in skin.bones.Select((bone,i)=>new{bone,matrix=world*bind[i].inverse}).OrderBy(v=>Depth(v.bone)))
            {
                if(item.bone==null||item.bone.parent==null||!item.bone.IsChildOf(visual.transform))throw new InvalidDataException("S4_BIND_SKIN_BONE_SCOPE:"+key);
                var local=item.bone.parent.worldToLocalMatrix*item.matrix;
                item.bone.localPosition=local.GetColumn(3);item.bone.localRotation=local.rotation;item.bone.localScale=local.lossyScale;
            }
        }
        sealed class ChildPose
        {
            readonly Transform transform;readonly Vector3 position,scale;readonly Quaternion rotation;
            public ChildPose(Transform value){transform=value;position=value.position;rotation=value.rotation;scale=value.localScale;}
            public void Restore(){transform.SetPositionAndRotation(position,rotation);transform.localScale=scale;}
        }
    }
}
