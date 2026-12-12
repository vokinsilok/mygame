// Исходник helper: импортёр компилирует только в своё выделенное окно Unity.
// Build возвращает несохранённый клип и восстанавливает предоставленную bind-позу.
using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEditor;
namespace DevGame.VisualSlice.JogAuthoringV2
{
    public static class OwnerKolyaJogAuthoringV2
    {
        public static AnimationClip Build(GameObject bindActor,string targetsFile)
        {
            if(bindActor==null)throw new ArgumentNullException(nameof(bindActor));
            if(EditorUtility.IsPersistent(bindActor))throw new InvalidOperationException("JOG_SCENE_INSTANCE_REQUIRED");
            var animator=bindActor.GetComponent<Animator>();
            if(animator!=null&&animator.enabled)throw new InvalidOperationException("JOG_DISABLE_ANIMATOR_REQUIRED");
            VerifyApprovedFrame(bindActor);
            var transforms=bindActor.GetComponentsInChildren<Transform>();
            if(transforms.Select(t=>t.name).Distinct().Count()!=transforms.Length)throw new InvalidOperationException("JOG_UNIQUE_NAMES_REQUIRED");
            var input=JObject.Parse(File.ReadAllText(targetsFile));var config=(JObject)input["config"];var samples=(JArray)input["samples"];
            if((string)input["schema"]!="devgame.owner-kolya-motion-targets.v1"||(float)config["targetSpeed"]!=3.5f||(bool)config["rootMotion"]||samples.Count!=Mathf.RoundToInt((float)config["cycleSeconds"]*(int)config["fps"])+1)throw new InvalidOperationException("JOG_INPUT_CONTRACT_REQUIRED");
            foreach(var value in input.Descendants().OfType<JValue>())if(value.Type==JTokenType.Float&&(double.IsNaN((double)value)||double.IsInfinity((double)value)))throw new InvalidOperationException("JOG_FINITE_REQUIRED");
            var actualNames=transforms.Where(t=>t.name.StartsWith("jnt_")).Select(t=>t.name).OrderBy(x=>x).ToArray();
            var expectedNames=((JArray)input["rig"]["requiredJointNames"]).Select(x=>(string)x).OrderBy(x=>x).ToArray();
            if(!actualNames.SequenceEqual(expectedNames))throw new InvalidOperationException("JOG_RIG_NAMES_REQUIRED");
            var skins=bindActor.GetComponentsInChildren<SkinnedMeshRenderer>();
            if(skins.Length!=1||skins[0].sharedMesh==null||skins[0].sharedMesh.vertexCount!=(int)input["rig"]["vertexCount"])throw new InvalidOperationException("JOG_SOURCE_MESH_REQUIRED");
            var author=new PoseAuthor(bindActor.transform,config,samples);
            try{return author.Bake();}finally{author.Restore();}
        }
        public const string CalibrationPrefab="Assets/DevGame/VisualSlice/Content/ModelPorting/OwnerKolyaRunV1/RunSample.prefab";
        public static void VerifyApprovedFrame(GameObject actor)
        {
            var reference=AssetDatabase.LoadAssetAtPath<GameObject>(CalibrationPrefab);
            var expected=reference.GetComponentInChildren<Animator>(true).transform;var placement=actor.transform.parent;
            if(placement==null||Vector3.Distance(placement.position,reference.transform.localPosition)>.00001f||Quaternion.Angle(placement.rotation,reference.transform.localRotation)>.001f||(placement.lossyScale-reference.transform.localScale).sqrMagnitude>1e-12f||Vector3.Distance(actor.transform.localPosition,expected.localPosition)>.00001f||Quaternion.Angle(actor.transform.localRotation,expected.localRotation)>.001f||(actor.transform.localScale-expected.localScale).sqrMagnitude>1e-12f)throw new InvalidOperationException("JOG_APPROVED_CALIBRATION_REQUIRED");
            var skin=actor.GetComponentInChildren<SkinnedMeshRenderer>();var bones=actor.GetComponentsInChildren<Transform>().ToDictionary(t=>t.name,t=>t);
            if(skin==null||skin.bounds.size.y<1.80f||skin.bounds.size.y>1.90f||(skin.transform.lossyScale-Vector3.one).sqrMagnitude>.00001f)throw new InvalidOperationException("JOG_METRIC_HEIGHT_SCALE_REQUIRED");
            var l=bones["jnt_l_foot"].position;var r=bones["jnt_r_foot"].position;float hips=bones["jnt_hips"].position.y;
            if(l.x>-.08f||r.x<.08f||Mathf.Abs(l.x-r.x)<Mathf.Abs(l.z-r.z)*4||hips<.8f||hips>1.05f)throw new InvalidOperationException("JOG_METRIC_AXES_REQUIRED");
            var raw=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DevGame/VisualSlice/Content/ModelPorting/OwnerKolyaRunV1/OwnerKolyaRun.fbx").GetComponentsInChildren<Transform>().ToDictionary(t=>t.name,t=>t);
            foreach(var actual in actor.GetComponentsInChildren<Transform>().Skip(1))if(!raw.ContainsKey(actual.name)||Vector3.Distance(actual.localPosition,raw[actual.name].localPosition)>.00001f||Quaternion.Angle(actual.localRotation,raw[actual.name].localRotation)>.01f||(actual.localScale-raw[actual.name].localScale).sqrMagnitude>1e-10f)throw new InvalidOperationException("JOG_RAW_BIND_REQUIRED "+actual.name);
        }
        private sealed class PoseAuthor
        {
            public readonly JObject Config;
            private readonly JArray targets;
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
            public PoseAuthor(Transform actor,JObject config,JArray targets)
            {
                this.actor=actor;Config=config;this.targets=targets;all=actor.GetComponentsInChildren<Transform>();bones=all.ToDictionary(t=>t.name,t=>t);positions=all.Select(t=>t.localPosition).ToArray();rotations=all.Select(t=>t.localRotation).ToArray();worldPositions=all.ToDictionary(t=>t.name,t=>t.position);worldRotations=all.ToDictionary(t=>t.name,t=>t.rotation);skin=actor.GetComponentInChildren<SkinnedMeshRenderer>();
                var mesh=new Mesh();try{skin.BakeMesh(mesh);var v=mesh.vertices.Select(skin.transform.TransformPoint).ToArray();leftSole=Enumerable.Range(0,v.Length).Where(i=>v[i].y<.045f&&v[i].x<-.08f).ToArray();rightSole=Enumerable.Range(0,v.Length).Where(i=>v[i].y<.045f&&v[i].x>.08f).ToArray();if(leftSole.Length==0||rightSole.Length==0)throw new InvalidOperationException("JOG_SOLE_POINTS_REQUIRED");leftPlant=leftSole.Where(i=>v[i].y<leftSole.Min(j=>v[j].y)+.015f).OrderByDescending(i=>v[i].z).First();rightPlant=rightSole.Where(i=>v[i].y<rightSole.Min(j=>v[j].y)+.015f).OrderByDescending(i=>v[i].z).First();}finally{UnityEngine.Object.DestroyImmediate(mesh);}
            }
            public void Restore(){for(int n=0;n<all.Length;n++){all[n].localPosition=positions[n];all[n].localRotation=rotations[n];}}
            private void Rotate(string name,float degrees,Vector3 axis){bones[name].rotation=Quaternion.AngleAxis(degrees,axis)*bones[name].rotation;}
            private void Solve(string upper,string lower,string end,Vector3 target,Vector3 pole)
            {
                var a=bones[upper];var b=bones[lower];var c=bones[end];float l1=Vector3.Distance(a.position,b.position),l2=Vector3.Distance(b.position,c.position);var direction=target-a.position;float distance=direction.magnitude;var unit=direction.normalized;
                float d=Mathf.Clamp(distance,Mathf.Abs(l1-l2)+.0001f,l1+l2-.0001f);float along=(l1*l1-l2*l2+d*d)/(2*d);float height=Mathf.Sqrt(Mathf.Max(0,l1*l1-along*along));var bend=(pole-Vector3.Dot(pole,unit)*unit).normalized;var knee=a.position+unit*along+bend*height;
                a.rotation=Quaternion.FromToRotation(b.position-a.position,knee-a.position)*a.rotation;b.rotation=Quaternion.FromToRotation(c.position-b.position,target-b.position)*b.rotation;
            }
            private void Pose(float phase)
            {
                Restore();float tau=Mathf.PI*2;
                int frame=Mathf.RoundToInt(phase*(targets.Count-1));var row=targets[frame];
                var hips=bones["jnt_hips"];hips.position=new Vector3(worldPositions["jnt_hips"].x+(float)row["pelvis"]["x"],(float)row["pelvis"]["y"],worldPositions["jnt_hips"].z);
                Rotate("jnt_spine_01",(float)Config["torsoLeanDegrees"],Vector3.right);Rotate("jnt_spine_03",(float)Config["spineTwistDegrees"]*Mathf.Sin(tau*phase),Vector3.up);Rotate("jnt_head",(float)Config["headCounterLeanDegrees"],Vector3.right);Rotate("jnt_head",(float)Config["headYawDegrees"]*Mathf.Sin(tau*phase),Vector3.up);
                foreach(string side in new[]{"l","r"})
                {
                    float sign=side=="l"?-1:1;var target=row[side=="l"?"left":"right"];
                    float z=(float)target["z"],y=(float)target["height"],pitch=(float)target["pitch"];
                    string foot="jnt_"+side+"_foot";var ankle=worldPositions[foot];ankle.x=sign*(float)Config["footHalfWidth"];ankle.z=worldPositions["jnt_hips"].z+z;ankle.y+=y;
                    var footRotation=Quaternion.AngleAxis(pitch,Vector3.right)*worldRotations[foot];var ids=side=="l"?leftSole:rightSole;int anchorId=side=="l"?leftPlant:rightPlant;var contactTarget=new Vector3(ankle.x,0,worldPositions["jnt_hips"].z+z);
                    Solve("jnt_"+side+"_up_leg","jnt_"+side+"_leg",foot,ankle,Vector3.forward);bones[foot].rotation=footRotation;
                    var mesh=new Mesh();try{for(int pass=0;pass<2;pass++){skin.BakeMesh(mesh);var v=mesh.vertices;float min=ids.Min(i=>skin.transform.TransformPoint(v[i]).y);var actualAnchor=skin.transform.TransformPoint(v[anchorId]);ankle.x+=contactTarget.x-actualAnchor.x;ankle.z+=contactTarget.z-actualAnchor.z;ankle.y+=y-min;Solve("jnt_"+side+"_up_leg","jnt_"+side+"_leg",foot,ankle,Vector3.forward);bones[foot].rotation=footRotation;}}finally{UnityEngine.Object.DestroyImmediate(mesh);}
                    if(Vector3.Distance(bones[foot].position,ankle)>.008f)throw new InvalidOperationException("JOG_LEG_REACH_REQUIRED "+phase+" "+side+" error="+Vector3.Distance(bones[foot].position,ankle)+" target="+ankle);
                    float swing=(float)row[side=="l"?"leftArmSwing":"rightArmSwing"],flex=(float)Config["elbowFlexDegrees"];
                    var upper=bones["jnt_"+side+"_arm"];var lower=bones["jnt_"+side+"_fore_arm"];var hand=bones["jnt_"+side+"_hand"];
                    var upperDirection=(Quaternion.AngleAxis(-swing,Vector3.right)*Vector3.down+Vector3.right*sign*(float)Config["armOutward"]).normalized;
                    upper.rotation=Quaternion.FromToRotation(lower.position-upper.position,upperDirection)*upper.rotation;
                    var foreDirection=Quaternion.AngleAxis(-flex,Vector3.right)*upperDirection;lower.rotation=Quaternion.FromToRotation(hand.position-lower.position,foreDirection)*lower.rotation;
                    var handDirection=bones["jnt_"+side+"_hand_middle_01"].position-hand.position;hand.rotation=Quaternion.FromToRotation(handDirection,foreDirection)*hand.rotation;
                    var axis=(bones["jnt_"+side+"_hand_index_01"].position-bones["jnt_"+side+"_hand_pinky_01"].position).normalized;
                    foreach(string finger in new[]{"index","middle","ring","pinky"})foreach(string segment in new[]{"01","02","03"})Rotate("jnt_"+side+"_hand_"+finger+"_"+segment,(side=="l"?1:-1)*(segment=="01"?(float)Config["fingerCurlDegrees"][0]:segment=="02"?(float)Config["fingerCurlDegrees"][1]:(float)Config["fingerCurlDegrees"][2]),axis);
                }
            }
            public AnimationClip Bake()
            {
                string name="Jog";float duration=(float)Config["cycleSeconds"];int frames=Mathf.RoundToInt(duration*(int)Config["fps"]);
                var tracked=all.Where(t=>t.name.StartsWith("jnt_")).ToArray();var channels=tracked.ToDictionary(t=>t,t=>Enumerable.Range(0,7).Select(_=>new List<Keyframe>()).ToArray());
                for(int frame=0;frame<=frames;frame++)
                {
                    float time=duration*frame/frames;Pose(frame==frames?0:(float)frame/frames);
                    foreach(var t in tracked){var p=t.localPosition;var q=t.localRotation;float[] values={p.x,p.y,p.z,q.x,q.y,q.z,q.w};if(values.Any(x=>float.IsNaN(x)||float.IsInfinity(x)))throw new InvalidOperationException("JOG_POSE_FINITE_REQUIRED");for(int n=0;n<7;n++)channels[t][n].Add(new Keyframe(time,values[n]));}
                }
                var clip=new AnimationClip{name="OwnerKolya_"+name+"_v2",frameRate=(int)Config["fps"],wrapMode=WrapMode.Loop};string[] properties={"m_LocalPosition.x","m_LocalPosition.y","m_LocalPosition.z","m_LocalRotation.x","m_LocalRotation.y","m_LocalRotation.z","m_LocalRotation.w"};
                foreach(var t in tracked)for(int n=0;n<7;n++){var keys=channels[t][n].ToArray();if(keys.Max(k=>k.value)-keys.Min(k=>k.value)<.000001f)keys=new[]{new Keyframe(0,keys[0].value),new Keyframe(duration,keys[0].value)};var curve=new AnimationCurve(keys);for(int k=0;k<curve.length;k++){AnimationUtility.SetKeyLeftTangentMode(curve,k,AnimationUtility.TangentMode.Linear);AnimationUtility.SetKeyRightTangentMode(curve,k,AnimationUtility.TangentMode.Linear);}AnimationUtility.SetEditorCurve(clip,EditorCurveBinding.FloatCurve(AnimationUtility.CalculateTransformPath(t,actor),typeof(Transform),properties[n]),curve);}
                clip.EnsureQuaternionContinuity();var settings=AnimationUtility.GetAnimationClipSettings(clip);settings.loopTime=true;settings.loopBlend=false;AnimationUtility.SetAnimationClipSettings(clip,settings);return clip;
            }
        }
    }
}
