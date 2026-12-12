using System;
using System.Collections.Generic;
using System.Linq;
using DevGame.World.Population;
using UnityEngine;
using UnityEngine.AI;

namespace DevGame.S1.Zone.Server
{
    public sealed class PopulationSceneBody
    {
        public Guid Body;
        public Transform Root;
        public bool Damageable; // Только trusted actor/population bodies; не геометрия и не props.
    }
    public sealed class PopulationObserver
    {
        public PopulationPoint Position, Eye, Forward;
        // Только проверенная сервером камера. При недоступном FOV/повороте используется консервативный обзор 360°.
        public bool CameraCertified;
        public float HalfAngleDegrees=100;
    }
    public sealed class PopulationSceneProp
    {
        public Guid Id;
        public Rigidbody Body;
        public float Radius=.35f;
        public bool WorldOwned, Available;
    }

    // Конкретная граница Unity: не создаёт NPC/предметы, не требует Camera/AudioListener на dedicated.
    // RefreshFrame принимает только trusted snapshots из dedicated, не клиентский список целей/камер/props.
    public sealed class ZonePopulationWorldAdapter : IPopulationWorld
    {
        readonly int blockerMask, navAreaMask;
        readonly PhysicsScene physics;
        readonly RaycastHit[] hits=new RaycastHit[512];
        readonly Collider[] overlaps=new Collider[512];
        readonly Func<Guid,PopulationCarver> readCarver;
        List<PopulationTarget> targets=new List<PopulationTarget>();
        List<PopulationObserver> observers=new List<PopulationObserver>();
        Dictionary<Guid,Transform> roots=new Dictionary<Guid,Transform>();
        List<Transform> damageableRoots=new List<Transform>();
        List<PopulationSceneProp> props=new List<PopulationSceneProp>();
        public IReadOnlyList<PopulationTarget> Targets => targets;
        public ZonePopulationWorldAdapter(int blockerMask,int navAreaMask,Func<Guid,PopulationCarver> readCarver,PhysicsScene surfacePhysics)
        {
            if(blockerMask==0||navAreaMask==0)throw new ArgumentException("POPULATION_SCENE_MASK");
            if(!surfacePhysics.IsValid())throw new ArgumentException("POPULATION_SURFACE_PHYSICS_REQUIRED");physics=surfacePhysics;
            this.blockerMask=blockerMask;this.navAreaMask=navAreaMask;this.readCarver=readCarver??throw new ArgumentNullException(nameof(readCarver));
        }
        public void RefreshFrame(IEnumerable<PopulationTarget> trustedTargets,IEnumerable<PopulationObserver> trustedObservers,
            IEnumerable<PopulationSceneBody> trustedBodies,IEnumerable<PopulationSceneProp> worldProps)
        {
            targets=trustedTargets.ToList();observers=trustedObservers.ToList();var bodies=trustedBodies.Where(x=>x.Root!=null).ToList();roots=bodies.ToDictionary(x=>x.Body,x=>x.Root);
            damageableRoots=bodies.Where(x=>x.Damageable).Select(x=>x.Root).ToList();
            props=worldProps.Where(p=>p.Id!=Guid.Empty&&p.WorldOwned&&p.Body!=null).ToList();
            foreach(var p in props)roots[p.Id]=p.Body.transform;
        }
        static Vector3 V(PopulationPoint p) => new Vector3(p.X,p.Y,p.Z);
        static PopulationPoint P(Vector3 p) => new PopulationPoint(p.x,p.y,p.z);
        bool Belongs(Collider c,Guid id) => id!=Guid.Empty&&roots.TryGetValue(id,out var root)&&root!=null&&(c.transform==root||c.transform.IsChildOf(root));
        public bool ClearLine(Guid ignoreAgent,PopulationPoint from,PopulationPoint to,Guid targetBody)
        {
            Vector3 delta=V(to)-V(from);float distance=delta.magnitude;if(distance<.01f)return true;
            int count=physics.Raycast(V(from),delta/distance,hits,distance,blockerMask,QueryTriggerInteraction.Ignore);
            if(count==hits.Length)return false;
            foreach(var hit in hits.Take(count))
                if(!Belongs(hit.collider,ignoreAgent)&&!Belongs(hit.collider,targetBody)&&hit.distance<distance-.01f)return false;
            return true;
        }
        public bool TryMove(Guid agent,PopulationPoint from,PopulationPoint desired,float radius,float height,bool aerial,out PopulationPoint accepted,bool attackSweep=false)
        {
            accepted=from;Vector3 start=V(from),end=V(desired);float maximum=(end-start).magnitude;
            if(maximum<.0001f)return true;
            if(!aerial) {
                if(!NavMesh.SamplePosition(start,out var startHit,1,navAreaMask)||!NavMesh.SamplePosition(end,out var endHit,1,navAreaMask))return false;
                var path=new NavMeshPath();
                if(!NavMesh.CalculatePath(startHit.position,endHit.position,navAreaMask,path)||path.status!=NavMeshPathStatus.PathComplete||path.corners.Length<2)return false;
                end=Vector3.MoveTowards(start,path.corners[1],maximum);
                if(!NavMesh.SamplePosition(end,out var supported,.3f,navAreaMask))return false;end=supported.position;
                if((end-start).magnitude>maximum+.35f)return false;
            }
            Vector3 delta=end-start;float distance=delta.magnitude;if(distance<.0001f)return true;
            bool isProp=props.Any(p=>p.Id==agent);
            Vector3 low=isProp?start:start+Vector3.up*(radius+.03f),high=isProp?start:start+Vector3.up*Math.Max(radius+.03f,height-radius+.03f);
            float obstruction=distance;
            int count=physics.CapsuleCast(low,high,radius,delta/distance,hits,distance,blockerMask,QueryTriggerInteraction.Ignore);
            if(count==hits.Length)return false;
            foreach(var hit in hits.Take(count)) {
                if(Belongs(hit.collider,agent))continue;
                // Во время attack sweep контакт с телом решает серверный hit sweep; стена всё ещё блокирует.
                if(attackSweep&&damageableRoots.Any(root=>root!=null&&(hit.collider.transform==root||hit.collider.transform.IsChildOf(root))))continue;
                obstruction=Math.Min(obstruction,hit.distance);
            }
            if(obstruction<distance-.01f) { accepted=P(start+delta/distance*Math.Max(0,obstruction-.03f));return false; }
            accepted=P(end);return true;
        }
        public bool NearObserver(PopulationPoint point,float distance) => observers.Any(o=>PopulationPoint.Distance(o.Position,point)<=distance);
        public bool CanMaterialize(PopulationPoint point,float radius,float height)
        {
            // Нет клиентской камеры => нет оптимистического разрешения spawn в невидимом секторе.
            if(observers.Count==0)return false;
            var center=point+new PopulationPoint(0,height*.5f,0);
            foreach(var o in observers) {
                float distance=PopulationPoint.Distance(o.Eye,center);if(distance<35)return false;if(distance>220)continue;
                float margin=(float)(Math.Asin(Math.Min(1,(height+radius)/Math.Max(.1f,distance)))*180/Math.PI);
                float half=o.CameraCertified?Math.Min(179,Math.Max(1,o.HalfAngleDegrees)+margin):180;
                bool inView=half>=179||PopulationPoint.Dot((center-o.Eye).Normal,o.Forward.Normal)>Math.Cos(half*Math.PI/180);
                if(!inView)continue;
                var probes=new[]{center,point+new PopulationPoint(0,height,0),point+new PopulationPoint(radius,.15f,0),point+new PopulationPoint(-radius,.15f,0),point+new PopulationPoint(0,.15f,radius),point+new PopulationPoint(0,.15f,-radius)};
                if(probes.Any(p=>ClearLine(Guid.Empty,o.Eye,p,Guid.Empty)))return false;
            }
            if(!NavMesh.SamplePosition(V(point),out var nav,.5f,navAreaMask)||Vector3.Distance(nav.position,V(point))>.5f)return false;
            Vector3 low=V(point)+Vector3.up*(radius+.03f),high=V(point)+Vector3.up*Math.Max(radius+.03f,height-radius);
            // Нельзя создать тело внутри существующей физики; триггеры авторских POI не препятствуют.
            return physics.OverlapCapsule(low,high,radius,overlaps,blockerMask,QueryTriggerInteraction.Ignore)==0;
        }
        public bool TryCover(Guid agent,PopulationPoint from,PopulationPoint threat,float radius,float height,out PopulationPoint point)
        {
            point=from;float best=float.MaxValue;bool found=false;
            for(int i=0;i<8;i++) {
                float angle=i*(float)Math.PI/4;var guess=from+new PopulationPoint((float)Math.Cos(angle)*6,0,(float)Math.Sin(angle)*6);
                if(!NavMesh.SamplePosition(V(guess),out var nav,1.5f,navAreaMask))continue;
                var candidate=P(nav.position);
                if(ClearLine(agent,threat+new PopulationPoint(0,1,0),candidate+new PopulationPoint(0,height*.7f,0),agent))continue;
                var path=new NavMeshPath();if(!NavMesh.CalculatePath(V(from),nav.position,navAreaMask,path)||path.status!=NavMeshPathStatus.PathComplete)continue;
                float score=PopulationPoint.Distance(candidate,from)+PopulationPoint.Distance(candidate,threat)*.1f;
                if(score<best){best=score;point=candidate;found=true;}
            }
            return found;
        }
        public bool TryProp(Guid agent,PopulationPoint from,out PopulationProp prop)
        {
            prop=null;
            var p=props.Where(x=>Usable(x)&&Vector3.Distance(x.Body.position,V(from))<9)
                .OrderBy(x=>Vector3.Distance(x.Body.position,V(from))).ThenBy(x=>x.Id)
                .FirstOrDefault(x=>ClearLine(agent,from+new PopulationPoint(0,.8f,0),P(x.Body.position),x.Id));
            if(p==null)return false;prop=new PopulationProp { Id=p.Id,Position=P(p.Body.position),Radius=p.Radius };return true;
        }
        static bool Usable(PopulationSceneProp p) => p.WorldOwned&&p.Available&&p.Body!=null&&p.Body.gameObject.activeInHierarchy&&p.Body.mass>0&&p.Body.mass<=40;
        public bool PropStillAvailable(Guid prop) => props.Any(p=>p.Id==prop&&Usable(p));
        public bool TryCarver(Guid character,out PopulationCarver carver) { carver=readCarver(character);return carver!=null&&carver.Character==character; }
    }
}
