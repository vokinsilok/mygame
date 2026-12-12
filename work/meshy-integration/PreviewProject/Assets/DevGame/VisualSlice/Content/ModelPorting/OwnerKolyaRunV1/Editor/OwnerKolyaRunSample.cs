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
using DevGame.VisualSlice.RunPreview;

namespace DevGame.VisualSlice.EditorTools
{
    public static class OwnerKolyaRunSample
    {
        public const string Root="Assets/DevGame/VisualSlice/Content/ModelPorting/OwnerKolyaRunV1";
        public const string Model=Root+"/OwnerKolyaRun.fbx";
        public const string Scene="Assets/DevGame/VisualSlice/Scenes/OwnerKolyaRunSample.unity";
        public static string Output=>Path.GetFullPath("../../../work/model-porting/owner-kolya-run-v1");
        public static string Source=>Path.GetFullPath("../../../assets-source/visual-slice/animations/owner-kolya-run-v1");
        public static void Create(bool resumePartial=false)
        {
            if(EditorApplication.isPlaying)throw new InvalidOperationException("RUN_NO_PLAY_AUTHORING");
            if(resumePartial){if(EditorSceneManager.GetActiveScene().path!=Scene||File.Exists(Root+"/Run.anim")||File.Exists(Root+"/Run.anim"))throw new InvalidOperationException("RUN_PARTIAL_IMPORT_ONLY");}
            else if(EditorSceneManager.GetActiveScene().isDirty||File.Exists(Model)||File.Exists(Scene))throw new InvalidOperationException("RUN_NEW_CLEAN_TARGET_REQUIRED");
            if(!resumePartial&&!AssetDatabase.CopyAsset(OwnerKolyaBuilder.ModelPath,Model))throw new InvalidOperationException("RUN_COPY_FAILED");
            var importer=(ModelImporter)AssetImporter.GetAtPath(Model);importer.animationType=ModelImporterAnimationType.Generic;importer.optimizeGameObjects=false;importer.importAnimation=true;importer.SaveAndReimport();
            var scene=EditorSceneManager.OpenScene(resumePartial?Scene:OwnerKolyaBuilder.ScenePath);if(!resumePartial)EditorSceneManager.SaveScene(scene,Scene);
            var old=UnityEngine.Object.FindFirstObjectByType<SkinnedMeshRenderer>();var oldInstance=PrefabUtility.GetOutermostPrefabInstanceRoot(old.gameObject);var placement=oldInstance.transform.parent;
            var actor=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Model));actor.transform.SetParent(placement,false);actor.transform.localPosition=oldInstance.transform.localPosition;actor.transform.localRotation=oldInstance.transform.localRotation;actor.transform.localScale=oldInstance.transform.localScale;
            actor.name="OwnerKolyaRunV1";actor.GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterials=old.sharedMaterials;UnityEngine.Object.DestroyImmediate(oldInstance);
            // После импорта Unity fake-null не совпадает с CLR-null; оператор ?? здесь непригоден.
            var animator=actor.GetComponent<Animator>();if(animator==null)animator=actor.AddComponent<Animator>();animator.enabled=false;animator.applyRootMotion=false;
            var author=new PoseAuthor(actor.transform,JObject.Parse(File.ReadAllText(Source+"/AUTHORING.json")));
            var idle=AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/DevGame/VisualSlice/Content/ModelPorting/OwnerKolyaGenericV1/Idle.anim");AnimationClip run=null;
            try{run=author.Bake();}finally{author.Restore();}
            var controller=AnimatorController.CreateAnimatorControllerAtPath(Root+"/Sample.controller");controller.AddParameter("Run",AnimatorControllerParameterType.Bool);
            var machine=controller.layers[0].stateMachine;var idleState=machine.AddState("Idle");idleState.motion=idle;var runState=machine.AddState("Run");runState.motion=run;machine.defaultState=idleState;
            var enter=idleState.AddTransition(runState);enter.hasExitTime=false;enter.hasFixedDuration=true;enter.duration=.22f;enter.AddCondition(AnimatorConditionMode.If,0,"Run");
            var leave=runState.AddTransition(idleState);leave.hasExitTime=false;leave.hasFixedDuration=true;leave.duration=.22f;leave.AddCondition(AnimatorConditionMode.IfNot,0,"Run");
            animator.runtimeAnimatorController=controller;animator.enabled=true;
            PrefabUtility.SaveAsPrefabAsset(placement.gameObject,Root+"/RunSample.prefab");
            var preview=placement.gameObject.AddComponent<RunSamplePreview>();preview.Actor=animator;preview.SourceCamera=UnityEngine.Object.FindFirstObjectByType<Camera>();preview.VisualSpeed=(float)author.Config["targetSpeed"];preview.IdleSeconds=(float)author.Config["previewIdleSeconds"];preview.RunSeconds=(float)author.Config["previewRunSeconds"];
            // Небольшие напольные ориентиры показывают скольжение относительно мира.
            var material=new Material(Shader.Find("Standard")){name="ContactMarkers",color=new Color(.35f,.37f,.39f)};AssetDatabase.CreateAsset(material,Root+"/ContactMarkers.mat");
            var markerRoot=new GameObject("Контактные ориентиры / только sample");
            for(int n=-4;n<80;n++){var marker=GameObject.CreatePrimitive(PrimitiveType.Cube);marker.name="Полоса "+n;marker.transform.SetParent(markerRoot.transform);marker.transform.position=new Vector3(0,.002f,n*.5f);marker.transform.localScale=new Vector3(2,.003f,.008f);UnityEngine.Object.DestroyImmediate(marker.GetComponent<Collider>());marker.GetComponent<Renderer>().sharedMaterial=material;}
            preview.SourceCamera.transform.position=new Vector3(2.8f,1.25f,4.5f);preview.SourceCamera.transform.LookAt(new Vector3(0,.95f,0));preview.SourceCamera.fieldOfView=32;
            GameObject.Find("Нейтральный пол / масштаб и тень").transform.localScale=Vector3.one*8;AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        }
        public static void ReviseOwnSample()
        {
            if(File.Exists(Output+"/product-manifest.json"))throw new InvalidOperationException("RUN_FROZEN_PRODUCT");
            if(EditorApplication.isPlaying||EditorSceneManager.GetActiveScene().path!=Scene)throw new InvalidOperationException("RUN_OWN_SCENE_REQUIRED");
            var animator=UnityEngine.Object.FindFirstObjectByType<Animator>();bool enabled=animator.enabled;animator.enabled=false;
            var author=new PoseAuthor(animator.transform,JObject.Parse(File.ReadAllText(Source+"/AUTHORING.json")));
            try{author.Bake();}finally{author.Restore();animator.enabled=enabled;}
            GameObject.Find("Нейтральный пол / масштаб и тень").transform.localScale=Vector3.one*8;
            var prefab=PrefabUtility.LoadPrefabContents(Root+"/RunSample.prefab");try{var preview=prefab.GetComponent<RunSamplePreview>();if(preview!=null)UnityEngine.Object.DestroyImmediate(preview);PrefabUtility.SaveAsPrefabAsset(prefab,Root+"/RunSample.prefab");}finally{PrefabUtility.UnloadPrefabContents(prefab);}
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
            private readonly int leftPlant,rightPlant;
            private readonly SkinnedMeshRenderer skin;
            public PoseAuthor(Transform actor,JObject config)
            {
                this.actor=actor;Config=config;all=actor.GetComponentsInChildren<Transform>();bones=all.ToDictionary(t=>t.name,t=>t);positions=all.Select(t=>t.localPosition).ToArray();rotations=all.Select(t=>t.localRotation).ToArray();worldPositions=all.ToDictionary(t=>t.name,t=>t.position);worldRotations=all.ToDictionary(t=>t.name,t=>t.rotation);skin=actor.GetComponentInChildren<SkinnedMeshRenderer>();
                var mesh=new Mesh();try{skin.BakeMesh(mesh);var v=mesh.vertices.Select(skin.transform.TransformPoint).ToArray();leftSole=Enumerable.Range(0,v.Length).Where(i=>v[i].y<.045f&&v[i].x<-.08f).ToArray();rightSole=Enumerable.Range(0,v.Length).Where(i=>v[i].y<.045f&&v[i].x>.08f).ToArray();leftPlant=leftSole.Where(i=>v[i].y<leftSole.Min(j=>v[j].y)+.015f).OrderByDescending(i=>v[i].z).First();rightPlant=rightSole.Where(i=>v[i].y<rightSole.Min(j=>v[j].y)+.015f).OrderByDescending(i=>v[i].z).First();}finally{UnityEngine.Object.DestroyImmediate(mesh);}
                if(leftSole.Length==0||rightSole.Length==0)throw new InvalidOperationException("RUN_SOLE_POINTS_REQUIRED");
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
            private void Pose(float phase)
            {
                Restore();float tau=Mathf.PI*2,T=(float)Config["cycleSeconds"],duty=(float)Config["stanceFraction"],speed=(float)Config["targetSpeed"];
                float contact=T*duty,flight=T*.5f-contact,gravity=(float)Config["gravityForTrajectory"],apex=gravity*flight*flight/8,compression=gravity*flight*contact/(2*Mathf.PI),half=Mathf.Repeat(phase,.5f);
                float hipY=half<duty?(float)Config["contactPelvisY"]-compression*Mathf.Sin(Mathf.PI*half/duty):(float)Config["contactPelvisY"]+4*apex*((half-duty)/(.5f-duty))*(1-(half-duty)/(.5f-duty));
                var hips=bones["jnt_hips"];hips.position=new Vector3(worldPositions["jnt_hips"].x-.018f*Mathf.Cos(tau*(phase-duty*.5f)),hipY,worldPositions["jnt_hips"].z);
                Rotate("jnt_spine_01",(float)Config["torsoLeanDegrees"],Vector3.right);Rotate("jnt_spine_03",4*Mathf.Sin(tau*phase),Vector3.up);Rotate("jnt_head",-6,Vector3.right);Rotate("jnt_head",2*Mathf.Sin(tau*phase),Vector3.up);
                foreach(string side in new[]{"l","r"})
                {
                    float sign=side=="l"?-1:1,p=Mathf.Repeat(phase+(side=="r"?.5f:0),1),z=0,y=0,pitch=0;
                    if(p<duty){float u=p/duty;z=speed*contact*.5f-speed*T*p;pitch=u<.5f?Mathf.Lerp((float)Config["contactPitchDegrees"][0],(float)Config["contactPitchDegrees"][1],u*2):Mathf.Lerp((float)Config["contactPitchDegrees"][1],(float)Config["contactPitchDegrees"][2],(u-.5f)*2);}
                    else
                    {
                        float u=(p-duty)/(1-duty);var keys=(JArray)Config["swingKeys"];
                        for(int n=0;n<keys.Count-1;n++){var a=keys[n];var b=keys[n+1];float start=(float)a["u"],end=(float)b["u"];if(u<start||u>end)continue;float span=end-start,t=(u-start)/span;
                            z=Hermite((float)a["z"],(float)b["z"],(float)a["dzdu"]*span,(float)b["dzdu"]*span,t);y=Mathf.Max(0,Hermite((float)a["height"],(float)b["height"],(float)a["dydu"]*span,(float)b["dydu"]*span,t));pitch=Mathf.Lerp((float)a["pitch"],(float)b["pitch"],t);break;}
                    }
                    string foot="jnt_"+side+"_foot";var ankle=worldPositions[foot];ankle.x=sign*(float)Config["footHalfWidth"];ankle.z=worldPositions["jnt_hips"].z+z;ankle.y+=y;
                    var footRotation=Quaternion.AngleAxis(pitch,Vector3.right)*worldRotations[foot];var ids=side=="l"?leftSole:rightSole;int anchorId=side=="l"?leftPlant:rightPlant;var contactTarget=new Vector3(ankle.x,0,worldPositions["jnt_hips"].z+z);
                    Solve("jnt_"+side+"_up_leg","jnt_"+side+"_leg",foot,ankle,Vector3.forward);bones[foot].rotation=footRotation;
                    var mesh=new Mesh();try{for(int pass=0;pass<2;pass++){skin.BakeMesh(mesh);var v=mesh.vertices;float min=ids.Min(i=>skin.transform.TransformPoint(v[i]).y);var actualAnchor=skin.transform.TransformPoint(v[anchorId]);ankle.x+=contactTarget.x-actualAnchor.x;ankle.z+=contactTarget.z-actualAnchor.z;ankle.y+=y-min;Solve("jnt_"+side+"_up_leg","jnt_"+side+"_leg",foot,ankle,Vector3.forward);bones[foot].rotation=footRotation;}}finally{UnityEngine.Object.DestroyImmediate(mesh);}
                    if(Vector3.Distance(bones[foot].position,ankle)>.008f)throw new InvalidOperationException("RUN_LEG_REACH_REQUIRED "+phase+" "+side+" error="+Vector3.Distance(bones[foot].position,ankle)+" target="+ankle);
                    float swing=-(float)Config["armSwingDegrees"]*Mathf.Cos(tau*(p-duty*.5f)),flex=(float)Config["elbowFlexDegrees"];
                    var upper=bones["jnt_"+side+"_arm"];var lower=bones["jnt_"+side+"_fore_arm"];var hand=bones["jnt_"+side+"_hand"];
                    var upperDirection=(Quaternion.AngleAxis(-swing,Vector3.right)*Vector3.down+Vector3.right*sign*.12f).normalized;
                    upper.rotation=Quaternion.FromToRotation(lower.position-upper.position,upperDirection)*upper.rotation;
                    var foreDirection=Quaternion.AngleAxis(-flex,Vector3.right)*upperDirection;lower.rotation=Quaternion.FromToRotation(hand.position-lower.position,foreDirection)*lower.rotation;
                    var handDirection=bones["jnt_"+side+"_hand_middle_01"].position-hand.position;hand.rotation=Quaternion.FromToRotation(handDirection,foreDirection)*hand.rotation;
                    var axis=(bones["jnt_"+side+"_hand_index_01"].position-bones["jnt_"+side+"_hand_pinky_01"].position).normalized;
                    foreach(string finger in new[]{"index","middle","ring","pinky"})foreach(string segment in new[]{"01","02","03"})Rotate("jnt_"+side+"_hand_"+finger+"_"+segment,(side=="l"?1:-1)*(segment=="01"?(float)Config["fingerCurlDegrees"][0]:segment=="02"?(float)Config["fingerCurlDegrees"][1]:(float)Config["fingerCurlDegrees"][2]),axis);
                }
            }
            public AnimationClip Bake()
            {
                string name="Run";float duration=(float)Config["cycleSeconds"];int frames=Mathf.RoundToInt(duration*(int)Config["fps"]);
                var sampled=new List<object>();var tracked=all.Where(t=>t.name.StartsWith("jnt_")).ToArray();var channels=tracked.ToDictionary(t=>t,t=>Enumerable.Range(0,7).Select(_=>new List<Keyframe>()).ToArray());
                for(int frame=0;frame<=frames;frame++)
                {
                    float time=duration*frame/frames;Pose(frame==frames?0:(float)frame/frames);
                    foreach(var t in tracked){var p=t.localPosition;var q=t.localRotation;float[] values={p.x,p.y,p.z,q.x,q.y,q.z,q.w};for(int n=0;n<7;n++)channels[t][n].Add(new Keyframe(time,values[n]));}
                    sampled.Add(new{time,phase=frame==frames?0:(float)frame/frames,bones=tracked.Select(t=>new{name=t.name,position=new[]{t.localPosition.x,t.localPosition.y,t.localPosition.z},rotation=new[]{t.localRotation.x,t.localRotation.y,t.localRotation.z,t.localRotation.w}}).ToArray()});
                }
                var clip=new AnimationClip{name="OwnerKolya_"+name+"_v1",frameRate=(int)Config["fps"],wrapMode=WrapMode.Loop};string[] properties={"m_LocalPosition.x","m_LocalPosition.y","m_LocalPosition.z","m_LocalRotation.x","m_LocalRotation.y","m_LocalRotation.z","m_LocalRotation.w"};
                foreach(var t in tracked)for(int n=0;n<7;n++){var keys=channels[t][n].ToArray();if(keys.Max(k=>k.value)-keys.Min(k=>k.value)<.000001f)keys=new[]{new Keyframe(0,keys[0].value),new Keyframe(duration,keys[0].value)};var curve=new AnimationCurve(keys);for(int k=0;k<curve.length;k++){AnimationUtility.SetKeyLeftTangentMode(curve,k,AnimationUtility.TangentMode.Linear);AnimationUtility.SetKeyRightTangentMode(curve,k,AnimationUtility.TangentMode.Linear);}AnimationUtility.SetEditorCurve(clip,EditorCurveBinding.FloatCurve(AnimationUtility.CalculateTransformPath(t,actor),typeof(Transform),properties[n]),curve);}
                clip.EnsureQuaternionContinuity();var settings=AnimationUtility.GetAnimationClipSettings(clip);settings.loopTime=true;settings.loopBlend=false;AnimationUtility.SetAnimationClipSettings(clip,settings);var existing=AssetDatabase.LoadAssetAtPath<AnimationClip>(Root+"/"+name+".anim");if(existing==null)AssetDatabase.CreateAsset(clip,Root+"/"+name+".anim");else{EditorUtility.CopySerialized(clip,existing);UnityEngine.Object.DestroyImmediate(clip);clip=existing;EditorUtility.SetDirty(clip);}File.WriteAllText(Source+"/"+name+"-keys.json",JsonConvert.SerializeObject(new{name,duration,fps=(int)Config["fps"],contactAnchors=new[]{leftPlant,rightPlant},samples=sampled},Formatting.None));return clip;
            }
        }
    }
}
