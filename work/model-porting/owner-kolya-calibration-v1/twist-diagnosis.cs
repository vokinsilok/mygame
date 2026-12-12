var preview=UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();var records=new System.Collections.Generic.List<object>();
try{foreach(float factor in new[]{.5f,0f,1f}){
 var root=UnityEngine.Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(DevGame.VisualSlice.EditorTools.OwnerKolyaCalibration.Root+"/OwnerKolyaCalibration.prefab"));UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root,preview);UnityEngine.Avatar avatar=null;
 try{var a=root.GetComponentInChildren<UnityEngine.Animator>();var skin=root.GetComponentInChildren<UnityEngine.SkinnedMeshRenderer>();var d=((UnityEditor.ModelImporter)UnityEditor.AssetImporter.GetAtPath(DevGame.VisualSlice.EditorTools.OwnerKolyaCalibration.Model)).humanDescription;
 d.upperArmTwist=factor;d.lowerArmTwist=factor;d.upperLegTwist=factor;d.lowerLegTwist=factor;var skeleton=d.skeleton;var first=skeleton[0];first.name=a.gameObject.name;skeleton[0]=first;d.skeleton=skeleton;
 avatar=UnityEngine.AvatarBuilder.BuildHumanAvatar(a.gameObject,d);if(!avatar.isValid)throw new System.Exception("DIAG_AVATAR_INVALID");
 var handler=new UnityEngine.HumanPoseHandler(avatar,a.transform);var mesh=new UnityEngine.Mesh();
 try{skin.BakeMesh(mesh);var before=mesh.vertices.Select(skin.transform.TransformPoint).ToArray();var pose=new UnityEngine.HumanPose();handler.GetHumanPose(ref pose);handler.SetHumanPose(ref pose);skin.BakeMesh(mesh);var after=mesh.vertices.Select(skin.transform.TransformPoint).ToArray();var delta=after.Select((v,i)=>UnityEngine.Vector3.Distance(v,before[i])).ToArray();records.Add(new{factor,max=delta.Max(),rms=System.Math.Sqrt(delta.Select(v=>(double)v*v).Average())});}
 finally{handler.Dispose();UnityEngine.Object.DestroyImmediate(mesh);}
 }finally{if(avatar!=null)UnityEngine.Object.DestroyImmediate(avatar);UnityEngine.Object.DestroyImmediate(root);}
}}finally{UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(preview);}
System.IO.File.WriteAllText(DevGame.VisualSlice.EditorTools.OwnerKolyaCalibration.Output+"/twist-diagnosis.json",Newtonsoft.Json.JsonConvert.SerializeObject(records,Newtonsoft.Json.Formatting.Indented));return records;
