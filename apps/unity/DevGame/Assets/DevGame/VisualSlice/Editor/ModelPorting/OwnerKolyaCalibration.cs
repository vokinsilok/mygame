using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DevGame.VisualSlice.EditorTools
{
    public static class OwnerKolyaCalibration
    {
        public const string Root="Assets/DevGame/VisualSlice/Content/ModelPorting/OwnerKolyaCalibrationV1";
        public const string Model=Root+"/OwnerKolyaCalibration.fbx";
        public const string Scene="Assets/DevGame/VisualSlice/Scenes/OwnerKolyaCalibration.unity";
        public static string Output=>Path.GetFullPath("../../../work/model-porting/owner-kolya-calibration-v1");
        private const BindingFlags Flags=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        public static void Create()
        {
            if(Application.unityVersion!="6000.3.27f1")throw new InvalidOperationException("CALIBRATION_EDITOR_VERSION_REQUIRED");
            if(EditorApplication.isPlaying||EditorSceneManager.GetActiveScene().isDirty||File.Exists(Model)||File.Exists(Scene))throw new InvalidOperationException("CALIBRATION_NEW_CLEAN_TARGET_REQUIRED");
            Directory.CreateDirectory(Root);AssetDatabase.Refresh();
            if(!AssetDatabase.CopyAsset(OwnerKolyaRigValidation.Model,Model))throw new InvalidOperationException("CALIBRATION_COPY_FAILED");
            var importer=(ModelImporter)AssetImporter.GetAtPath(Model);var description=importer.humanDescription;
            var preview=EditorSceneManager.NewPreviewScene();var instance=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Model));
            instance.name=AssetDatabase.LoadAssetAtPath<GameObject>(Model).name;
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(instance,preview);
            try
            {
                // Штатное выравнивание Editor пересчитывает reference pose после изменения finger mapping.
                // Внутренний API проверен на закреплённом Editor; runtime от него не зависит.
                var tool=typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.AvatarSetupTool",true);
                tool.GetMethod("TransferDescriptionToPose",Flags,null,new[]{typeof(SerializedObject),typeof(Transform)},null).Invoke(null,new object[]{new SerializedObject(importer),instance.transform});
                var mappings=description.human.ToDictionary(h=>h.humanName,h=>h.boneName);
                var bones=instance.GetComponentsInChildren<Transform>().ToDictionary(t=>t,t=>true);
                var getBones=tool.GetMethods(Flags).Single(m=>m.Name=="GetHumanBones"&&m.GetParameters()[0].ParameterType==typeof(Dictionary<string,string>));
                var wrappers=getBones.Invoke(null,new object[]{mappings,bones});
                float before=(float)tool.GetMethod("GetPoseError",Flags).Invoke(null,new[]{wrappers});
                var previous=instance.GetComponentsInChildren<Transform>().ToDictionary(t=>t.name,t=>t.localRotation);
                tool.GetMethod("MakePoseValid",Flags).Invoke(null,new[]{wrappers});
                float after=(float)tool.GetMethod("GetPoseError",Flags).Invoke(null,new[]{wrappers});
                bool valid=(bool)tool.GetMethod("IsPoseValid",Flags).Invoke(null,new[]{wrappers});
                if(!valid||after>.001f)throw new InvalidOperationException("CALIBRATION_REFERENCE_INVALID");
                description.skeleton=(SkeletonBone[])tool.GetMethod("GetSkeletonBones",Flags).Invoke(null,new object[]{instance.transform});
                importer.humanDescription=description;importer.SaveAndReimport();
                File.WriteAllText(Output+"/reference-correction.json",JsonConvert.SerializeObject(new{before,after,valid,changes=instance.GetComponentsInChildren<Transform>().Select(t=>new{t.name,angle=Quaternion.Angle(previous[t.name],t.localRotation)}).Where(t=>t.angle>.001f).ToArray()},Formatting.Indented));
                File.WriteAllText(Root+"/ReferencePose.json",JsonConvert.SerializeObject(new{editor=Application.unityVersion,status="failed-neutral-roundtrip",description.upperArmTwist,description.lowerArmTwist,description.upperLegTwist,description.lowerLegTwist,mapping=description.human.Select(h=>new{h.humanName,h.boneName,h.limit.useDefaultValues}),skeleton=description.skeleton.Select(b=>new{b.name,position=new[]{b.position.x,b.position.y,b.position.z},rotation=new[]{b.rotation.x,b.rotation.y,b.rotation.z,b.rotation.w},scale=new[]{b.scale.x,b.scale.y,b.scale.z}})},Formatting.Indented));
            }
            finally{UnityEngine.Object.DestroyImmediate(instance);EditorSceneManager.ClosePreviewScene(preview);}
            var avatar=AssetDatabase.LoadAllAssetsAtPath(Model).OfType<Avatar>().Single();if(!avatar.isValid||!avatar.isHuman)throw new InvalidOperationException("CALIBRATION_AVATAR_INVALID");
            var scene=EditorSceneManager.OpenScene(OwnerKolyaRigValidation.Scene);EditorSceneManager.SaveScene(scene,Scene);
            var old=UnityEngine.Object.FindFirstObjectByType<SkinnedMeshRenderer>();var oldInstance=PrefabUtility.GetOutermostPrefabInstanceRoot(old.gameObject);
            var parent=oldInstance.transform.parent;var materials=old.sharedMaterials;
            var replacement=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Model));replacement.transform.SetParent(parent,false);
            replacement.transform.localPosition=oldInstance.transform.localPosition;replacement.transform.localRotation=oldInstance.transform.localRotation;replacement.transform.localScale=oldInstance.transform.localScale;
            replacement.name="OwnerKolyaCalibrationV1 / отдельный Avatar";replacement.GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterials=materials;replacement.GetComponent<Animator>().enabled=false;
            UnityEngine.Object.DestroyImmediate(oldInstance);PrefabUtility.SaveAsPrefabAsset(parent.gameObject,Root+"/OwnerKolyaCalibration.prefab");
            AssetDatabase.Refresh();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        }
    }
}
