using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DevGame.S1;
using DevGame.S1.Server;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace DevGame.S4.ContentAuthoring
{
    public static partial class S4ActorVehicleCreateNew
    {
        sealed class VehiclePlan
        {
            public Vector3 CenterOfMass;
            public float Suspension,IdleFuel,FullFuel,Fluid,FreeJoules,BodyJoules=5000,OccupantJoules=9000;
            public readonly List<(Vector3 center,Vector3 size)> Boxes=new List<(Vector3,Vector3)>();
            public readonly List<(Vector3 a,Vector3 b,float radius)> Capsules=new List<(Vector3,Vector3,float)>();
            public VehiclePlan Box(Vector3 center,Vector3 size){Boxes.Add((center,size));return this;}
            public VehiclePlan Capsule(Vector3 a,Vector3 b,float radius){Capsules.Add((a,b,radius));return this;}
        }
        static VehiclePlan Plan(string key)
        {
            // Явные начальные параметры authoring, не выводятся из цены или фейкового runtime.
            switch(key)
            {
                case "car":return new VehiclePlan{CenterOfMass=new Vector3(0,.54f,-.10f),Suspension=.22f,IdleFuel=.25f,FullFuel=2.4f,Fluid=.015f,FreeJoules=3000}
                    .Box(new Vector3(0,.43f,0),new Vector3(1.62f,.25f,3.86f)).Box(new Vector3(0,.70f,1.40f),new Vector3(1.60f,.23f,1.10f)).Box(new Vector3(0,.64f,-1.55f),new Vector3(1.62f,.40f,.80f))
                    .Box(new Vector3(0,1.50f,-.15f),new Vector3(1.50f,.10f,1.90f)).Box(new Vector3(-.84f,.70f,-.15f),new Vector3(.08f,.50f,1.80f)).Box(new Vector3(.84f,.70f,-.15f),new Vector3(.08f,.50f,1.80f));
                case "offroad":return new VehiclePlan{CenterOfMass=new Vector3(0,.70f,-.05f),Suspension=.30f,IdleFuel=.35f,FullFuel=3.8f,Fluid=.020f,FreeJoules=4000}
                    .Box(new Vector3(0,.65f,0),new Vector3(1.80f,.32f,4.05f)).Box(new Vector3(0,1.02f,1.36f),new Vector3(1.80f,.35f,1.10f)).Box(new Vector3(0,1.95f,-.15f),new Vector3(1.72f,.11f,2.15f))
                    .Box(new Vector3(-.91f,.95f,-.15f),new Vector3(.09f,.60f,2.15f)).Box(new Vector3(.91f,.95f,-.15f),new Vector3(.09f,.60f,2.15f));
                case "truck":return new VehiclePlan{CenterOfMass=new Vector3(0,.92f,-.55f),Suspension=.26f,IdleFuel=.65f,FullFuel=7.5f,Fluid=.030f,FreeJoules=8000,BodyJoules=14000,OccupantJoules=11000}
                    .Box(new Vector3(0,.68f,0),new Vector3(1.90f,.34f,6.55f)).Box(new Vector3(0,1.10f,-1.35f),new Vector3(2.18f,.18f,3.85f)).Box(new Vector3(-1.08f,1.52f,-1.35f),new Vector3(.08f,.84f,3.85f)).Box(new Vector3(1.08f,1.52f,-1.35f),new Vector3(.08f,.84f,3.85f))
                    .Box(new Vector3(0,2.43f,1.73f),new Vector3(2.02f,.12f,2.10f)).Box(new Vector3(-1.06f,1.34f,1.73f),new Vector3(.08f,.65f,2.10f)).Box(new Vector3(1.06f,1.34f,1.73f),new Vector3(.08f,.65f,2.10f));
                case "bus":return new VehiclePlan{CenterOfMass=new Vector3(0,1.16f,-.20f),Suspension=.24f,IdleFuel=.75f,FullFuel=8,Fluid=.040f,FreeJoules=12000,BodyJoules=22000,OccupantJoules=11000}
                    .Box(new Vector3(0,.88f,0),new Vector3(2.30f,.30f,9.20f)).Box(new Vector3(-1.20f,1.70f,0),new Vector3(.10f,1.65f,8.95f)).Box(new Vector3(1.20f,1.70f,0),new Vector3(.10f,1.65f,8.95f))
                    .Box(new Vector3(0,3.08f,0),new Vector3(2.25f,.12f,8.95f)).Box(new Vector3(0,1.32f,4.18f),new Vector3(2.30f,.70f,.12f)).Box(new Vector3(0,1.40f,-4.18f),new Vector3(2.30f,.90f,.12f));
                case "motorcycle":return new VehiclePlan{CenterOfMass=new Vector3(0,.52f,-.05f),Suspension=.16f,IdleFuel=.09f,FullFuel=.8f,Fluid=.008f,FreeJoules=700,BodyJoules=2200,OccupantJoules=5000}.Box(new Vector3(0,.59f,-.04f),new Vector3(.43f,.58f,1.35f));
                case "quad":return new VehiclePlan{CenterOfMass=new Vector3(0,.50f,-.02f),Suspension=.20f,IdleFuel=.12f,FullFuel=1.15f,Fluid=.010f,FreeJoules=1000,BodyJoules=3000,OccupantJoules=5000}.Box(new Vector3(0,.57f,0),new Vector3(.95f,.44f,1.55f));
                case "bicycle":return new VehiclePlan{CenterOfMass=new Vector3(0,.52f,0),Suspension=.12f,FreeJoules=150,BodyJoules=700,OccupantJoules=4000}
                    .Capsule(new Vector3(0,.43f,0),new Vector3(0,.95f,-.15f),.045f).Capsule(new Vector3(0,.43f,0),new Vector3(0,.99f,.48f),.045f).Capsule(new Vector3(0,.95f,-.15f),new Vector3(0,.99f,.48f),.045f);
                case "boat":return new VehiclePlan{CenterOfMass=new Vector3(0,.40f,-.30f),IdleFuel=.20f,FullFuel=3,Fluid=.020f,FreeJoules=1600,BodyJoules=4000,OccupantJoules=7000}
                    .Box(new Vector3(0,.30f,-.55f),new Vector3(1.42f,.34f,3.15f)).Box(new Vector3(-.85f,.65f,-.5f),new Vector3(.13f,.36f,3.15f)).Box(new Vector3(.85f,.65f,-.5f),new Vector3(.13f,.36f,3.15f))
                    .Box(new Vector3(0,.53f,1.50f),new Vector3(.77f,.34f,1.15f));
                case "helicopter":return new VehiclePlan{CenterOfMass=new Vector3(0,1.25f,-.15f),IdleFuel=.9f,FullFuel=12,Fluid=.040f,FreeJoules=6500,BodyJoules=9000,OccupantJoules=10000}
                    .Box(new Vector3(0,1.12f,.20f),new Vector3(1.68f,.18f,3.0f)).Box(new Vector3(0,2.35f,-.10f),new Vector3(1.55f,.26f,2.60f))
                    .Box(new Vector3(0,2.77f,-5.32f),new Vector3(.12f,1.30f,.65f)).Capsule(new Vector3(0,1.30f,1.35f),new Vector3(0,1.45f,1.90f),.30f)
                    .Capsule(new Vector3(0,1.73f,-1.45f),new Vector3(0,2.24f,-5.25f),.23f).Capsule(new Vector3(-1.02f,.22f,-1.85f),new Vector3(-1.02f,.22f,1.5f),.065f).Capsule(new Vector3(1.02f,.22f,-1.85f),new Vector3(1.02f,.22f,1.5f),.065f);
                default:throw new InvalidDataException("S4_BIND_VEHICLE_PLAN:"+key);
            }
        }
        static JObject CreateVehicle(string modelPath,JObject row)
        {
            string key=Key(row);var settings=S4VehicleSettings.Initial(Guid.Empty);var model=settings.Models.Single(m=>m.Id==key);
            if(model.Seats!=I(row,"seats")||model.Slots.Count(s=>s.Kind==S4VehiclePartKind.Wheel)!=((JArray)row["wheel_rigs"]).Count)throw new InvalidDataException("S4_BIND_MODEL_CONTRACT:"+key);
            var plan=Plan(key);var root=NewVisual(modelPath,row,out var visual);
            try
            {
                VerifyAnchors(root.transform,visual.transform,row);
                var initialParts=InitialParts(model);float chassisKg=F(row,"empty_chassis_kg");
                float nodeKg=(float)initialParts.Cast<JObject>().Sum(p=>I(p,"DryGrams")/1000d+I(p,"FillMl")*(double)I(p,"FluidGramsPerLitre")/1000000d);
                var body=root.AddComponent<Rigidbody>();body.mass=chassisKg+nodeKg;body.centerOfMass=plan.CenterOfMass;
                body.useGravity=true;body.isKinematic=true;body.interpolation=RigidbodyInterpolation.None;body.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;body.maxAngularVelocity=12;
                var profile=S4VehicleMotorProfile.Initial(model.Category);profile.Validate();body.linearDamping=profile.LinearDamping;body.angularDamping=profile.AngularDamping;
                var physicsMaterial=new PhysicsMaterial(key+"_Hull"){dynamicFriction=.50f,staticFriction=.65f,bounciness=.05f,frictionCombine=PhysicsMaterialCombine.Average,bounceCombine=PhysicsMaterialCombine.Minimum};CreateAsset(physicsMaterial,Output+"/Physics/"+key+"_Hull.physicMaterial");
                var hull=CreateHull(root.transform,plan,physicsMaterial);
                var motor=root.AddComponent<S4VehicleServerMotor>();var replica=root.AddComponent<S4VehicleReplica>();var presentation=root.AddComponent<S4VehicleMechanicalPresentation>();presentation.Replica=replica;presentation.Body=body;
                presentation.MaximumSteeringDegrees=profile.SteeringDegrees;
                var motorData=new SerializedObject(motor);motorData.FindProperty("body").objectReferenceValue=body;SetObjects(motorData.FindProperty("hullColliders"),hull.Cast<Object>().ToArray());SetProfile(motorData.FindProperty("profile"),profile);
                var wheelData=motorData.FindProperty("wheels");var wheelRows=(JArray)row["wheel_rigs"];wheelData.arraySize=wheelRows.Count;var wheelVisual=new List<S4VehicleWheelPresentation>();var wheelIndex=new JArray();
                for(int i=0;i<wheelRows.Count;i++)
                {
                    var wr=(JObject)wheelRows[i];var pivot=Find(visual.transform,S(wr,"pivot"));var meshNames=new[]{S(wr,"mesh"),S(wr,"mesh")+"_LOD1",S(wr,"mesh")+"_LOD2"};
                    foreach(string name in meshNames)Find(visual.transform,name).SetParent(pivot,true);
                    var colliderObject=new GameObject("PhysicsWheel_"+i.ToString("00"));colliderObject.transform.SetParent(root.transform,false);colliderObject.transform.position=pivot.position+Vector3.up*plan.Suspension*.5f;
                    var wheel=colliderObject.AddComponent<WheelCollider>();wheel.radius=F(wr,"radius_m");wheel.mass=Mathf.Clamp(body.mass*.02f,1,60);wheel.suspensionDistance=plan.Suspension;wheel.center=Vector3.zero;wheel.wheelDampingRate=.8f;wheel.forceAppPointDistance=.1f;wheel.sprungMass=body.mass/wheelRows.Count;
                    var spring=wheel.suspensionSpring;spring.spring=Mathf.Clamp(wheel.sprungMass*9.81f/Mathf.Max(.03f,plan.Suspension*.5f),500,250000);spring.damper=2*Mathf.Sqrt(spring.spring*wheel.sprungMass)*.85f;spring.targetPosition=.5f;wheel.suspensionSpring=spring;
                    wheel.forwardFriction=new WheelFrictionCurve{extremumSlip=.35f,extremumValue=1,asymptoteSlip=.8f,asymptoteValue=.75f,stiffness=1.2f};wheel.sidewaysFriction=new WheelFrictionCurve{extremumSlip=.22f,extremumValue=1,asymptoteSlip=.55f,asymptoteValue=.75f,stiffness=1.25f};
                    bool steering=wr["steering"].Value<bool>(),driven=key=="offroad"||key=="quad"||!steering;
                    var item=wheelData.GetArrayElementAtIndex(i);item.FindPropertyRelative("SlotId").stringValue=S(wr,"part_slot");item.FindPropertyRelative("Collider").objectReferenceValue=wheel;item.FindPropertyRelative("Driven").boolValue=driven;item.FindPropertyRelative("Steering").boolValue=steering;
                    wheelVisual.Add(new S4VehicleWheelPresentation{VisualPivot=pivot,ServerCollider=wheel,RadiusMetres=wheel.radius,Steering=steering});
                    wheelIndex.Add(new JObject{{"slot",S(wr,"part_slot")},{"collider",Relative(root.transform,wheel.transform)},{"visualPivot",Relative(root.transform,pivot)},{"radiusMetres",wheel.radius},{"suspensionMetres",wheel.suspensionDistance},{"spring",spring.spring},{"damper",spring.damper},{"driven",driven},{"steering",steering}});
                }
                presentation.Wheels=wheelVisual.ToArray();
                if(wheelRows.Count>1){var z=wheelVisual.Select(w=>root.transform.InverseTransformPoint(w.VisualPivot.position).z).ToArray();presentation.WheelbaseMetres=z.Max()-z.Min();}
                var seats=new Transform[model.Seats];var exits=new JArray();var seatIndex=new JArray();var replicaData=new SerializedObject(replica);replicaData.FindProperty("body").objectReferenceValue=body;var seatData=replicaData.FindProperty("seats");seatData.arraySize=model.Seats;
                for(int i=0;i<model.Seats;i++)
                {
                    seats[i]=Find(visual.transform,"Seat_"+i.ToString("00"));var eye=Find(visual.transform,"Eye_"+i.ToString("00"));var exit=Find(visual.transform,"Exit_"+i.ToString("00"));
                    if(!eye.IsChildOf(seats[i]))throw new InvalidDataException("S4_BIND_EYE_NOT_IN_SEAT:"+key+":"+i);
                    var rig=seatData.GetArrayElementAtIndex(i);rig.FindPropertyRelative("SeatAnchor").objectReferenceValue=seats[i];rig.FindPropertyRelative("EyeAnchor").objectReferenceValue=eye;rig.FindPropertyRelative("LookYawDegrees").floatValue=i==0?105:120;rig.FindPropertyRelative("MinimumLookPitch").floatValue=-70;rig.FindPropertyRelative("MaximumLookPitch").floatValue=65;
                    exits.Add(Relative(root.transform,exit));seatIndex.Add(new JObject{{"index",i},{"seat",Relative(root.transform,seats[i])},{"eye",Relative(root.transform,eye)},{"exit",Relative(root.transform,exit)}});
                }
                replicaData.FindProperty("interpolationSeconds").floatValue=.1f;replicaData.FindProperty("maximumExtrapolationSeconds").floatValue=.1f;replicaData.ApplyModifiedPropertiesWithoutUndo();
                SetObjects(motorData.FindProperty("seatAnchors"),seats.Cast<Object>().ToArray());
                var buoyancy=motorData.FindProperty("buoyancy");buoyancy.arraySize=model.Category==S4VehicleCategory.Boat?3:0;
                if(model.Category==S4VehicleCategory.Boat)
                {
                    var names=new[]{"BuoyancyBow","BuoyancySternL","BuoyancySternR"};for(int i=0;i<3;i++){var item=buoyancy.GetArrayElementAtIndex(i);item.FindPropertyRelative("Point").objectReferenceValue=Find(visual.transform,names[i]);item.FindPropertyRelative("CubicMetres").floatValue=.65f;item.FindPropertyRelative("FullSubmersionMetres").floatValue=.50f;}
                    presentation.PropellerPivot=Group(visual.transform,"PropellerPivot",new[]{"PropellerBlade_0","PropellerBlade_1","PropellerBlade_2"});motorData.FindProperty("propeller").objectReferenceValue=presentation.PropellerPivot;
                }
                if(model.Category==S4VehicleCategory.Helicopter)
                {
                    presentation.MainRotorPivot=Group(visual.transform,"MainRotorPivot",new[]{"MainRotorBlade_0","MainRotorBlade_1","MainRotorBlade_2","MainRotorBlade_3","MainRotorHub"});presentation.TailRotorPivot=Group(visual.transform,"TailRotorPivot",new[]{"TailRotorBlade_0","TailRotorBlade_1"});motorData.FindProperty("rotorHub").objectReferenceValue=presentation.MainRotorPivot;
                }
                if(model.Category!=S4VehicleCategory.Helicopter)
                {
                    string steering=(string)row["mechanical_meshes"]["steering"];presentation.SteeringPivot=Group(visual.transform,"SteeringPivot",new[]{steering});
                    bool handlebar=key=="motorcycle"||key=="quad"||key=="bicycle";presentation.SteeringLocalAxis=handlebar?Vector3.up:Vector3.forward;presentation.SteeringRatio=handlebar?-1:12;
                }
                else presentation.SteeringPivot=Group(visual.transform,"SteeringPivot",new[]{"SteeringWheel"});
                motorData.ApplyModifiedPropertiesWithoutUndo();Physics.SyncTransforms();InvokeContract(motor,"ValidateEquipment");InvokeContract(replica,"ValidateRig");
                var prefab=SavePrefab(root,"Vehicles");var authored=(JObject)row["lods"][0]["bounds_unity_m"];Vector3 min=V(authored["min"]),max=V(authored["max"]);
                var definition=new JObject{{"ModelId",key},{"EmptyChassisKg",chassisKg},{"IssueHalfExtents",new JObject{{"x",(max.x-min.x)*.5f+.15f},{"y",(max.y-min.y)*.5f+.15f},{"z",(max.z-min.z)*.5f+.15f}}},{"IssueCenterY",(max.y+min.y)*.5f},{"OccupantKg",80},{"DraftMetres",model.Category==S4VehicleCategory.Boat?.35f:0},{"IdleFuelMlPerSecond",plan.IdleFuel},{"FullLoadFuelMlPerSecond",plan.FullFuel},{"FluidMlPerSecond",plan.Fluid},{"CollisionFreeJoules",plan.FreeJoules},{"JoulesPerBodyHp",plan.BodyJoules},{"JoulesPerOccupantHp",plan.OccupantJoules},{"ImpactBodyPart",(int)S2BodyPart.Chest},{"InitialParts",initialParts}};
                var check=new S4VehiclePrefab{Prefab=prefab};JsonConvert.PopulateObject(definition.ToString(),check);check.Validate(model);
                try{typeof(S4VehiclePrefab).GetMethod("ReadInitialParts").Invoke(check,new object[]{model,null});}catch(TargetInvocationException e){throw new InvalidDataException("S4_BIND_INITIAL_PARTS_ACTUAL_CONTRACT:"+key,e.InnerException);}
                var anchors=new JObject();foreach(JObject a in (JArray)row["anchors"]){string name=S(a,"name");anchors[name]=Relative(root.transform,Find(visual.transform,name));}
                return new JObject{{"modelId",key},{"category",model.Category.ToString()},{"prefab",AssetDatabase.GetAssetPath(prefab)},{"guid",AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(prefab))},{"sourceFbx",modelPath},{"definition",definition},{"initialRigidbodyKg",body.mass},{"initialNodeKg",nodeKg},{"seats",seatIndex},{"exits",exits},{"wheels",wheelIndex},{"anchors",anchors},{"centerOfMass",Vec(plan.CenterOfMass)},{"physicsAuthorityBinding","Root должен BindServer с реальными IS4VehiclePhysicsAuthority и IPrototypeWorldStreaming; автоматической привязки нет"},{"clientMechanicalPresentation","Оценка по серверным Motion velocity/yaw; solver/состояние не изменяются"}};
            }
            finally{Object.DestroyImmediate(root);}
        }
        static void VerifyAnchors(Transform root,Transform visual,JObject row)
        {
            foreach(JObject a in (JArray)row["anchors"])
            {
                var t=Find(visual,S(a,"name"));var parentName=(string)a["parent"];Vector3 expected=V(a["local_position_unity_m"]);
                if(parentName==Key(row))
                {
                    if((root.InverseTransformPoint(t.position)-expected).magnitude>.002f)throw new InvalidDataException("S4_BIND_ANCHOR_POSITION:"+Key(row)+":"+t.name);
                }
                else
                {
                    var parent=Find(visual,parentName);if(t.parent!=parent||(t.localPosition-expected).magnitude>.002f)throw new InvalidDataException("S4_BIND_NESTED_ANCHOR:"+Key(row)+":"+t.name);
                }
                if(Vector3.Dot(t.forward,Vector3.forward)<.999f)throw new InvalidDataException("S4_BIND_ANCHOR_FORWARD:"+Key(row)+":"+t.name);
            }
        }
        static Transform Group(Transform visual,string anchor,string[] meshNames)
        {
            var pivot=Find(visual,anchor);foreach(string name in meshNames)foreach(string suffix in new[]{"","_LOD1","_LOD2"})
            {
                var t=Find(visual,name+suffix);Vector3 before=t.position;Quaternion rotation=t.rotation;Vector3 scale=t.lossyScale;t.SetParent(pivot,true);
                if(Vector3.Distance(t.position,before)>.0001f||Quaternion.Angle(t.rotation,rotation)>.01f||(t.lossyScale-scale).magnitude>.0001f)throw new InvalidDataException("S4_BIND_MECHANICAL_WORLD_POSE:"+name);
            }
            return pivot;
        }
        static Collider[] CreateHull(Transform root,VehiclePlan plan,PhysicsMaterial material)
        {
            var result=new List<Collider>();int index=0;
            foreach(var box in plan.Boxes)
            {
                var go=new GameObject("HullBox_"+(index++).ToString("00"));go.layer=QueryLayer;go.transform.SetParent(root,false);go.transform.localPosition=box.center;var c=go.AddComponent<BoxCollider>();c.size=box.size;c.sharedMaterial=material;result.Add(c);
            }
            foreach(var capsule in plan.Capsules)
            {
                var go=new GameObject("HullCapsule_"+(index++).ToString("00"));go.layer=QueryLayer;go.transform.SetParent(root,false);go.transform.localPosition=(capsule.a+capsule.b)*.5f;go.transform.localRotation=Quaternion.FromToRotation(Vector3.up,(capsule.b-capsule.a).normalized);
                var c=go.AddComponent<CapsuleCollider>();c.direction=1;c.radius=capsule.radius;c.height=Vector3.Distance(capsule.a,capsule.b)+capsule.radius*2;c.sharedMaterial=material;result.Add(c);
            }
            return result.ToArray();
        }
        static void SetObjects(SerializedProperty array,Object[] items){if(array==null)throw new InvalidDataException("S4_BIND_SERIALIZED_ARRAY");array.arraySize=items.Length;for(int i=0;i<items.Length;i++)array.GetArrayElementAtIndex(i).objectReferenceValue=items[i];}
        static void SetProfile(SerializedProperty property,S4VehicleMotorProfile value)
        {
            foreach(var f in typeof(S4VehicleMotorProfile).GetFields(BindingFlags.Instance|BindingFlags.Public))
            {
                var p=property.FindPropertyRelative(f.Name);if(p==null)throw new InvalidDataException("S4_BIND_PROFILE_FIELD:"+f.Name);
                if(f.FieldType==typeof(float))p.floatValue=(float)f.GetValue(value);else if(f.FieldType==typeof(uint))p.longValue=(uint)f.GetValue(value);else if(f.FieldType.IsEnum)p.intValue=Convert.ToInt32(f.GetValue(value));else throw new InvalidDataException("S4_BIND_PROFILE_TYPE:"+f.Name);
            }
        }
        static void InvokeContract(MonoBehaviour target,string method)
        {
            var found=target.GetType().GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic);if(found==null)throw new MissingMethodException(target.GetType().Name,method);
            try{found.Invoke(target,null);}catch(TargetInvocationException e){throw new InvalidDataException("S4_BIND_ACTUAL_CONTRACT:"+target.GetType().Name+":"+e.InnerException?.Message,e.InnerException);}
        }
        static JArray InitialParts(S4VehicleModel model)
        {
            // Явные grams/ml, от purchase price не зависят; owner/found UID здесь не создаются.
            var specs=new Dictionary<string,int[]>(StringComparer.Ordinal)
            {
                {"car",new[]{180000,17000,150000,15000,10000,45000,2000,6000}},
                {"offroad",new[]{260000,26000,220000,19000,14000,70000,3000,8500}},
                {"truck",new[]{650000,60000,480000,35000,25000,180000,6000,18000}},
                {"bus",new[]{1500000,65000,560000,42000,30000,220000,8000,22000}},
                {"motorcycle",new[]{45000,7000,42000,5000,3500,16000,1000,2200}},
                {"quad",new[]{75000,11000,60000,6000,5000,24000,1400,3000}},
                {"bicycle",new[]{9000,1700,0,0,0,0,0,0}},
                {"boat",new[]{125000,0,70000,15000,9000,60000,1600,3500}},
                {"helicopter",new[]{310000,0,240000,28000,28000,200000,5000,15000}}
            };
            var p=specs[model.Id];var result=new JArray();
            foreach(var slot in model.Slots)
            {
                int grams=slot.Kind==S4VehiclePartKind.Body?p[0]:slot.Kind==S4VehiclePartKind.Wheel?p[1]:slot.Kind==S4VehiclePartKind.Engine?p[2]:slot.Kind==S4VehiclePartKind.Battery?p[3]:slot.Kind==S4VehiclePartKind.Fuel?p[4]:slot.Kind==S4VehiclePartKind.Fluid?p[6]:slot.Kind==S4VehiclePartKind.WaterPropulsor?18000:slot.Kind==S4VehiclePartKind.Rotor?125000:0;
                bool fuel=slot.Kind==S4VehiclePartKind.Fuel,fluid=slot.Kind==S4VehiclePartKind.Fluid;int capacity=fuel?p[5]:fluid?p[7]:0;
                if(grams<=0||((fuel||fluid)&&capacity<=0))throw new InvalidDataException("S4_BIND_INITIAL_PART_NUMBERS:"+model.Id+":"+slot.Id);
                result.Add(new JObject{{"SlotId",slot.Id},{"DryGrams",grams},{"FluidFamily",fuel?"vehicle-fuel":fluid?"vehicle-coolant":""},{"CapacityMl",capacity},{"FillMl",capacity},{"FluidGramsPerLitre",fuel?750:1000},{"Health",100},{"Maximum",100}});
            }
            return result;
        }
        public static S4PopulationRoleBinding[] ReadPopulationBindings()
        {
            var index=ReadIndex();return ((JArray)index["population"]).Cast<JObject>().Select(r=>new S4PopulationRoleBinding{Profile=S(r,"profile"),Prefab=RequiredPrefab(S(r,"prefab"))}).ToArray();
        }
        public static S4VehiclePrefab[] ReadVehicleBindings()
        {
            RequireInitialPartsContract();var index=ReadIndex();return ((JArray)index["vehicles"]).Cast<JObject>().Select(r=>{var result=new S4VehiclePrefab{Prefab=RequiredPrefab(S(r,"prefab"))};JsonConvert.PopulateObject(r["definition"].ToString(),result);return result;}).ToArray();
        }
        static JObject ReadIndex()
        {
            if(File.Exists(Full(Output+"/BINDING_FAILED.json")))throw new InvalidDataException("S4_BIND_FAILED_OUTPUT_NOT_USABLE");
            string path=Full(Output+"/binding-index.json");var complete=JObject.Parse(File.ReadAllText(Full(Output+"/BINDING_COMPLETE.json")));Pin(path,S(complete,"indexSha256"));if(S(complete,"sourceManifestSha256")!=FrozenManifestSha)throw new InvalidDataException("S4_BIND_COMPLETE_SOURCE");return JObject.Parse(File.ReadAllText(path));
        }
        static GameObject RequiredPrefab(string path)=>AssetDatabase.LoadAssetAtPath<GameObject>(path)??throw new InvalidDataException("S4_BIND_PREFAB_REFERENCE:"+path);
        static void RequireInitialPartsContract(){if(typeof(S4VehiclePrefab).GetField("InitialParts",BindingFlags.Instance|BindingFlags.Public)==null||typeof(S4VehiclePrefab).GetMethod("ReadInitialParts")==null)throw new InvalidOperationException("S4_BIND_ACQUISITION_INITIAL_PARTS_CONTRACT_REQUIRED");}
    }
}
