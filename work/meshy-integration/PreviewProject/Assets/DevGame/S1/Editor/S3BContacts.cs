using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using DevGame.S2.Content;
using DevGame.Prototype.Core;
using DevGame.V01.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DevGame.S1.Editor
{
    public static class S3BContacts
    {
        [Serializable] sealed class Shape
        {
            public string scope="Editor production preview; not running game", bodyPrefab;
            public int animators, bones;
            public bool sameBonesAndRoot, allReadable;
            public float maximumBindMatrixError;
            public string[] clips, cells;
        }
        public static void PrepareReview(){S3BPresentationBuilder.BuildEquipmentWrappers();Run();}
        [Serializable] sealed class PMKDiagnostic { public int totalTriangles, repeatedIndexTriangles, nearZeroAreaTriangles; public float minimumPositiveArea; public string source="Exact safe FBX; Unity world-space area accounting"; }
        public static void NeckAndPMKReview()
        {
            RequireCopy();
            var c=JsonUtility.FromJson<S3BPresentationBuilder.Config>(File.ReadAllText("MESHY_S3B_BUILD.json"));
            string fbx="Assets/DevGame/S3/Content/Meshy/S3B/pmk4-safe-v3/PMK4_StaticDisplay_LOD0.fbx";var importer=(ModelImporter)AssetImporter.GetAtPath(fbx);importer.isReadable=true;importer.SaveAndReimport();
            var diagnostic=new PMKDiagnostic{minimumPositiveArea=float.MaxValue};var preview=EditorSceneManager.NewPreviewScene();
            try{var pmk=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(fbx),preview);foreach(var renderer in pmk.GetComponentsInChildren<MeshRenderer>(true)){var mesh=renderer.GetComponent<MeshFilter>().sharedMesh;var points=mesh.vertices;for(int slot=0;slot<mesh.subMeshCount;slot++){var indices=mesh.GetTriangles(slot);for(int i=0;i<indices.Length;i+=3){diagnostic.totalTriangles++;int a=indices[i],b=indices[i+1],z=indices[i+2];if(a==b||a==z||b==z)diagnostic.repeatedIndexTriangles++;var A=renderer.transform.TransformPoint(points[a]);var B=renderer.transform.TransformPoint(points[b]);var C=renderer.transform.TransformPoint(points[z]);float area=Vector3.Cross(B-A,C-A).magnitude*.5f;if(area<1e-12f)diagnostic.nearZeroAreaTriangles++;else diagnostic.minimumPositiveArea=Mathf.Min(diagnostic.minimumPositiveArea,area);}}}}finally{EditorSceneManager.ClosePreviewScene(preview);}
            File.WriteAllText("MeshyPreviewEvidence/S3B/PMK4_UNITY_AREA_DIAGNOSTIC.json",JsonUtility.ToJson(diagnostic,true)+"\n");
            var model=PrefabUtility.LoadPrefabContents(c.bodyPrefab);try{if(model.transform.Find("MeshyBodyForward")==null)throw new InvalidOperationException("S3B_NECK_MASK_REQUIRES_FORWARD_MARKER");var body=model.GetComponentsInChildren<SkinnedMeshRenderer>(true)[0];if(!AssetDatabase.GetAssetPath(body.sharedMesh).EndsWith("/BodyBase.asset",StringComparison.Ordinal))throw new InvalidOperationException("S3B_DERIVED_BODYBASE_ONLY");for(int slot=0;slot<body.sharedMesh.subMeshCount;slot++)if(body.sharedMaterials[slot].name.StartsWith("MI_fac_20_00_a",StringComparison.Ordinal))body.sharedMesh.SetTriangles(Array.Empty<int>(),slot,false);body.sharedMesh.UploadMeshData(false);EditorUtility.SetDirty(body.sharedMesh);PrefabUtility.SaveAsPrefabAsset(model,c.bodyPrefab);AssetDatabase.SaveAssets();}finally{PrefabUtility.UnloadPrefabContents(model);}
            Run();CaptureNeck(c);
        }
        static void CaptureNeck(S3BPresentationBuilder.Config c)
        {
            for(int view=0;view<2;view++)
            {
                var scene=EditorSceneManager.NewPreviewScene();RenderTexture target=null;Texture2D pixels=null;var old=RenderTexture.active;
                try{var model=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(c.bodyPrefab),scene);S2RenderClone.RestoreBindPose(model);if(!S2AvatarCosmetics.TryApplyToAvatar(model,0,0,0))throw new InvalidOperationException("S3B_NECK_OWN_HEAD_NOT_READY");EquippedClothingVisibility.Apply(model.GetComponentsInChildren<Renderer>(true),28);var head=S2RenderClone.FindBone(model.transform,"jnt_head");var center=head.position+Vector3.up*.04f;var forward=AnatomicalForward(model.transform);var direction=view==0?forward:Vector3.Cross(Vector3.up,forward);var go=new GameObject("Neck review camera");UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go,scene);var camera=go.AddComponent<Camera>();camera.scene=scene;camera.orthographic=true;camera.orthographicSize=.24f;camera.transform.position=center+direction*2;camera.transform.LookAt(center);camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.13f,.15f,.17f);camera.nearClipPlane=.01f;camera.farClipPlane=10;for(int i=0;i<2;i++){var lightObject=new GameObject("Neck light");UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(lightObject,scene);var light=lightObject.AddComponent<Light>();light.type=LightType.Directional;light.intensity=i==0?1.2f:.6f;light.transform.rotation=camera.transform.rotation*Quaternion.Euler(i==0?new Vector3(25,-20,0):new Vector3(0,140,0));}target=new RenderTexture(640,640,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){antiAliasing=4};target.Create();camera.targetTexture=target;camera.aspect=1;camera.projectionMatrix=Matrix4x4.Ortho(-.24f,.24f,-.24f,.24f,.01f,10);camera.Render();RenderTexture.active=target;pixels=new Texture2D(640,640,TextureFormat.RGBA32,false,false);pixels.ReadPixels(new Rect(0,0,640,640),0,0);pixels.Apply();File.WriteAllBytes("MeshyPreviewEvidence/S3B/NECK-"+(view==0?"FRONT":"SIDE")+".png",pixels.EncodeToPNG());}
                finally{RenderTexture.active=old;if(target!=null){target.Release();UnityEngine.Object.DestroyImmediate(target);}if(pixels!=null)UnityEngine.Object.DestroyImmediate(pixels);EditorSceneManager.ClosePreviewScene(scene);}
            }
        }
        public static void RebaseAndRender()
        {
            RequireCopy();
            var c=JsonUtility.FromJson<S3BPresentationBuilder.Config>(File.ReadAllText("MESHY_S3B_BUILD.json"));var model=PrefabUtility.LoadPrefabContents(c.bodyPrefab);
            try
            {
                var body=model.GetComponentsInChildren<SkinnedMeshRenderer>(true)[0];var bones=body.bones;var ps=bones.Select(b=>b.localPosition).ToArray();var rs=bones.Select(b=>b.localRotation).ToArray();var ss=bones.Select(b=>b.localScale).ToArray();S2RenderClone.RestoreBindPose(model);
                foreach(var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(s=>s.name.StartsWith("Meshy",StringComparison.Ordinal)))
                {
                    var old=skin.transform.localToWorldMatrix;skin.transform.SetParent(body.transform.parent,false);skin.transform.localPosition=body.transform.localPosition;skin.transform.localRotation=body.transform.localRotation;skin.transform.localScale=body.transform.localScale;
                    var conversion=skin.transform.worldToLocalMatrix*old;var mesh=skin.sharedMesh;mesh.vertices=mesh.vertices.Select(conversion.MultiplyPoint3x4).ToArray();mesh.bindposes=bones.Select(b=>b.worldToLocalMatrix*skin.transform.localToWorldMatrix).ToArray();mesh.RecalculateBounds();mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.UploadMeshData(false);skin.localBounds=mesh.bounds;EditorUtility.SetDirty(mesh);
                }
                for(int i=0;i<bones.Length;i++){bones[i].localPosition=ps[i];bones[i].localRotation=rs[i];bones[i].localScale=ss[i];}PrefabUtility.SaveAsPrefabAsset(model,c.bodyPrefab);AssetDatabase.SaveAssets();
            }finally{PrefabUtility.UnloadPrefabContents(model);}Run();
        }
        static void RequireCopy(){if(Path.GetFullPath(Application.dataPath+"/..")!="/Users/vokinsilok/DevGame/work/meshy-integration/PreviewProject")throw new InvalidOperationException("S3B_ISOLATED_ONLY");}
        public static void SceneCounterAndContract()
        {
            RequireCopy();S3MeshySceneContractAudit.RunS3B();
            var display=UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects().Single(o=>o.name=="Товары торговца");
            var preview=EditorSceneManager.NewPreviewScene();RenderTexture target=null;Texture2D pixels=null;var old=RenderTexture.active;
            try
            {
                var anchor=new GameObject("Counter preview");UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(anchor,preview);var clone=S2RenderClone.Create(display,anchor.transform);clone.transform.localPosition=Vector3.zero;
                foreach(var node in clone.GetComponentsInChildren<Transform>(true).Where(t=>t.name.EndsWith("_LOD1",StringComparison.Ordinal)||t.name.EndsWith("_LOD2",StringComparison.Ordinal)).ToArray())if(node!=null)UnityEngine.Object.DestroyImmediate(node.gameObject);
                var bounds=VisibleBounds(clone);var go=new GameObject("Counter camera");UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go,preview);var camera=go.AddComponent<Camera>();camera.scene=preview;camera.orthographic=true;camera.transform.rotation=Quaternion.Euler(12,160,0);camera.transform.position=bounds.center-camera.transform.forward*5;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.13f,.15f,.17f);camera.nearClipPlane=.01f;camera.farClipPlane=20;
                float extent=0;foreach(int x in new[]{-1,1})foreach(int y in new[]{-1,1})foreach(int z in new[]{-1,1}){var p=camera.transform.InverseTransformVector(Vector3.Scale(bounds.extents,new Vector3(x,y,z)));extent=Mathf.Max(extent,Mathf.Abs(p.y),Mathf.Abs(p.x)*.5f);}camera.orthographicSize=extent*1.13f;
                for(int i=0;i<2;i++){var lightObject=new GameObject("Counter light");UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(lightObject,preview);var light=lightObject.AddComponent<Light>();light.type=LightType.Directional;light.intensity=i==0?1.2f:.7f;light.transform.rotation=camera.transform.rotation*Quaternion.Euler(i==0?new Vector3(25,-25,0):new Vector3(-10,125,0));}
                target=new RenderTexture(1400,700,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){antiAliasing=4};target.Create();camera.targetTexture=target;camera.aspect=2;float s=camera.orthographicSize;camera.projectionMatrix=Matrix4x4.Ortho(-s*2,s*2,-s,s,.01f,20);camera.Render();RenderTexture.active=target;pixels=new Texture2D(1400,700,TextureFormat.RGBA32,false,false);pixels.ReadPixels(new Rect(0,0,1400,700),0,0);pixels.Apply();File.WriteAllBytes("MeshyPreviewEvidence/S3B/DISPLAY_COUNTER.png",pixels.EncodeToPNG());
            }
            finally{RenderTexture.active=old;if(target!=null){target.Release();UnityEngine.Object.DestroyImmediate(target);}if(pixels!=null)UnityEngine.Object.DestroyImmediate(pixels);EditorSceneManager.ClosePreviewScene(preview);}
            Debug.Log("S3B_SCENE_COUNTER_AND_CONTRACT_DONE_NO_APP_BUILD");
        }
        public static void Run()
        {
            if(Path.GetFullPath(Application.dataPath+"/..")!="/Users/vokinsilok/DevGame/work/meshy-integration/PreviewProject")throw new InvalidOperationException("S3B_ISOLATED_ONLY");
            var c=JsonUtility.FromJson<S3BPresentationBuilder.Config>(File.ReadAllText("MESHY_S3B_BUILD.json"));
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(c.bodyPrefab);if(prefab==null)throw new InvalidOperationException("S3B_FIT_BODY_FIRST");
            var profile=AssetDatabase.LoadAssetAtPath<CharacterPresentationProfile>(c.profileAsset);var clips=profile.controller.animationClips.Distinct().ToArray();
            Directory.CreateDirectory("MeshyPreviewEvidence/S3B");
            var sheet=new Texture2D(2400,3200,TextureFormat.RGBA32,false,false);var labels=new List<string>();var shape=new Shape{bodyPrefab=c.bodyPrefab,clips=clips.Select(k=>k.name).ToArray(),sameBonesAndRoot=true,allReadable=true};
            try
            {
                for(int row=0;row<4;row++)for(int column=0;column<3;column++)
                {
                    var scene=EditorSceneManager.NewPreviewScene();RenderTexture target=null;Texture2D pixels=null;var old=RenderTexture.active;
                    try
                    {
                        var body=(GameObject)PrefabUtility.InstantiatePrefab(prefab,scene);var source=body.GetComponentsInChildren<SkinnedMeshRenderer>(true)[0];
                        S2RenderClone.RestoreBindPose(body);var skins=body.GetComponentsInChildren<SkinnedMeshRenderer>(true);shape.animators=body.GetComponentsInChildren<Animator>(true).Length;shape.bones=source.bones.Length;
                        foreach(var skin in skins){shape.sameBonesAndRoot&=skin.bones.SequenceEqual(source.bones)&&skin.rootBone==source.rootBone;shape.allReadable&=skin.sharedMesh.isReadable;if(skin.name.StartsWith("Meshy",StringComparison.Ordinal))for(int b=0;b<skin.bones.Length;b++){var expected=skin.bones[b].worldToLocalMatrix*skin.transform.localToWorldMatrix;for(int n=0;n<16;n++)shape.maximumBindMatrixError=Mathf.Max(shape.maximumBindMatrixError,Mathf.Abs(expected[n]-skin.sharedMesh.bindposes[b][n]));}}
                        var animator=body.GetComponentInChildren<Animator>();animator.enabled=false;string pose="BIND";
                        if(row==1||row==2)
                        {
                            string wanted=row==1?"idle":"run";var clip=clips.FirstOrDefault(k=>k.name.IndexOf(wanted,StringComparison.OrdinalIgnoreCase)>=0);
                            if(clip==null)throw new InvalidOperationException("S3B_POSE_CLIP_MISSING "+wanted+" actual="+string.Join(",",shape.clips));
                            clip.SampleAnimation(animator.gameObject,clip.length*(row==1?.35f:.27f));pose=clip.name;
                        }
                        S2AvatarCosmetics.TryApplyToAvatar(body,0,0,0);EquippedClothingVisibility.Apply(body.GetComponentsInChildren<Renderer>(true),4|8|16);
                        if(row==3){var equipment=body.AddComponent<S2EquipmentPresentation>();equipment.Configure(AssetDatabase.LoadAssetAtPath<GameObject>(c.equipment.Single(e=>e.templateName=="ArmorVest").equippedPrefab),AssetDatabase.LoadAssetAtPath<GameObject>(c.equipment.Single(e=>e.templateName=="Helmet").equippedPrefab));equipment.Apply(body,true,true);pose="EQUIPMENT_BIND";}
                        var bounds=VisibleBounds(body);var forward=AnatomicalForward(body.transform);var direction=column==0?forward:column==1?-forward:Vector3.Cross(Vector3.up,forward);
                        var go=new GameObject("S3B contact camera");UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go,scene);var camera=go.AddComponent<Camera>();camera.scene=scene;camera.orthographic=true;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.13f,.15f,.17f);camera.nearClipPlane=.01f;camera.farClipPlane=20;
                        camera.transform.position=bounds.center+direction*4;camera.transform.LookAt(bounds.center);camera.orthographicSize=Mathf.Max(bounds.extents.y,bounds.extents.x)*1.12f;camera.aspect=1;
                        for(int l=0;l<3;l++){var lightObject=new GameObject("S3B contact light");UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(lightObject,scene);var light=lightObject.AddComponent<Light>();light.type=LightType.Directional;light.intensity=l==0?1.1f:.5f;light.shadows=LightShadows.None;light.transform.rotation=camera.transform.rotation*Quaternion.Euler(l==0?new Vector3(25,-25,0):l==1?new Vector3(0,120,0):new Vector3(-20,180,0));}
                        target=new RenderTexture(800,800,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){antiAliasing=4};target.Create();camera.targetTexture=target;camera.aspect=1;float s=camera.orthographicSize;camera.projectionMatrix=Matrix4x4.Ortho(-s,s,-s,s,.01f,20);camera.Render();RenderTexture.active=target;
                        pixels=new Texture2D(800,800,TextureFormat.RGBA32,false,false);pixels.ReadPixels(new Rect(0,0,800,800),0,0);pixels.Apply();sheet.SetPixels(column*800,(3-row)*800,800,800,pixels.GetPixels());
                        string name=pose+"-"+(column==0?"FRONT":column==1?"BACK":"SIDE");labels.Add(name);File.WriteAllBytes("MeshyPreviewEvidence/S3B/"+row+"-"+column+".png",pixels.EncodeToPNG());
                    }
                    finally{RenderTexture.active=old;if(target!=null){target.Release();UnityEngine.Object.DestroyImmediate(target);}if(pixels!=null)UnityEngine.Object.DestroyImmediate(pixels);EditorSceneManager.ClosePreviewScene(scene);}
                }
                sheet.Apply();File.WriteAllBytes("MeshyPreviewEvidence/S3B/CONTACTSHEET.png",sheet.EncodeToPNG());shape.cells=labels.ToArray();File.WriteAllText("MeshyPreviewEvidence/S3B/SHAPE.json",JsonUtility.ToJson(shape,true)+"\n");
                if(shape.animators!=1||!shape.sameBonesAndRoot||!shape.allReadable||shape.maximumBindMatrixError>.01f)throw new InvalidOperationException("S3B_SKIN_SHAPE_MISMATCH "+JsonUtility.ToJson(shape));
                Debug.Log("S3B_CONTACTS_WRITTEN_EDITOR_ONLY_NO_CLIENT_BUILD");
            }
            finally{UnityEngine.Object.DestroyImmediate(sheet);}
        }
        static Bounds VisibleBounds(GameObject root)
        {
            var bounds=new Bounds();bool first=true;foreach(var renderer in root.GetComponentsInChildren<Renderer>(true).Where(r=>r.enabled&&r.gameObject.activeInHierarchy))
            {
                Mesh mesh=null;bool owned=false;if(renderer is SkinnedMeshRenderer skin){mesh=new Mesh();skin.BakeMesh(mesh);owned=true;}else mesh=renderer.GetComponent<MeshFilter>()?.sharedMesh;if(mesh==null)continue;
                var points=mesh.vertices;foreach(int i in mesh.triangles.Distinct()){var p=renderer.transform.TransformPoint(points[i]);if(first){bounds=new Bounds(p,Vector3.zero);first=false;}else bounds.Encapsulate(p);}if(owned)UnityEngine.Object.DestroyImmediate(mesh);
            }return bounds;
        }
        static Vector3 AnatomicalForward(Transform root)
        {
            var lf=S2RenderClone.FindBone(root,"jnt_l_foot");var lt=S2RenderClone.FindBone(root,"jnt_l_toe_base");var rf=S2RenderClone.FindBone(root,"jnt_r_foot");var rt=S2RenderClone.FindBone(root,"jnt_r_toe_base");
            var direction=Vector3.ProjectOnPlane((lt.position-lf.position)+(rt.position-rf.position),Vector3.up);return direction.normalized;
        }
        static Vector3 FaceForward(SkinnedMeshRenderer skin,Transform root)
        {
            var head=S2RenderClone.FindBone(root,"jnt_head");var points=skin.sharedMesh.vertices;var vertices=new HashSet<int>();
            for(int i=0;i<skin.sharedMesh.subMeshCount;i++)if(skin.sharedMaterials[i]!=null&&skin.sharedMaterials[i].name.StartsWith("MI_fac_20_00_a",StringComparison.Ordinal))foreach(int index in skin.sharedMesh.GetTriangles(i))vertices.Add(index);
            var center=Vector3.zero;foreach(int i in vertices)center+=skin.transform.TransformPoint(points[i]);if(vertices.Count!=0)center/=vertices.Count;
            var direction=Vector3.ProjectOnPlane(center-(head!=null?head.position:root.position),Vector3.up);return direction.sqrMagnitude>.0001f?direction.normalized:root.forward;
        }
    }
}
