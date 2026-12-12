using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DevGame.S1;
using DevGame.S1.Zone;
using DevGame.World.Population;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object=UnityEngine.Object;

namespace DevGame.S4.ContentAuthoring
{
    public static partial class S4ActorVehicleCreateNew
    {
        static void ImportActualClips(string path,JObject row)
        {
            var importer=(ModelImporter)AssetImporter.GetAtPath(path);
            var defaults=importer.defaultClipAnimations;
            if(defaults==null||defaults.Length!=5)throw new InvalidDataException("S4_BIND_FIVE_ACTUAL_TAKES_REQUIRED:"+Key(row)+":"+string.Join(",",defaults?.Select(c=>c.takeName)??Array.Empty<string>()));
            var originalTakes=new JArray(defaults.Select(c=>new JObject{{"name",c.name},{"takeName",c.takeName},{"firstFrame",c.firstFrame},{"lastFrame",c.lastFrame}}));
            var used=new HashSet<string>(StringComparer.Ordinal);var configured=new List<ModelImporterClipAnimation>();
            foreach(string canonical in Clips)
            {
                var matching=defaults.Where(c=>TakeMatches(c.takeName,canonical)||TakeMatches(c.name,canonical)).ToArray();
                if(matching.Length!=1)throw new InvalidDataException("S4_BIND_ACTUAL_TAKE_UNKNOWN:"+Key(row)+":"+canonical);
                var clip=matching[0];if(!used.Add(clip.takeName))throw new InvalidDataException("S4_BIND_TAKE_REUSED:"+clip.takeName);
                var expected=((JArray)row["clips"]).Cast<JObject>().Single(c=>S(c,"name")==canonical);
                var frames=(JArray)expected["frames"];float length=clip.lastFrame-clip.firstFrame;
                if(Mathf.Abs(length-((float)frames[1]-(float)frames[0]))>1.1f)throw new InvalidDataException("S4_BIND_TAKE_FRAME_RANGE:"+clip.takeName+":"+clip.firstFrame+".."+clip.lastFrame);
                clip.name=canonical;clip.loopTime=canonical=="Idle"||canonical=="Walk"||canonical=="Run";clip.loopPose=false;
                clip.lockRootRotation=true;clip.lockRootHeightY=true;clip.lockRootPositionXZ=true;
                clip.keepOriginalOrientation=true;clip.keepOriginalPositionY=true;clip.keepOriginalPositionXZ=true;clip.heightFromFeet=false;
                clip.wrapMode=clip.loopTime?WrapMode.Loop:WrapMode.ClampForever;configured.Add(clip);
            }
            var attack=configured.Single(c=>c.name=="Attack");
            // Реальные subclips того же source take, без синтеза AnimationCurve.
            // Стадия сервера удерживает non-loop endpoint при задержке следующей projection.
            foreach(var phase in new[]{("AttackWindup",0f,16f),("AttackCommit",17f,25f),("AttackRecovery",26f,35f)})
            {
                configured.Add(new ModelImporterClipAnimation{name=phase.Item1,takeName=attack.takeName,firstFrame=attack.firstFrame+phase.Item2,lastFrame=attack.firstFrame+phase.Item3,loopTime=false,loopPose=false,wrapMode=WrapMode.ClampForever,lockRootRotation=true,lockRootHeightY=true,lockRootPositionXZ=true,keepOriginalOrientation=true,keepOriginalPositionY=true,keepOriginalPositionXZ=true,heightFromFeet=false});
            }
            importer.clipAnimations=configured.ToArray();importer.SaveAndReimport();
            var actual=AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Where(c=>!c.name.StartsWith("__preview__",StringComparison.Ordinal)).ToArray();
            foreach(string expected in Clips.Concat(new[]{"AttackWindup","AttackCommit","AttackRecovery"}))
            {
                var matching=actual.Where(c=>c.name==expected).ToArray();if(matching.Length!=1||matching[0].length<=0||AnimationUtility.GetCurveBindings(matching[0]).Length==0)throw new InvalidDataException("S4_BIND_IMPORTED_CLIP_EMPTY:"+Key(row)+":"+expected);
            }
            WriteJson(Output+"/Inspection/"+Key(row)+"-takes.json",new JObject{{"sourceFbx",path},{"actualDefaultTakes",originalTakes},{"configuredSourceAndPhaseClips",new JArray(configured.Select(c=>new JObject{{"name",c.name},{"takeName",c.takeName},{"firstFrame",c.firstFrame},{"lastFrame",c.lastFrame},{"loop",c.loopTime}}))},{"loadedClips",new JArray(actual.Select(c=>new JObject{{"name",c.name},{"seconds",c.length},{"curveBindings",AnimationUtility.GetCurveBindings(c).Length}}))},{"syntheticCurves",false}});
        }
        static bool TakeMatches(string name,string canonical)=>name==canonical||name!=null&&name.EndsWith("|"+canonical,StringComparison.Ordinal);

        static JObject CreatePopulation(string modelPath,JObject row)
        {
            var profile=ZonePopulationProfiles.Create()[Key(row)];var root=NewVisual(modelPath,row,out var visual);
            try
            {
                var animators=visual.GetComponentsInChildren<Animator>(true);if(animators.Length!=1)throw new InvalidDataException("S4_BIND_ONE_GENERIC_ANIMATOR:"+Key(row));
                var animator=animators[0];animator.enabled=true;animator.applyRootMotion=false;animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
                if(animator.avatar==null||!animator.avatar.isValid||animator.avatar.isHuman)throw new InvalidDataException("S4_BIND_VALID_GENERIC_AVATAR:"+Key(row));
                if(animator.transform!=visual.transform)throw new InvalidDataException("S4_BIND_ANIMATOR_ROOT_UNEXPECTED:"+Key(row)+":"+Relative(visual.transform,animator.transform));
                var clips=AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<AnimationClip>().Where(c=>!c.name.StartsWith("__preview__",StringComparison.Ordinal)).ToDictionary(c=>c.name,StringComparer.Ordinal);
                animator.runtimeAnimatorController=CreatePopulationController(profile,clips);
                var replica=root.AddComponent<S4PopulationReplica>();replica.Animation=animator;replica.AimPivot=Find(visual.transform,"AimPivot");
                replica.AimLocalForward=replica.AimPivot.worldToLocalMatrix.MultiplyVector(root.transform.forward).normalized;
                replica.AimLocalUp=replica.AimPivot.worldToLocalMatrix.MultiplyVector(root.transform.up).normalized;
                if(Vector3.Dot(replica.AimPivot.localToWorldMatrix.MultiplyVector(replica.AimLocalForward).normalized,root.transform.forward)<.999f)throw new InvalidDataException("S4_BIND_AIM_FORWARD_AXIS:"+Key(row));
                var body=root.AddComponent<Rigidbody>();body.isKinematic=true;body.useGravity=false;body.interpolation=RigidbodyInterpolation.None;
                var collider=root.AddComponent<CapsuleCollider>();collider.direction=1;collider.radius=profile.Radius;collider.height=Mathf.Max(profile.Height,2*profile.Radius);collider.center=Vector3.up*(collider.height*.5f);collider.isTrigger=false;
                // Существующая проверка контракта, без Spawn/StartServer/выдачи agent/state.
                replica.ValidateContent(profile,false);
                var prefab=SavePrefab(root,"Population");
                return new JObject{{"profile",profile.Key},{"prefab",AssetDatabase.GetAssetPath(prefab)},{"guid",AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(prefab))},{"aimPivot",Relative(root.transform,replica.AimPivot)},{"aimForward",Vec(replica.AimPivot.forward)},{"opaqueLayer",QueryLayer},{"radiusMetres",profile.Radius},{"heightMetres",collider.height},{"controller",AssetDatabase.GetAssetPath(animator.runtimeAnimatorController)},{"sourceFbx",modelPath},{"defaultTakeCount",5},{"derivedAttackPhaseClips",3}};
            }
            finally{Object.DestroyImmediate(root);}
        }

        sealed class PopulationVisualState
        {
            public AnimatorState State;
            public PopulationBehaviour? Behaviour;
            public PopulationAttackStage? Stage;
            public PopulationAttackKind? Kind;
        }
        static AnimatorController CreatePopulationController(PopulationProfile profile,Dictionary<string,AnimationClip> clips)
        {
            string path=Output+"/Controllers/"+profile.Key+".controller";Directory.CreateDirectory(Path.GetDirectoryName(Full(path)));AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var controller=AnimatorController.CreateAnimatorControllerAtPath(path);
            controller.AddParameter(new AnimatorControllerParameter{name="PopulationState",type=AnimatorControllerParameterType.Int,defaultInt=(int)PopulationBehaviour.Rest});
            controller.AddParameter("AttackStage",AnimatorControllerParameterType.Int);controller.AddParameter("AttackKind",AnimatorControllerParameterType.Int);
            controller.AddParameter(new AnimatorControllerParameter{name="Health",type=AnimatorControllerParameterType.Float,defaultFloat=profile.Health});controller.AddParameter("Carcass",AnimatorControllerParameterType.Bool);
            var sm=controller.layers[0].stateMachine;var alive=new List<PopulationVisualState>();
            foreach(PopulationBehaviour behaviour in Enum.GetValues(typeof(PopulationBehaviour)))
            {
                if(behaviour==PopulationBehaviour.Dead||behaviour==PopulationBehaviour.Attack)continue;
                string motion=behaviour==PopulationBehaviour.Rest?"Idle":behaviour==PopulationBehaviour.Chase||behaviour==PopulationBehaviour.Flank||behaviour==PopulationBehaviour.Fear?"Run":"Walk";
                var state=sm.AddState(behaviour.ToString());state.motion=clips[motion];state.writeDefaultValues=false;alive.Add(new PopulationVisualState{State=state,Behaviour=behaviour});
            }
            var waiting=sm.AddState("AttackAwaitStage");waiting.motion=clips["Idle"];waiting.writeDefaultValues=false;alive.Add(new PopulationVisualState{State=waiting,Behaviour=PopulationBehaviour.Attack,Stage=PopulationAttackStage.None});
            foreach(var attack in profile.Attacks)
            foreach(var spec in new[]{(PopulationAttackStage.Windup,"AttackWindup",attack.Windup),(PopulationAttackStage.Commit,"AttackCommit",attack.CommitSeconds),(PopulationAttackStage.Recovery,"AttackRecovery",attack.Recovery)})
            {
                var state=sm.AddState(attack.Kind+"_"+spec.Item1);state.motion=clips[spec.Item2];state.speed=clips[spec.Item2].length/Mathf.Max(.01f,spec.Item3);state.writeDefaultValues=false;
                alive.Add(new PopulationVisualState{State=state,Behaviour=PopulationBehaviour.Attack,Stage=spec.Item1,Kind=attack.Kind});
            }
            var death=sm.AddState("Death");death.motion=clips["Death"];death.writeDefaultValues=false;death.speed=1;
            // Единственные AnyState переходы ведут в Death. У Death нет выхода и
            // отсутствует путь обратно даже при последующем изменении параметров.
            var deadCarcass=sm.AddAnyStateTransition(death);Transition(deadCarcass);deadCarcass.AddCondition(AnimatorConditionMode.If,0,"Carcass");
            var deadHealth=sm.AddAnyStateTransition(death);Transition(deadHealth);deadHealth.AddCondition(AnimatorConditionMode.Less,.0001f,"Health");
            var deadBehaviour=sm.AddAnyStateTransition(death);Transition(deadBehaviour);deadBehaviour.AddCondition(AnimatorConditionMode.Equals,(int)PopulationBehaviour.Dead,"PopulationState");
            foreach(var from in alive)foreach(var to in alive)
            {
                if(from==to)continue;var t=from.State.AddTransition(to.State);Transition(t);
                t.AddCondition(AnimatorConditionMode.IfNot,0,"Carcass");t.AddCondition(AnimatorConditionMode.Greater,0,"Health");
                t.AddCondition(AnimatorConditionMode.Equals,(int)to.Behaviour.Value,"PopulationState");
                if(to.Stage.HasValue)t.AddCondition(AnimatorConditionMode.Equals,(int)to.Stage.Value,"AttackStage");
                if(to.Kind.HasValue)t.AddCondition(AnimatorConditionMode.Equals,(int)to.Kind.Value,"AttackKind");
            }
            sm.defaultState=alive.Single(x=>x.Behaviour==PopulationBehaviour.Rest).State;
            EditorUtility.SetDirty(controller);return controller;
        }
        static void Transition(AnimatorStateTransition t)
        {
            t.hasExitTime=false;t.hasFixedDuration=true;t.duration=.045f;t.offset=0;t.canTransitionToSelf=false;t.interruptionSource=TransitionInterruptionSource.None;t.orderedInterruption=true;
        }
    }
}
