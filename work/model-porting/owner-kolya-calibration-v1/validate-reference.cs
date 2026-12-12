var rootPath=DevGame.VisualSlice.EditorTools.OwnerKolyaCalibration.Model;
var importer=(UnityEditor.ModelImporter)UnityEditor.AssetImporter.GetAtPath(rootPath);var scene=UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
var model=UnityEngine.Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(rootPath));UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(model,scene);
try{
 var tool=typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.AvatarSetupTool");var flags=System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic;
 tool.GetMethod("TransferDescriptionToPose",flags,null,new[]{typeof(UnityEditor.SerializedObject),typeof(UnityEngine.Transform)},null).Invoke(null,new object[]{new UnityEditor.SerializedObject(importer),model.transform});
 var map=importer.humanDescription.human.ToDictionary(h=>h.humanName,h=>h.boneName);var bones=model.GetComponentsInChildren<UnityEngine.Transform>().ToDictionary(t=>t,t=>true);
 var method=tool.GetMethods(flags).Single(m=>m.Name=="GetHumanBones"&&m.GetParameters()[0].ParameterType==typeof(System.Collections.Generic.Dictionary<string,string>));var wrappers=method.Invoke(null,new object[]{map,bones});
 var before=(float)tool.GetMethod("GetPoseError",flags).Invoke(null,new[]{wrappers});var validBefore=(bool)tool.GetMethod("IsPoseValid",flags).Invoke(null,new[]{wrappers});
 var transforms=model.GetComponentsInChildren<UnityEngine.Transform>();var rotations=transforms.ToDictionary(t=>t.name,t=>t.localRotation);
 tool.GetMethod("MakePoseValid",flags).Invoke(null,new[]{wrappers});
 var after=(float)tool.GetMethod("GetPoseError",flags).Invoke(null,new[]{wrappers});var validAfter=(bool)tool.GetMethod("IsPoseValid",flags).Invoke(null,new[]{wrappers});
 var changes=transforms.Select(t=>new{t.name,angle=UnityEngine.Quaternion.Angle(rotations[t.name],t.localRotation)}).Where(t=>t.angle>.001f);
 var result=new{before,validBefore,after,validAfter,changes};System.IO.File.WriteAllText("/Users/vokinsilok/DevGame/work/model-porting/owner-kolya-calibration-v1/reference-final-validation.json",Newtonsoft.Json.JsonConvert.SerializeObject(result,Newtonsoft.Json.Formatting.Indented));return result;
}finally{UnityEngine.Object.DestroyImmediate(model);UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);}
