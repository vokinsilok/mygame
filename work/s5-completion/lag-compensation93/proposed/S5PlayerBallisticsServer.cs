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
            public readonly S5BallisticHistory History=new S5BallisticHistory();
        }
        sealed class S5RewoundPlayerHit
        {
            public Session Session;public Guid Body;public S5BallisticPose Pose;
        }
        struct S5RewindRestore
        {
            public S5PlayerQueryBinding Binding;public Vector3 Position,Scale,Center;public Quaternion Rotation;public float Radius,Height;public bool Enabled;
        }
        readonly List<S5RewindRestore> s5RewindRestores=new List<S5RewindRestore>(32);
        readonly Dictionary<Session,S5PlayerQueryBinding> s5PlayerQueries=new Dictionary<Session,S5PlayerQueryBinding>();
        readonly Dictionary<S1Player,S5PlayerQueryBinding> s5PlayerQueriesByPlayer=new Dictionary<S1Player,S5PlayerQueryBinding>();
        readonly RaycastHit[] s5PlayerRayHits=new RaycastHit[512];
        readonly Collider[] s5PlayerStartOverlaps=new Collider[512];
        readonly List<Session> s5PlayerLiveSessions=new List<Session>(1000),s5PlayerRetiredSessions=new List<Session>(1000);
        readonly HashSet<Session> s5PlayerLiveSet=new HashSet<Session>();
        int s5PlayerQueryFrame=-1;
        const int S5MaximumPlayerQueries=1000;
        readonly Guid s5TraceOperation=S5ReadTraceOperation();int s5TraceRows;
        static Guid S5ReadTraceOperation()
            =>Guid.TryParseExact(Environment.GetEnvironmentVariable("DEVGAME_S5_TRACE_OPERATION"),"D",out var id)?id:Guid.Empty;
        bool S5Trace(Guid operation)=>Debug.isDebugBuild&&S1Game.Version=="s5.0.0-dev"&&operation!=Guid.Empty&&operation==s5TraceOperation&&s5TraceRows++<16;
        void TraceS5Launch(Guid operation,Vector3 origin,Vector3 aim,double rewindSeconds)
        {
            if(!S5Trace(operation))return;
            Debug.Log("S5_BALLISTIC_TRACE "+new Newtonsoft.Json.Linq.JObject{["kind"]="launch",["operation"]=operation.ToString("D"),
                ["x"]=origin.x,["y"]=origin.y,["z"]=origin.z,["dx"]=aim.x,["dy"]=aim.y,["dz"]=aim.z,["rewind_seconds"]=rewindSeconds}.ToString(Newtonsoft.Json.Formatting.None));
        }
        void TraceS5Query(Round round,RaycastHit hit)
        {
            if(!S5Trace(round.Operation))return;
            var player=hit.collider==null?null:hit.collider.GetComponentInParent<S1Player>();
            var target=player==null?null:sessions.Values.FirstOrDefault(v=>v.Player==player);
            S5RewoundPlayerHit historical=null;if(hit.collider!=null)round.PlayerHitPoses.TryGetValue(hit.collider,out historical);
            Debug.Log("S5_BALLISTIC_TRACE "+new Newtonsoft.Json.Linq.JObject{["kind"]="query",["operation"]=round.Operation.ToString("D"),["space"]=round.Space,
                ["collider"]=hit.collider==null?"none":hit.collider.GetType().Name,["distance"]=hit.collider==null?0:hit.distance,
                ["target"]=target?.Character.ToString("D")??"",["body"]=target?.State?.BodyId.ToString("D")??"",
                ["vulnerable"]=target!=null&&Vulnerable(target),["targetLife"]=target?.State==null?-1:(int)target.State.Vitals.Life,
                ["targetProtected"]=target?.Player!=null&&S4PlayerProtected(target.Player.transform.position,S4CharacterSpace(target.Character)),
                ["shooterProtected"]=round.ShooterProtectedAtAttack,["queryBodies"]=s5PlayerQueries.Count,["rewind_seconds"]=round.PlayerRewindSeconds,
                ["historical_target"]=historical!=null,["historical_server_time"]=historical==null?0:historical.Pose.At,["historical_protected"]=historical!=null&&historical.Pose.Protected}.ToString(Newtonsoft.Json.Formatting.None));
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
            bool changed=false;var live=s5PlayerLiveSessions;var liveSet=s5PlayerLiveSet;live.Clear();liveSet.Clear();
            foreach(var session in sessions.Values)if(S5PlayerQueryLive(session)){live.Add(session);liveSet.Add(session);}
            if(live.Count>S5MaximumPlayerQueries)throw new InvalidOperationException("S5_PLAYER_QUERY_BUDGET");
            s5PlayerRetiredSessions.Clear();
            foreach(var pair in s5PlayerQueries)
                if(!liveSet.Contains(pair.Key)||pair.Value.Player!=pair.Key.Player||pair.Value.Body!=pair.Key.State.BodyId||pair.Value.Shape==null)s5PlayerRetiredSessions.Add(pair.Key);
            foreach(var session in s5PlayerRetiredSessions)
            {
                var binding=s5PlayerQueries[session];if(binding.Shape!=null){binding.Shape.enabled=false;Destroy(binding.Shape.gameObject);}
                if(!ReferenceEquals(binding.Player,null))s5PlayerQueriesByPlayer.Remove(binding.Player);
                s5PlayerQueries.Remove(session);changed=true;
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
            double sampledAt=Time.realtimeSinceStartupAsDouble;
            foreach(var binding in s5PlayerQueries.Values)
            {
                string space=S4CharacterSpace(binding.Session.Character);
                if(!S5PlayerQueryBound(binding,space)){binding.History.Clear();continue;}
                var shape=binding.Shape;
                binding.History.Record(new S5BallisticPose{At=sampledAt,Position=binding.Player.transform.position,Rotation=binding.Player.transform.rotation,
                    Scale=binding.Player.transform.lossyScale,Center=shape.center,Radius=shape.radius,Height=shape.height,Space=space,
                    RestoreFrame=binding.Player.Avatar.RestoreDiagnostics.snapshotFrame,Protected=S4PlayerProtected(binding.Player.transform.position,space)});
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
        void BeginS5PlayerRewind(Round round,Vector3 origin,Vector3 direction,float distance)
        {
            if(s5RewindRestores.Count!=0)throw new InvalidOperationException("S5_PLAYER_QUERY_BINDING");
            round.PlayerHitPoses.Clear();
            if(round.PlayerRewindSeconds<=0||round.PlayerRewindSeconds>S5BallisticHistory.MaximumRewindSeconds)return;
            double now=Time.realtimeSinceStartupAsDouble,at=now-round.PlayerRewindSeconds;
            var ray=new Ray(origin,direction);
            foreach(var binding in s5PlayerQueries.Values)
            {
                // The authoritative muzzle is current: never rewind the shooter into their own outgoing bullet.
                if(binding.Session.Character==round.Shooter||!S5PlayerQueryBound(binding,round.Space)||!binding.History.TrySample(at,now,out var pose)||pose.Space!=round.Space)continue;
                var bounds=pose.Bounds;var currentBounds=binding.Shape.bounds;
                bool historicalCandidate=bounds.Contains(origin)||bounds.IntersectRay(ray,out float near)&&near<=distance;
                bool currentCandidate=currentBounds.Contains(origin)||currentBounds.IntersectRay(ray,out float currentNear)&&currentNear<=distance;
                if(!historicalCandidate&&!currentCandidate)continue;
                if(s5RewindRestores.Count>=512)throw new InvalidOperationException("S4_BALLISTIC_QUERY_BUDGET");
                var shape=binding.Shape;var node=shape.transform;
                s5RewindRestores.Add(new S5RewindRestore{Binding=binding,Position=node.localPosition,Rotation=node.localRotation,Scale=node.localScale,
                    Center=shape.center,Radius=shape.radius,Height=shape.height,Enabled=shape.enabled});
                // A current-only intersection must not become a second chance against a historical miss.
                if(!historicalCandidate){shape.enabled=false;continue;}
                // Only the query trigger moves. CharacterController, player, render, seats and durable pose stay current.
                node.SetPositionAndRotation(pose.Position,pose.Rotation);shape.center=pose.Center;shape.radius=pose.Radius;shape.height=pose.Height;
                round.PlayerHitPoses.Add(shape,new S5RewoundPlayerHit{Session=binding.Session,Body=binding.Body,Pose=pose});
            }
            if(s5RewindRestores.Count!=0)Physics.SyncTransforms();
        }
        void EndS5PlayerRewind()
        {
            bool changed=s5RewindRestores.Count!=0;
            foreach(var saved in s5RewindRestores)
            {
                var shape=saved.Binding.Shape;if(shape==null)throw new InvalidOperationException("S5_PLAYER_QUERY_BINDING");
                shape.transform.localPosition=saved.Position;shape.transform.localRotation=saved.Rotation;shape.transform.localScale=saved.Scale;
                shape.center=saved.Center;shape.radius=saved.Radius;shape.height=saved.Height;shape.enabled=saved.Enabled;
            }
            s5RewindRestores.Clear();if(changed)Physics.SyncTransforms();
        }
        bool S5HistoricalPlayerPart(Round round,RaycastHit hit,Session victim,out S2BodyPart part,out bool protectedAtQuery)
        {
            part=default;protectedAtQuery=false;
            if(hit.collider==null||!round.PlayerHitPoses.TryGetValue(hit.collider,out var historical))return false;
            if(!ReferenceEquals(historical.Session,victim)||historical.Body!=victim.State.BodyId||historical.Pose.Space!=round.Space||
                !s5PlayerQueries.TryGetValue(victim,out var binding)||binding.Shape!=hit.collider||!S5PlayerQueryBound(binding,round.Space))
                throw new InvalidOperationException("S5_PLAYER_QUERY_BINDING");
            part=HitLocalPart(historical.Pose.LocalToWorld.inverse.MultiplyPoint3x4(hit.point),historical.Pose.Height);
            protectedAtQuery=historical.Pose.Protected;return true;
        }
        void AddS5PlayerQueryHits(Round round,Vector3 origin,Vector3 direction,float distance,List<RaycastHit> result)
        {
            // PhysX broadphase handles up to1000 registered bodies; reusable buffers bound work/allocations.
            // Never enable queries against every trigger in the world: only IgnoreRaycast, then exact bound shape identity.
            var physics=S4PhysicsScene(round.Space);
            try
            {
                BeginS5PlayerRewind(round,origin,direction,distance);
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
            finally{try{EndS5PlayerRewind();}finally{Array.Clear(s5PlayerRayHits,0,s5PlayerRayHits.Length);Array.Clear(s5PlayerStartOverlaps,0,s5PlayerStartOverlaps.Length);}}
        }
    }
}
