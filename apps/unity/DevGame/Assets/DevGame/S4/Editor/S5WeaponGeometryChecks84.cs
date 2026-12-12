using System;
using System.IO;
using DevGame.S1;
using Newtonsoft.Json.Linq;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S4.Editor
{
    // Isolated physics fixtures only; no authored scene, world or saved character is edited.
    public static class S5WeaponGeometryChecks84
    {
        static readonly JArray Checks=new JArray();
        static void Need(bool condition,string name)
        {if(!condition)throw new InvalidOperationException("S5_GEOMETRY_CHECK:"+name);Checks.Add(name);}
        static GameObject Box(Scene scene,Vector3 position,Vector3 scale,bool trigger=false,Transform parent=null)
        {
            var value=new GameObject("S5 isolated obstacle");SceneManager.MoveGameObjectToScene(value,scene);
            if(parent!=null)value.transform.SetParent(parent,false);
            value.transform.position=position;var shape=value.AddComponent<BoxCollider>();shape.size=scale;shape.isTrigger=trigger;return value;
        }
        public static void Run()
        {
            string repo=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../.."));
            string path=Path.Combine(repo,"work/s5-completion/physics84-r1/RESULT.json");
            if(File.Exists(path))throw new IOException("S5_GEOMETRY_CREATE_ONLY");
            var scene=EditorSceneManager.NewPreviewScene();
            var foreign=EditorSceneManager.NewPreviewScene();
            var physics=scene.GetPhysicsScene();var other=foreign.GetPhysicsScene();
            try
            {
                Need(physics.IsValid()&&other.IsValid()&&physics!=other&&physics!=Physics.defaultPhysicsScene,"separate actual physics scenes");
                var owner=new GameObject("S5 isolated owner");SceneManager.MoveGameObjectToScene(owner,scene);
                int scenario=0;
                foreach(var profile in new[]{S3WeaponCatalog.K1,S3WeaponCatalog.M700})
                foreach(bool ads in new[]{false,true})
                foreach(var direction in new[]{Vector3.forward,new Vector3(1,.2f,0).normalized,new Vector3(-.6f,-.2f,.8f).normalized})
                {
                    string key=(++scenario)+":"+profile.Weapon+":"+ads;
                    float yaw=Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg;
                    Vector3 eye=new Vector3(0,scenario%2==0?.45f:1.6f,0),shoulder=eye-Vector3.up*.205f;
                    Vector3 muzzle=S5WeaponGeometry.Muzzle(eye,yaw,direction,ads,profile);
                    Vector3 expected=profile.Weapon==S1ItemTemplate.Rifle?
                        eye-Vector3.up*.205f+Quaternion.Euler(0,yaw,0)*Vector3.right*.22f+direction*1.37f:
                        eye+Quaternion.LookRotation(direction,Vector3.up)*new Vector3(ads?profile.AdsX:profile.HipX,ads?profile.AdsY:profile.HipY,ads?profile.AdsZ:profile.HipZ);
                    Need(Vector3.Distance(muzzle,expected)<1e-6f,key+":canonical muzzle retained");
                    Need(!S5WeaponGeometry.Blocked(physics,eye,muzzle,owner.transform),key+":clear path");
                    Vector3 middle=Vector3.Lerp(shoulder,muzzle,.6f),perpendicular=Vector3.Cross(muzzle-shoulder,Vector3.up).normalized;
                    var wall=Box(scene,middle,Vector3.one*.12f);Physics.SyncTransforms();physics.Simulate(.01f);
                    Need(S5WeaponGeometry.Blocked(physics,eye,muzzle,owner.transform),key+":solid wall");
                    wall.GetComponent<Collider>().isTrigger=true;Physics.SyncTransforms();physics.Simulate(.01f);
                    Need(!S5WeaponGeometry.Blocked(physics,eye,muzzle,owner.transform),key+":trigger ignored");
                    UnityEngine.Object.DestroyImmediate(wall);
                    var pole=Box(scene,middle+perpendicular*.025f,Vector3.one*.008f);Physics.SyncTransforms();physics.Simulate(.01f);
                    Need(!S4PhysicsQuery.Linecast(physics,shoulder,muzzle,out _,Physics.DefaultRaycastLayers),key+":pole misses old centre ray");
                    Need(S5WeaponGeometry.Blocked(physics,eye,muzzle,owner.transform),key+":barrel radius catches pole");
                    UnityEngine.Object.DestroyImmediate(pole);
                    var overlap=Box(scene,shoulder,Vector3.one*.12f);Physics.SyncTransforms();physics.Simulate(.01f);
                    Need(S5WeaponGeometry.Blocked(physics,eye,muzzle,owner.transform),key+":initial overlap blocked");
                    overlap.transform.SetParent(owner.transform,true);Physics.SyncTransforms();physics.Simulate(.01f);
                    Need(!S5WeaponGeometry.Blocked(physics,eye,muzzle,owner.transform),key+":own hierarchy ignored");
                    UnityEngine.Object.DestroyImmediate(overlap);
                    var roomWall=Box(foreign,middle,Vector3.one*.2f);Physics.SyncTransforms();other.Simulate(.01f);
                    Need(!S5WeaponGeometry.Blocked(physics,eye,muzzle,owner.transform),key+":separate room cannot block surface");
                    Need(S5WeaponGeometry.Blocked(other,eye,muzzle,owner.transform),key+":room checks its own wall");
                    UnityEngine.Object.DestroyImmediate(roomWall);
                }
                var disposedScene=EditorSceneManager.NewPreviewScene();var invalidPhysics=disposedScene.GetPhysicsScene();EditorSceneManager.ClosePreviewScene(disposedScene);
                Need(!invalidPhysics.IsValid()&&S5WeaponGeometry.Blocked(invalidPhysics,Vector3.zero,Vector3.forward,owner.transform),"invalid physics fails closed");
                Need(S5WeaponGeometry.Blocked(physics,Vector3.zero,Vector3.forward,null),"missing owner fails closed");
                Need(S5WeaponGeometry.Blocked(physics,new Vector3(float.NaN,0,0),Vector3.forward,owner.transform),"invalid pose fails closed");
                var output=new JObject{["status"]="ACTUAL_UNITY_ISOLATED_PHYSICS_CHECKS_PASS_NOT_GAMEPLAY",["checks"]=Checks,["count"]=Checks.Count,["scenarios"]=scenario,["barrelRadius"]=S5WeaponGeometry.BarrelRadius,["authoredAssetsChanged"]=false,["savedDataAccessed"]=false};
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write))using(var writer=new StreamWriter(file))writer.Write(output.ToString());
                Debug.Log("S5_WEAPON_GEOMETRY_CHECKS_PASS:"+Checks.Count);
            }
            finally{EditorSceneManager.ClosePreviewScene(foreign);EditorSceneManager.ClosePreviewScene(scene);}
        }
    }
}
