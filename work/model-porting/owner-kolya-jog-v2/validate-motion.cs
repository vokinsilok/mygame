if(UnityEditor.EditorApplication.isPlaying)throw new System.Exception("GENERIC_EDIT_VALIDATION_REQUIRED");var a=UnityEngine.Object.FindFirstObjectByType<UnityEngine.Animator>();bool enabled=a.enabled;a.enabled=false;var ts=a.GetComponentsInChildren<UnityEngine.Transform>();var positions=ts.Select(t=>t.localPosition).ToArray();var rotations=ts.Select(t=>t.localRotation).ToArray();var records=new System.Collections.Generic.List<object>();var skin=a.GetComponentInChildren<UnityEngine.SkinnedMeshRenderer>();var mesh=new UnityEngine.Mesh();
try{
 skin.BakeMesh(mesh);var bind=mesh.vertices.Select(skin.transform.TransformPoint).ToArray();var soles=new[]{Enumerable.Range(0,bind.Length).Where(i=>bind[i].y<.045f&&bind[i].x<-.08f).ToArray(),Enumerable.Range(0,bind.Length).Where(i=>bind[i].y<.045f&&bind[i].x>.08f).ToArray()};
 var source=Newtonsoft.Json.Linq.JObject.Parse(System.IO.File.ReadAllText(System.IO.Path.GetFullPath("../../../assets-source/visual-slice/animations/owner-kolya-run-v1/Run-keys.json")));var anchorIds=((Newtonsoft.Json.Linq.JArray)source["contactAnchors"]).Select(x=>(int)x).ToArray();
 var plantLocals=new[]{ts.Single(t=>t.name=="jnt_l_foot").InverseTransformPoint(bind[anchorIds[0]]),ts.Single(t=>t.name=="jnt_r_foot").InverseTransformPoint(bind[anchorIds[1]])};
 foreach(string name in new[]{"Jog"}){
  var clip=UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.AnimationClip>(DevGame.VisualSlice.JogEditorV2.JogSampleBuilderV2.Root+"/"+name+".anim");clip.SampleAnimation(a.gameObject,0);var p0=ts.Select(t=>t.localPosition).ToArray();var q0=ts.Select(t=>t.localRotation).ToArray();clip.SampleAnimation(a.gameObject,clip.length);float loopPosition=ts.Select((t,i)=>UnityEngine.Vector3.Distance(t.localPosition,p0[i])).Max(),loopAngle=ts.Select((t,i)=>UnityEngine.Quaternion.Angle(t.localRotation,q0[i])).Max();
  var footRecords=new System.Collections.Generic.List<object>();var plants=new[]{new System.Collections.Generic.List<UnityEngine.Vector3>(),new System.Collections.Generic.List<UnityEngine.Vector3>()};float minSole=100,maxStanceSole=-100;bool finite=true;var sway=new System.Collections.Generic.List<object>();
  int bothAir=0;float maxProxyGeometryError=0;for(int frame=0;frame<=120;frame++){
   float t=clip.length*frame/120;clip.SampleAnimation(a.gameObject,t);skin.BakeMesh(mesh);var v=mesh.vertices.Select(skin.transform.TransformPoint).ToArray();finite&=v.All(p=>float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z));
   if(soles.All(ids=>ids.Min(i=>v[i].y)>.005f))bothAir++;
   for(int side=0;side<2;side++){
    float phase=UnityEngine.Mathf.Repeat((float)frame/120+side*.5f,1);if(name=="Jog"&&phase>=.025f&&phase<=.255f){float hipX=ts.Single(x=>x.name=="jnt_hips").position.x;bool toward=side==0?hipX<0:hipX>0;if(!toward)throw new System.Exception("GENERIC_HIP_SWAY_AWAY_FROM_STANCE");sway.Add(new{frame,side,hipX,toward});}float sole=soles[side].Min(i=>v[i].y);minSole=UnityEngine.Mathf.Min(minSole,sole);
    var foot=ts.Single(x=>x.name==(side==0?"jnt_l_foot":"jnt_r_foot"));maxProxyGeometryError=UnityEngine.Mathf.Max(maxProxyGeometryError,UnityEngine.Vector3.Distance(foot.TransformPoint(plantLocals[side]),v[anchorIds[side]]));if(name=="Jog"&&phase>=.025f&&phase<=.255f){maxStanceSole=UnityEngine.Mathf.Max(maxStanceSole,sole);var anchor=v[anchorIds[side]]+UnityEngine.Vector3.forward*3.5f*t;anchor.y=0;plants[side].Add(anchor);}
    footRecords.Add(new{frame,t,side,phase,sole,position=foot.position.ToString("F6")});
   }
  }
  var slip=plants.Select(list=>list.Count==0?0:list.Max(p=>UnityEngine.Vector3.Distance(p,list[0]))).ToArray();
  records.Add(new{name,clip.length,clip.isLooping,loopPosition,loopAngle,minSole,maxStanceSole=name=="Jog"?maxStanceSole:0,stancePlantXZTravel=slip,finite,sway,footRecords,bothAir,maxProxyGeometryError,anchorIds,bindings=UnityEditor.AnimationUtility.GetCurveBindings(clip).Length});
 }
}finally{for(int n=0;n<ts.Length;n++){ts[n].localPosition=positions[n];ts[n].localRotation=rotations[n];}a.enabled=enabled;UnityEngine.Object.DestroyImmediate(mesh);}
System.IO.File.WriteAllText(DevGame.VisualSlice.JogEditorV2.JogSampleBuilderV2.Output+"/motion-validation.json",Newtonsoft.Json.JsonConvert.SerializeObject(records,Newtonsoft.Json.Formatting.Indented));return records.Select(r=>r.ToString()).ToArray();
