var preview=UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();var records=new System.Collections.Generic.List<object>();var policy=UnityEngine.QualitySettings.skinWeights;
try{foreach(var pair in new[]{new{name="before",path=DevGame.VisualSlice.EditorTools.OwnerKolyaRigValidation.Root+"/OwnerKolyaRigV1.prefab"},new{name="after",path=DevGame.VisualSlice.EditorTools.OwnerKolyaCalibration.Root+"/OwnerKolyaCalibration.prefab"}}){
 var root=UnityEngine.Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(pair.path));UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root,preview);
 try{var a=root.GetComponentInChildren<UnityEngine.Animator>();var skin=root.GetComponentInChildren<UnityEngine.SkinnedMeshRenderer>();var handler=new UnityEngine.HumanPoseHandler(a.avatar,a.transform);
 try{
  System.Func<UnityEngine.Vector3[]> vertices=()=>{var mesh=new UnityEngine.Mesh();try{skin.BakeMesh(mesh);return mesh.vertices.Select(skin.transform.TransformPoint).ToArray();}finally{UnityEngine.Object.DestroyImmediate(mesh);}};
  var importer=(UnityEditor.ModelImporter)UnityEditor.AssetImporter.GetAtPath(pair.name=="before"?DevGame.VisualSlice.EditorTools.OwnerKolyaRigValidation.Model:DevGame.VisualSlice.EditorTools.OwnerKolyaCalibration.Model);
  var tool=typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.AvatarSetupTool");var flags=System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic;
  var lp=a.transform.localPosition;var lr=a.transform.localRotation;var ls=a.transform.localScale;
  tool.GetMethod("TransferDescriptionToPose",flags,null,new[]{typeof(UnityEditor.SerializedObject),typeof(UnityEngine.Transform)},null).Invoke(null,new object[]{new UnityEditor.SerializedObject(importer),a.transform});a.transform.localPosition=lp;a.transform.localRotation=lr;a.transform.localScale=ls;
  UnityEngine.QualitySettings.skinWeights=UnityEngine.SkinWeights.FourBones;var before=vertices();var p=new UnityEngine.HumanPose();handler.GetHumanPose(ref p);var hp=(float[])p.muscles.Clone();
  handler.SetHumanPose(ref p);var after=vertices();var delta=after.Select((v,i)=>UnityEngine.Vector3.Distance(v,before[i])).ToArray();
  records.Add(new{pair.name,policy=UnityEngine.QualitySettings.skinWeights.ToString(),a.avatar.isValid,a.avatar.isHuman,max=delta.Max(),rms=System.Math.Sqrt(delta.Select(d=>(double)d*d).Average()),maxVertex=System.Array.IndexOf(delta,delta.Max()),height=before.Max(v=>v.y)-before.Min(v=>v.y),sole=before.Min(v=>v.y),muscles=UnityEngine.HumanTrait.MuscleName.Select((n,i)=>new{name=n,index=i,value=hp[i]}).ToArray(),outside=UnityEngine.HumanTrait.MuscleName.Select((n,i)=>new{name=n,index=i,value=hp[i]}).Where(m=>System.Math.Abs(m.value)>1.0001f).ToArray()});
 }finally{handler.Dispose();}}
 finally{UnityEngine.Object.DestroyImmediate(root);}
}}finally{UnityEngine.QualitySettings.skinWeights=policy;UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(preview);}
System.IO.File.WriteAllText(DevGame.VisualSlice.EditorTools.OwnerKolyaCalibration.Output+"/reference-roundtrip.json",Newtonsoft.Json.JsonConvert.SerializeObject(records,Newtonsoft.Json.Formatting.Indented));return records;
