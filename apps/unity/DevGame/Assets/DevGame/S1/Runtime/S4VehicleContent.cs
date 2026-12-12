using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using DevGame.S1.Server;

namespace DevGame.S1
{
    // Физические параметры нового узла заданы авторским content, не выводятся из цены машины.
    [Serializable] public sealed class S4VehicleInitialPart
    {
        public string SlotId="",FluidFamily="";
        public int DryGrams,CapacityMl,FillMl,FluidGramsPerLitre=1000;
        public float Health=100,Maximum=100;
    }
    [Serializable] public sealed class S4FoundVehicleDefinition
    {
        public string AuthoredId="",ModelId="";
        // Только измеренная мировая поза. null блокирует import, координаты не подбираются заново.
        public S4VehiclePose Pose;
        // Пустой массив использует InitialParts соответствующего authored prefab.
        public S4VehicleInitialPart[] Parts=Array.Empty<S4VehicleInitialPart>();
    }
    [Serializable] public sealed class S4VehiclePrefab
    {
        public string ModelId="";
        public GameObject Prefab;
        public S4VehicleInitialPart[] InitialParts=Array.Empty<S4VehicleInitialPart>();
        // Масса пустого шасси БЕЗ отдельно учитываемых узлов/груза/людей, кг.
        public float EmptyChassisKg;
        public Vector3 IssueHalfExtents;
        public float IssueCenterY, OccupantKg=80, DraftMetres;
        // Authored расход в мл/с. Не баланс по умолчанию: нули/отсутствующий профиль запрещены для ДВС.
        public float IdleFuelMlPerSecond, FullLoadFuelMlPerSecond, FluidMlPerSecond;
        // Удельный damage из настоящих J столкновения, после безопасного порога.
        public float CollisionFreeJoules, JoulesPerBodyHp, JoulesPerOccupantHp;
        public S2BodyPart ImpactBodyPart=S2BodyPart.Chest;
        public void Validate(S4VehicleModel model)
        {
            if(model==null||model.Id!=ModelId||Prefab==null||Prefab.GetComponent<NetworkObject>()==null||
                Prefab.GetComponent<S4VehicleServerMotor>()==null||Prefab.GetComponent<S4VehicleReplica>()==null||
                Prefab.GetComponentsInChildren<NetworkTransform>(true).Length!=0||Prefab.GetComponent<Rigidbody>()==null||
                !Positive(EmptyChassisKg)||!Positive(OccupantKg)||!Positive(IssueHalfExtents.x)||!Positive(IssueHalfExtents.y)||!Positive(IssueHalfExtents.z)||
                !float.IsFinite(IssueCenterY)||!float.IsFinite(CollisionFreeJoules)||CollisionFreeJoules<0||
                !Positive(JoulesPerBodyHp)||!Positive(JoulesPerOccupantHp)||!Enum.IsDefined(typeof(S2BodyPart),ImpactBodyPart))
                throw new InvalidOperationException("S4_VEHICLE_AUTHORED_PREFAB_REQUIRED");
            if(model.Category!=S4VehicleCategory.Bicycle&&(!Positive(IdleFuelMlPerSecond)||!Positive(FullLoadFuelMlPerSecond)||!Positive(FluidMlPerSecond)))
                throw new InvalidOperationException("S4_VEHICLE_AUTHORED_CONSUMPTION_REQUIRED");
            if(model.Category==S4VehicleCategory.Bicycle&&(IdleFuelMlPerSecond!=0||FullLoadFuelMlPerSecond!=0||FluidMlPerSecond!=0))
                throw new InvalidOperationException("S4_VEHICLE_BICYCLE_SUPPLIES");
            if(model.Category==S4VehicleCategory.Boat&&!Positive(DraftMetres))throw new InvalidOperationException("S4_VEHICLE_AUTHORED_DRAFT_REQUIRED");
        }
        // Этот контракт требуется только factory; восстановление прежних fleet UID не зависит от новых templates.
        public S4VehicleInitialPart[] ReadInitialParts(S4VehicleModel model,S4VehicleInitialPart[] overrides=null)
        {
            var source=overrides!=null&&overrides.Length>0?overrides:InitialParts;
            if(model==null||model.Id!=ModelId||source==null||source.Length!=model.Slots.Count||
                source.Any(p=>p==null||string.IsNullOrWhiteSpace(p.SlotId))||source.Select(p=>p.SlotId).Distinct(StringComparer.Ordinal).Count()!=source.Length)
                throw new InvalidOperationException("S4_VEHICLE_INITIAL_PARTS_REQUIRED");
            var result=new List<S4VehicleInitialPart>();
            foreach(var slot in model.Slots)
            {
                var part=source.SingleOrDefault(p=>p.SlotId==slot.Id);
                bool liquid=slot.Kind==S4VehiclePartKind.Fuel||slot.Kind==S4VehiclePartKind.Fluid;
                if(part==null||part.DryGrams<=0||part.DryGrams>100000000||!Positive(part.Health)||!Positive(part.Maximum)||
                    part.Health>part.Maximum||part.Maximum>100||part.CapacityMl<0||part.FillMl<0||part.FillMl>part.CapacityMl||
                    part.FluidGramsPerLitre<=0||part.FluidGramsPerLitre>2000||
                    (liquid?part.CapacityMl<=0||string.IsNullOrWhiteSpace(part.FluidFamily)||part.FluidFamily.Length>100:
                        part.CapacityMl!=0||part.FillMl!=0||part.FluidFamily!=""))
                    throw new InvalidOperationException("S4_VEHICLE_INITIAL_PART_BINDING:"+slot.Id);
                result.Add(new S4VehicleInitialPart{SlotId=part.SlotId,FluidFamily=part.FluidFamily,DryGrams=part.DryGrams,
                    CapacityMl=part.CapacityMl,FillMl=part.FillMl,FluidGramsPerLitre=part.FluidGramsPerLitre,
                    Health=part.Health,Maximum=part.Maximum});
            }
            return result.ToArray();
        }
        static bool Positive(float v)=>float.IsFinite(v)&&v>0;
    }
    [Serializable] public sealed class S4VehicleWaterRegion
    {
        // Геометрия авторитетной карты: coverage включает сушу, водные объёмы задаются явно.
        public Bounds Coverage;
        public bool HasWater;
        public float SurfaceY;
        public Vector3 FlowMetresPerSecond;
        // Геометрия поверхности в мировых XZ. Coverage — один full-height tile, а не вода во всём bbox.
        public Vector2[] SurfaceXZ=Array.Empty<Vector2>();
        public int[] SurfaceTriangles=Array.Empty<int>();
        public bool Covers(Vector3 point)=>point.x>=Coverage.min.x&&point.x<Coverage.max.x&&point.z>=Coverage.min.z&&point.z<Coverage.max.z&&point.y>=Coverage.min.y&&point.y<=Coverage.max.y;
        public bool WetAt(Vector3 point)
        {
            if(!HasWater)return false;
            if(SurfaceXZ==null||SurfaceTriangles==null||SurfaceTriangles.Length==0||SurfaceTriangles.Length%3!=0)throw new InvalidOperationException("S4_VEHICLE_WATER_GEOMETRY_REQUIRED");
            var p=new Vector2(point.x,point.z);
            for(int i=0;i<SurfaceTriangles.Length;i+=3)
            {
                int ia=SurfaceTriangles[i],ib=SurfaceTriangles[i+1],ic=SurfaceTriangles[i+2];
                if(ia<0||ib<0||ic<0||ia>=SurfaceXZ.Length||ib>=SurfaceXZ.Length||ic>=SurfaceXZ.Length)throw new InvalidOperationException("S4_VEHICLE_WATER_TRIANGLE_BINDING");
                var a=SurfaceXZ[ia];var b=SurfaceXZ[ib];var c=SurfaceXZ[ic];
                float area=Cross(b-a,c-a);if(Mathf.Abs(area)<.000001f)continue;
                float u=Cross(b-p,c-p)/area,v=Cross(c-p,a-p)/area,w=1-u-v;
                if(u>=-.00001f&&v>=-.00001f&&w>=-.00001f)return true;
            }
            return false;
        }
        static float Cross(Vector2 a,Vector2 b)=>a.x*b.y-a.y*b.x;
    }
    [DisallowMultipleComponent] public sealed class S4VehicleContent : MonoBehaviour
    {
        public S4VehiclePrefab[] Vehicles=Array.Empty<S4VehiclePrefab>();
        public S4VehicleStation[] Stations=Array.Empty<S4VehicleStation>();
        public S4VehicleWaterRegion[] WaterRegions=Array.Empty<S4VehicleWaterRegion>();
        // Только явно подтверждаемое admin content действие, ни одного вызова import из boot.
        public string FoundWorld="",FoundOperation="",FoundRevision="";
        public S4FoundVehicleDefinition[] FoundVehicles=Array.Empty<S4FoundVehicleDefinition>();
        readonly HashSet<NetworkManager> registered=new HashSet<NetworkManager>();
        public S4VehiclePrefab Resolve(string modelId)=>Vehicles.SingleOrDefault(x=>x!=null&&x.ModelId==modelId)
            ??throw new InvalidOperationException("S4_VEHICLE_PREFAB_NOT_AUTHORED");
        public S4VehicleSettings CreateSettings(Guid world)
        {
            var settings=S4VehicleSettings.Initial(world);
            if(Stations==null||Stations.Any(s=>s==null||s.Position==null||s.Categories==null))throw new InvalidOperationException("S4_VEHICLE_STATION_CONFIGURATION");
            settings.Stations=Stations.Select(s=>new S4VehicleStation{Id=s.Id,Position=s.Position.Copy(),Garage=s.Garage,Workshop=s.Workshop,
                Categories=new List<S4VehicleCategory>(s.Categories)}).ToList();
            S4VehicleRules.ValidateSettings(settings);return settings;
        }
        public void RegisterPrefabs(NetworkManager network,S4VehicleSettings settings)
        {
            if(network==null||network.IsListening||settings==null||Vehicles==null||WaterRegions==null||
                Vehicles.Any(x=>x==null)||Vehicles.Select(x=>x.ModelId).Distinct(StringComparer.Ordinal).Count()!=Vehicles.Length)
                throw new InvalidOperationException("S4_VEHICLE_PREFAB_REGISTRATION");
            if(registered.Contains(network))return;
            foreach(var entry in Vehicles){entry.Validate(settings.Models.SingleOrDefault(m=>m.Id==entry.ModelId));network.AddNetworkPrefab(entry.Prefab);}
            registered.Add(network);
        }
        public bool IsRegistered(NetworkManager network)=>registered.Contains(network);
        public bool TrySampleWater(Vector3 point,out S4VehicleWaterSample sample)
        {
            sample=default;S4VehicleWaterRegion selected=null;
            if(!float.IsFinite(point.x)||!float.IsFinite(point.y)||!float.IsFinite(point.z))return false;
            foreach(var region in WaterRegions)
            {
                if(region==null||!region.Covers(point))continue;
                if(selected!=null)return false; // перекрывающиеся источники не выбираются случайным порядком.
                selected=region;
            }
            if(selected==null||!float.IsFinite(selected.SurfaceY)||!float.IsFinite(selected.FlowMetresPerSecond.sqrMagnitude))return false;
            sample=new S4VehicleWaterSample{HasWater=selected.WetAt(point),SurfaceY=selected.SurfaceY,SurfaceNormal=Vector3.up,FlowMetresPerSecond=selected.FlowMetresPerSecond};return true;
        }
    }
}
