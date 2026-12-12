using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using DevGame.VisualSlice.GenericPreview;

namespace DevGame.VisualSlice.EditorTools
{
    public static class OwnerKolyaGenericSample
    {
        public const string Root="Assets/DevGame/VisualSlice/Content/ModelPorting/OwnerKolyaGenericV1";
        public const string Model=Root+"/OwnerKolyaGeneric.fbx";
        public const string Scene="Assets/DevGame/VisualSlice/Scenes/OwnerKolyaGenericSample.unity";
        public static string Output=>Path.GetFullPath("../../../work/model-porting/owner-kolya-generic-v1");
        public static string Source=>Path.GetFullPath("../../../assets-source/visual-slice/animations/owner-kolya-generic-v1");
        public static void Create(bool resumePartial=false)
        {
            if(EditorApplication.isPlaying)throw new InvalidOperationException("GENERIC_NO_PLAY_AUTHORING");
            if(resumePartial){if(EditorSceneManager.GetActiveScene().path!=Scene||File.Exists(Root+"/Idle.anim")||File.Exists(Root+"/Walk.anim"))throw new InvalidOperationException("GENERIC_PARTIAL_IMPORT_ONLY");}
            else if(EditorSceneManager.GetActiveScene().isDirty||File.Exists(Model)||File.Exists(Scene))throw new InvalidOperationException("GENERIC_NEW_CLEAN_TARGET_REQUIRED");
            if(!resumePartial&&!AssetDatabase.CopyAsset(OwnerKolyaBuilder.ModelPath,Model))throw new InvalidOperationException("GENERIC_COPY_FAILED");
            var importer=(ModelImporter)AssetImporter.GetAtPath(Model);importer.animationType=ModelImporterAnimationType.Generic;importer.optimizeGameObjects=false;importer.importAnimation=true;importer.SaveAndReimport();
            var scene=EditorSceneManager.OpenScene(resumePartial?Scene:OwnerKolyaBuilder.ScenePath);if(!resumePartial)EditorSceneManager.SaveScene(scene,Scene);
            var old=UnityEngine.Object.FindFirstObjectByType<SkinnedMeshRenderer>();var oldInstance=PrefabUtility.GetOutermostPrefabInstanceRoot(old.gameObject);var placement=oldInstance.transform.parent;
            var actor=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Model));actor.transform.SetParent(placement,false);actor.transform.localPosition=oldInstance.transform.localPosition;actor.transform.localRotation=oldInstance.transform.localRotation;actor.transform.localScale=oldInstance.transform.localScale;
            actor.name="OwnerKolyaGenericV1";actor.GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterials=old.sharedMaterials;UnityEngine.Object.DestroyImmediate(oldInstance);
            // После импорта Unity fake-null не совпадает с CLR-null; оператор ?? здесь непригоден.
            var animator=actor.GetComponent<Animator>();if(animator==null)animator=actor.AddComponent<Animator>();animator.enabled=false;animator.applyRootMotion=false;
            var author=new PoseAuthor(actor.transform,JObject.Parse(File.ReadAllText(Source+"/AUTHORING.json")));
            AnimationClip idle=null,walk=null;
            try{idle=author.Bake(false);walk=author.Bake(true);}finally{author.Restore();}
            var controller=AnimatorController.CreateAnimatorControllerAtPath(Root+"/Sample.controller");controller.AddParameter("Walk",AnimatorControllerParameterType.Bool);
            var machine=controller.layers[0].stateMachine;var idleState=machine.AddState("Idle");idleState.motion=idle;var walkState=machine.AddState("Walk");walkState.motion=walk;machine.defaultState=idleState;
            var enter=idleState.AddTransition(walkState);enter.hasExitTime=false;enter.hasFixedDuration=true;enter.duration=.22f;enter.AddCondition(AnimatorConditionMode.If,0,"Walk");
            var leave=walkState.AddTransition(idleState);leave.hasExitTime=false;leave.hasFixedDuration=true;leave.duration=.22f;leave.AddCondition(AnimatorConditionMode.IfNot,0,"Walk");
            animator.runtimeAnimatorController=controller;animator.enabled=true;
            PrefabUtility.SaveAsPrefabAsset(placement.gameObject,Root+"/GenericSample.prefab");
            var preview=placement.gameObject.AddComponent<GenericSamplePreview>();preview.Actor=animator;preview.SourceCamera=UnityEngine.Object.FindFirstObjectByType<Camera>();preview.VisualSpeed=(float)author.Config["visualSpeed"];
            // Небольшие напольные ориентиры показывают скольжение относительно мира.
            var material=new Material(Shader.Find("Standard")){name="ContactMarkers",color=new Color(.35f,.37f,.39f)};AssetDatabase.CreateAsset(material,Root+"/ContactMarkers.mat");
            var markerRoot=new GameObject("Контактные ориентиры / только sample");
            for(int n=-4;n<32;n++){var marker=GameObject.CreatePrimitive(PrimitiveType.Cube);marker.name="Полоса "+n;marker.transform.SetParent(markerRoot.transform);marker.transform.position=new Vector3(0,.002f,n*.2f);marker.transform.localScale=new Vector3(2,.003f,.008f);UnityEngine.Object.DestroyImmediate(marker.GetComponent<Collider>());marker.GetComponent<Renderer>().sharedMaterial=material;}
            preview.SourceCamera.transform.position=new Vector3(2.8f,1.25f,4.5f);preview.SourceCamera.transform.LookAt(new Vector3(0,.95f,0));preview.SourceCamera.fieldOfView=32;
            GameObject.Find("Нейтральный пол / масштаб и тень").transform.localScale=Vector3.one*2;AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        }
        public static void ReviseOwnSample()
        {
            if(File.Exists(Output+"/product-manifest.json"))throw new InvalidOperationException("GENERIC_FROZEN_PRODUCT");
            if(EditorApplication.isPlaying||EditorSceneManager.GetActiveScene().path!=Scene)throw new InvalidOperationException("GENERIC_OWN_SCENE_REQUIRED");
            var animator=UnityEngine.Object.FindFirstObjectByType<Animator>();bool enabled=animator.enabled;animator.enabled=false;
            var author=new PoseAuthor(animator.transform,JObject.Parse(File.ReadAllText(Source+"/AUTHORING.json")));
            try{author.Bake(false);author.Bake(true);}finally{author.Restore();animator.enabled=enabled;}
            GameObject.Find("Нейтральный пол / масштаб и тень").transform.localScale=Vector3.one*2;
            var prefab=PrefabUtility.LoadPrefabContents(Root+"/GenericSample.prefab");try{var preview=prefab.GetComponent<GenericSamplePreview>();if(preview!=null)UnityEngine.Object.DestroyImmediate(preview);PrefabUtility.SaveAsPrefabAsset(prefab,Root+"/GenericSample.prefab");}finally{PrefabUtility.UnloadPrefabContents(prefab);}
            AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        }
        private sealed class PoseAuthor
        {
            public readonly JObject Config;
            private readonly Transform actor;
            private readonly Transform[] all;
            private readonly Dictionary<string,Transform> bones;
            private readonly Vector3[] positions;
            private readonly Quaternion[] rotations;
            private readonly Dictionary<string,Vector3> worldPositions;
            private readonly Dictionary<string,Quaternion> worldRotations;
            private readonly int[] leftSole;
            private readonly int[] rightSole;
            private readonly SkinnedMeshRenderer skin;
            public PoseAuthor(Transform actor,JObject config)
            {
                this.actor=actor;Config=config;all=actor.GetComponentsInChildren<Transform>();bones=all.ToDictionary(t=>t.name,t=>t);positions=all.Select(t=>t.localPosition).ToArray();rotations=all.Select(t=>t.localRotation).ToArray();worldPositions=all.ToDictionary(t=>t.name,t=>t.position);worldRotations=all.ToDictionary(t=>t.name,t=>t.rotation);skin=actor.GetComponentInChildren<SkinnedMeshRenderer>();
                var mesh=new Mesh();try{skin.BakeMesh(mesh);var v=mesh.vertices.Select(skin.transform.TransformPoint).ToArray();leftSole=Enumerable.Range(0,v.Length).Where(i=>v[i].y<.045f&&v[i].x<-.08f).ToArray();rightSole=Enumerable.Range(0,v.Length).Where(i=>v[i].y<.045f&&v[i].x>.08f).ToArray();}finally{UnityEngine.Object.DestroyImmediate(mesh);}
                if(leftSole.Length==0||rightSole.Length==0)throw new InvalidOperationException("GENERIC_SOLE_POINTS_REQUIRED");
            }
            public void Restore(){for(int n=0;n<all.Length;n++){all[n].localPosition=positions[n];all[n].localRotation=rotations[n];}}
            private void Rotate(string name,float degrees,Vector3 axis){bones[name].rotation=Quaternion.AngleAxis(degrees,axis)*bones[name].rotation;}
            private void Solve(string upper,string lower,string end,Vector3 target,Vector3 pole)
            {
                var a=bones[upper];var b=bones[lower];var c=bones[end];float l1=Vector3.Distance(a.position,b.position),l2=Vector3.Distance(b.position,c.position);var direction=target-a.position;float distance=direction.magnitude;var unit=direction.normalized;
                float d=Mathf.Clamp(distance,Mathf.Abs(l1-l2)+.0001f,l1+l2-.0001f);float along=(l1*l1-l2*l2+d*d)/(2*d);float height=Mathf.Sqrt(Mathf.Max(0,l1*l1-along*along));var bend=(pole-Vector3.Dot(pole,unit)*unit).normalized;var knee=a.position+unit*along+bend*height;
                a.rotation=Quaternion.FromToRotation(b.position-a.position,knee-a.position)*a.rotation;b.rotation=Quaternion.FromToRotation(c.position-b.position,target-b.position)*b.rotation;
            }
            private static float Hermite(float a,float b,float ta,float tb,float t){float t2=t*t,t3=t2*t;return(2*t3-3*t2+1)*a+(t3-2*t2+t)*ta+(-2*t3+3*t2)*b+(t3-t2)*tb;}
            private void Pose(bool walk,float phase)
            {
                Restore();float tau=Mathf.PI*2;var hips=bones["jnt_hips"];
                hips.position+=new Vector3((walk?-.021f:.004f)*Mathf.Sin(tau*(phase-.1f)),(walk?-(float)Config["walkHipLowering"]:-.012f)+(walk?-(float)Config["walkHipBob"]*Mathf.Cos(2*tau*(phase-(float)Config["hipBobPhase"])):.002f*Mathf.Cos(2*tau*phase)),0);
                Rotate("jnt_spine_01",walk?3.5f:.35f*Mathf.Sin(tau*phase),Vector3.right);Rotate("jnt_spine_03",(walk?1.5f:.6f)*Mathf.Sin(tau*phase),Vector3.up);Rotate("jnt_head",(walk?3:5)*Mathf.Sin(tau*phase),Vector3.up);
                foreach(string side in new[]{"l","r"})
                {
                    float sign=side=="l"?-1:1;float p=Mathf.Repeat(phase+(side=="r"?.5f:0),1);float stance=(float)Config["stanceFraction"],travel=(float)Config["stanceTravel"];
                    float z=0,y=0,pitch=0;
                    if(walk)
                    {
                        if(p<stance){z=travel*.5f-travel*p/stance;if(p<.1f)pitch=-7*(1-p/.1f);else if(p>.5f){float u=(p-.5f)/(stance-.5f);pitch=15*u*u;}}
                        else{float u=(p-stance)/(1-stance);float tangent=-travel/stance*(1-stance);z=Hermite(-travel*.5f,travel*.5f,tangent,tangent,u);y=(float)Config["swingHeight"]*Mathf.Pow(Mathf.Sin(Mathf.PI*u),1.5f);pitch=15*(1-u)-7*u;}
                    }
                    string foot="jnt_"+side+"_foot";var ankle=worldPositions[foot];ankle.x=sign*(float)Config[walk?"footHalfWidth":"idleFootHalfWidth"];ankle.z+=z;
                    var footRotation=Quaternion.AngleAxis(pitch,Vector3.right)*worldRotations[foot];var ids=side=="l"?leftSole:rightSole;
                    // Геометрическая коррекция опоры производится на настоящем mesh, затем запекается в ключи.
                    ankle.y+=y;Solve("jnt_"+side+"_up_leg","jnt_"+side+"_leg",foot,ankle,Vector3.forward);bones[foot].rotation=footRotation;
                    var mesh=new Mesh();try{for(int pass=0;pass<2;pass++){skin.BakeMesh(mesh);var v=mesh.vertices;float min=ids.Min(i=>skin.transform.TransformPoint(v[i]).y);ankle.y+=y-min;Solve("jnt_"+side+"_up_leg","jnt_"+side+"_leg",foot,ankle,Vector3.forward);bones[foot].rotation=footRotation;}}finally{UnityEngine.Object.DestroyImmediate(mesh);}
                    var wrist=worldPositions["jnt_"+side+"_hand"];wrist.x=sign*.29f;wrist.y=.97f+(walk?.006f*Mathf.Cos(2*tau*phase):.002f*Mathf.Sin(tau*phase));wrist.z=.035f+(walk?-.07f*Mathf.Cos(tau*p):0);
                    Solve("jnt_"+side+"_arm","jnt_"+side+"_fore_arm","jnt_"+side+"_hand",wrist,Vector3.back*.8f+Vector3.right*sign*.3f);
                    var hand=bones["jnt_"+side+"_hand"];var direction=bones["jnt_"+side+"_hand_middle_01"].position-hand.position;hand.rotation=Quaternion.FromToRotation(direction,Vector3.Slerp(Vector3.down,(hand.position-bones["jnt_"+side+"_fore_arm"].position).normalized,.65f))*hand.rotation;
                    var axis=(bones["jnt_"+side+"_hand_index_01"].position-bones["jnt_"+side+"_hand_pinky_01"].position).normalized;
                    foreach(string finger in new[]{"index","middle","ring","pinky"})foreach(string segment in new[]{"01","02","03"})Rotate("jnt_"+side+"_hand_"+finger+"_"+segment,(side=="l"?1:-1)*(segment=="01"?12:segment=="02"?18:8),axis);
                }
            }
            public AnimationClip Bake(bool walk)
            {
                string name=walk?"Walk":"Idle";float duration=(float)Config[walk?"walkSeconds":"idleSeconds"];int frames=Mathf.RoundToInt(duration*(int)Config["fps"]);
                var sampled=new List<object>();var tracked=all.Where(t=>t.name.StartsWith("jnt_")).ToArray();var channels=tracked.ToDictionary(t=>t,t=>Enumerable.Range(0,7).Select(_=>new List<Keyframe>()).ToArray());
                for(int frame=0;frame<=frames;frame++)
                {
                    float time=duration*frame/frames;Pose(walk,frame==frames?0:(float)frame/frames);
                    foreach(var t in tracked){var p=t.localPosition;var q=t.localRotation;float[] values={p.x,p.y,p.z,q.x,q.y,q.z,q.w};for(int n=0;n<7;n++)channels[t][n].Add(new Keyframe(time,values[n]));}
                    sampled.Add(new{time,phase=frame==frames?0:(float)frame/frames,bones=tracked.Select(t=>new{name=t.name,position=new[]{t.localPosition.x,t.localPosition.y,t.localPosition.z},rotation=new[]{t.localRotation.x,t.localRotation.y,t.localRotation.z,t.localRotation.w}}).ToArray()});
                }
                var clip=new AnimationClip{name="OwnerKolya_"+name+"_v1",frameRate=(int)Config["fps"],wrapMode=WrapMode.Loop};string[] properties={"m_LocalPosition.x","m_LocalPosition.y","m_LocalPosition.z","m_LocalRotation.x","m_LocalRotation.y","m_LocalRotation.z","m_LocalRotation.w"};
                foreach(var t in tracked)for(int n=0;n<7;n++){var keys=channels[t][n].ToArray();if(keys.Max(k=>k.value)-keys.Min(k=>k.value)<.000001f)keys=new[]{new Keyframe(0,keys[0].value),new Keyframe(duration,keys[0].value)};var curve=new AnimationCurve(keys);for(int k=0;k<curve.length;k++){AnimationUtility.SetKeyLeftTangentMode(curve,k,AnimationUtility.TangentMode.Linear);AnimationUtility.SetKeyRightTangentMode(curve,k,AnimationUtility.TangentMode.Linear);}AnimationUtility.SetEditorCurve(clip,EditorCurveBinding.FloatCurve(AnimationUtility.CalculateTransformPath(t,actor),typeof(Transform),properties[n]),curve);}
                clip.EnsureQuaternionContinuity();var settings=AnimationUtility.GetAnimationClipSettings(clip);settings.loopTime=true;settings.loopBlend=false;AnimationUtility.SetAnimationClipSettings(clip,settings);var existing=AssetDatabase.LoadAssetAtPath<AnimationClip>(Root+"/"+name+".anim");if(existing==null)AssetDatabase.CreateAsset(clip,Root+"/"+name+".anim");else{EditorUtility.CopySerialized(clip,existing);UnityEngine.Object.DestroyImmediate(clip);clip=existing;EditorUtility.SetDirty(clip);}File.WriteAllText(Source+"/"+name+"-keys.json",JsonConvert.SerializeObject(new{name,duration,fps=(int)Config["fps"],samples=sampled},Formatting.None));return clip;
            }
        }
    }
}
