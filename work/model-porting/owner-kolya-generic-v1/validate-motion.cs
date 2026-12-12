if(UnityEditor.EditorApplication.isPlaying)throw new System.Exception("GENERIC_EDIT_VALIDATION_REQUIRED");var a=UnityEngine.Object.FindFirstObjectByType<UnityEngine.Animator>();bool enabled=a.enabled;a.enabled=false;var ts=a.GetComponentsInChildren<UnityEngine.Transform>();var positions=ts.Select(t=>t.localPosition).ToArray();var rotations=ts.Select(t=>t.localRotation).ToArray();var records=new System.Collections.Generic.List<object>();var skin=a.GetComponentInChildren<UnityEngine.SkinnedMeshRenderer>();var mesh=new UnityEngine.Mesh();
try{
 skin.BakeMesh(mesh);var bind=mesh.vertices.Select(skin.transform.TransformPoint).ToArray();var soles=new[]{Enumerable.Range(0,bind.Length).Where(i=>bind[i].y<.045f&&bind[i].x<-.08f).ToArray(),Enumerable.Range(0,bind.Length).Where(i=>bind[i].y<.045f&&bind[i].x>.08f).ToArray()};
 foreach(string name in new[]{"Idle","Walk"}){
  var clip=UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.AnimationClip>(DevGame.VisualSlice.EditorTools.OwnerKolyaGenericSample.Root+"/"+name+".anim");clip.SampleAnimation(a.gameObject,0);var p0=ts.Select(t=>t.localPosition).ToArray();var q0=ts.Select(t=>t.localRotation).ToArray();clip.SampleAnimation(a.gameObject,clip.length);float loopPosition=ts.Select((t,i)=>UnityEngine.Vector3.Distance(t.localPosition,p0[i])).Max(),loopAngle=ts.Select((t,i)=>UnityEngine.Quaternion.Angle(t.localRotation,q0[i])).Max();
  var footRecords=new System.Collections.Generic.List<object>();var plants=new[]{new System.Collections.Generic.List<UnityEngine.Vector3>(),new System.Collections.Generic.List<UnityEngine.Vector3>()};float minSole=100,maxStanceSole=-100;bool finite=true;var sway=new System.Collections.Generic.List<object>();
  for(int frame=0;frame<=72;frame++){
   float t=clip.length*frame/72;clip.SampleAnimation(a.gameObject,t);skin.BakeMesh(mesh);var v=mesh.vertices.Select(skin.transform.TransformPoint).ToArray();finite&=v.All(p=>float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z));
   for(int side=0;side<2;side++){
    float phase=UnityEngine.Mathf.Repeat((float)frame/72+side*.5f,1);if(name=="Walk"&&phase>=.12f&&phase<=.48f){float hipX=ts.Single(x=>x.name=="jnt_hips").position.x;bool toward=side==0?hipX<0:hipX>0;if(!toward)throw new System.Exception("GENERIC_HIP_SWAY_AWAY_FROM_STANCE");sway.Add(new{frame,side,hipX,toward});}float sole=soles[side].Min(i=>v[i].y);minSole=UnityEngine.Mathf.Min(minSole,sole);
    var foot=ts.Single(x=>x.name==(side==0?"jnt_l_foot":"jnt_r_foot"));if(name=="Walk"&&phase>=.12f&&phase<=.48f){maxStanceSole=UnityEngine.Mathf.Max(maxStanceSole,sole);plants[side].Add(foot.position+UnityEngine.Vector3.forward*.6451612903f*t);}
    footRecords.Add(new{frame,t,side,phase,sole,position=foot.position.ToString("F6")});
   }
  }
  var slip=plants.Select(list=>list.Count==0?0:list.Max(p=>UnityEngine.Vector3.Distance(p,list[0]))).ToArray();
  records.Add(new{name,clip.length,clip.isLooping,loopPosition,loopAngle,minSole,maxStanceSole=name=="Walk"?maxStanceSole:0,stanceAnkleTravel=slip,finite,sway,footRecords,bindings=UnityEditor.AnimationUtility.GetCurveBindings(clip).Length});
 }
}finally{for(int n=0;n<ts.Length;n++){ts[n].localPosition=positions[n];ts[n].localRotation=rotations[n];}a.enabled=enabled;UnityEngine.Object.DestroyImmediate(mesh);}
System.IO.File.WriteAllText(DevGame.VisualSlice.EditorTools.OwnerKolyaGenericSample.Output+"/motion-validation.json",Newtonsoft.Json.JsonConvert.SerializeObject(records,Newtonsoft.Json.Formatting.Indented));return records.Select(r=>r.ToString()).ToArray();
