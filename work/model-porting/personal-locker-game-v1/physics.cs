if(UnityEditor.EditorApplication.isPlaying)throw new System.Exception("LOCKER_NO_PLAY");
var test=UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
var physics=test.GetPhysicsScene();var records=new System.Collections.Generic.List<object>();
try{
 foreach(string state in new[]{"Closed","Open"}){
  var prefab=UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(DevGame.LockerPort.EditorTools.LockerPort.Root+"/Locker"+state+".prefab");var go=UnityEngine.Object.Instantiate(prefab);UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go,test);
  UnityEngine.Physics.SyncTransforms();physics.Simulate(.02f);
  var colliders=go.GetComponentsInChildren<UnityEngine.BoxCollider>();if(colliders.Length!=13)throw new System.Exception("LOCKER_COLLIDER_COUNT");
  var hits=new System.Collections.Generic.List<object>();
  foreach(var ray in new[]{new{name="front",origin=new UnityEngine.Vector3(0,1,1),direction=UnityEngine.Vector3.back,expected=state=="Closed"?"COL_Door":"COL_Back"},new{name="side",origin=new UnityEngine.Vector3(-1,1,0),direction=UnityEngine.Vector3.right,expected="COL_Right"},new{name="shelf",origin=new UnityEngine.Vector3(0,.65f,0),direction=UnityEngine.Vector3.down,expected="COL_Shelf0"}}){
   bool hit=physics.Raycast(ray.origin,ray.direction,out var rh,3);hits.Add(new{ray.name,hit,actual=hit?rh.collider.name:null,ray.expected,distance=hit?rh.distance:0});if(!hit||rh.collider.name!=ray.expected)throw new System.Exception("LOCKER_RAY_FAILED "+ray.name+" "+(hit?rh.collider.name:"none"));
  }
  var overlaps=new UnityEngine.Collider[16];int cavity=physics.OverlapSphere(new UnityEngine.Vector3(0,1,0),.075f,overlaps,~0,UnityEngine.QueryTriggerInteraction.Ignore);if(cavity!=0)throw new System.Exception("LOCKER_CAVITY_BLOCKED");
  var door=colliders.Single(c=>c.name=="COL_Door");bool boxCast=physics.BoxCast(new UnityEngine.Vector3(0,1,.6f),UnityEngine.Vector3.one*.03f,UnityEngine.Vector3.back,out var cast,UnityEngine.Quaternion.identity,2);if(!boxCast||cast.collider.name!=(state=="Closed"?"COL_Door":"COL_Back"))throw new System.Exception("LOCKER_SHAPECAST_FAILED");
  var sphereGo=new UnityEngine.GameObject("ContactProbe");UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(sphereGo,test);var sphere=sphereGo.AddComponent<UnityEngine.SphereCollider>();sphere.radius=.04f;sphereGo.transform.position=door.transform.TransformPoint(door.center);
  bool contact=UnityEngine.Physics.ComputePenetration(sphere,sphereGo.transform.position,sphereGo.transform.rotation,door,door.transform.position,door.transform.rotation,out var direction,out float depth);if(!contact||depth<=0)throw new System.Exception("LOCKER_CONTACT_FAILED");UnityEngine.Object.DestroyImmediate(sphereGo);
  var pivot=go.GetComponentsInChildren<UnityEngine.Transform>().Single(t=>t.name=="Door_Pivot");
  records.Add(new{state,colliders=colliders.Length,cavity,hits,shapeHit=cast.collider.name,contact,depth,pivot=pivot.position.ToString("F6"),doorCenter=door.transform.TransformPoint(door.center).ToString("F6"),doorSize=door.bounds.size.ToString("F6")});UnityEngine.Object.DestroyImmediate(go);
 }
}finally{UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(test);}
System.IO.File.WriteAllText(DevGame.LockerPort.EditorTools.LockerPort.Output+"/physics.json",Newtonsoft.Json.JsonConvert.SerializeObject(records,Newtonsoft.Json.Formatting.Indented));return records;
