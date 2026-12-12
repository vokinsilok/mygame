using System;
using System.Collections.Generic;
using System.IO;
using DevGame.Prototype.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.Integration.EditorTools
{
    public static class PrototypeRestorePhysicsProbe
    {
        public static readonly Vector3 SavedCreasePose = new Vector3(728.3927612304688f, 17.819854736328125f, -648.3610229492188f);
        [Serializable] public sealed class Cycle
        {
            public int cycle;
            public Vector3 snapshot, preMove, firstMove, settled;
            public bool grounded;
            public int flags;
            public float verticalSpeed;
        }
        [Serializable] public sealed class Result
        {
            public string mode;
            public Vector3 initial;
            public float cumulativeXZ;
            public List<Cycle> cycles = new List<Cycle>();
        }

        public static void Save(string file, object result)
        {
            string root = Path.GetFullPath("../../../work/prototype-fix1");
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, file), JsonUtility.ToJson(result, true));
        }

        public sealed class Fixture : IDisposable
        {
            private readonly Scene previous, scene;
            private readonly SimulationMode previousMode;
            private readonly List<GameObject> objects = new List<GameObject>();
            public CharacterController Controller { get; }
            public PhysicsScene PhysicsWorld => scene.GetPhysicsScene();

            public Fixture(bool flat = false)
            {
                foreach (Collider other in UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsSortMode.None))
                    if (other.gameObject.scene.isLoaded) throw new InvalidOperationException("PROTO_FIX_FOREIGN_COLLIDER");
                previous = SceneManager.GetActiveScene();
                previousMode = Physics.simulationMode;
                // TestRunner предоставляет пустую unsaved сцену; не создаём additive сцену поверх неё.
                scene = previous;
                if (!string.IsNullOrEmpty(scene.path)) throw new InvalidOperationException("PROTO_FIX_REQUIRES_TEST_SCENE");
                Physics.simulationMode = SimulationMode.Script;
                try
                {
                    if (flat) AddBox("Контрольная плоскость", new Vector3(0, -.5f, 0), new Vector3(40, 1, 40));
                    else
                    {
                        Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Extensions/Zone/Blockout/Generated/Meshes/Terrain_x27_z3.asset");
                        if (mesh == null) throw new InvalidOperationException("PROTO_FIX_MESH_MISSING");
                        var floor = AddObject("Копия готового collider");
                        floor.transform.position = new Vector3(500, 0, -1000);
                        floor.AddComponent<MeshCollider>().sharedMesh = mesh;
                    }
                    var player = AddObject("Диагностическая капсула");
                    Controller = player.AddComponent<CharacterController>();
                    Controller.height = 1.8f; Controller.radius = .35f; Controller.center = Vector3.up * .9f;
                    Controller.skinWidth = .03f; Controller.stepOffset = .35f; Controller.slopeLimit = 45; Controller.minMoveDistance = .001f;
                    Controller.enabled = false;
                }
                catch { Dispose(); throw; }
            }

            private GameObject AddObject(string name)
            {
                var obj = new GameObject(name);
                SceneManager.MoveGameObjectToScene(obj, scene);
                objects.Add(obj);
                return obj;
            }

            public void AddBox(string name, Vector3 center, Vector3 size)
            {
                var box = AddObject(name);
                box.transform.position = center;
                box.AddComponent<BoxCollider>().size = size;
            }

            public bool Enable(Vector3 pose, out CapsuleRestoreSupport support)
            {
                Controller.enabled = false;
                Controller.transform.position = pose;
                return CapsulePoseRestore.TryEnable(Controller, out support);
            }

            public Vector3 Settle(Vector3 pose)
            {
                if (!Enable(pose, out CapsuleRestoreSupport support)) throw new InvalidOperationException(support.Failure);
                Step(150, out _, out _, out _);
                return Controller.transform.position;
            }

            public Result Run(Vector3 initial, bool legacy = false)
            {
                Vector3 snapshot = initial;
                var result = new Result { mode = legacy ? "legacy-center-ray" : "production-capsule-restore", initial = initial };
                for (int cycle = 0; cycle < 10; cycle++)
                {
                    Controller.enabled = false;
                    Controller.transform.position = snapshot;
                    Physics.SyncTransforms();
                    if (legacy)
                    {
                        // Зафиксированный ошибочный алгоритм v1: baseline для проверки чувствительности fixture.
                        if (!PhysicsWorld.Raycast(snapshot + Vector3.up * 1000, Vector3.down, out RaycastHit hit,
                            2000, ~0, QueryTriggerInteraction.Ignore)) throw new InvalidOperationException("PROTO_FIX_NO_GROUND");
                        Controller.transform.position = new Vector3(snapshot.x, hit.point.y + .05f, snapshot.z);
                        Controller.enabled = true;
                    }
                    else if (!CapsulePoseRestore.TryEnable(Controller, out CapsuleRestoreSupport support))
                        throw new InvalidOperationException(support.Failure);
                    Physics.SyncTransforms();
                    var record = new Cycle { cycle = cycle, snapshot = snapshot, preMove = Controller.transform.position };
                    Step(150, out record.firstMove, out CollisionFlags flags, out float speed);
                    record.settled = Controller.transform.position;
                    record.grounded = Controller.isGrounded; record.flags = (int)flags; record.verticalSpeed = speed;
                    result.cycles.Add(record);
                    snapshot = record.settled;
                }
                result.cumulativeXZ = Vector2.Distance(new Vector2(initial.x, initial.z), new Vector2(snapshot.x, snapshot.z));
                return result;
            }

            private void Step(int count, out Vector3 first, out CollisionFlags flags, out float speed)
            {
                first = default; flags = CollisionFlags.None; speed = 0;
                for (int step = 0; step < count; step++)
                {
                    if (Controller.isGrounded && speed < 0) speed = -2;
                    speed = Mathf.Max(speed + Physics.gravity.y / 30, -30);
                    flags = Controller.Move(Vector3.up * speed / 30);
                    PhysicsWorld.Simulate(1f / 30);
                    if (step == 0) first = Controller.transform.position;
                }
            }

            public void Dispose()
            {
                for (int i = objects.Count - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(objects[i]);
                objects.Clear();
                
                if (previous.IsValid()) SceneManager.SetActiveScene(previous);
                Physics.simulationMode = previousMode;
            }
        }
    }
}
