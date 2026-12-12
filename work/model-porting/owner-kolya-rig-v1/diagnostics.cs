if(UnityEditor.EditorApplication.isPlaying)throw new System.Exception("RIG_NO_PLAY");
var scene=UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene();
if(scene.path!=DevGame.VisualSlice.EditorTools.OwnerKolyaRigValidation.Scene)throw new System.Exception("RIG_WRONG_SCENE");
var animator=UnityEngine.Object.FindFirstObjectByType<UnityEngine.Animator>();
var skin=animator.GetComponentInChildren<UnityEngine.SkinnedMeshRenderer>();
var transforms=animator.GetComponentsInChildren<UnityEngine.Transform>();
var positions=transforms.Select(t=>t.localPosition).ToArray();var rotations=transforms.Select(t=>t.localRotation).ToArray();var scales=transforms.Select(t=>t.localScale).ToArray();
var bones=transforms.ToDictionary(t=>t.name,t=>t);
System.Action restore=()=>{for(int i=0;i<transforms.Length;i++){transforms[i].localPosition=positions[i];transforms[i].localRotation=rotations[i];transforms[i].localScale=scales[i];}};
System.Action<string,float,UnityEngine.Vector3> rotate=(n,a,axis)=>{var t=bones[n];t.rotation=UnityEngine.Quaternion.AngleAxis(a,axis)*t.rotation;};
var camera=UnityEngine.Object.FindFirstObjectByType<UnityEngine.Camera>();
var cp=camera.transform.position;var cr=camera.transform.rotation;float cf=camera.fieldOfView;
bool cms=camera.allowMSAA,chdr=camera.allowHDR,async=UnityEditor.ShaderUtil.allowAsyncCompilation;
var path=camera.renderingPath;var ct=camera.targetTexture;var active=UnityEngine.RenderTexture.active;var quality=UnityEngine.QualitySettings.skinWeights;
string output=DevGame.VisualSlice.EditorTools.OwnerKolyaRigValidation.Output;
System.IO.Directory.CreateDirectory(output+"/frames");
var records=new System.Collections.Generic.List<object>();
System.Func<UnityEngine.Vector3[]> vertices=()=>{var mesh=new UnityEngine.Mesh();try{skin.BakeMesh(mesh);return mesh.vertices.Select(skin.transform.TransformPoint).ToArray();}finally{UnityEngine.Object.DestroyImmediate(mesh);}};
var baseline=vertices();
System.Action<string,UnityEngine.Vector3,UnityEngine.Vector3,int,int,float> capture=(name,pos,target,width,height,fov)=>{
 var baked=new UnityEngine.Mesh();skin.BakeMesh(baked);
 var snapshot=new UnityEngine.GameObject("Диагностический BakeMesh / временный");snapshot.transform.SetParent(skin.transform,false);
 snapshot.AddComponent<UnityEngine.MeshFilter>().sharedMesh=baked;var mr=snapshot.AddComponent<UnityEngine.MeshRenderer>();mr.sharedMaterials=skin.sharedMaterials;mr.shadowCastingMode=skin.shadowCastingMode;mr.receiveShadows=skin.receiveShadows;
 bool visible=skin.enabled;skin.enabled=false;
 camera.transform.position=pos;camera.transform.LookAt(target);camera.fieldOfView=fov;
 var d=new UnityEngine.RenderTextureDescriptor(width,height,UnityEngine.RenderTextureFormat.ARGB32,24){msaaSamples=4,sRGB=true};
 if(UnityEngine.SystemInfo.GetRenderTextureSupportedMSAASampleCount(d)!=4)throw new System.Exception("RIG_MSAA4_REQUIRED");
 var render=new UnityEngine.RenderTexture(d);d.msaaSamples=1;d.depthBufferBits=0;var resolved=new UnityEngine.RenderTexture(d);var image=new UnityEngine.Texture2D(width,height,UnityEngine.TextureFormat.RGB24,false);
 try{if(!render.Create()||!resolved.Create())throw new System.Exception("RIG_RT_FAILED");camera.targetTexture=render;camera.Render();render.ResolveAntiAliasedSurface(resolved);UnityEngine.RenderTexture.active=resolved;image.ReadPixels(new UnityEngine.Rect(0,0,width,height),0,0);image.Apply();System.IO.File.WriteAllBytes(output+"/frames/"+name+".png",image.EncodeToPNG());}
 finally{camera.targetTexture=null;UnityEngine.RenderTexture.active=null;UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(render);UnityEngine.Object.DestroyImmediate(resolved);skin.enabled=visible;UnityEngine.Object.DestroyImmediate(snapshot);UnityEngine.Object.DestroyImmediate(baked);}
};
try{
 camera.allowMSAA=true;camera.allowHDR=false;camera.renderingPath=UnityEngine.RenderingPath.Forward;UnityEditor.ShaderUtil.allowAsyncCompilation=false;
 foreach(string pose in new[]{"bind","avatar-roundtrip","humanoid-fist","hand","elbow","shoulder","crouch"}){
 restore();
 if(pose.StartsWith("avatar")||pose=="humanoid-fist"){
  var handler=new UnityEngine.HumanPoseHandler(animator.avatar,animator.transform);
  try{var hp=new UnityEngine.HumanPose();handler.GetHumanPose(ref hp);
   if(pose=="humanoid-fist")for(int i=55;i<hp.muscles.Length;i++){if(UnityEngine.HumanTrait.MuscleName[i].Contains("Stretched"))hp.muscles[i]=-.65f;if(UnityEngine.HumanTrait.MuscleName[i].Contains("Spread"))hp.muscles[i]=0;}
   handler.SetHumanPose(ref hp);
  }finally{handler.Dispose();}
 }
 if(pose=="hand")foreach(string side in new[]{"l","r"}){
  var wrist=bones["jnt_"+side+"_hand"];var middle=bones["jnt_"+side+"_hand_middle_01"];var index=bones["jnt_"+side+"_hand_index_01"];var little=bones["jnt_"+side+"_hand_pinky_01"];
  var axis=(index.position-little.position).normalized;
  foreach(string finger in new[]{"index","middle","ring","pinky"})foreach(string segment in new[]{"01","02","03"})rotate("jnt_"+side+"_hand_"+finger+"_"+segment,side=="l"?55:-55,axis);
 }
 if(pose=="elbow")foreach(string side in new[]{"l","r"}){
  var fore=bones["jnt_"+side+"_fore_arm"];var hand=bones["jnt_"+side+"_hand"];
  fore.rotation=UnityEngine.Quaternion.FromToRotation(hand.position-fore.position,new UnityEngine.Vector3(0,.8f,.6f))*fore.rotation;
 }
 if(pose=="shoulder")foreach(string side in new[]{"l","r"}){
  var arm=bones["jnt_"+side+"_arm"];var fore=bones["jnt_"+side+"_fore_arm"];
  arm.rotation=UnityEngine.Quaternion.FromToRotation(fore.position-arm.position,new UnityEngine.Vector3(side=="l"?-1:1,.5f,0))*arm.rotation;
 }
 if(pose=="crouch"){
  bones["jnt_hips"].position+=UnityEngine.Vector3.down*.42f;
  foreach(string side in new[]{"l","r"}){rotate("jnt_"+side+"_up_leg",-55,UnityEngine.Vector3.right);rotate("jnt_"+side+"_leg",105,UnityEngine.Vector3.right);rotate("jnt_"+side+"_foot",-50,UnityEngine.Vector3.right);}
  rotate("jnt_spine_01",15,UnityEngine.Vector3.right);
  float sole=vertices().Min(v=>v.y);bones["jnt_hips"].position-=UnityEngine.Vector3.up*sole;
 }
 UnityEngine.Vector3[] four=null;
 foreach(var policy in new[]{UnityEngine.SkinWeights.FourBones,UnityEngine.SkinWeights.Unlimited}){
  UnityEngine.QualitySettings.skinWeights=policy;
  var v=vertices();if(four==null)four=v;var policyDeltas=v.Select((p,i)=>UnityEngine.Vector3.Distance(p,four[i])).ToArray();var bounds=new UnityEngine.Bounds(v[0],UnityEngine.Vector3.zero);foreach(var point in v)bounds.Encapsulate(point);
  string id=pose+"-"+policy;
  capture(id+"-full",new UnityEngine.Vector3(2.4f,1.25f,3.5f),new UnityEngine.Vector3(0,.95f,0),1280,1600,33);
  if(pose=="bind"||pose=="hand"||pose=="humanoid-fist"||pose=="avatar-roundtrip"){
   var target=(bones["jnt_r_hand_middle_01"].position+bones["jnt_r_hand_middle_03"].position)*.5f;
   capture(id+"-hand",target+new UnityEngine.Vector3(.38f,.2f,.48f),target,1100,1000,30);
  }
  if(pose=="bind"||pose=="crouch")capture(id+"-side",new UnityEngine.Vector3(3.7f,1.1f,.1f),new UnityEngine.Vector3(0,.9f,0),1280,1500,33);
  if(pose=="elbow"||pose=="shoulder"||pose=="crouch")capture(id+"-back",new UnityEngine.Vector3(-2.4f,1.4f,-3.4f),new UnityEngine.Vector3(0,1f,0),1280,1500,33);
  if(pose=="bind"||pose=="elbow"||pose=="shoulder")capture(id+"-upper",new UnityEngine.Vector3(1.9f,1.6f,2.6f),new UnityEngine.Vector3(0,1.43f,0),1400,1000,32);
  records.Add(new{pose,policy=policy.ToString(),maxVsFour=policyDeltas.Max(),rmsVsFour=System.Math.Sqrt(policyDeltas.Select(d=>(double)d*d).Average()),renderer=skin.quality.ToString(),bounds=bounds.ToString("F6"),maxDisplacement=v.Select((p,i)=>UnityEngine.Vector3.Distance(p,baseline[i])).Max(),finite=v.All(p=>float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z)),bones=transforms.Where(t=>t.name.StartsWith("jnt_")).Select(t=>new{name=t.name,position=t.position.ToString("F6"),rotation=t.localRotation.ToString("F6")}).ToArray()});
 }
 }
}finally{restore();UnityEngine.QualitySettings.skinWeights=quality;camera.transform.SetPositionAndRotation(cp,cr);camera.fieldOfView=cf;camera.allowMSAA=cms;camera.allowHDR=chdr;camera.renderingPath=path;camera.targetTexture=ct;UnityEngine.RenderTexture.active=active;UnityEditor.ShaderUtil.allowAsyncCompilation=async;}
var meshData=skin.sharedMesh;var counts=meshData.GetBonesPerVertex();int max=0,over4=0;foreach(var n in counts){max=System.Math.Max(max,n);if(n>4)over4++;}counts.Dispose();
System.IO.File.WriteAllText(output+"/diagnostics.json",Newtonsoft.Json.JsonConvert.SerializeObject(new{version=UnityEngine.Application.unityVersion,records,qualityRestored=UnityEngine.QualitySettings.skinWeights==quality,quality=quality.ToString(),maxInfluences=max,verticesOver4=over4,sceneDirty=scene.isDirty,clips=UnityEditor.AssetDatabase.LoadAllAssetsAtPath(DevGame.VisualSlice.EditorTools.OwnerKolyaRigValidation.Model).OfType<UnityEngine.AnimationClip>().Count()},Newtonsoft.Json.Formatting.Indented));
return new{records=records.Count,qualityRestored=UnityEngine.QualitySettings.skinWeights==quality,maxInfluences=max,verticesOver4=over4};
