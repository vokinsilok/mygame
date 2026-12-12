using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using DevGame.S1;
using DevGame.S1.Server;
using DevGame.S4.ContentAuthoring;
using Newtonsoft.Json.Linq;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;
using static DevGame.S4.SceneAuthoring.S4SceneAuthoringShared;

namespace DevGame.S4.SceneAuthoring
{
    // Guarded in-place finalization of the nine produced prefabs, never a rebuild of the 25-source package.
    public static class S4VehicleBallisticsFinalizeNew
    {
        const string DtoSha="e42755809e44a81125902cc19bd83beaaf207e2db4e9ad586e84cb66266e1872";
        static string Output=>S4ActorVehicleCreateNew.Output+"/BallisticsFinalization/v1";
        [MenuItem("DevGame/S4/Scene/4 FinalizeNew nine vehicle ballistic rigs")]
        public static void FinalizeNew()=>Finalize(false);
        public static void ResumeAfterPersistentPrefabValidationFix()=>Finalize(true);
        static void Finalize(bool resume)
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode,"S4_BALLISTIC_EDITOR_ONLY");
            Pin(Full("Assets/DevGame/S1/Runtime/S4VehicleBallisticRig.cs"),DtoSha);
            Require(!File.Exists(Full(Output+"/COMPLETE.json"))&&(resume||!Directory.Exists(Full(Output))),"S4_BALLISTIC_FINALIZATION_EXISTS");
            if(resume){Pin(Full(Output+"/FAILED.json"),"a98d4aca5ca1e04f36636f296711039485c1c3b21e6d1cfa8e0e9d89d1c6d26c");Pin(Full(Output+"/BEFORE.json"),"f069f59f3eca4a4fca25e4bb090205cb4902a21fe9246ef2c922d9155c2333d8");}
            var definitions=S4ActorVehicleCreateNew.ReadVehicleBindings();Require(definitions.Length==9,"S4_BALLISTIC_MATRIX9");
            string index=S4ActorVehicleCreateNew.Output+"/binding-index.json",complete=S4ActorVehicleCreateNew.Output+"/BINDING_COMPLETE.json";
            string indexSha=Hash(Full(index)),completeSha=Hash(Full(complete));var before=new JArray();var models=S4VehicleSettings.Initial(Guid.Parse(S4SceneAuthoringShared.World)).Models;
            var savedBefore=resume?JObject.Parse(File.ReadAllText(Full(Output+"/BEFORE.json"))):null;
            var previous=resume?((JArray)JObject.Parse(File.ReadAllText(Full(Output+"/FAILED.json")))["completed"]).DeepClone() as JArray:new JArray();
            Require(!resume||previous.Count==1&&(string)previous[0]["model"]=="bicycle","S4_BALLISTIC_KNOWN_PARTIAL");
            if(resume){Require((string)savedBefore["sourceIndexSha256"]==indexSha&&(string)savedBefore["sourceCompleteSha256"]==completeSha,"S4_BALLISTIC_RESUME_SOURCE");before=(JArray)savedBefore["prefabs"].DeepClone();Require(before.Count==9,"S4_BALLISTIC_RESUME_BEFORE9");}
            foreach(var d in definitions)
            {
                string path=AssetDatabase.GetAssetPath(d.Prefab);
                if(resume)
                {
                    var original=before.Cast<JObject>().Single(x=>(string)x["model"]==d.ModelId&&(string)x["prefab"]==path);var done=previous.Cast<JObject>().SingleOrDefault(x=>(string)x["model"]==d.ModelId);
                    Pin(Full(path),done==null?(string)original["sha256"]:(string)done["afterSha256"]);Pin(Full(path+".meta"),(string)original["metaSha256"]);
                    var netBefore=d.Prefab.GetComponent<NetworkObject>();Require(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(netBefore,out string g,out long l)&&g==(string)original["guid"]&&l==(long)original["networkLocalId"]&&NetworkHash(netBefore)==(long)original["networkHash"],"S4_BALLISTIC_RESUME_NETWORK_ID");
                    if(done!=null){d.Prefab.GetComponent<S4VehicleBallisticRig>().Validate(models.Single(m=>m.Id==d.ModelId));continue;}
                    Require(d.Prefab.GetComponent<S4VehicleBallisticRig>()==null,"S4_BALLISTIC_RESUME_UNPROVED_RIG");continue;
                }
                Require(d.Prefab.GetComponent<S4VehicleBallisticRig>()==null,"S4_BALLISTIC_ALREADY_BOUND:"+d.ModelId);
                var net=d.Prefab.GetComponent<NetworkObject>();string guid="";long local=0;Require(net!=null&&AssetDatabase.TryGetGUIDAndLocalFileIdentifier(net,out guid,out local),"S4_BALLISTIC_NETWORK_ID");
                before.Add(new JObject{{"model",d.ModelId},{"prefab",path},{"sha256",Hash(Full(path))},{"metaSha256",Hash(Full(path+".meta"))},{"guid",guid},{"networkLocalId",local},{"networkHash",NetworkHash(net)}});
            }
            if(!resume){Mk(Output);Json(Output+"/BEFORE.json",new JObject{{"sourceIndex",index},{"sourceIndexSha256",indexSha},{"sourceCompleteSha256",completeSha},{"prefabs",before}});}
            var after=previous;
            try
            {
                foreach(JObject input in before)
                {
                    string path=(string)input["prefab"],modelId=(string)input["model"];if(after.Cast<JObject>().Any(x=>(string)x["model"]==modelId))continue;Pin(Full(path),(string)input["sha256"]);Pin(Full(path+".meta"),(string)input["metaSha256"]);
                    var root=PrefabUtility.LoadPrefabContents(path);
                    try
                    {
                        var model=models.Single(m=>m.Id==modelId);var lod=root.GetComponent<LODGroup>();Require(lod!=null&&lod.GetLODs().Length==3,"S4_BALLISTIC_REAL_LODS");
                        var meshes=lod.GetLODs()[0].renderers.ToDictionary(r=>r.name,StringComparer.Ordinal);var rig=root.AddComponent<S4VehicleBallisticRig>();var parts=new List<S4VehicleBallisticPartBinding>();var geometry=new JArray();
                        var queryRoot=new GameObject("BallisticSemanticQueries");queryRoot.transform.SetParent(root.transform,false);queryRoot.layer=S4VehicleBallisticRig.QueryLayer;
                        foreach(var slot in model.Slots)
                        {
                            var shapes=new List<Collider>();float energy,penetration,thickness;S2SurfaceKind kind=S2SurfaceKind.Metal;
                            switch(slot.Kind)
                            {
                                case S4VehiclePartKind.Body:
                                    energy=BodyEnergy(model.Category);penetration=4;thickness=model.Category==S4VehicleCategory.Truck?.004f:.002f;
                                    foreach(var source in meshes.Values.Where(r=>BodyMesh(model.Category,r.name)))
                                    {bool glass=source.name.IndexOf("Glass",StringComparison.OrdinalIgnoreCase)>=0||source.name.IndexOf("Windshield",StringComparison.OrdinalIgnoreCase)>=0||source.name=="Windscreen";shapes.Add(MeshBox(source,slot.Id,glass?S2SurfaceKind.Glass:S2SurfaceKind.Metal,glass?.005f:thickness));}
                                    Require(shapes.Count>0&&shapes.Count<=64,"S4_BALLISTIC_BODY_EXACT_MESH_SET:"+modelId);break;
                                case S4VehiclePartKind.Wheel:
                                    energy=180;penetration=0;thickness=.025f;string wheel="Wheel_"+int.Parse(slot.Id.Substring("wheel-".Length)).ToString("00");Require(meshes.ContainsKey(wheel),"S4_BALLISTIC_EXACT_WHEEL:"+wheel);shapes.Add(MeshBox(meshes[wheel],slot.Id,S2SurfaceKind.Wood,thickness));break;
                                case S4VehiclePartKind.Battery:
                                    energy=200;penetration=6;thickness=.008f;Require(meshes.ContainsKey("BatteryCase"),"S4_BALLISTIC_BATTERY_CASE");shapes.Add(MeshBox(meshes["BatteryCase"],slot.Id,kind,thickness));break;
                                case S4VehiclePartKind.Engine:
                                    energy=450;penetration=12;thickness=.025f;
                                    string engine=model.Category==S4VehicleCategory.Boat?"OutboardCowling":model.Category==S4VehicleCategory.Helicopter?"EngineHousing":"EngineBlock";
                                    if(meshes.TryGetValue(engine,out var engineMesh))shapes.Add(MeshBox(engineMesh,slot.Id,kind,thickness));
                                    else shapes.Add(ServiceBox(root.transform,queryRoot.transform,"EngineService",slot.Id,EngineSize(model.Category),kind,thickness));break;
                                case S4VehiclePartKind.Fuel:
                                    energy=250;penetration=3;thickness=.0015f;
                                    if(meshes.TryGetValue("FuelTank",out var tank))shapes.Add(MeshBox(tank,slot.Id,kind,thickness));
                                    else shapes.Add(ServiceBox(root.transform,queryRoot.transform,"FuelService",slot.Id,new Vector3(.36f,.22f,.52f),kind,thickness));break;
                                case S4VehiclePartKind.Fluid:
                                    energy=180;penetration=3;thickness=.001f;shapes.Add(ServiceBox(root.transform,queryRoot.transform,"FluidService",slot.Id,new Vector3(.18f,.19f,.16f),S2SurfaceKind.Wood,thickness));break;
                                case S4VehiclePartKind.WaterPropulsor:
                                    energy=240;penetration=5;thickness=.012f;foreach(var source in meshes.Values.Where(r=>r.name=="OutboardLeg"||r.name=="PropellerShaft"||r.name.StartsWith("PropellerBlade_",StringComparison.Ordinal)))shapes.Add(MeshBox(source,slot.Id,kind,thickness));break;
                                case S4VehiclePartKind.Rotor:
                                    energy=250;penetration=8;thickness=.006f;foreach(var source in meshes.Values.Where(r=>r.name=="MainRotorMast"||r.name=="MainRotorHub"||r.name.StartsWith("MainRotorBlade_",StringComparison.Ordinal)||r.name.StartsWith("TailRotorBlade_",StringComparison.Ordinal)))shapes.Add(MeshBox(source,slot.Id,kind,thickness));break;
                                default:throw new InvalidDataException("S4_BALLISTIC_UNHANDLED_SLOT:"+slot.Id);
                            }
                            Require(shapes.Count>0,"S4_BALLISTIC_EMPTY_SLOT:"+slot.Id);parts.Add(new S4VehicleBallisticPartBinding{SlotId=slot.Id,QueryShapes=shapes.ToArray(),JoulesPerHp=energy,MinimumPenetration=penetration});geometry.Add(new JObject{{"slot",slot.Id},{"energyJoulesPerHp",energy},{"minimumPenetration",penetration},{"queryPaths",new JArray(shapes.Select(c=>PathOf(root.transform,c.transform)))}});
                        }
                        rig.Parts=parts.ToArray();var seats=new List<S4VehicleBallisticSeatBinding>();var replica=new SerializedObject(root.GetComponent<S4VehicleReplica>());var authoredSeats=replica.FindProperty("seats");Require(authoredSeats.arraySize==model.Seats,"S4_BALLISTIC_SEATS_COUNT");
                        var motorSeats=new SerializedObject(root.GetComponent<S4VehicleServerMotor>()).FindProperty("seatAnchors");Require(motorSeats.arraySize==model.Seats,"S4_BALLISTIC_MOTOR_SEATS_COUNT");
                        for(int seatIndex=0;seatIndex<model.Seats;seatIndex++)
                        {var entry=authoredSeats.GetArrayElementAtIndex(seatIndex);var seat=(Transform)entry.FindPropertyRelative("SeatAnchor").objectReferenceValue;var eye=(Transform)entry.FindPropertyRelative("EyeAnchor").objectReferenceValue;Require(motorSeats.GetArrayElementAtIndex(seatIndex).objectReferenceValue==seat,"S4_BALLISTIC_ACTUAL_MOTOR_REPLICA_SEAT_REFERENCE");seats.Add(SeatShapes(root.transform,seat,eye,seatIndex));}
                        rig.Seats=seats.ToArray();Physics.SyncTransforms();var all=rig.Parts.SelectMany(p=>p.QueryShapes).Concat(rig.Seats.SelectMany(s=>s.BodyShapes).Select(s=>s.Shape)).ToArray();rig.LocalQueryBounds=SweptBounds(root,S4VehicleBallisticRig.MeasureLocalBounds(root.transform,all),all);rig.Validate(model);
                        // Explicitly prove no new query reference entered the authoritative solver hull.
                        var motor=new SerializedObject(root.GetComponent<S4VehicleServerMotor>());var hull=motor.FindProperty("hullColliders");for(int n=0;n<hull.arraySize;n++)Require(!all.Contains(hull.GetArrayElementAtIndex(n).objectReferenceValue as Collider),"S4_BALLISTIC_QUERY_IN_SOLVER");
                        Pin(Full(path),(string)input["sha256"]);PrefabUtility.SaveAsPrefabAsset(root,path);
                        after.Add(new JObject{{"model",modelId},{"prefab",path},{"beforeSha256",input["sha256"]},{"afterSha256",Hash(Full(path))},{"queryCount",all.Length},{"parts",geometry},{"seats",rig.Seats.Length},{"localQueryBounds",JObject.Parse(JsonUtility.ToJson(new BoundRecord{Bounds=rig.LocalQueryBounds}))["Bounds"]}});
                    }
                    finally{PrefabUtility.UnloadPrefabContents(root);}
                    AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);var saved=AssetDatabase.LoadAssetAtPath<GameObject>(path);saved.GetComponent<S4VehicleBallisticRig>().Validate(models.Single(m=>m.Id==modelId));var savedNet=saved.GetComponent<NetworkObject>();Require(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(savedNet,out string afterGuid,out long afterLocal)&&afterGuid==(string)input["guid"]&&afterLocal==(long)input["networkLocalId"]&&NetworkHash(savedNet)==(long)input["networkHash"],"S4_BALLISTIC_NETWORK_ID_CHANGED");Pin(Full(path+".meta"),(string)input["metaSha256"]);
                }
                Pin(Full(index),indexSha);Pin(Full(complete),completeSha);Require(after.Count==9&&S4ActorVehicleCreateNew.ReadVehicleBindings().Length==9,"S4_BALLISTIC_SOURCE_REFERENCES");
                Json(Output+"/COMPLETE.json",new JObject{{"schema","devgame-s4-ballistic-finalization-v1"},{"sourceIndex",index},{"sourceIndexSha256",indexSha},{"originalCompleteSha256",completeSha},{"runtimeDtoSha256",DtoSha},{"prefabs",after},{"status","Editor authoring complete; no game/bullet/art PASS"}});AssetDatabase.SaveAssets();AssetDatabase.Refresh();
            }
            catch(Exception ex){string failed=Output+(resume?"/RESUME_32_FAILED.json":"/FAILED.json");Require(!File.Exists(Full(failed)),"S4_BALLISTIC_FAILURE_REFUSE_OVERWRITE");Json(failed,new JObject{{"error",ex.ToString()},{"completed",after},{"retry","guarded partial; no blind rebuild/overwrite"}});throw;}
        }
        static Bounds SweptBounds(GameObject root,Bounds initial,Collider[] shapes)
        {
            var presentation=root.GetComponent<S4VehicleMechanicalPresentation>();Require(presentation!=null,"S4_BALLISTIC_MECHANICAL_PRESENTATION");
            foreach(var sweep in new[]{Tuple.Create(presentation.MainRotorPivot,1),Tuple.Create(presentation.TailRotorPivot,0),Tuple.Create(presentation.PropellerPivot,2)})
            {
                var pivot=sweep.Item1;if(pivot==null)continue;var relevant=shapes.Where(c=>c.transform.IsChildOf(pivot)).ToArray();Require(relevant.Length>0,"S4_BALLISTIC_MOVING_QUERY_REFERENCE:"+pivot.name);var bounds=S4VehicleBallisticRig.MeasureLocalBounds(pivot,relevant);float radial=0,lo=bounds.min[sweep.Item2],hi=bounds.max[sweep.Item2];
                foreach(var corner in Corners(bounds)){var q=corner;q[sweep.Item2]=0;radial=Mathf.Max(radial,q.magnitude);}var size=Vector3.one*(radial*2);size[sweep.Item2]=hi-lo;var center=Vector3.zero;center[sweep.Item2]=(lo+hi)/2;foreach(var p in Corners(new Bounds(center,size)))initial.Encapsulate(root.transform.InverseTransformPoint(pivot.TransformPoint(p)));
            }
            foreach(var wheel in presentation.Wheels)
            {
                Require(wheel.VisualPivot!=null&&wheel.ServerCollider!=null,"S4_BALLISTIC_WHEEL_SWEEP_REFERENCE");var relevant=shapes.Where(c=>c.transform.IsChildOf(wheel.VisualPivot)).ToArray();Require(relevant.Length>0,"S4_BALLISTIC_WHEEL_QUERY_REFERENCE");float radius=Corners(S4VehicleBallisticRig.MeasureLocalBounds(wheel.VisualPivot,relevant)).Max(p=>p.magnitude)+wheel.ServerCollider.suspensionDistance;Vector3 center=root.transform.InverseTransformPoint(wheel.VisualPivot.position);initial.Encapsulate(center-Vector3.one*radius);initial.Encapsulate(center+Vector3.one*radius);
            }
            return initial;
        }
        static IEnumerable<Vector3> Corners(Bounds b){for(int x=0;x<2;x++)for(int y=0;y<2;y++)for(int z=0;z<2;z++)yield return new Vector3(x==0?b.min.x:b.max.x,y==0?b.min.y:b.max.y,z==0?b.min.z:b.max.z);}
        [Serializable]sealed class BoundRecord{public Bounds Bounds;}
        static long NetworkHash(NetworkObject value){var p=new SerializedObject(value).FindProperty("GlobalObjectIdHash");Require(p!=null,"S4_BALLISTIC_NETWORK_HASH_FIELD");return p.longValue;}
        static string PathOf(Transform root,Transform child){var names=new List<string>();for(var t=child;t!=root;t=t.parent){Require(t!=null,"S4_BALLISTIC_PATH");names.Add(t.name);}names.Reverse();return string.Join("/",names);}
        static Transform Exact(Transform root,string name)=>root.GetComponentsInChildren<Transform>(true).Single(t=>t.name==name);
        static bool BodyMesh(S4VehicleCategory category,string name)
        {
            if(name.StartsWith("Wheel",StringComparison.Ordinal)||name.StartsWith("Seat",StringComparison.Ordinal)||name.StartsWith("Headrest",StringComparison.Ordinal))return false;
            string[] roots=category==S4VehicleCategory.Bicycle||category==S4VehicleCategory.Motorcycle||category==S4VehicleCategory.Quad?new[]{"FrameTube","Fork","Saddle"}:category==S4VehicleCategory.Boat?new[]{"Hull","CockpitFloor","Gunwale","Foredeck","Windshield"}:category==S4VehicleCategory.Helicopter?new[]{"LowerFuselage","CabinRoof","BubbleWindshield","PilotSideGlass","CabinSideGlass","TailBoom","TailFin","Tailplane","LandingSkid"}:new[]{"Chassis","CabinFloor","Roof","Bonnet","BootLid","BodySidePanel","SideGlass","Windscreen","RearGlass","PassengerDoor","CargoBed","CabPanel","WindowGlass","DoorL","DoorR","WindowPillar","Sill","FlatbedFloor","FlatbedSide","Tailgate","CargoStake"};
            return roots.Any(p=>name==p||name.StartsWith(p+".",StringComparison.Ordinal)||name.StartsWith(p+"_",StringComparison.Ordinal));
        }
        static float BodyEnergy(S4VehicleCategory c)=>c==S4VehicleCategory.Bicycle?250:c==S4VehicleCategory.Motorcycle?700:c==S4VehicleCategory.Quad?850:c==S4VehicleCategory.Truck?4500:c==S4VehicleCategory.Bus?4000:c==S4VehicleCategory.Helicopter?3000:c==S4VehicleCategory.OffRoad?3000:c==S4VehicleCategory.Boat?1800:2000;
        static Vector3 EngineSize(S4VehicleCategory c)=>c==S4VehicleCategory.Bus?new Vector3(.75f,.65f,.65f):c==S4VehicleCategory.Truck?new Vector3(.62f,.65f,.75f):new Vector3(.6f,.38f,.55f);
        static BoxCollider MeshBox(Renderer source,string slot,S2SurfaceKind kind,float thickness)
        {var mesh=source.GetComponent<MeshFilter>()?.sharedMesh;Require(mesh!=null,"S4_BALLISTIC_MESH_SOURCE:"+source.name);var shape=Box(source.transform,"Ballistic_"+slot,mesh.bounds.center,Vector3.Max(mesh.bounds.size,Vector3.one*.006f));Surface(shape,kind,thickness);return shape;}
        static BoxCollider ServiceBox(Transform root,Transform queries,string anchor,string slot,Vector3 size,S2SurfaceKind kind,float thickness)
        {var service=Exact(root,anchor);var holder=new GameObject("Semantic_"+slot+"_at_"+anchor);holder.transform.SetParent(queries,false);holder.transform.position=service.position;holder.transform.rotation=service.rotation;var result=Box(holder.transform,"PartVolume",Vector3.zero,size);Surface(result,kind,thickness);return result;}
        static BoxCollider Box(Transform parent,string name,Vector3 center,Vector3 size)
        {var go=new GameObject(name);go.layer=S4VehicleBallisticRig.QueryLayer;go.transform.SetParent(parent,false);var box=go.AddComponent<BoxCollider>();box.center=center;box.size=size;box.isTrigger=true;return box;}
        static void Surface(Collider shape,S2SurfaceKind kind,float thickness){var surface=shape.gameObject.AddComponent<S2BallisticSurface>();surface.Kind=kind;surface.ThicknessMetres=thickness;}
        static S4VehicleBallisticSeatBinding SeatShapes(Transform root,Transform seat,Transform eye,int index)
        {
            Require(seat!=null&&eye!=null&&eye.IsChildOf(seat),"S4_BALLISTIC_ACTUAL_SEAT_EYE");var list=new List<S4VehicleBallisticBodyShape>();Vector3 head=seat.InverseTransformPoint(eye.position)+new Vector3(0,.015f,-.045f);
            var h=new GameObject("BallisticRider_Head");h.layer=S4VehicleBallisticRig.QueryLayer;h.transform.SetParent(seat,false);var sphere=h.AddComponent<SphereCollider>();sphere.center=head;sphere.radius=.125f;sphere.isTrigger=true;list.Add(new S4VehicleBallisticBodyShape{Part=S2BodyPart.Head,Shape=sphere});
            list.Add(new S4VehicleBallisticBodyShape{Part=S2BodyPart.Chest,Shape=Box(seat,"BallisticRider_Chest",head+Vector3.down*.29f,new Vector3(.35f,.34f,.23f))});list.Add(new S4VehicleBallisticBodyShape{Part=S2BodyPart.Abdomen,Shape=Box(seat,"BallisticRider_Abdomen",head+Vector3.down*.54f,new Vector3(.31f,.23f,.24f))});
            foreach(float side in new[]{-1f,1f})
            {
                var arm=side<0?S2BodyPart.LeftArm:S2BodyPart.RightArm;var leg=side<0?S2BodyPart.LeftLeg:S2BodyPart.RightLeg;
                Vector3 shoulder=head+new Vector3(side*.22f,-.18f,-.02f),elbow=new Vector3(side*.25f,.24f,.22f),hand=new Vector3(side*.18f,.10f,.34f);
                if(index==0){var steering=root.GetComponentsInChildren<Transform>(true).SingleOrDefault(t=>t.name=="SteeringPivot");if(steering!=null)hand=seat.InverseTransformPoint(steering.position)+new Vector3(side*.12f,0,0);}
                list.Add(new S4VehicleBallisticBodyShape{Part=arm,Shape=Limb(seat,arm+"_Upper",shoulder,elbow,.075f)});list.Add(new S4VehicleBallisticBodyShape{Part=arm,Shape=Limb(seat,arm+"_Forearm",elbow,hand,.065f)});
                Vector3 hip=new Vector3(side*.11f,.02f,0),knee=new Vector3(side*.12f,-.12f,.37f),ankle=new Vector3(side*.12f,-.46f,.43f);list.Add(new S4VehicleBallisticBodyShape{Part=leg,Shape=Limb(seat,leg+"_Thigh",hip,knee,.09f)});list.Add(new S4VehicleBallisticBodyShape{Part=leg,Shape=Limb(seat,leg+"_Lower",knee,ankle,.075f)});
            }
            return new S4VehicleBallisticSeatBinding{SeatIndex=index,SeatAnchor=seat,EyeAnchor=eye,BodyShapes=list.ToArray()};
        }
        static CapsuleCollider Limb(Transform seat,string name,Vector3 a,Vector3 b,float radius)
        {var go=new GameObject("BallisticRider_"+name);go.layer=S4VehicleBallisticRig.QueryLayer;go.transform.SetParent(seat,false);go.transform.localPosition=(a+b)/2;go.transform.localRotation=Quaternion.FromToRotation(Vector3.up,(b-a).normalized);var c=go.AddComponent<CapsuleCollider>();c.direction=1;c.radius=radius;c.height=Vector3.Distance(a,b)+radius*2;c.isTrigger=true;return c;}
    }
}
