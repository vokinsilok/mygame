using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S4.Editor
{
    public static class S4SkinBasisSurvey
    {
        [Serializable] sealed class Row
        {
            public string name;public Vector3 scale,euler;public Matrix4x4 matrix;
            public Bounds nativeFalseMatrix,nativeTrueMatrix,nativeFalseNoScale,nativeTrueNoScale,boneSkinWorld;
        }
        [Serializable] sealed class Report {public Row[] rows;}
        [Serializable] sealed class BindReport {public Bounds before,after,rawBefore,rawAfter;public int changedBones;}
        static Bounds BoundsOf(Vector3[] vertices,Matrix4x4 matrix)
        {var b=new Bounds(matrix.MultiplyPoint3x4(vertices[0]),Vector3.zero);foreach(var v in vertices.Skip(1))b.Encapsulate(matrix.MultiplyPoint3x4(v));return b;}
        static Bounds ModelBounds(GameObject model,bool raw)
        {
            bool have=false;Bounds result=default;
            foreach(var renderer in model.GetComponentsInChildren<Renderer>(true).Where(r=>r.name.EndsWith("LOD0",StringComparison.Ordinal)))
            {
                Mesh mesh;bool temporary=false;
                if(renderer is SkinnedMeshRenderer skin){if(raw)mesh=skin.sharedMesh;else{mesh=new Mesh();skin.BakeMesh(mesh);temporary=true;}}
                else mesh=renderer.GetComponent<MeshFilter>().sharedMesh;
                var bound=BoundsOf(mesh.vertices,renderer.transform.localToWorldMatrix);if(have)result.Encapsulate(bound);else{result=bound;have=true;}
                if(temporary)UnityEngine.Object.DestroyImmediate(mesh);
            }
            return result;
        }
        public static void ZombieBindPose()
        {
            var scene=EditorSceneManager.NewPreviewScene();
            try
            {
                var model=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DevGame/S4/Content/ActorsVehicles/v4/Models/zombified-stalker.fbx"),scene);
                var report=new BindReport{before=ModelBounds(model,false),rawBefore=ModelBounds(model,true)};
                var skin=model.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r=>r.name=="Body_LOD0");var bind=skin.sharedMesh.bindposes;
                var targets=skin.bones.Select((bone,i)=>new{bone,matrix=skin.transform.localToWorldMatrix*bind[i].inverse}).OrderBy(v=>Depth(v.bone)).ToArray();
                foreach(var target in targets)
                {
                    var local=target.bone.parent.worldToLocalMatrix*target.matrix;
                    if(Vector3.Distance(target.bone.position,target.matrix.GetColumn(3))>.00001f||Quaternion.Angle(target.bone.rotation,target.matrix.rotation)>.001f)report.changedBones++;
                    target.bone.localPosition=local.GetColumn(3);target.bone.localRotation=local.rotation;target.bone.localScale=local.lossyScale;
                }
                report.after=ModelBounds(model,false);report.rawAfter=ModelBounds(model,true);
                string path=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../../work/s4-integration/zombie-bind-survey.json"));
                using var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write);using var writer=new StreamWriter(file);writer.Write(JsonUtility.ToJson(report,true));
                UnityEngine.Object.DestroyImmediate(model);
            }
            finally{EditorSceneManager.ClosePreviewScene(scene);}
        }
        static int Depth(Transform t){int value=0;while(t.parent!=null){value++;t=t.parent;}return value;}
        public static void Run()
        {
            var scene=EditorSceneManager.NewPreviewScene();GameObject root=null;
            try
            {
                root=new GameObject("readonly skin basis");SceneManager.MoveGameObjectToScene(root,scene);
                var model=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DevGame/S4/Content/ActorsVehicles/v3/Models/bayun.fbx"),scene);
                model.transform.SetParent(root.transform,false);root.transform.localScale=new Vector3(1,1,-1);
                var rows=model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r=>r.name=="Body_LOD0").Select(r=>{
                    var source=r.sharedMesh;var vertices=source.vertices;var weights=source.boneWeights;var bind=source.bindposes;
                    var matrices=r.bones.Select((bone,i)=>bone.localToWorldMatrix*bind[i]).ToArray();var world=new Vector3[vertices.Length];
                    for(int i=0;i<world.Length;i++)
                    {var w=weights[i];var v=vertices[i];if(w.weight0>0)world[i]+=matrices[w.boneIndex0].MultiplyPoint3x4(v)*w.weight0;if(w.weight1>0)world[i]+=matrices[w.boneIndex1].MultiplyPoint3x4(v)*w.weight1;if(w.weight2>0)world[i]+=matrices[w.boneIndex2].MultiplyPoint3x4(v)*w.weight2;if(w.weight3>0)world[i]+=matrices[w.boneIndex3].MultiplyPoint3x4(v)*w.weight3;}
                    var a=new Mesh();var b=new Mesh();r.BakeMesh(a,false);r.BakeMesh(b,true);
                    var full=r.transform.localToWorldMatrix;var noScale=Matrix4x4.TRS(r.transform.position,r.transform.rotation,Vector3.one);
                    var row=new Row{name=r.name,scale=r.transform.lossyScale,euler=r.transform.eulerAngles,matrix=full,
                        nativeFalseMatrix=BoundsOf(a.vertices,full),nativeTrueMatrix=BoundsOf(b.vertices,full),nativeFalseNoScale=BoundsOf(a.vertices,noScale),nativeTrueNoScale=BoundsOf(b.vertices,noScale),boneSkinWorld=BoundsOf(world,Matrix4x4.identity)};
                    UnityEngine.Object.DestroyImmediate(a);UnityEngine.Object.DestroyImmediate(b);return row;
                }).ToArray();
                string path=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../../work/s4-integration/skin-basis-survey.json"));
                using var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write);using var writer=new StreamWriter(file);writer.Write(JsonUtility.ToJson(new Report{rows=rows},true));
            }
            finally{if(root!=null)UnityEngine.Object.DestroyImmediate(root);EditorSceneManager.ClosePreviewScene(scene);}
        }
    }
}
