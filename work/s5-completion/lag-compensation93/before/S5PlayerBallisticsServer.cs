using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        sealed class S5PlayerQueryBinding
        {
            public Session Session;
            public S1Player Player;
            public Guid Body;
            public CapsuleCollider Shape;
            public Vector3 Position,Scale;
            public Quaternion Rotation;
        }
        readonly Dictionary<Session,S5PlayerQueryBinding> s5PlayerQueries=new Dictionary<Session,S5PlayerQueryBinding>();
        readonly Dictionary<S1Player,S5PlayerQueryBinding> s5PlayerQueriesByPlayer=new Dictionary<S1Player,S5PlayerQueryBinding>();
        readonly RaycastHit[] s5PlayerRayHits=new RaycastHit[512];
        readonly Collider[] s5PlayerStartOverlaps=new Collider[512];
        int s5PlayerQueryFrame=-1;
        const int S5MaximumPlayerQueries=1000;
        readonly Guid s5TraceOperation=S5ReadTraceOperation();int s5TraceRows;
        static Guid S5ReadTraceOperation()
            =>Guid.TryParseExact(Environment.GetEnvironmentVariable("DEVGAME_S5_TRACE_OPERATION"),"D",out var id)?id:Guid.Empty;
        bool S5Trace(Guid operation)=>Debug.isDebugBuild&&S1Game.Version=="s5.0.0-dev"&&operation!=Guid.Empty&&operation==s5TraceOperation&&s5TraceRows++<16;
        void TraceS5Launch(Guid operation,Vector3 origin,Vector3 aim)
        {
            if(!S5Trace(operation))return;
            Debug.Log("S5_BALLISTIC_TRACE "+new Newtonsoft.Json.Linq.JObject{["kind"]="launch",["operation"]=operation.ToString("D"),
                ["x"]=origin.x,["y"]=origin.y,["z"]=origin.z,["dx"]=aim.x,["dy"]=aim.y,["dz"]=aim.z}.ToString(Newtonsoft.Json.Formatting.None));
        }
        void TraceS5Query(Round round,RaycastHit hit)
        {
            if(!S5Trace(round.Operation))return;
            var player=hit.collider==null?null:hit.collider.GetComponentInParent<S1Player>();
            var target=player==null?null:sessions.Values.FirstOrDefault(v=>v.Player==player);
            Debug.Log("S5_BALLISTIC_TRACE "+new Newtonsoft.Json.Linq.JObject{["kind"]="query",["operation"]=round.Operation.ToString("D"),["space"]=round.Space,
                ["collider"]=hit.collider==null?"none":hit.collider.GetType().Name,["distance"]=hit.collider==null?0:hit.distance,
                ["target"]=target?.Character.ToString("D")??"",["body"]=target?.State?.BodyId.ToString("D")??"",
                ["vulnerable"]=target!=null&&Vulnerable(target),["targetLife"]=target?.State==null?-1:(int)target.State.Vitals.Life,
                ["targetProtected"]=target?.Player!=null&&S4PlayerProtected(target.Player.transform.position,S4CharacterSpace(target.Character)),
                ["shooterProtected"]=round.ShooterProtectedAtAttack,["queryBodies"]=s5PlayerQueries.Count}.ToString(Newtonsoft.Json.Formatting.None));
        }
        bool S5PlayerQueryLive(Session session)
            =>session!=null&&session.State!=null&&session.Player!=null&&session.Player.IsSpawned&&Vulnerable(session)&&
                session.State.CharacterId==session.Character&&session.State.BodyId!=Guid.Empty&&session.State.Vitals.Life!=S2LifeState.Dead&&
                !session.Player.Avatar.VehicleSeated.Value;
        bool S5PlayerQueryBound(S5PlayerQueryBinding binding,string space)
            =>binding!=null&&S5PlayerQueryLive(binding.Session)&&ReferenceEquals(binding.Player,binding.Session.Player)&&
                binding.Body==binding.Session.State.BodyId&&S4CharacterSpace(binding.Session.Character)==space&&
                binding.Shape!=null&&binding.Shape.enabled&&binding.Shape.isTrigger&&binding.Shape.gameObject.layer==2&&
                binding.Shape.transform.parent==binding.Player.transform&&binding.Shape.gameObject.scene==binding.Player.gameObject.scene&&
                binding.Shape.gameObject.scene.GetPhysicsScene()==S4PhysicsScene(space);
        void SyncS5PlayerQueries()
        {
            if(s5PlayerQueryFrame==Time.frameCount)return;
            bool changed=false;var live=sessions.Values.Where(S5PlayerQueryLive).ToArray();var liveSet=new HashSet<Session>(live);
            if(live.Length>S5MaximumPlayerQueries)throw new InvalidOperationException("S5_PLAYER_QUERY_BUDGET");
            foreach(var pair in s5PlayerQueries.ToArray())
                if(!liveSet.Contains(pair.Key)||pair.Value.Player!=pair.Key.Player||pair.Value.Body!=pair.Key.State.BodyId||pair.Value.Shape==null)
                {
                    if(pair.Value.Shape!=null){pair.Value.Shape.enabled=false;Destroy(pair.Value.Shape.gameObject);}
                    if(!ReferenceEquals(pair.Value.Player,null))s5PlayerQueriesByPlayer.Remove(pair.Value.Player);
                    s5PlayerQueries.Remove(pair.Key);changed=true;
                }
            foreach(var session in live)
            {
                var player=session.Player;var controller=player.GetComponent<CharacterController>();
                if(controller==null||controller.transform!=player.transform||!float.IsFinite(controller.height)||!float.IsFinite(controller.radius)||
                    !float.IsFinite(controller.center.sqrMagnitude)||controller.radius<=0||controller.height<controller.radius*2||
                    !float.IsFinite(player.transform.position.sqrMagnitude)||!float.IsFinite(player.transform.lossyScale.sqrMagnitude))
                    throw new InvalidOperationException("S5_PLAYER_QUERY_BINDING");
                if(!s5PlayerQueries.TryGetValue(session,out var binding))
                {
                    // Query-only trigger on IgnoreRaycast. Ordinary scene rays and movement ignore it;
                    // only the bounded, session/body/space-bound projectile query below considers it.
                    if(s5PlayerQueriesByPlayer.ContainsKey(player))throw new InvalidOperationException("S5_PLAYER_QUERY_BINDING");
                    var node=new GameObject("S5 player ballistic query"){layer=2};
                    node.transform.SetParent(player.transform,false);
                    var shape=node.AddComponent<CapsuleCollider>();shape.enabled=false;shape.isTrigger=true;shape.direction=1;
                    binding=new S5PlayerQueryBinding{Session=session,Player=player,Body=session.State.BodyId,Shape=shape};
                    s5PlayerQueries.Add(session,binding);s5PlayerQueriesByPlayer.Add(player,binding);changed=true;
                }
                var target=binding.Shape;
                if(target.radius!=controller.radius){target.radius=controller.radius;changed=true;}
                if(target.height!=controller.height){target.height=controller.height;changed=true;}
                if(target.center!=controller.center){target.center=controller.center;changed=true;}
                if(target.enabled!=controller.enabled){target.enabled=controller.enabled;changed=true;}
                if(binding.Position!=player.transform.position||binding.Rotation!=player.transform.rotation||binding.Scale!=player.transform.lossyScale)
                {binding.Position=player.transform.position;binding.Rotation=player.transform.rotation;binding.Scale=player.transform.lossyScale;changed=true;}
            }
            if(changed)s4BallisticSyncedFrame=-1;
            SyncS4BallisticQueries();s5PlayerQueryFrame=Time.frameCount;
        }
        bool ReplacedS5PlayerController(Collider collider,string space)
        {
            if(!(collider is CharacterController))return false;
            var player=collider.GetComponentInParent<S1Player>();if(player==null)return false;
            return s5PlayerQueriesByPlayer.TryGetValue(player,out var binding)&&S5PlayerQueryBound(binding,space);
        }
        bool S5PlayerQueryShape(Collider shape,string space)
        {
            var player=shape==null?null:shape.GetComponentInParent<S1Player>();
            return player!=null&&s5PlayerQueriesByPlayer.TryGetValue(player,out var binding)&&binding.Shape==shape&&S5PlayerQueryBound(binding,space);
        }
        void AddS5PlayerQueryHits(Round round,Vector3 origin,Vector3 direction,float distance,List<RaycastHit> result)
        {
            // PhysX broadphase handles up to1000 registered bodies; reusable buffers bound work/allocations.
            // Never enable queries against every trigger in the world: only IgnoreRaycast, then exact bound shape identity.
            var physics=S4PhysicsScene(round.Space);
            try
            {
                int count=physics.Raycast(origin,direction,s5PlayerRayHits,distance,1<<2,QueryTriggerInteraction.Collide);
                if(count>=s5PlayerRayHits.Length)throw new InvalidOperationException("S4_BALLISTIC_QUERY_BUDGET");
                for(int i=0;i<count;i++)
                {
                    var hit=s5PlayerRayHits[i];if(!S5PlayerQueryShape(hit.collider,round.Space))continue;
                    if(!float.IsFinite(hit.distance)||hit.distance<0||hit.distance>distance)throw new InvalidOperationException("S5_PLAYER_QUERY_BINDING");
                    result.Add(hit);
                }
                int overlaps=physics.OverlapSphere(origin,.00001f,s5PlayerStartOverlaps,1<<2,QueryTriggerInteraction.Collide);
                if(overlaps>=s5PlayerStartOverlaps.Length)throw new InvalidOperationException("S4_BALLISTIC_QUERY_BUDGET");
                for(int i=0;i<overlaps;i++)
                {
                    var shape=s5PlayerStartOverlaps[i];if(!S5PlayerQueryShape(shape,round.Space)||result.Any(h=>h.collider==shape)||
                        (shape.ClosestPoint(origin)-origin).sqrMagnitude>1e-10f)continue;
                    float reach=Mathf.Max(distance,shape.bounds.size.magnitude+1);
                    if(!shape.Raycast(new Ray(origin+direction*reach,-direction),out var hit,reach+.01f))throw new InvalidOperationException("S5_PLAYER_QUERY_BINDING");
                    hit.point=origin;hit.normal=-hit.normal;hit.distance=0;result.Add(hit);
                }
                if(result.Count>=512)throw new InvalidOperationException("S4_BALLISTIC_QUERY_BUDGET");
            }
            finally{Array.Clear(s5PlayerRayHits,0,s5PlayerRayHits.Length);Array.Clear(s5PlayerStartOverlaps,0,s5PlayerStartOverlaps.Length);}
        }
    }
}
