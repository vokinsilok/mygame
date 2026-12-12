from pathlib import Path
import hashlib, json, difflib, uuid
ROOT=Path('/Users/vokinsilok/DevGame'); PK=ROOT/'work/s4-staged/PhysicsSpaces'; TARGET='apps/unity/DevGame/Assets/DevGame/S1/'
entries={}; originals={}
def load(target, origin, parent):
    origin=ROOT/origin; data=origin.read_bytes(); dest=PK/'frozen-baselines'/target; dest.parent.mkdir(parents=True,exist_ok=True)
    if dest.exists() and dest.read_bytes()!=data: raise RuntimeError('baseline changed '+target)
    dest.write_bytes(data); originals[target]=data.decode(); entries[target]={'parent':parent,'original_baseline_file':str(origin.relative_to(ROOT)),'baseline_file':str(dest.relative_to(ROOT))}
    metas=[origin.with_suffix(origin.suffix+'.meta'), ROOT/'work/s4-staged/WorldLifecycle/frozen-baselines'/ (target+'.meta'),ROOT/'work/s4-staged/composed/source-03/source-overlay'/(target+'.meta'),ROOT/target.replace('.cs','.cs.meta')]
    for m in metas:
        if m.exists():
            md=PK/'frozen-baselines'/(target+'.meta');md.parent.mkdir(parents=True,exist_ok=True);md.write_bytes(m.read_bytes());entries[target]['original_meta_file']=str(m.relative_to(ROOT));entries[target]['meta_file']=str(md.relative_to(ROOT));entries[target]['meta_sha256']=sha(md.read_bytes());break
    return data.decode()
def sha(x):return hashlib.sha256(x).hexdigest()
def save(target,text):
    dest=PK/'proposed'/target;dest.parent.mkdir(parents=True,exist_ok=True);dest.write_text(text)
    entries[target].update(path=target,before_sha256=sha(originals[target].encode()),after_sha256=sha(text.encode()),proposed_file=str(dest.relative_to(ROOT)))
def edit(name,fn,part='Server',pack='WorldLifecycle',branch='proposed'):
    target=TARGET+part+'/'+name+'.cs'; text=load(target,f'work/s4-staged/{pack}/{branch}/{target}',pack);save(target,fn(text))
def replace(text,a,b):
    if text.count(a)!=1:raise ValueError('replacement count '+str(text.count(a))+' '+a[:110])
    return text.replace(a,b)
def new(name,text,part='Runtime'):
    target=TARGET+part+'/'+name+'.cs';dest=PK/'source'/target;dest.parent.mkdir(parents=True,exist_ok=True);dest.write_text(text)
    meta='fileFormatVersion: 2\nguid: '+uuid.uuid5(uuid.NAMESPACE_URL,'devgame-s4-physics-spaces/'+target).hex+'\n'
    dest.with_suffix('.cs.meta').write_text(meta)

# WorldBootstrap owns every room scene and releases only geometry at shutdown.
def bootstrap(s):
    s=s.replace('public S4SurfaceStreaming Surface { get; private set; }','public S4SurfaceStreaming Surface { get; private set; }\n        public S4PhysicsSpaces PhysicsSpaces { get; private set; }')
    s=s.replace('(Surface == null || Surface.IsShutdownComplete);','(Surface == null || Surface.IsShutdownComplete) && (PhysicsSpaces == null || PhysicsSpaces.IsShutdownComplete);')
    s=s.replace('Surface.Initialize(parsed.Surface, world, dedicated);','PhysicsSpaces = GetComponent<S4PhysicsSpaces>() ?? gameObject.AddComponent<S4PhysicsSpaces>();\n            GeometryGeneration = Guid.NewGuid().ToString("N");\n            PhysicsSpaces.Initialize(world, GeometryGeneration, gameObject.scene, dedicated);\n            Surface.Initialize(parsed.Surface, world, dedicated);')
    s=s.replace('GeometryGeneration = Guid.NewGuid().ToString("N"); Initialized = true;','Initialized = true;')
    s=s.replace('if (!TryRoom(space, out var room)) return false;','if (!TryRoom(space, out var room) || !PhysicsSpaces.RoomReady(room)) return false;')
    s=s.replace('return Initialized&&!Stopping&&TryRoom(space,out var room)&&','return Initialized&&!Stopping&&TryRoom(space,out var room)&&PhysicsSpaces.RoomReady(room)&&')
    s=s.replace('if (Surface != null) Surface.BeginShutdown();','if (Surface != null) Surface.BeginShutdown();\n            PhysicsSpaces?.BeginShutdown();')
    s=s.replace('        public Vector3 InitialArrival()', '''        public void BindRemoteGeometryGeneration(string generation)
        {
            if(!Initialized||Stopping)throw new InvalidOperationException("S4_CLIENT_GEOMETRY_NOT_INITIALIZED");
            PhysicsSpaces.BindRemoteGeneration(generation);GeometryGeneration=generation;
        }
        public Vector3 InitialArrival()''')
    return s
edit('S4WorldBootstrap',bootstrap,'Runtime',branch='source')
# Presentation creates real bunker-owned scene roots; no spatial room guessing is used in S4 readiness.
def presentation(s):
    s=s.replace('foreach(var view in rooms.Values)BindS4RoomStructure(view);','foreach(var view in rooms.Values){BindS4RoomStructure(view);OwnS4Room(view);}')
    s=s.replace('marker.StructureId=room.Id.ToString("N");marker.BindScope', 'marker.StructureId=room.Id.ToString("N");marker.BindScope')
    anchor='        public bool IsRoomGeometryReady(Vector3 position)'
    method='''        S4PhysicsSpaces Spaces => GetComponent<S4WorldBootstrap>()?.PhysicsSpaces;
        void OwnS4Room(RoomView view)
        {
            if(s4RoomWorld==Guid.Empty)return;
            var spaces=Spaces??throw new InvalidOperationException("S4_ROOM_PHYSICS_OWNER_REQUIRED");
            spaces.OwnRoom(view.Id,view.Root.gameObject,view.RequiredColliders,s4RoomWorld,s4RoomGeneration);
        }
'''
    s=s.replace(anchor,method+anchor)
    s=s.replace('room.Root!=null&&room.Root.gameObject.activeInHierarchy&&room.RequiredColliders', 'room.Root!=null&&room.Root.gameObject.activeInHierarchy&&(Spaces?.RoomReady(roomId)??false)&&room.RequiredColliders',1) if False else s
    s=s.replace('BindS4RoomStructure(view);\n            }','BindS4RoomStructure(view);OwnS4Room(view);\n            }')
    s=s.replace('Where(c=>c.enabled&&!c.isTrigger).ToArray();','Where(c=>c.enabled&&!c.isTrigger&&!equipmentViews.Values.Any(e=>e.Root!=null&&c.transform.IsChildOf(e.Root.transform))).ToArray();')
    s=s.replace('ready=false;\n            if(!Finite(position.x)', 'ready=false;\n            if(s4RoomWorld!=Guid.Empty)return false; // S4 требует явный room UID, XYZ не являются identity.\n            if(!Finite(position.x)')
    s=s.replace('public bool IsRoomCollisionReady(Vector3 position,float radius)\n        {','public bool IsRoomCollisionReady(Vector3 position,float radius)\n        {\n            if(s4RoomWorld!=Guid.Empty)return false; // Не разрешать scope-less readiness внутри S4.')
    s=s.replace('view.Root.transform.position = position;','''view.Root.transform.position = position;
                if(s4RoomWorld!=Guid.Empty)
                {
                    if(!rooms.TryGetValue(item.BunkerId,out var room)||!IsRoomGeometryReady(item.BunkerId))throw new InvalidOperationException("S4_EQUIPMENT_ROOM_UNKNOWN");
                    view.Root.transform.SetParent(null,true);
                    Spaces.OwnRoomObject(item.BunkerId,view.Root);
                    view.Root.transform.SetParent(room.Root,true);
                }''')
    # Room roots are independent scene roots, never a child of bootstrap/DontDestroy hierarchy.
    s=s.replace('Root("Бункер / " + bunker.Id.ToString("N"), transform)', 'Root("Бункер / " + bunker.Id.ToString("N"), s4RoomWorld==Guid.Empty?transform:null)')
    # UID-based readiness checks verify actual colliders' scenes, not merely their enabled flag.
    s=s.replace('public bool IsRoomGeometryReady(Guid roomId)\n        {','public bool IsRoomGeometryReady(Guid roomId)\n        {\n            if(s4RoomWorld!=Guid.Empty&&!(Spaces?.RoomReady(roomId)??false))return false;')
    s=s.replace('public bool IsRoomCollisionReady(Guid roomId,Vector3 position,float radius)\n        {','public bool IsRoomCollisionReady(Guid roomId,Vector3 position,float radius)\n        {\n            if(s4RoomWorld!=Guid.Empty&&!(Spaces?.RoomReady(roomId)??false))return false;')
    return s
edit('S3WorldPresentation',presentation,'Runtime')
# Server bootstrap uses one actual world/generation identity on server and client.
def lifecycle(s):
    s=s.replace('["geometryGeneration"]=s4WorldBoot.ToString("N")','["geometryGeneration"]=S4Content.GeometryGeneration')
    s=s.replace('S4Content.ForSpace(()=>s4Peers.TryGetValue(session,out var peer)&&peer.Accepted?S4CharacterSpace(session.Character):"pending")','S4Content.ForSpace(()=>s4Peers.TryGetValue(session,out var peer)&&peer.Accepted&&session.Player!=null&&S4Content.PhysicsSpaces.ActorInSpace(session.Player.gameObject,S4CharacterSpace(session.Character))?S4CharacterSpace(session.Character):"pending")')
    s=s.replace('if (!S4WorldEnabled || s4Interest==null || value==null', 'if (!S4WorldEnabled || s4Interest==null || value==null')
    s=s.replace('try { spawn(value);CompleteS4Registration(tracked);complete=true;return tracked; }','try { S4Content.PhysicsSpaces.BindActor(value.gameObject,authoritativeSpace(),false);spawn(value);CompleteS4Registration(tracked);complete=true;return tracked; }')
    s=s.replace('s4Interest.AfterDespawn(tracked.Publication);s4Publications.Remove(value);','S4Content.PhysicsSpaces.ReleaseActor(value.gameObject);s4Interest.AfterDespawn(tracked.Publication);s4Publications.Remove(value);')
    # scene tracking is removed only at actual despawn; retained sessions keep their registered room body.
    s=s.replace('if(tracked.Object==null||!tracked.Object.IsSpawned){s4Interest.AfterDespawn(tracked.Publication);s4Publications.Remove(tracked.Object);continue;}','if(tracked.Object==null||!tracked.Object.IsSpawned){if(tracked.Object!=null)S4Content.PhysicsSpaces.ReleaseActor(tracked.Object.gameObject);s4Interest.AfterDespawn(tracked.Publication);s4Publications.Remove(tracked.Object);continue;}')
    # All surface publishers run in default physics; manager rejects different actual scene.
    s=s.replace('if(value!=null&&s4PhysicsTargetSet.Add(value))','if(value!=null&&S4Content.PhysicsSpaces.IsSurfaceObject(value.gameObject)&&s4PhysicsTargetSet.Add(value))')
    s=s.replace('Physics.Raycast(near+Vector3.up*2,Vector3.down,out var hit,4,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)','S4PhysicsScene(S4InterestIndex.Surface).Raycast(near+Vector3.up*2,Vector3.down,out var hit,4,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)')
    s=s.replace('Physics.OverlapCapsule(foot+Vector3.up*.34f,foot+Vector3.up*1.5f,.32f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)','S4PhysicsQuery.OverlapCapsule(S4PhysicsScene(S4InterestIndex.Surface),foot+Vector3.up*.34f,foot+Vector3.up*1.5f,.32f,Physics.DefaultRaycastLayers)')
    s=s.replace('var reserve=new GameObject("Резерв authored S4 arrival");reserve.transform.position','var reserve=new GameObject("Резерв authored S4 arrival");S4Content.PhysicsSpaces.MoveTransient(reserve,S4InterestIndex.Surface);reserve.transform.position')
    # Physical scene move happens after durable ACK and before SetServerState/first movement (in S3World patch).
    anchor='        void CompleteS4WorldTransfer(S3Work work)'
    methods='''        PhysicsScene S4PhysicsScene(string space) => S4WorldEnabled?S4Content.PhysicsSpaces.ForSpace(space):Physics.defaultPhysicsScene;
        PhysicsScene S4ActorPhysics(Session session)
        {
            if(!S4WorldEnabled)return Physics.defaultPhysicsScene;
            string space=S4CharacterSpace(session.Character);
            if(session.Player==null||!S4Content.PhysicsSpaces.ActorInSpace(session.Player.gameObject,space))throw new InvalidOperationException("S4_ACTOR_PHYSICS_SCOPE_MISMATCH");
            return S4PhysicsScene(space);
        }
        bool BindS4CommittedSpace(Session session)
        {
            if(!S4WorldEnabled||session.Player==null)return false;
            string space=S4CharacterSpace(session.Character);
            bool changed=!S4Content.PhysicsSpaces.ActorInSpace(session.Player.gameObject,space);
            if(changed)S4Content.PhysicsSpaces.BindActor(session.Player.gameObject,space,true);
            return changed;
        }
'''
    s=s.replace(anchor,methods+anchor)
    return s
edit('S4WorldLifecycleServer',lifecycle,branch='source')
def dedicated(s):
    s=s.replace('avatar.InitializeServerBeforeSpawn(game.Network,', 'if(S4WorldEnabled)S4Content.PhysicsSpaces.BindActor(obj,S4CharacterSpace(session.Character),true);\n            avatar.InitializeServerBeforeSpawn(game.Network,')
    s=s.replace('Physics.Linecast(shoulder, Muzzle(player, aim), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)', 'S4PhysicsQuery.Linecast(S4ActorPhysics(s),shoulder,Muzzle(player,aim),out _,Physics.DefaultRaycastLayers)')
    s=s.replace('Physics.Linecast(s.Player.Avatar.ServerEyePosition - Vector3.up * .205f, shotOrigin, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)', 'S4PhysicsQuery.Linecast(S4ActorPhysics(s),s.Player.Avatar.ServerEyePosition-Vector3.up*.205f,shotOrigin,out _,Physics.DefaultRaycastLayers)')
    s=s.replace('Physics.Raycast(round.Position, direction, out RaycastHit hit, length, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)', 'S4PhysicsScene(round.Space).Raycast(round.Position,direction,out RaycastHit hit,length,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)')
    return s
edit('S1Dedicated',dedicated)
def world(s):
    s=s.replace('CompleteS4VehicleCommit(work);\n            foreach', 'CompleteS4VehicleCommit(work);\n            PresentS3Geometry(s3Realm); // Durable realm уже принят; новое помещение создаётся до physical transfer.\n            foreach')
    s=s.replace('bool actorSpawnSelection=saved.Id', 'bool spaceChanged=BindS4CommittedSpace(live);\n                bool actorSpawnSelection=saved.Id')
    s=s.replace('(moved||(actorSpawnSelection&&!live.Player.Avatar.Ready.Value))','(moved||spaceChanged||(actorSpawnSelection&&!live.Player.Avatar.Ready.Value))')
    return s
edit('S3WorldServer',world)
def calendar(s):
    s=s.replace('s3Presentation.ConfigureS4RoomScope(worldId,s4WorldBoot.ToString("N"))','s3Presentation.ConfigureS4RoomScope(worldId,S4Content.GeometryGeneration)')
    s=s.replace('s3Presentation.IsRoomCollisionReady(actor.Player.transform.position,.3f)', '(S4WorldEnabled?s3Presentation.IsRoomCollisionReady(room.Id,actor.Player.transform.position,.3f):s3Presentation.IsRoomCollisionReady(actor.Player.transform.position,.3f))')
    s=s.replace('Physics.SyncTransforms();\n            foreach(var offset', 'Physics.SyncTransforms();\n            var physics=S4PhysicsScene(S4WorldBootstrap.Space(destinationRoom));\n            foreach(var offset')
    s=s.replace('Physics.RaycastAll(near+Vector3.up*4,Vector3.down,10,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)', 'S4PhysicsQuery.RaycastAll(physics,near+Vector3.up*4,Vector3.down,10,Physics.DefaultRaycastLayers)')
    s=s.replace('Physics.OverlapCapsule(foot+Vector3.up*.34f,foot+Vector3.up*1.5f,.3f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)', 'S4PhysicsQuery.OverlapCapsule(physics,foot+Vector3.up*.34f,foot+Vector3.up*1.5f,.3f,Physics.DefaultRaycastLayers)')
    s=s.replace('var reservation=new GameObject("Резерв перехода S3");reservation.transform.position', 'var reservation=new GameObject("Резерв перехода S3");if(S4WorldEnabled)S4Content.PhysicsSpaces.MoveTransient(reservation,S4WorldBootstrap.Space(destinationRoom));reservation.transform.position')
    return s
edit('S3CalendarServer',calendar)
def combat(s):
    s=s.replace('!KnifeLine(origin,point,candidate.Player)', '!KnifeLine(origin,point,candidate.Player,S4CharacterSpace(actor.Character))')
    s=s.replace('KnifeLine(origin,mutantPoint,null)', 'KnifeLine(origin,mutantPoint,null,S4InterestIndex.Surface)')
    s=s.replace('bool KnifeLine(Vector3 origin,Vector3 target,S1Player expected)', 'bool KnifeLine(Vector3 origin,Vector3 target,S1Player expected,string space)')
    s=s.replace('Physics.Linecast(origin,target,out var hit,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)', 'S4PhysicsQuery.Linecast(S4PhysicsScene(space),origin,target,out var hit,Physics.DefaultRaycastLayers)')
    s=s.replace('Physics.RaycastAll(hit.point+direction*.005f,direction,actual-.005f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)', 'S4PhysicsQuery.RaycastAll(S4PhysicsScene(round.Space),hit.point+direction*.005f,direction,actual-.005f,Physics.DefaultRaycastLayers)')
    return s
edit('S2CombatServer',combat)
def survival(s):
    s=s.replace('(patient.Closing&&!patient.Detached) || Vector3.Distance(player.transform.position, patient.Player.transform.position)', '(patient.Closing&&!patient.Detached) || S4WorldEnabled&&S4CharacterSpace(s.Character)!=S4CharacterSpace(patient.Character) || Vector3.Distance(player.transform.position, patient.Player.transform.position)')
    return s
edit('S2SurvivalServer',survival)
def vehicles(s):
    s=s.replace('if(s4VehicleBooting||!s3Ready||', 'if(s4VehicleBooting||!s3Ready||S4WorldEnabled&&sessions.TryGetValue(sender,out var spaceSession)&&S4CharacterSpace(spaceSession.Character)!=S4InterestIndex.Surface||')
    s=s.replace('observer.Player==null||', 'observer.Player==null||S4WorldEnabled&&S4CharacterSpace(observer.Character)!=S4InterestIndex.Surface||')
    return s
edit('S4VehicleAuthorityServer',vehicles)
new('S4PhysicsQuery','''using System;
using UnityEngine;

namespace DevGame.S1
{
    // Полнота составного query обязательна: переполнение закрывает действие, а не теряет препятствие.
    public static class S4PhysicsQuery
    {
        public static bool Linecast(PhysicsScene scene,Vector3 from,Vector3 to,out RaycastHit hit,int layers)
        {Vector3 delta=to-from;hit=default;return delta.sqrMagnitude>1e-10f&&scene.Raycast(from,delta.normalized,out hit,delta.magnitude,layers,QueryTriggerInteraction.Ignore);}
        public static RaycastHit[] RaycastAll(PhysicsScene scene,Vector3 from,Vector3 direction,float distance,int layers)
        {
            var hits=new RaycastHit[512];int count=scene.Raycast(from,direction,hits,distance,layers,QueryTriggerInteraction.Ignore);
            if(count>=hits.Length)throw new InvalidOperationException("S4_PHYSICS_RAY_RESULT_BUDGET");
            Array.Resize(ref hits,count);return hits;
        }
        public static Collider[] OverlapCapsule(PhysicsScene scene,Vector3 a,Vector3 b,float radius,int layers)
        {
            var hits=new Collider[512];int count=scene.OverlapCapsule(a,b,radius,hits,layers,QueryTriggerInteraction.Ignore);
            if(count>=hits.Length)throw new InvalidOperationException("S4_PHYSICS_OVERLAP_RESULT_BUDGET");
            Array.Resize(ref hits,count);return hits;
        }
    }
}
''')
new('S4PhysicsSpaces','''using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S1
{
    // Только ephemeral geometry/lifecycle. Сохранённые координаты, UID, предметы и TTL здесь не изменяются.
    // Каждый durable bunker имеет собственный PhysX world; XYZ никогда не определяют принадлежность пространству.
    [DefaultExecutionOrder(20000),DisallowMultipleComponent]
    public sealed class S4PhysicsSpaces : MonoBehaviour
    {
        sealed class Room
        {
            public Guid Id;
            public Scene Scene;
            public GameObject Geometry;
            public Collider[] Colliders;
            public AsyncOperation Unload;
            public int ActorCount;
        }
        readonly Dictionary<Guid,Room> rooms=new Dictionary<Guid,Room>();
        readonly Dictionary<GameObject,string> actors=new Dictionary<GameObject,string>();
        readonly Dictionary<Renderer,bool> hiddenRenderers=new Dictionary<Renderer,bool>();
        Scene surfaceScene;
        Guid world;
        string generation,visibleSpace;
        bool dedicated,initialized,stopping;
        public bool IsShutdownComplete=>stopping&&rooms.Count==0;
        public void Initialize(Guid worldId,string geometryGeneration,Scene surface,bool isDedicated)
        {
            if(initialized||worldId==Guid.Empty||!Guid.TryParseExact(geometryGeneration,"N",out var epoch)||epoch==Guid.Empty||
                !surface.IsValid()||!surface.isLoaded||surface.GetPhysicsScene()!=Physics.defaultPhysicsScene)
                throw new InvalidOperationException("S4_PHYSICS_SPACE_INITIALIZATION");
            world=worldId;generation=geometryGeneration;surfaceScene=surface;dedicated=isDedicated;initialized=true;
        }
        public void OwnRoom(Guid roomId,GameObject root,Collider[] required,Guid worldId,string geometryGeneration)
        {
            if(!initialized||stopping||roomId==Guid.Empty||worldId!=world||geometryGeneration!=generation||root==null||
                required==null||required.Length<6||required.Any(c=>c==null||!c.enabled||c.isTrigger||!c.transform.IsChildOf(root.transform)))
                throw new InvalidOperationException("S4_ROOM_GEOMETRY_SCOPE_INVALID");
            if(!rooms.TryGetValue(roomId,out var room))
            {
                // Scene name содержит реальные WorldId, bunker UID и generation текущего geometry owner.
                var scene=SceneManager.CreateScene("S4-room-"+world.ToString("N")+"-"+roomId.ToString("N")+"-"+generation,new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                if(!scene.IsValid()||!scene.isLoaded||!scene.GetPhysicsScene().IsValid()||scene.GetPhysicsScene()==Physics.defaultPhysicsScene)
                    throw new InvalidOperationException("S4_LOCAL_PHYSICS_CREATION_FAILED");
                room=new Room{Id=roomId,Scene=scene,Geometry=root};rooms.Add(roomId,room);
                root.transform.SetParent(null,true);SceneManager.MoveGameObjectToScene(root,scene);
            }
            if(room.Unload!=null||room.Geometry!=root||root.scene!=room.Scene)throw new InvalidOperationException("S4_ROOM_GEOMETRY_OWNER_CHANGED");
            room.Colliders=(Collider[])required.Clone();Physics.SyncTransforms();
            if(!RoomReady(roomId))throw new InvalidOperationException("S4_ROOM_COLLIDERS_IN_WRONG_PHYSICS_WORLD");
            ApplyRoomVisibility(room);
        }
        public void OwnRoomObject(Guid roomId,GameObject root)
        {
            if(root==null||!RoomReady(roomId)||root.transform.parent!=null)throw new InvalidOperationException("S4_ROOM_OBJECT_WITHOUT_GEOMETRY");
            SceneManager.MoveGameObjectToScene(root,rooms[roomId].Scene);
        }
        public bool RoomReady(Guid id)
        {
            return initialized&&!stopping&&id!=Guid.Empty&&rooms.TryGetValue(id,out var room)&&room.Unload==null&&
                room.Scene.IsValid()&&room.Scene.isLoaded&&room.Scene.GetPhysicsScene().IsValid()&&
                room.Scene.GetPhysicsScene()!=Physics.defaultPhysicsScene&&room.Geometry!=null&&room.Geometry.scene==room.Scene&&
                room.Geometry.activeInHierarchy&&room.Colliders!=null&&room.Colliders.Length>=6&&
                room.Colliders.All(c=>c!=null&&c.enabled&&!c.isTrigger&&c.gameObject.activeInHierarchy&&c.gameObject.scene==room.Scene);
        }
        Scene SceneFor(string space)
        {
            if(!initialized||stopping)throw new InvalidOperationException("S4_PHYSICS_SPACES_NOT_RUNNING");
            if(space==S4InterestIndex.Surface)
            {
                if(!surfaceScene.IsValid()||!surfaceScene.isLoaded||surfaceScene.GetPhysicsScene()!=Physics.defaultPhysicsScene)throw new InvalidOperationException("S4_SURFACE_PHYSICS_OWNER_MISSING");
                return surfaceScene;
            }
            if(!S4WorldBootstrap.TryRoom(space,out var id)||!RoomReady(id))throw new InvalidOperationException("S4_ROOM_PHYSICS_UNKNOWN");
            return rooms[id].Scene;
        }
        public PhysicsScene ForSpace(string space)=>SceneFor(space).GetPhysicsScene();
        public bool IsSurfaceObject(GameObject value)=>value!=null&&value.scene.IsValid()&&value.scene.GetPhysicsScene()==Physics.defaultPhysicsScene;
        public bool ActorInSpace(GameObject root,string space)
        {
            if(root==null||!actors.TryGetValue(root,out var current)||current!=space||stopping)return false;
            if(space==S4InterestIndex.Surface)return IsSurfaceObject(root);
            return S4WorldBootstrap.TryRoom(space,out var id)&&RoomReady(id)&&root.scene==rooms[id].Scene;
        }
        public void BindActor(GameObject root,string space,bool suspendController)
        {
            var scene=SceneFor(space);
            if(root==null||root.transform.parent!=null)throw new InvalidOperationException("S4_PHYSICS_ACTOR_ROOT_REQUIRED");
            var controller=root.GetComponent<CharacterController>();bool enabled=controller!=null&&controller.enabled;
            if(controller!=null)controller.enabled=false;
            // Unity scene move сохраняет transform. Не меняем XYZ/Y/rotation, body UID, network UID или inventory.
            if(root.scene!=scene)SceneManager.MoveGameObjectToScene(root,scene);
            if(actors.TryGetValue(root,out var previous)&&S4WorldBootstrap.TryRoom(previous,out var previousRoom)&&rooms.TryGetValue(previousRoom,out var previousRecord))previousRecord.ActorCount--;
            actors[root]=space;if(S4WorldBootstrap.TryRoom(space,out var currentRoom))rooms[currentRoom].ActorCount++;
            Physics.SyncTransforms();
            if(controller!=null&&!suspendController)controller.enabled=enabled;
            if(!ActorInSpace(root,space))throw new InvalidOperationException("S4_ACTOR_SCENE_MIGRATION_FAILED");
        }
        public void MoveTransient(GameObject root,string space)
        {
            if(root==null||root.transform.parent!=null)throw new InvalidOperationException("S4_TRANSIENT_ROOT_REQUIRED");
            SceneManager.MoveGameObjectToScene(root,SceneFor(space));
        }
        public void ReleaseActor(GameObject root)
        {
            if(ReferenceEquals(root,null)||!actors.TryGetValue(root,out var space))return;
            if(S4WorldBootstrap.TryRoom(space,out var id)&&rooms.TryGetValue(id,out var room))room.ActorCount--;
            if(root!=null&&root.scene!=surfaceScene)
            {
                var controller=root.GetComponent<CharacterController>();if(controller!=null)controller.enabled=false;
                root.transform.SetParent(null,true);SceneManager.MoveGameObjectToScene(root,surfaceScene);
            }
            actors.Remove(root);
        }
        public void SetVisibleSpace(string space)
        {
            if(dedicated||stopping)return;
            SceneFor(space);visibleSpace=space;
            foreach(var room in rooms.Values)ApplyRoomVisibility(room);
        }
        void ApplyRoomVisibility(Room room)
        {
            if(dedicated||room.Geometry==null)return;
            bool show=visibleSpace==S4WorldBootstrap.Space(room.Id);
            foreach(var renderer in room.Geometry.GetComponentsInChildren<Renderer>(true))
            {
                if(!show){if(!hiddenRenderers.ContainsKey(renderer))hiddenRenderers.Add(renderer,renderer.forceRenderingOff);renderer.forceRenderingOff=true;}
                else if(hiddenRenderers.TryGetValue(renderer,out bool original)){renderer.forceRenderingOff=original;hiddenRenderers.Remove(renderer);}
            }
        }
        void FixedUpdate()
        {
            if(!initialized||stopping)return;
            // Unity автоматически шагает только default PhysicsScene; локальные комнаты требуют явного server/client шага.
            // Выполняется один раз после avatar FixedUpdate, без второго шага default surface.
            foreach(var room in rooms.Values)
                if(room.ActorCount>0&&RoomReady(room.Id))room.Scene.GetPhysicsScene().Simulate(Time.fixedDeltaTime);
        }
        public void BeginShutdown()
        {
            if(stopping)return;
            // Caller уже остановил gameplay/motors. Извлекаем настоящие user roots ДО UnloadSceneAsync,
            // иначе Unity уничтожила бы retained/reconnect bodies вместе с собственной геометрией.
            foreach(var pair in actors.ToArray())
            {
                var root=pair.Key;if(root==null)continue;
                foreach(var controller in root.GetComponentsInChildren<CharacterController>(true))controller.enabled=false;
                root.transform.SetParent(null,true);
                if(root.scene!=surfaceScene)SceneManager.MoveGameObjectToScene(root,surfaceScene);
            }
            actors.Clear();stopping=true;
            foreach(var room in rooms.Values)
            {
                // Только дерево собственной geometry. Любой неучтённый root запрещает выгрузку/удаление.
                var foreign=room.Scene.GetRootGameObjects().Where(r=>r!=null&&r!=room.Geometry).ToArray();
                if(foreign.Length!=0)throw new InvalidOperationException("S4_ROOM_UNLOAD_FOREIGN_ROOT");
                room.Unload=SceneManager.UnloadSceneAsync(room.Scene);
                if(room.Unload==null)throw new InvalidOperationException("S4_ROOM_UNLOAD_NOT_STARTED");
            }
        }
        void Update()
        {
            foreach(var actor in actors.Keys.Where(a=>a==null).ToArray())ReleaseActor(actor);
            foreach(var renderer in hiddenRenderers.Keys.Where(r=>r==null).ToArray())hiddenRenderers.Remove(renderer);
            if(!stopping)return;
            foreach(var pair in rooms.Where(p=>p.Value.Unload!=null&&p.Value.Unload.isDone).ToArray())
            {
                if(pair.Value.Scene.IsValid()&&pair.Value.Scene.isLoaded)throw new InvalidOperationException("S4_ROOM_UNLOAD_INCOMPLETE");
                rooms.Remove(pair.Key);
            }
        }
        void OnDestroy()
        {if(initialized&&!IsShutdownComplete)Debug.LogError("S4_PHYSICS_OWNER_DESTROYED_BEFORE_UNLOAD_COMPLETE");}
    }
}
''')
# Client maps every visible avatar to its actual observer space; AOI itself never supplies collider isolation.
def client(s):
    s=s.replace('content = game.GetComponent<S4WorldBootstrap>();','content = game.GetComponent<S4WorldBootstrap>();')
    s=s.replace('if (value["room"] is JObject room) rooms.ApplyRooms(new[] { room.ToObject<S3StorageBunker>() });','''if(S4WorldBootstrap.TryRoom(space,out var roomId))
                {
                    if(!(value["room"] is JObject room))throw new InvalidOperationException("S4_CLIENT_ROOM_GEOMETRY_MISSING");
                    var bunker=room.ToObject<S3StorageBunker>();if(bunker==null||bunker.Id!=roomId)throw new InvalidOperationException("S4_CLIENT_ROOM_GEOMETRY_ID");
                    rooms.ApplyRooms(new[]{bunker});
                }
                else if(value["room"]!=null)throw new InvalidOperationException("S4_CLIENT_SURFACE_WITH_ROOM");''')
    s=s.replace('scoped = content.ForSpace(() => CurrentSpace);','scoped = content.ForSpace(() => game.LocalPlayer!=null&&content.PhysicsSpaces.ActorInSpace(game.LocalPlayer.gameObject,CurrentSpace)?CurrentSpace:"pending");')
    s=s.replace('if (player != null && CurrentSpace == S4InterestIndex.Surface)', 'if (player != null && CurrentSpace == S4InterestIndex.Surface && content.PhysicsSpaces.ActorInSpace(player.gameObject,CurrentSpace))')
    s=s.replace('CurrentSpace = space; destination', 'CurrentSpace = space; content.PhysicsSpaces.SetVisibleSpace(space);content.Surface.SetVisualsEnabled(space==S4InterestIndex.Surface); destination')
    s=s.replace('if (pending && !content.CollisionReady', '''// Сервер публикует только объекты текущего observer space. Собственный avatar дополнительно
            // ждёт authoritative S4WorldSpace: offer не даёт права двигаться/переносить server state.
            foreach(var network in game.Network.SpawnManager.SpawnedObjectsList)
            {
                var body=network.GetComponent<S1Player>();if(body==null)continue;
                string space=body.IsOwner?body.S4WorldSpace.Value.ToString():CurrentSpace;
                if(string.IsNullOrEmpty(space)||space!=CurrentSpace)continue;
                if(!content.PhysicsSpaces.ActorInSpace(body.gameObject,space))content.PhysicsSpaces.BindActor(body.gameObject,space,false);
            }
            if (pending && !content.CollisionReady''')
    return s
edit('S4WorldClientLifecycle',client,'Runtime',branch='source')
# Hide actual loaded surface renderers inside room, including freshly completed async scene loads.
# No layer/collision-mask workaround: physics separation is the independent LocalPhysicsMode scene above.
target=TARGET+'Runtime/S4SurfaceStreaming.cs';s=load(target,'work/s4-staged/WorldStreaming/source/Assets/DevGame/S1/Runtime/S4SurfaceStreaming.cs','WorldStreaming latest')
s=s.replace('bool dedicated, initialized, stopping;', '''bool dedicated, initialized, stopping;
        bool visualsEnabled=true;
        readonly Dictionary<Renderer,bool> hiddenSurfaceRenderers=new Dictionary<Renderer,bool>();
        readonly Dictionary<Terrain,Vector2Int> hiddenSurfaceTerrains=new Dictionary<Terrain,Vector2Int>();
        public void SetVisualsEnabled(bool value)
        {
            visualsEnabled=value;
            foreach(var tile in tiles){ApplyVisualVisibility(tile.Collision);ApplyVisualVisibility(tile.Visual);}
            foreach(var renderer in new List<Renderer>(hiddenSurfaceRenderers.Keys))if(renderer==null)hiddenSurfaceRenderers.Remove(renderer);
            foreach(var terrain in new List<Terrain>(hiddenSurfaceTerrains.Keys))if(terrain==null)hiddenSurfaceTerrains.Remove(terrain);
        }
        void ApplyVisualVisibility(Part part)
        {
            if(dedicated||!part.Scene.IsValid()||!part.Scene.isLoaded)return;
            foreach(var root in part.Scene.GetRootGameObjects())foreach(var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if(!visualsEnabled){if(!hiddenSurfaceRenderers.ContainsKey(renderer))hiddenSurfaceRenderers.Add(renderer,renderer.forceRenderingOff);renderer.forceRenderingOff=true;}
                else if(hiddenSurfaceRenderers.TryGetValue(renderer,out bool original)){renderer.forceRenderingOff=original;hiddenSurfaceRenderers.Remove(renderer);}
            }
            foreach(var root in part.Scene.GetRootGameObjects())foreach(var terrain in root.GetComponentsInChildren<Terrain>(true))
            {
                if(!visualsEnabled){if(!hiddenSurfaceTerrains.ContainsKey(terrain))hiddenSurfaceTerrains.Add(terrain,new Vector2Int(terrain.drawHeightmap?1:0,terrain.drawTreesAndFoliage?1:0));terrain.drawHeightmap=false;terrain.drawTreesAndFoliage=false;}
                else if(hiddenSurfaceTerrains.TryGetValue(terrain,out var original)){terrain.drawHeightmap=original.x!=0;terrain.drawTreesAndFoliage=original.y!=0;hiddenSurfaceTerrains.Remove(terrain);}
            }
        }''')
s=s.replace('part.Ready = true;', 'part.Ready = true;ApplyVisualVisibility(part);')
save(target,s)
# Host passes actual actor space through all geometry/environment/charger/exposure seams.
def host(s):
    s=s.replace('new S4ShelterQuery(S4GeometryReady,S4HostContent.BuildingLayers.value),S4GeometryReady,S4HostContent.OpaqueLayers.value)', 'new S4ShelterQuery(S4GeometryReady,S4PhysicsScene,S4HostContent.BuildingLayers.value),S4GeometryReady,S4PhysicsScene,S4HostContent.OpaqueLayers.value)')
    start=s.index('        bool S4GeometryReady(Vector3 point,float radius)');end=s.index('        bool S4PoweredCharger(Vector3 point)',start)
    s=s[:start]+'''        // Совместимый surface-only seam для NPC/vehicles. Никогда не угадывает room по XYZ.
        bool S4GeometryReady(Vector3 point,float radius)=>S4GeometryReady(S4InterestIndex.Surface,point,radius);
        bool S4GeometryReady(string space,Vector3 point,float radius)
        {
            if(space==S4InterestIndex.Surface)return S4Content.CollisionReady(space,point,radius);
            return S4Content.RoomGeometryReady(space)&&S4Content.CollisionReady(space,point,0);
        }
        void SetS4HostStreamingTargets(){if(S4WorldEnabled)UpdateS4PhysicsTargets();}
'''+s[end:]
    s=s.replace('bool S4PoweredCharger(Vector3 point)', 'bool S4PoweredCharger(string space,Vector3 point)')
    s=s.replace('if(!S4GeometryReady(point,3))return false;', 'if(!S4GeometryReady(space,point,3))return false;\n            var physics=S4PhysicsScene(space);')
    s=s.replace('if(collider!=null&&collider.enabled&&collider.gameObject.activeInHierarchy)', 'if(collider!=null&&collider.enabled&&collider.gameObject.activeInHierarchy&&collider.gameObject.scene.GetPhysicsScene()==physics)')
    s=s.replace('!Physics.Linecast(point+Vector3.up,closest+Vector3.up*.05f,S4HostContent.OpaqueLayers.value,QueryTriggerInteraction.Ignore)', '!S4PhysicsQuery.Linecast(physics,point+Vector3.up,closest+Vector3.up*.05f,out _,S4HostContent.OpaqueLayers.value)')
    s=s.replace('S4ZoneExposure SampleS4LocalExposure(Vector3 point)', 'S4ZoneExposure SampleS4LocalExposure(string space,Vector3 point)')
    s=s.replace('if(!S4GeometryReady(point,1))throw', 'if(!S4GeometryReady(space,point,1))throw')
    s=s.replace('var exposure=new S4ZoneExposure();','var exposure=new S4ZoneExposure();var physics=S4PhysicsScene(space);')
    s=s.replace('if(source==null||source.Volume==null||', 'if(source==null||source.Volume==null||source.Volume.gameObject.scene.GetPhysicsScene()!=physics||')
    s=s.replace('if(!S4GeometryReady(point,32))throw', 'string space=S4CharacterSpace(actor);\n            if(!S4GeometryReady(space,point,32))throw')
    s=s.replace('bool covered=Physics.Raycast(point,Vector3.up,32,S4HostContent.OpaqueLayers.value,QueryTriggerInteraction.Ignore);', 'bool covered=S4PhysicsScene(space).Raycast(point,Vector3.up,out _,32,S4HostContent.OpaqueLayers.value,QueryTriggerInteraction.Ignore);')
    s=s.replace('using UnityEngine;', 'using UnityEngine;\nusing UnityEngine.SceneManagement;')
    return s
edit('S4WorldHostServer',host,pack='WorldHost',branch='source')
def authority(s):
    s=s.replace('Func<Vector3,bool> poweredCharger','Func<string,Vector3,bool> poweredCharger').replace('Func<Vector3,S4ZoneExposure> localExposure','Func<string,Vector3,S4ZoneExposure> localExposure')
    s=s.replace('var position=s.Player.transform.position;var exposure=localExposure(position)', 'string space=root.S4CharacterSpace(characterId);root.S4ActorPhysics(s);\n                var position=s.Player.transform.position;var exposure=localExposure(space,position)')
    s=s.replace('return new S4ZoneActor{CurrentAdmission=', 'return new S4ZoneActor{Space=space,CurrentAdmission=')
    s=s.replace('poweredCharger(position)', 'poweredCharger(space,position)')
    return s
edit('S4DedicatedZoneAuthority',authority,pack='WorldHost')
# Shelter rays require both same structure and real physics world.
target=TARGET+'Server/S4ShelterQuery.cs';s=load(target,'work/s4-staged/ZoneEvents/source/Assets/DevGame/S1/Server/S4ShelterQuery.cs','ZoneEvents latest shared marker')
s=s.replace('readonly Func<Vector3, float, bool> geometryReady;', 'readonly Func<string,Vector3,float,bool> geometryReady;\n        readonly Func<string,PhysicsScene> physicsScene;')
start=s.index('        public S4ShelterQuery(IPrototypeWorldStreaming');end=s.index('        public S4ShelterResult Sample',start)
s=s[:start]+'''        // Старые surface callers сохраняют явный default PhysicsScene; S4 actor callers передают точный space.
        public S4ShelterQuery(IPrototypeWorldStreaming streaming,int layers,float roofMeters=32,float wallMeters=12)
            :this(streaming==null?throw new ArgumentNullException(nameof(streaming)):new Func<Vector3,float,bool>(streaming.IsCollisionReady),layers,roofMeters,wallMeters){}
        public S4ShelterQuery(Func<Vector3,float,bool> ready,int layers,float roofMeters=32,float wallMeters=12)
            :this((space,p,r)=>space==S4InterestIndex.Surface&&ready(p,r),space=>space==S4InterestIndex.Surface?Physics.defaultPhysicsScene:throw new InvalidOperationException("S4_SHELTER_SPACE_UNBOUND"),layers,roofMeters,wallMeters){}
        public S4ShelterQuery(Func<string,Vector3,float,bool> ready,Func<string,PhysicsScene> physics,int layers,float roofMeters=32,float wallMeters=12)
        {
            geometryReady=ready??throw new ArgumentNullException(nameof(ready));physicsScene=physics??throw new ArgumentNullException(nameof(physics));
            if(layers==0||!Finite(roofMeters)||roofMeters<=0||roofMeters>64||!Finite(wallMeters)||wallMeters<=0||wallMeters>32)throw new ArgumentException("S4_SHELTER_SETTINGS");
            layerMask=layers;this.roofMeters=roofMeters;this.wallMeters=wallMeters;
        }

'''+s[end:]
s=s.replace('public S4ShelterResult Sample(Vector3 authoritativeEye)\n        {','public S4ShelterResult Sample(Vector3 authoritativeEye)=>Sample(S4InterestIndex.Surface,authoritativeEye);\n        public S4ShelterResult Sample(string space,Vector3 authoritativeEye)\n        {')
s=s.replace('if (!geometryReady(authoritativeEye, Mathf.Max(roofMeters, wallMeters))) return Unknown();','float walls=space==S4InterestIndex.Surface?wallMeters:Mathf.Max(wallMeters,32);\n            if (!geometryReady(authoritativeEye, Mathf.Max(roofMeters, walls))) return Unknown();')
s=s.replace('Mathf.Cos(angle)), wallMeters, roof, false,','Mathf.Cos(angle)), walls, roof, false,')
s=s.replace('geometryReady(authoritativeEye,','geometryReady(space,authoritativeEye,')
s=s.replace('Ray(authoritativeEye,', 'Ray(space,authoritativeEye,')
s=s.replace('bool Ray(Vector3 origin,', 'bool Ray(string space,Vector3 origin,')
s=s.replace('Physics.RaycastNonAlloc(origin, direction, hits, distance, layerMask, QueryTriggerInteraction.Ignore)', 'physicsScene(space).Raycast(origin,direction,hits,distance,layerMask,QueryTriggerInteraction.Ignore)')
save(target,s)
# Surface anomaly/field data are never spatially overlaid onto a room actor.
def bridge(s):
    s=s.replace('public Guid ServerId,AdmissionId;\n        public bool CurrentAdmission', 'public Guid ServerId,AdmissionId;\n        public string Space;\n        public bool CurrentAdmission')
    s=s.replace('readonly Func<Vector3,float,bool> geometryReady;', 'readonly Func<string,Vector3,float,bool> geometryReady;\n        readonly Func<string,PhysicsScene> physicsScene;')
    s=s.replace('Func<Vector3,float,bool> geometryReady,int opaqueLayers)', 'Func<string,Vector3,float,bool> geometryReady,Func<string,PhysicsScene> physicsScene,int opaqueLayers)')
    s=s.replace('this.geometryReady=geometryReady??throw new ArgumentNullException(nameof(geometryReady));', 'this.geometryReady=geometryReady??throw new ArgumentNullException(nameof(geometryReady));this.physicsScene=physicsScene??throw new ArgumentNullException(nameof(physicsScene));')
    s=s.replace('!geometryReady(actor.Eye,1)||Physics.Linecast(actor.Eye,origin,opaqueLayers,QueryTriggerInteraction.Ignore)', '!geometryReady(actor.Space,actor.Eye,1)||S4PhysicsQuery.Linecast(physicsScene(actor.Space),actor.Eye,origin,out _,opaqueLayers)')
    s=s.replace('new S4ZoneBolt{OperationId=operation,', 'new S4ZoneBolt{Space=actor.Space,OperationId=operation,')
    s=s.replace('case S4ZoneIntentKind.PickupArtifact:\n', 'case S4ZoneIntentKind.PickupArtifact:\n                    if(actor.Space!=S4InterestIndex.Surface)throw new InvalidOperationException("S4_FIELD_NOT_IN_ACTOR_SPACE");\n')
    s=s.replace('Visible(actor.Eye,', 'Visible(actor.Space,actor.Eye,')
    s=s.replace('if(actor.Character.Vitals.Life==S2LifeState.Dead)continue;', 'if(actor.Space!=S4InterestIndex.Surface||actor.Character.Vitals.Life==S2LifeState.Dead)continue;')
    s=s.replace('z.RecentAnomalies.Where(w=>w.EndMilliseconds>bodyStart)', 'z.RecentAnomalies.Where(w=>actor.Space==S4InterestIndex.Surface&&w.EndMilliseconds>bodyStart)')
    s=s.replace('shelters.Sample(actor.Eye)', 'shelters.Sample(actor.Space,actor.Eye)')
    s=s.replace('WarningDistance=S4ZoneSimulation.WarningDistance(prepared.Zone,Point(actor.Position))', 'WarningDistance=actor.Space==S4InterestIndex.Surface?S4ZoneSimulation.WarningDistance(prepared.Zone,Point(actor.Position)):-1')
    s=s.replace('WarningDistance=S4ZoneSimulation.WarningDistance(current,Point(actor.Position))', 'WarningDistance=actor.Space==S4InterestIndex.Surface?S4ZoneSimulation.WarningDistance(current,Point(actor.Position)):-1')
    s=s.replace('foreach(var anomaly in current.Anomalies)if(', 'foreach(var anomaly in current.Anomalies)if(actor.Space==S4InterestIndex.Surface&&')
    s=s.replace('foreach(var field in current.Fields)foreach(var item in field.Items)', 'foreach(var field in current.Fields.Where(f=>actor.Space==S4InterestIndex.Surface))foreach(var item in field.Items)')
    s=s.replace('!geometryReady(from,Vector3.Distance(from,to)+.2f)', '!geometryReady(bolt.Space,from,Vector3.Distance(from,to)+.2f)')
    s=s.replace('Physics.Raycast(from,delta.normalized,out var hit,maximum,opaqueLayers,QueryTriggerInteraction.Ignore)', 'physicsScene(bolt.Space).Raycast(from,delta.normalized,out var hit,maximum,opaqueLayers,QueryTriggerInteraction.Ignore)')
    s=s.replace('foreach(var a in z.Anomalies){if(', 'foreach(var a in z.Anomalies){if(bolt.Space!=S4InterestIndex.Surface||')
    s=s.replace('bool Visible(Vector3 from,Vector3 to)\n        {if(!geometryReady(bolt.Space,from,Vector3.Distance(from,to)+.2f))', 'bool Visible(string space,Vector3 from,Vector3 to)\n        {if(!geometryReady(space,from,Vector3.Distance(from,to)+.2f))')
    s=s.replace('return !Physics.Linecast(from,to,opaqueLayers,QueryTriggerInteraction.Ignore);', 'return !S4PhysicsQuery.Linecast(physicsScene(space),from,to,out _,opaqueLayers);')
    s=s.replace('a.CharacterVersion<0||!Finite(a.Position)', 'a.CharacterVersion<0||(a.Space!=S4InterestIndex.Surface&&!S4WorldBootstrap.TryRoom(a.Space,out _))||!Finite(a.Position)')
    return s
edit('S4ZoneServerBridge',bridge,pack='WorldHost')
# A bolt keeps launch space across room exits/reconnect/restart; legacy unknown scope is not guessed by XYZ.
target=TARGET+'Runtime/S4ZoneState.cs';s=load(target,'work/s4-staged/composed/source-03/source-overlay/'+target,'S4_SOURCE_03')
s=s.replace('public Guid OperationId,BodyId;\n        public S4ZonePoint Position,Velocity;', 'public Guid OperationId,BodyId;\n        public string Space;\n        public S4ZonePoint Position,Velocity;')
s=s.replace('foreach(var bolt in Bolts){if(bolt==null||', 'foreach(var bolt in Bolts){if(bolt!=null&&string.IsNullOrWhiteSpace(bolt.Space))throw new InvalidDataException("S4_BOLT_SPACE_MIGRATION_REQUIRED");if(bolt==null||')
s=s.replace('if(bolt==null||bolt.OperationId==Guid.Empty', 'if(bolt==null||(bolt.Space!=S4InterestIndex.Surface&&!S4WorldBootstrap.TryRoom(bolt.Space,out _))||bolt.OperationId==Guid.Empty')
save(target,s)
# Population remains a surface population. Room bodies never enter target/observer/scene-body lists.
# These are frozen patches only; PopulationHost source files are untouched.
def population(s):
    s=s.replace('foreach(var session in sessions.Values.Where(S4SimulatedBody))', 'foreach(var session in sessions.Values.Where(s=>S4SimulatedBody(s)&&S4CharacterSpace(s.Character)==S4InterestIndex.Surface))')
    return s
edit('S4PopulationHostServer',population,pack='PopulationHost',branch='source')
def popcombat(s):
    s=s.replace('if(!S4WorldEnabled||s4Population==null||s4PopulationFailed||S4PopulationProtected(actor.Player.transform.position))', 'if(!S4WorldEnabled||S4CharacterSpace(actor.Character)!=S4InterestIndex.Surface||s4Population==null||s4PopulationFailed||S4PopulationProtected(actor.Player.transform.position))')
    s=s.replace('if(!S4WorldEnabled||hit.collider==null)return false;', 'if(!S4WorldEnabled||round.Space!=S4InterestIndex.Surface||hit.collider==null)return false;')
    return s
edit('S4PopulationCombatServer',popcombat,pack='PopulationHost',branch='source')
def popcommands(s):
    s=s.replace('if(s?.State==null||s.Player==null||', 'if(s?.State==null||s.Player==null||S4CharacterSpace(character)!=S4InterestIndex.Surface||')
    return s
edit('S4PopulationCommandsServer',popcommands,pack='PopulationHost',branch='source')

# Late source corrections are applied only inside this packet.
def amend(name,fn,part='Runtime'):
    target=TARGET+part+'/'+name+'.cs';save(target,fn((PK/'proposed'/target).read_text()))
# Client scenes must share the server geometry-generation identity instead of a client-generated random epoch.
p=PK/'source'/(TARGET+'Runtime/S4PhysicsSpaces.cs');s=p.read_text();s=s.replace('        public void OwnRoom(Guid roomId,', '''        public void BindRemoteGeneration(string value)
        {
            if(dedicated||!initialized||stopping||!Guid.TryParseExact(value,"N",out var parsed)||parsed==Guid.Empty||rooms.Count!=0&&generation!=value)
                throw new InvalidOperationException("S4_REMOTE_GEOMETRY_GENERATION_CHANGED");
            generation=value;
        }
        public void OwnRoom(Guid roomId,''')
s=s.replace('SceneManager.MoveGameObjectToScene(root,rooms[roomId].Scene);', 'SceneManager.MoveGameObjectToScene(root,rooms[roomId].Scene);\n            root.transform.SetParent(rooms[roomId].Geometry.transform,true);ApplyRoomVisibility(rooms[roomId]);')
p.write_text(s)
amend('S4WorldClientLifecycle',lambda s:s.replace('rooms.ConfigureS4RoomScope(content.WorldId, (string)value["geometryGeneration"]);','content.BindRemoteGeometryGeneration((string)value["geometryGeneration"]);\n                rooms.ConfigureS4RoomScope(content.WorldId, (string)value["geometryGeneration"]);'))
# Full patch outputs and exact per-target parents; no full proposed file may overwrite sibling deltas.
patch=[]
for target,entry in entries.items():
    after=(PK/'proposed'/target).read_text();before=originals[target]
    if before==after:raise RuntimeError('unchanged target '+target)
    patch.extend(difflib.unified_diff(before.splitlines(True),after.splitlines(True),fromfile='a/'+target,tofile='b/'+target))
(PK/'integration.patch').write_text(''.join(patch))
newfiles=[]
for p in sorted((PK/'source').rglob('*')):
    if p.is_file():newfiles.append({'source':str(p.relative_to(ROOT)),'target':str(p.relative_to(PK/'source')),'sha256':sha(p.read_bytes())})
manifest={'id':'S4_PHYSICS_SPACES_1','status':'SOURCE_ONLY_NOT_COMPILED_NOT_TESTED_NOT_IN_GAME','targets':list(entries.values()),'copy_mapping':newfiles,'patch':'work/s4-staged/PhysicsSpaces/integration.patch','constraints':['No active/apps/packages/scenes/CURRENT writes','No compiler/Unity/tests/services/DB/download/UI','No saved coordinate/UID/TTL rewrites','One room-local PhysicsScene per actual world/bunker/generation; surface default physics','Room geometry stays owned until shutdown; no live-room unload under retained bodies'],'requires':['WorldLifecycle frozen ce5ae8b7 source packet; explicit same-target hunk composition','WorldHost latest + ZoneClimateAdmin shared authority/host/state explicit merge','PopulationHost frozen40e32d6f same-target fence patches only','CorpseSpace owns corpse rawspace/payload/projectionloot; no storage migration here','Main final T3 rebase + coherent S4 identity/save/client/server/content validation + unified T4']}
manifest['parent_packets']=[{'path':f'work/s4-staged/{name}/MANIFEST.json','sha256':sha((ROOT/f'work/s4-staged/{name}/MANIFEST.json').read_bytes())} for name in ['WorldLifecycle','WorldHost','WorldStreaming','ZoneEvents','PopulationHost']]
(PK/'COMPOSE_BASELINES.json').write_text(json.dumps(manifest,indent=2,ensure_ascii=False)+'\n')
(PK/'MANIFEST.json').write_text(json.dumps({'id':manifest['id'],'status':manifest['status'],'compose_sha256':sha((PK/'COMPOSE_BASELINES.json').read_bytes()),'patch_sha256':sha((PK/'integration.patch').read_bytes()),'target_count':len(entries),'new_files':newfiles},indent=2,ensure_ascii=False)+'\n')
print(json.dumps({'targets':len(entries),'new_files':len(newfiles),'patch_sha256':sha((PK/'integration.patch').read_bytes())}))
