using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using DevGame.S1.Server;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DevGame.S1
{
    // Только собственная диагностическая сцена. Без BindServer, сети, мира и хранилищ.
    public sealed class S4VehicleMotorNativeProbe78 : MonoBehaviour
    {
        [Serializable] public sealed class Entry
        {
            public string Category, AssetPath, PrefabSha256;
            public GameObject Prefab;
            public int ExpectedHulls, ExpectedWheels, ExpectedSeats, ExpectedBuoyancy;
        }
        public Entry[] Entries;
        public string InputPinsSha256;
        readonly List<GameObject> owned = new List<GameObject>();
        readonly Stopwatch clock = new Stopwatch();
        JObject report; JArray vehicles; string output; bool finished;
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static T Field<T>(S4VehicleServerMotor motor, string name)
        {
            var f = typeof(S4VehicleServerMotor).GetField(name, Private);
            if (f == null) throw new InvalidOperationException("VEH78_REFLECTION_FIELD");
            return (T)f.GetValue(motor);
        }
        static Exception Actual(Exception e) => e is TargetInvocationException && e.InnerException != null ? e.InnerException : e;
        static string Error(Exception e)
        {
            e = Actual(e); string m = e.Message ?? "";
            // Не выводим произвольные сообщения/stack/path/argument. Product validation codes публичны.
            return e.GetType().Name + (m.StartsWith("S4_MOTOR_", StringComparison.Ordinal) || m.StartsWith("VEH78_", StringComparison.Ordinal) ? ":" + m.Split('\n')[0].Split('\r')[0].Substring(0, Math.Min(m.Split('\n')[0].Split('\r')[0].Length, 120)) : "");
        }
        static string Argument(string name)
        {
            var a = Environment.GetCommandLineArgs(); var at = Enumerable.Range(0, a.Length).Where(i => a[i] == name).ToArray();
            if (at.Length != 1 || at[0] + 1 >= a.Length) throw new InvalidOperationException("VEH78_PROOF_ARGUMENT");
            return Path.GetFullPath(a[at[0] + 1]);
        }
        static bool Finite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);
        static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);
        static JObject V(Vector3 v) => new JObject { { "x", v.x }, { "y", v.y }, { "z", v.z } };
        static JObject Ref(Object v) => new JObject { { "managedReferencePresent", !ReferenceEquals(v, null) }, { "unityObjectPresent", v != null }, { "type", v != null ? v.GetType().Name : null }, { "name", v != null ? v.name : null } };
        static JObject Call(S4VehicleServerMotor motor, string name)
        {
            var method = typeof(S4VehicleServerMotor).GetMethod(name, Private);
            if (method == null) throw new InvalidOperationException("VEH78_REFLECTION_METHOD");
            try { object value = method.Invoke(motor, null); return new JObject { { "invoked", true }, { "accepted", true }, { "returnValue", value == null ? JValue.CreateNull() : JToken.FromObject(value) } }; }
            catch (TargetInvocationException e) { return new JObject { { "invoked", true }, { "accepted", false }, { "error", Error(e) } }; }
        }
        static JObject Profile(S4VehicleMotorProfile p)
        {
            var r = new JObject { { "present", p != null } }; if (p == null) return r;
            r["actualFields"] = JObject.FromObject(p);
            try { p.Validate(); r["actualValidateAccepted"] = true; }
            catch (Exception e) { r["actualValidateAccepted"] = false; r["error"] = Error(e); }
            return r;
        }
        // Prefab asset: только refs/сериализованные параметры и pure profile.Validate.
        // Не вызываем на asset attachedRigidbody/bounds/Rigidbody.position/centerOfMass/ValidateEquipment.
        public static JObject AssetSnapshot(GameObject root)
        {
            var motor = root.GetComponent<S4VehicleServerMotor>();
            if (motor == null) throw new InvalidOperationException("VEH78_ASSET_MOTOR_MISSING");
            var hulls = Field<Collider[]>(motor, "hullColliders"); var wheels = Field<S4VehicleWheelRig[]>(motor, "wheels");
            var seats = Field<Transform[]>(motor, "seatAnchors"); var buoyancy = Field<S4VehicleBuoyancyRig[]>(motor, "buoyancy");
            return new JObject {
                { "assetOnlyNoPhysicsAPI", true }, { "actualEquipmentValidationInvoked", false }, { "activeSelf", root.activeSelf },
                { "body", Ref(Field<Rigidbody>(motor, "body")) }, { "profile", Profile(Field<S4VehicleMotorProfile>(motor, "profile")) },
                { "hulls", hulls == null ? null : new JArray(hulls.Select(c => Ref(c))) },
                { "wheels", wheels == null ? null : new JArray(wheels.Select(w => w == null ? JValue.CreateNull() : (JToken)new JObject { { "slot", w.SlotId }, { "collider", Ref(w.Collider) }, { "driven", w.Driven }, { "steering", w.Steering } })) },
                { "seats", seats == null ? null : new JArray(seats.Select(s => Ref(s))) },
                { "buoyancy", buoyancy == null ? null : new JArray(buoyancy.Select(b => b == null ? JValue.CreateNull() : (JToken)new JObject { { "point", Ref(b.Point) }, { "cubicMetres", b.CubicMetres }, { "fullSubmersionMetres", b.FullSubmersionMetres } })) },
                { "propeller", Ref(Field<Transform>(motor, "propeller")) }, { "rotorHub", Ref(Field<Transform>(motor, "rotorHub")) },
                { "componentTypes", new JArray(root.GetComponentsInChildren<Component>(true).GroupBy(c => c == null ? "MISSING" : c.GetType().FullName).OrderBy(g => g.Key).Select(g => new JObject { { "type", g.Key }, { "count", g.Count() } })) }
            };
        }
        JObject Sample(Entry entry, GameObject root, string stage)
        {
            var row = new JObject { { "stage", stage }, { "frame", Time.frameCount }, { "seconds", clock.Elapsed.TotalSeconds }, { "autoSyncTransforms", Physics.autoSyncTransforms } };
            var motor = root.GetComponent<S4VehicleServerMotor>(); if (motor == null) throw new InvalidOperationException("VEH78_INSTANCE_MOTOR_MISSING");
            var p = Field<S4VehicleMotorProfile>(motor, "profile"); var body = Field<Rigidbody>(motor, "body");
            var hulls = Field<Collider[]>(motor, "hullColliders"); var wheels = Field<S4VehicleWheelRig[]>(motor, "wheels");
            var seats = Field<Transform[]>(motor, "seatAnchors"); var buoyancy = Field<S4VehicleBuoyancyRig[]>(motor, "buoyancy");
            var propeller = Field<Transform>(motor, "propeller"); var rotor = Field<Transform>(motor, "rotorHub");
            row["rootActiveSelf"] = root.activeSelf; row["rootActiveHierarchy"] = root.activeInHierarchy; row["rootPosition"] = V(root.transform.position);
            row["profile"] = Profile(p); row["body"] = Ref(body); row["physicsGravity"] = V(Physics.gravity);
            var checks = new JObject {
                { "profilePresent", p != null }, { "bodyPresent", body != null }, { "bodyOnMotorTransform", body != null && body.transform == motor.transform },
                { "bodyActiveHierarchy", body != null && body.gameObject.activeInHierarchy }, { "hullsArrayPresentNonempty", hulls != null && hulls.Length > 0 },
                { "seatsArrayPresentNonempty", seats != null && seats.Length > 0 }, { "wheelsArrayPresent", wheels != null }, { "buoyancyArrayPresent", buoyancy != null },
                { "expectedHullCount", hulls != null && hulls.Length == entry.ExpectedHulls }, { "expectedWheelCount", wheels != null && wheels.Length == entry.ExpectedWheels },
                { "expectedSeatCount", seats != null && seats.Length == entry.ExpectedSeats }, { "expectedBuoyancyCount", buoyancy != null && buoyancy.Length == entry.ExpectedBuoyancy },
                { "gravityFinite", Finite(Physics.gravity) }, { "gravityXWithin001", Mathf.Abs(Physics.gravity.x) <= .001f }, { "gravityZWithin001", Mathf.Abs(Physics.gravity.z) <= .001f },
                { "gravityDownward", Physics.gravity.y < -.001f }, { "gravityMagnitudeWithin20", Physics.gravity.magnitude <= 20 }
            };
            checks["hullsIntact"] = hulls != null && hulls.All(c => c != null && c.enabled && !c.isTrigger && c.attachedRigidbody == body);
            checks["seatsIntact"] = seats != null && seats.All(t => t != null && t.IsChildOf(motor.transform) && Finite(t.position));
            // Объясняющая ветка нового predicate; actual private методы ниже — основной результат.
            checks["wheelHierarchyAndEnabledAttachmentIntactExplainer"] = wheels != null && wheels.All(w => w != null && w.Collider != null && w.Collider.gameObject.activeInHierarchy && w.Collider.GetComponentInParent<Rigidbody>() == body && (!w.Collider.enabled || w.Collider.attachedRigidbody == body));
            checks["boatForcePointsIntact"] = p != null && (p.Category != S4VehicleCategory.Boat || body != null && propeller != null && propeller.IsChildOf(motor.transform) && Finite(propeller.position) && Vector3.Distance(propeller.position, body.position) <= p.CollisionEnvelopeMetres && buoyancy != null && buoyancy.All(b => b != null && b.Point != null && b.Point.IsChildOf(motor.transform) && Finite(b.Point.position) && Vector3.Distance(b.Point.position, body.position) <= p.CollisionEnvelopeMetres && Finite(b.CubicMetres) && b.CubicMetres > 0 && Finite(b.FullSubmersionMetres) && b.FullSubmersionMetres > 0));
            checks["helicopterRotorIntact"] = p != null && (p.Category != S4VehicleCategory.Helicopter || body != null && rotor != null && rotor.IsChildOf(motor.transform) && Finite(rotor.position) && Vector3.Distance(rotor.position, body.position) <= p.CollisionEnvelopeMetres);
            row["firstGateAndEquipmentChecks"] = checks;
            if (body != null) {
                checks["massFinitePositive"] = Finite(body.mass) && body.mass > 0; checks["centerOfMassFinite"] = Finite(body.centerOfMass);
                row["bodyMass"] = body.mass; row["bodyCenterOfMass"] = V(body.centerOfMass); row["bodyPosition"] = V(body.position);
                row["bodyIsKinematic"] = body.isKinematic; row["bodyDetectCollisions"] = body.detectCollisions;
                row["bodyTransformPositionDistance"] = Vector3.Distance(body.position, body.transform.position);
            }
            row["hulls"] = hulls == null ? null : new JArray(hulls.Select(c => {
                var r = Ref(c); if (c == null) return r;
                r["enabled"] = c.enabled; r["activeHierarchy"] = c.gameObject.activeInHierarchy; r["isTrigger"] = c.isTrigger;
                r["attachedRigidbodyPresent"] = c.attachedRigidbody != null; r["attachedRigidbodyMatchesBody"] = c.attachedRigidbody == body; r["nearestRigidbodyMatchesBody"] = c.GetComponentInParent<Rigidbody>() == body; r["enabledAttachmentRequirementSatisfied"] = !c.enabled || c.attachedRigidbody == body;
                r["boundsCenter"] = V(c.bounds.center); r["boundsExtents"] = V(c.bounds.extents);
                r["dynamicTypeAllowed"] = !(c is WheelCollider) && (!(c is MeshCollider mesh) || mesh.convex) && (c is BoxCollider || c is SphereCollider || c is CapsuleCollider || c is MeshCollider);
                if (body != null && p != null) { float distance = Vector3.Distance(c.bounds.center, body.position) + c.bounds.extents.magnitude; r["envelopeDistance"] = distance; r["insideEnvelope"] = distance <= p.CollisionEnvelopeMetres; }
                return r;
            }));
            row["wheels"] = wheels == null ? null : new JArray(wheels.Select(w => {
                if (w == null) return new JObject { { "rigPresent", false } };
                var r = Ref(w.Collider); r["rigPresent"] = true; r["slot"] = w.SlotId; r["slotNonempty"] = !string.IsNullOrWhiteSpace(w.SlotId); r["driven"] = w.Driven; r["steering"] = w.Steering;
                var c = w.Collider; if (c == null) return r;
                r["enabledObservedNotEquipmentPredicate"] = c.enabled; r["activeHierarchy"] = c.gameObject.activeInHierarchy;
                r["attachedRigidbodyPresent"] = c.attachedRigidbody != null; r["attachedRigidbodyMatchesBody"] = c.attachedRigidbody == body; r["nearestRigidbodyMatchesBody"] = c.GetComponentInParent<Rigidbody>() == body; r["enabledAttachmentRequirementSatisfied"] = !c.enabled || c.attachedRigidbody == body;
                r["radius"] = c.radius; r["radiusFinitePositive"] = Finite(c.radius) && c.radius > 0;
                r["suspensionDistance"] = c.suspensionDistance; r["suspensionFiniteNonnegative"] = Finite(c.suspensionDistance) && c.suspensionDistance >= 0;
                r["worldCenter"] = V(c.transform.TransformPoint(c.center));
                if (body != null && p != null) { float distance = Vector3.Distance(c.transform.TransformPoint(c.center), body.position) + c.radius + c.suspensionDistance; r["envelopeDistance"] = distance; r["insideEnvelope"] = distance <= p.CollisionEnvelopeMetres; }
                return r;
            }));
            row["seats"] = seats == null ? null : new JArray(seats.Select(t => Anchor(t, motor.transform, body, p)));
            row["buoyancy"] = buoyancy == null ? null : new JArray(buoyancy.Select(b => {
                if (b == null) return new JObject { { "rigPresent", false } };
                var r = Anchor(b.Point, motor.transform, body, p); r["rigPresent"] = true; r["cubicMetres"] = b.CubicMetres; r["cubicMetresFinitePositive"] = Finite(b.CubicMetres) && b.CubicMetres > 0;
                r["fullSubmersionMetres"] = b.FullSubmersionMetres; r["fullSubmersionFinitePositive"] = Finite(b.FullSubmersionMetres) && b.FullSubmersionMetres > 0; return r;
            }));
            row["propeller"] = Anchor(propeller, motor.transform, body, p); row["rotor"] = Anchor(rotor, motor.transform, body, p);
            row["actualEquipmentIntact"] = Call(motor, "EquipmentIntact"); row["actualValidateEquipment"] = Call(motor, "ValidateEquipment");
            row["instanceComponentTypes"] = new JArray(root.GetComponentsInChildren<Component>(true).GroupBy(c => c == null ? "MISSING" : c.GetType().FullName).OrderBy(g => g.Key).Select(g => new JObject { { "type", g.Key }, { "count", g.Count() } }));
            row["observationComplete"] = true; return row;
        }
        static JObject Anchor(Transform t, Transform root, Rigidbody body, S4VehicleMotorProfile p)
        {
            var r = Ref(t); if (t == null) return r;
            r["childOfMotor"] = t.IsChildOf(root); r["position"] = V(t.position); r["positionFinite"] = Finite(t.position);
            if (body != null && p != null) { float distance = Vector3.Distance(t.position, body.position); r["distanceToBody"] = distance; r["insideEnvelope"] = distance <= p.CollisionEnvelopeMetres; }
            return r;
        }
        static bool ValidationAccepted(JToken sample) => (bool?)sample?["actualValidateEquipment"]?["accepted"] == true && (bool?)sample?["actualEquipmentIntact"]?["returnValue"] == true && (bool?)sample?["profile"]?["actualValidateAccepted"] == true;
        static bool EquipmentRejected(JToken sample) => (bool?)sample?["actualValidateEquipment"]?["accepted"] == false && (bool?)sample?["actualEquipmentIntact"]?["returnValue"] == false && (string)sample?["actualValidateEquipment"]?["error"] == "InvalidOperationException:S4_MOTOR_AUTHORED_EQUIPMENT";
        sealed class ColliderState
        {
            readonly Collider collider; readonly Transform parent; readonly Vector3 position, scale; readonly Quaternion rotation; readonly bool enabled, active;
            public ColliderState(Collider c) { collider = c; parent = c.transform.parent; position = c.transform.localPosition; rotation = c.transform.localRotation; scale = c.transform.localScale; enabled = c.enabled; active = c.gameObject.activeSelf; }
            public void Restore() { collider.transform.SetParent(parent, false); collider.transform.localPosition = position; collider.transform.localRotation = rotation; collider.transform.localScale = scale; collider.enabled = enabled; collider.gameObject.SetActive(active); }
            public bool Exact => collider.transform.parent == parent && collider.transform.localPosition.Equals(position) && collider.transform.localRotation.Equals(rotation) && collider.transform.localScale.Equals(scale) && collider.enabled == enabled && collider.gameObject.activeSelf == active;
        }
        JObject NegativeControl(Entry entry, GameObject instance, Collider collider, string name, Action mutation, Action cleanup = null)
        {
            var saved = new ColliderState(collider); var r = new JObject { { "control", name }, { "noFrameOrSimulation", true }, { "before", Sample(entry, instance, name + "-before") } };
            try { mutation(); r["mutated"] = Sample(entry, instance, name + "-mutated"); }
            finally { saved.Restore(); cleanup?.Invoke(); Physics.SyncTransforms(); r["restoredExact"] = saved.Exact; r["restored"] = Sample(entry, instance, name + "-restored"); }
            r["contractAccepted"] = ValidationAccepted(r["before"]) && EquipmentRejected(r["mutated"]) && (bool)r["restoredExact"] && ValidationAccepted(r["restored"]); return r;
        }
        JArray NegativeControls(Entry entry, GameObject instance)
        {
            var motor = instance.GetComponent<S4VehicleServerMotor>(); var rigs = Field<S4VehicleWheelRig[]>(motor, "wheels"); var hulls = Field<Collider[]>(motor, "hullColliders"); var result = new JArray();
            if (rigs.Length > 0) {
                var wheel = rigs[0].Collider; GameObject foreign = null;
                result.Add(NegativeControl(entry, instance, wheel, "disabled-wheel-foreign-nearest-body", () => {
                    foreign = new GameObject("Vehicle78R3-owned-foreign-body-control"); foreign.transform.SetParent(instance.transform, false);
                    var foreignBody = foreign.AddComponent<Rigidbody>(); foreignBody.isKinematic = true; foreignBody.useGravity = false; foreignBody.detectCollisions = false;
                    wheel.enabled = false; wheel.transform.SetParent(foreign.transform, true);
                }, () => { if (foreign != null) Destroy(foreign); }));
                result.Add(NegativeControl(entry, instance, wheel, "inactive-wheel-object", () => wheel.gameObject.SetActive(false)));
            }
            result.Add(NegativeControl(entry, instance, hulls[0], "disabled-hull", () => hulls[0].enabled = false));
            return result;
        }
        void Capture(Entry e, GameObject instance, JArray samples, string stage)
        { try { samples.Add(Sample(e, instance, stage)); } catch (Exception ex) { samples.Add(new JObject { { "stage", stage }, { "observationComplete", false }, { "error", Error(ex) } }); } }
        IEnumerator Start()
        {
            clock.Start(); vehicles = new JArray();
#if UNITY_SERVER
            bool server = true;
#else
            bool server = false;
#endif
            report = new JObject { { "schema", "devgame-vehicle-motor78-native-observation-v1" }, { "unityVersion", Application.unityVersion }, { "platform", Application.platform.ToString() }, { "unityServer", server }, { "inputPinsSha256", InputPinsSha256 }, { "vehicles", vehicles }, { "gamePass", false }, { "networkStarted", false }, { "worldOrDBOpened", false }, { "productValidationBypassed", false } };
            try {
                output = Argument("--vehicle78-proof");
                if (!Path.IsPathRooted(output) || !Directory.Exists(Path.GetDirectoryName(output)) || File.Exists(output)) throw new InvalidOperationException("VEH78_PROOF_CREATE_ONLY");
                if (!server || Application.platform != RuntimePlatform.LinuxServer || Entries == null || Entries.Length != 9 || Entries.Select(e => e.Category).Distinct().Count() != 9 || Entries.Any(e => e.Prefab == null)) throw new InvalidOperationException("VEH78_LINUX_SERVER_NINE_REQUIRED");
            } catch (Exception e) { report["fatal"] = Error(e); Finish(false); }
            if (finished) yield break;
            for (int n = 0; n < Entries.Length; n++) {
                var e = Entries[n]; var r = new JObject { { "category", e.Category }, { "prefab", e.AssetPath }, { "prefabSha256", e.PrefabSha256 } }; vehicles.Add(r);
                try { r["prefabAsset"] = AssetSnapshot(e.Prefab); } catch (Exception ex) { r["assetError"] = Error(ex); }
                // Нормальный путь продукта: активный prefab, мировая поза перед Awake.
                Vector3 position = new Vector3(201 + n * 37, 53 + n * 2, 411 + n * 29); Quaternion rotation = Quaternion.Euler(0, 31 + n * 7, 0);
                var normal = new JArray(); r["normalInstantiate"] = normal; GameObject instance = null;
                try { instance = Instantiate(e.Prefab, position, rotation); owned.Add(instance); Capture(e, instance, normal, "normal-immediate-after-Awake-before-BindServer"); }
                catch (Exception ex) { r["normalInstantiateError"] = Error(ex); }
                if (instance != null) {
                    yield return null; if (finished) yield break; Capture(e, instance, normal, "normal-after-one-frame");
                    Physics.SyncTransforms(); Capture(e, instance, normal, "normal-after-Physics.SyncTransforms");
                    var toggle = new JArray(); r["wheelEnabledControl"] = toggle;
                    var rigs = Field<S4VehicleWheelRig[]>(instance.GetComponent<S4VehicleServerMotor>(), "wheels");
                    var colliders = (rigs ?? Array.Empty<S4VehicleWheelRig>()).Where(w => w?.Collider != null).Select(w => w.Collider).ToArray();
                    var enabledBefore = colliders.Select(c => c.enabled).ToArray(); r["wheelEnabledFlagsBeforeControl"] = new JArray(enabledBefore);
                    try {
                        foreach (var c in colliders) c.enabled = true;
                        Capture(e, instance, toggle, "same-instance-wheels-enabled-no-frame");
                        Physics.SyncTransforms(); Capture(e, instance, toggle, "same-instance-wheels-enabled-after-SyncTransforms");
                    } finally {
                        for (int i = 0; i < colliders.Length; i++) colliders[i].enabled = enabledBefore[i];
                        Physics.SyncTransforms();
                        r["wheelEnabledFlagsRestoredExact"] = colliders.Select(c => c.enabled).SequenceEqual(enabledBefore);
                    }
                    Capture(e, instance, toggle, "same-instance-wheels-original-enabled-flags-restored");
                    try { r["negativeControls"] = NegativeControls(e, instance); } catch (Exception ex) { r["negativeControlError"] = Error(ex); }
                    Destroy(instance); owned.Remove(instance); yield return null;
                }
                // Отдельный lifecycle control: inactive parent задерживает Awake. Никакой fleet/UID/BindServer.
                var controlled = new JArray(); r["inactiveParentLifecycleControl"] = controlled; GameObject parent = null; instance = null;
                try {
                    parent = new GameObject("Vehicle78-owned-inactive-parent"); parent.SetActive(false); owned.Add(parent);
                    instance = Instantiate(e.Prefab, position, rotation, parent.transform); owned.Add(instance);
                    Capture(e, instance, controlled, "inactive-parent-before-activation-Awake-deferred");
                    parent.SetActive(true); Capture(e, instance, controlled, "inactive-parent-immediate-after-activation-Awake");
                } catch (Exception ex) { r["controlledInstantiateError"] = Error(ex); }
                if (instance != null) {
                    yield return null; if (finished) yield break; Capture(e, instance, controlled, "inactive-parent-after-one-frame");
                    Physics.SyncTransforms(); Capture(e, instance, controlled, "inactive-parent-after-Physics.SyncTransforms");
                    Destroy(instance); owned.Remove(instance);
                }
                if (parent != null) { Destroy(parent); owned.Remove(parent); } yield return null;
            }
            bool complete = vehicles.Count == 9 && vehicles.Cast<JObject>().All(r => r["prefabAsset"] != null && r["normalInstantiate"] is JArray a && a.Count == 3 && a.All(v => (bool?)v["observationComplete"] == true) && r["inactiveParentLifecycleControl"] is JArray b && b.Count == 4 && b.All(v => (bool?)v["observationComplete"] == true) && r["wheelEnabledControl"] is JArray c && c.Count == 3 && c.All(v => (bool?)v["observationComplete"] == true) && (bool?)r["wheelEnabledFlagsRestoredExact"] == true);
            bool regressionAccepted = vehicles.Count == 9 && vehicles.Cast<JObject>().All(r =>
                r["normalInstantiate"] is JArray a && a.Count == 3 && a.All(ValidationAccepted) &&
                r["wheelEnabledControl"] is JArray b && b.Count == 3 && b.All(ValidationAccepted) &&
                r["inactiveParentLifecycleControl"] is JArray c && c.Count == 4 && EquipmentRejected(c[0]) && c.Skip(1).All(ValidationAccepted) &&
                r["negativeControls"] is JArray n && n.Count == ((string)r["category"] == "Boat" || (string)r["category"] == "Helicopter" ? 1 : 3) && n.All(v => (bool?)v["contractAccepted"] == true));
            report["regressionAccepted"] = regressionAccepted;
            report["ownedInstancesDestroyed"] = owned.Count == 0 && Object.FindObjectsByType<S4VehicleServerMotor>(FindObjectsSortMode.None).Length == 0;
            Finish(complete && regressionAccepted && (bool)report["ownedInstancesDestroyed"]);
        }
        void Update() { if (!finished && clock.IsRunning && clock.Elapsed.TotalSeconds > 20) { report["fatal"] = "VEH78_INTERNAL_DEADLINE"; Finish(false); } }
        void Finish(bool valid)
        {
            if (finished) return; finished = true;
            foreach (var obj in owned) if (obj != null) Destroy(obj); owned.Clear();
            report["diagnosticValid"] = valid; report["elapsedSeconds"] = clock.Elapsed.TotalSeconds; report["exitCode"] = valid ? 0 : 1;
            try { using var f = new FileStream(output, FileMode.CreateNew, FileAccess.Write); using var w = new StreamWriter(f, new UTF8Encoding(false)); w.Write(report.ToString(Newtonsoft.Json.Formatting.Indented)); }
            catch { valid = false; }
            UnityEngine.Debug.Log("VEH78_DIAGNOSTIC_VALID=" + valid + ";GAME_PASS=false"); Application.Quit(valid ? 0 : 1);
        }
    }
}
