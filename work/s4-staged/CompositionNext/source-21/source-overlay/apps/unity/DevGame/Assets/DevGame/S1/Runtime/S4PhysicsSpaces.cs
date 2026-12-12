using System;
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
        bool dedicated,initialized,stopping,captureHeld;
        SimulationMode capturePreviousMode;
        static S4PhysicsSpaces captureOwner;
        public static bool ServerCaptureSuspended=>captureOwner!=null&&captureOwner.captureHeld;
        public void BeginServerCapture()
        {
            if(!initialized||!dedicated||stopping||captureHeld||captureOwner!=null||Physics.simulationMode!=SimulationMode.FixedUpdate)
                throw new InvalidOperationException("S4_PHYSICS_CAPTURE_OWNER_CONFLICT");
            capturePreviousMode=Physics.simulationMode;captureOwner=this;captureHeld=true;
            // Единственный physics owner не шагает default Scene вручную. Rigidbody state/contact cache остаются.
            Physics.simulationMode=SimulationMode.Script;Physics.SyncTransforms();
        }
        public void EndServerCapture()
        {
            if(!captureHeld)return;
            if(captureOwner!=this||Physics.simulationMode!=SimulationMode.Script)throw new InvalidOperationException("S4_PHYSICS_CAPTURE_OWNER_CHANGED");
            Physics.simulationMode=capturePreviousMode;captureHeld=false;captureOwner=null;
        }
        public bool IsShutdownComplete=>stopping&&rooms.Count==0;
        public void Initialize(Guid worldId,string geometryGeneration,Scene surface,bool isDedicated)
        {
            if(initialized||worldId==Guid.Empty||!Guid.TryParseExact(geometryGeneration,"N",out var epoch)||epoch==Guid.Empty||
                !surface.IsValid()||!surface.isLoaded||surface.GetPhysicsScene()!=Physics.defaultPhysicsScene)
                throw new InvalidOperationException("S4_PHYSICS_SPACE_INITIALIZATION");
            world=worldId;generation=geometryGeneration;surfaceScene=surface;dedicated=isDedicated;initialized=true;
        }
        public void BindRemoteGeneration(string value)
        {
            if(dedicated||!initialized||stopping||!Guid.TryParseExact(value,"N",out var parsed)||parsed==Guid.Empty||rooms.Count!=0&&generation!=value)
                throw new InvalidOperationException("S4_REMOTE_GEOMETRY_GENERATION_CHANGED");
            generation=value;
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
            root.transform.SetParent(rooms[roomId].Geometry.transform,true);ApplyRoomVisibility(rooms[roomId]);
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
            if(!initialized||stopping||captureHeld)return;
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
        {
            if(captureOwner==this&&captureHeld&&Physics.simulationMode==SimulationMode.Script)
            {Physics.simulationMode=capturePreviousMode;captureHeld=false;captureOwner=null;}
            if(initialized&&!IsShutdownComplete)Debug.LogError("S4_PHYSICS_OWNER_DESTROYED_BEFORE_UNLOAD_COMPLETE");
        }
    }
}
