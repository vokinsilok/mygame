from pathlib import Path
import hashlib,json,difflib
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/player-query85';D.mkdir(exist_ok=False);base='apps/unity/DevGame/Assets/DevGame/S1/Server/';changes={}
p=base+'S5PlayerBallisticsServer.cs';new='''using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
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
        const int S5MaximumPlayerQueries=1000;
        bool S5PlayerQueryLive(Session session)
            =>session!=null&&session.State!=null&&session.Player!=null&&session.Player.IsSpawned&&Vulnerable(session)&&
                session.State.CharacterId==session.Character&&session.State.BodyId!=Guid.Empty&&session.State.Vitals.Life!=S2LifeState.Dead&&
                !session.Player.Avatar.VehicleSeated.Value;
        bool S5PlayerQueryBound(S5PlayerQueryBinding binding,string space)
            =>binding!=null&&S5PlayerQueryLive(binding.Session)&&ReferenceEquals(binding.Player,binding.Session.Player)&&
                binding.Body==binding.Session.State.BodyId&&S4CharacterSpace(binding.Session.Character)==space&&
                binding.Shape!=null&&binding.Shape.enabled&&binding.Shape.isTrigger&&binding.Shape.gameObject.layer==2&&
                binding.Shape.transform.parent==binding.Player.transform&&binding.Shape.gameObject.scene==binding.Player.gameObject.scene;
        void SyncS5PlayerQueries()
        {
            bool changed=false;var live=sessions.Values.Where(S5PlayerQueryLive).ToArray();
            if(live.Length>S5MaximumPlayerQueries)throw new InvalidOperationException("S5_PLAYER_QUERY_BUDGET");
            foreach(var pair in s5PlayerQueries.ToArray())
                if(!live.Contains(pair.Key)||pair.Value.Player!=pair.Key.Player||pair.Value.Body!=pair.Key.State.BodyId||pair.Value.Shape==null)
                {
                    if(pair.Value.Shape!=null){pair.Value.Shape.enabled=false;Destroy(pair.Value.Shape.gameObject);}s5PlayerQueries.Remove(pair.Key);changed=true;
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
                    var node=new GameObject("S5 player ballistic query"){layer=2,hideFlags=HideFlags.DontSave};
                    node.transform.SetParent(player.transform,false);
                    var shape=node.AddComponent<CapsuleCollider>();shape.enabled=false;shape.isTrigger=true;shape.direction=1;
                    binding=new S5PlayerQueryBinding{Session=session,Player=player,Body=session.State.BodyId,Shape=shape};
                    s5PlayerQueries.Add(session,binding);changed=true;
                }
                var target=binding.Shape;
                if(target.height!=controller.height){target.height=controller.height;changed=true;}
                if(target.radius!=controller.radius){target.radius=controller.radius;changed=true;}
                if(target.center!=controller.center){target.center=controller.center;changed=true;}
                if(target.enabled!=controller.enabled){target.enabled=controller.enabled;changed=true;}
                if(binding.Position!=player.transform.position||binding.Rotation!=player.transform.rotation||binding.Scale!=player.transform.lossyScale)
                {binding.Position=player.transform.position;binding.Rotation=player.transform.rotation;binding.Scale=player.transform.lossyScale;changed=true;}
            }
            if(changed)s4BallisticSyncedFrame=-1;
            SyncS4BallisticQueries();
        }
        bool ReplacedS5PlayerController(Collider collider,string space)
        {
            if(!(collider is CharacterController))return false;
            var player=collider.GetComponentInParent<S1Player>();if(player==null)return false;
            return s5PlayerQueries.Values.Any(b=>b.Player==player&&S5PlayerQueryBound(b,space));
        }
        void AddS5PlayerQueryHits(Round round,Vector3 origin,Vector3 direction,float distance,List<RaycastHit> result)
        {
            var ray=new Ray(origin,direction);
            foreach(var binding in s5PlayerQueries.Values)
            {
                if(!S5PlayerQueryBound(binding,round.Space))continue;
                var shape=binding.Shape;var bounds=shape.bounds;
                if(!bounds.Contains(origin)&&(!bounds.IntersectRay(ray,out float at)||at>distance))continue;
                if(shape.Raycast(ray,out var hit,distance))
                {
                    if(!float.IsFinite(hit.distance)||hit.distance<0||hit.distance>distance)throw new InvalidOperationException("S5_PLAYER_QUERY_BINDING");
                    result.Add(hit);
                }
                else if((shape.ClosestPoint(origin)-origin).sqrMagnitude<=1e-10f)
                {
                    float reach=Mathf.Max(distance,bounds.size.magnitude+1);
                    if(!shape.Raycast(new Ray(origin+direction*reach,-direction),out hit,reach+.01f))throw new InvalidOperationException("S5_PLAYER_QUERY_BINDING");
                    hit.point=origin;hit.normal=-hit.normal;hit.distance=0;result.Add(hit);
                }
                if(result.Count>=512)throw new InvalidOperationException("S4_BALLISTIC_QUERY_BUDGET");
            }
        }
    }
}
''';changes[p]=('',new)
p=base+'S4VehicleBallisticsServer.cs';old=(R/p).read_text();s=old
# Use the same normal-world obstacle query for all spaces, then add bound players;
# existing vehicle shapes are considered only in the surface branch.
a='''            if(!S4BallisticSurfaceSpace(round))return S4PhysicsQuery.RaycastAll(scene,origin,direction,distance,Physics.DefaultRaycastLayers);
            SyncS4BallisticQueries();var result=new List<RaycastHit>();var ray=new Ray(origin,direction);''';b='''            SyncS5PlayerQueries();var result=new List<RaycastHit>();var ray=new Ray(origin,direction);''';assert s.count(a)==1;s=s.replace(a,b)
a='''                var motor=hit.collider.GetComponentInParent<S4VehicleServerMotor>();''';b='''                if(ReplacedS5PlayerController(hit.collider,round.Space))continue;
'''+a;assert s.count(a)==1;s=s.replace(a,b)
a='''            foreach(var pair in S4BallisticCandidates(round,ray,distance))''';b='''            AddS5PlayerQueryHits(round,origin,direction,distance,result);
            if(S4BallisticSurfaceSpace(round))foreach(var pair in S4BallisticCandidates(round,ray,distance))''';assert s.count(a)==1;s=s.replace(a,b)
a='''            if(!S4BallisticSurfaceSpace(round))return S4PhysicsScene(round.Space).Raycast(round.Position,direction,out hit,distance,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
''';assert s.count(a)==1;s=s.replace(a,'');changes[p]=(old,s)
p=base+'S1Dedicated.cs';old=(R/p).read_text();a='e.Message=="S4_PHYSICS_RAY_RESULT_BUDGET")';b='e.Message=="S4_PHYSICS_RAY_RESULT_BUDGET"||e.Message=="S5_PLAYER_QUERY_BUDGET"||e.Message=="S5_PLAYER_QUERY_BINDING")';assert old.count(a)==1;changes[p]=(old,old.replace(a,b))
rows=[];patch=[]
for p,(old,new) in changes.items():
 for folder,txt in [('before',old),('proposed',new)]:
  q=D/folder/p;q.parent.mkdir(parents=True,exist_ok=True);q.write_text(txt)
 H=lambda s:hashlib.sha256(s.encode()).hexdigest();rows.append({'path':p,'beforeSha256':H(old) if old else None,'proposedSha256':H(new)});patch+=difflib.unified_diff(old.splitlines(True),new.splitlines(True),fromfile='a/'+p,tofile='b/'+p)
(D/'player-query85.patch').write_text(''.join(patch));(D/'manifest.json').write_text(json.dumps({'status':'STAGED_NOT_ACTIVE_NOT_COMPILED_OR_NATIVE','files':rows,'scope':'authoritative query-only CapsuleCollider copied from current CharacterController dimensions, bound to live/detached-vulnerable session+body+physics space; walking collider/pose/armor/protection/damage/receipts unchanged. Rooms and surface queries include players; seated players retain existing vehicle seat shapes.','limits':{'players':1000,'hits':512},'schemaUIDRPCNVChanges':False,'protocol':206,'knownDocumentation':'https://docs.unity.com/en-us/engine/6000.3/manual/physics-section/physics-overview/character-control-section/class-character-controller','nativeCauseNotFullyTraced':True,'requires':['review session/body/space filtering and lifecycle','actual Unity shape head/torso/near-miss/room/trigger controls','scoped and actual compile','actual two-client damage/ordinarydeath/NLR game route']},indent=2)+'\n');print({'staged':len(rows),'productChanged':False})
