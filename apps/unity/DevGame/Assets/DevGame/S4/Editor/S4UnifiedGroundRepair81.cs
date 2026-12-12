using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Reflection;
using System.Collections.Generic;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace DevGame.S4.Editor
{
    // Explicit, create-only visual repair. No gameplay, DB, collision, Nav or author-scene writes.
    public static class S4UnifiedGroundRepair81
    {
        public const string Repair = "Assets/DevGame/S4/OriginalWorld/original-002/Repairs/unified-ground-081";
        public const string Runtime = Repair + "/manifest-runtime.json", Full = Repair + "/manifest-navigable.json";
        public const string Receipt = Repair + "/RECEIPT.json";
        const string Work = "work/s4-integration/ground-surface81";
        const string Bindings = Work + "/BINDINGS-r2.json";
        const string BindingsSha = "12748a0e8a2bd588bafe41d353c3c4c4e4d025d9a5d206927e4fedc45d0e3813";
        const string Execution = Work + "/editor-execution-r6";
        const string Census = Execution + "/PREFLIGHT.json", Preimage = Execution + "/ZoneWorld_S4.before.txt";
        const string Helper = "Assets/DevGame/S4/Editor/S4UnifiedGroundRepair81.cs";
        const string Scratch = S4WorldPolishRepair77.Repair + "/MeasurementScratch.unity";
        const string MaterialPath = Repair + "/Materials/unified-ground.mat";
        static string Repo => Path.GetFullPath(Path.Combine(Application.dataPath, "../../../.."));
        static string Disk(string p) => p.StartsWith("repo:", StringComparison.Ordinal) ? Path.Combine(Repo, p.Substring(5)) : p.StartsWith("Assets/", StringComparison.Ordinal) ? Path.Combine(Application.dataPath, p.Substring(7)) : Path.Combine(Repo, p);
        static string Read(string p) => File.ReadAllText(Disk(p), Encoding.UTF8);
        static string Hash(string p) { using var h = SHA256.Create(); return string.Concat(h.ComputeHash(File.ReadAllBytes(Disk(p))).Select(b => b.ToString("x2"))); }
        static void Need(bool b, string code) { if (!b) throw new InvalidDataException("S5_GROUND81_" + code); }
        static void Create(string p, string s) { Directory.CreateDirectory(Path.GetDirectoryName(Disk(p))); using var f = new FileStream(Disk(p), FileMode.CreateNew, FileAccess.Write); var bytes = new UTF8Encoding(false).GetBytes(s); f.Write(bytes, 0, bytes.Length); }
        static void Json(string p, JObject o) => Create(p, o.ToString() + "\n");
        static string MeshPath(JToken t) => Repair + "/Meshes/" + (string)t["id"] + ".asset";
        static string VisualPath(JToken t) => Repair + "/Visual/" + (string)t["id"] + "-visual.unity";
        static JObject Pin(string p) => new JObject { ["path"] = p, ["sha256"] = Hash(p), ["guid"] = p.StartsWith("Assets/", StringComparison.Ordinal) && !p.EndsWith(".meta", StringComparison.Ordinal) ? AssetDatabase.AssetPathToGUID(p) : "" };
        static void CheckPin(JToken p) { var s = (string)p["path"]; Need(Hash(s) == (string)p["sha256"], "PIN_SHA"); var g = (string)p["guid"]; Need(string.IsNullOrEmpty(g) || AssetDatabase.AssetPathToGUID(s) == g, "PIN_GUID"); }
        static void EditorGuard()
        {
            Need(Application.unityVersion == "6000.3.27f1" && !EditorApplication.isPlayingOrWillChangePlaymode, "EDITOR_VERSION_OR_PLAY");
            Need(!Environment.GetCommandLineArgs().Any(a => a == "--s1-server" || a == "--s1-client" || a == "--s3-synthetic-driver"), "NO_GAMEPLAY_ENTRY");
            for (int i = 0; i < SceneManager.sceneCount; i++) { var s = SceneManager.GetSceneAt(i); Need(!s.isDirty && (s.path == "Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity" || s.path == Scratch || s.rootCount == 0 && string.IsNullOrEmpty(s.path)), "FOREIGN_OR_DIRTY_SCENE"); }
        }
        static JObject Load(bool before)
        {
            Need(Hash(Bindings) == BindingsSha, "BINDINGS_SHA"); var b = JObject.Parse(Read(Bindings));
            Need((string)b["schema"] == "devgame-unified-ground81-bindings-v1", "BINDINGS_SCHEMA");
            foreach (var p in ((JObject)b["sourcePins"]).Properties()) Need(Hash(p.Name) == (string)p.Value, "SOURCE_PIN");
            foreach (string k in new[] { "baseRuntime", "baseFull", "baseMaterial", "roadMaterial", "shader" }) CheckPin(b[k]);
            foreach (string k in new[] { "binary", "sourceMap", "meshPlanProof" }) Need(Hash((string)b[k + "Path"]) == (string)b[k + "Sha256"], "PLAN_PIN");
            Need(Hash((string)b["authorPath"]) == (string)b["authorSha256"], "AUTHOR_UNCHANGED");
            if (before) Need(Hash((string)b["mainPath"]) == (string)b["mainBeforeSha256"], "MAIN_BEFORE");
            Need(Hash("Assets/DevGame/S4/Editor/S4GarageGroundClipRepair78.cs") == (string)b["templateSource80HelperSha256"], "PARENT_HELPER");
            Need(((JArray)b["targets"]).Select(t => (string)t["id"]).SequenceEqual(new[] { "surface-15-15", "surface-16-15", "surface-15-16", "surface-16-16" }), "FOUR_TARGETS");
            var proof = JObject.Parse(Read((string)b["meshPlanProofPath"])); Need((bool)proof["allReadSourcesUnchanged"] && (double)proof["maximumPhysicalTopCentroidErrorMetres"] < .000001 && (double)proof["maximumParentProjectedDistanceMetres"] < .000004, "PLAN_PROOF");
            return b;
        }
        sealed class Plan : IDisposable
        {
            public readonly Mesh[] Meshes = new Mesh[4];
            public readonly int[][] Parents = new int[4][];
            public void Dispose() { foreach (var m in Meshes) if (m != null && !AssetDatabase.Contains(m)) UnityEngine.Object.DestroyImmediate(m); }
        }
        static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        static Plan ReadPlan(JObject b)
        {
            var plan = new Plan();
            try
            {
                using var f = new BinaryReader(File.OpenRead(Disk((string)b["binaryPath"])), Encoding.UTF8);
                Need(Encoding.ASCII.GetString(f.ReadBytes(8)) == "DG81MESH" && f.ReadUInt32() == 1 && f.ReadUInt32() == 4, "BINARY_HEADER");
                var targets = (JArray)b["targets"];
                for (int t = 0; t < 4; t++)
                {
                    int len = checked((int)f.ReadUInt32()); Need(len > 0 && len < 128, "BINARY_NAME_LENGTH");
                    Need(Encoding.UTF8.GetString(f.ReadBytes(len)) == (string)targets[t]["id"], "BINARY_TARGET"); int n = checked((int)f.ReadUInt32()); Need(n > 0 && n < 300000, "TRIANGLE_BUDGET");
                    var v = new Vector3[n * 3]; var normal = new Vector3[v.Length]; var uv = new Vector2[v.Length]; var color = new Color[v.Length];
                    for (int i = 0; i < v.Length; i++)
                    {
                        var a = new float[12]; for (int j = 0; j < 12; j++) { a[j] = f.ReadSingle(); Need(Finite(a[j]), "FINITE_ATTRIBUTE"); }
                        v[i] = new Vector3(a[0], a[1], a[2]); normal[i] = new Vector3(a[3], a[4], a[5]); uv[i] = new Vector2(a[6], a[7]); color[i] = new Color(a[8], a[9], a[10], a[11]);
                        Need(normal[i].sqrMagnitude > .99f && normal[i].sqrMagnitude < 1.01f && a.Skip(8).All(x => x >= 0 && x <= 1), "NORMAL_OR_MASK");
                    }
                    for (int i = 0; i < v.Length; i += 3) Need(Vector3.Cross(v[i + 1] - v[i], v[i + 2] - v[i]).y > 0, "UPWARD_NONDEGENERATE");
                    var parents = new int[n]; for (int i = 0; i < n; i++) parents[i] = f.ReadInt32(); plan.Parents[t] = parents;
                    var mesh = new Mesh { name = "Unified measured legacy ground " + (string)targets[t]["id"], indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.DontUnloadUnusedAsset };
                    plan.Meshes[t] = mesh; mesh.vertices = v; mesh.normals = normal; mesh.uv = uv; mesh.colors = color; mesh.triangles = Enumerable.Range(0, v.Length).ToArray(); mesh.RecalculateBounds(); mesh.RecalculateTangents();
                    Need(mesh.tangents.All(x => Finite(x.x) && Finite(x.y) && Finite(x.z) && Finite(x.w)), "FINITE_TANGENTS");
                }
                Need(f.BaseStream.Position == f.BaseStream.Length, "BINARY_EXACT_EOF"); return plan;
            }
            catch { plan.Dispose(); throw; }
        }
        static double Cross(double ax, double az, double bx, double bz) => ax * bz - az * bx;
        static double SegmentDistance(Vector3 p, Vector3 a, Vector3 c)
        {
            double x = c.x - (double)a.x, z = c.z - (double)a.z, dx = p.x - (double)a.x, dz = p.z - (double)a.z;
            double q = x * x + z * z, u = q == 0 ? 0 : Math.Max(0, Math.Min(1, (dx * x + dz * z) / q)); return Math.Sqrt(Math.Pow(dx - u * x, 2) + Math.Pow(dz - u * z, 2));
        }
        static JObject ValidateParents(JObject b, Plan plan)
        {
            var refs = (JArray)JArray.Parse(Read((string)b["sourceMapPath"]));
            var cache = new Dictionary<string, (Vector3[] V, int[] T)>(); double maxY = 0, maxOutside = 0; int checkedVertices = 0;
            for (int t = 0; t < 4; t++)
            {
                var verts = plan.Meshes[t].vertices;
                for (int i = 0; i < plan.Parents[t].Length; i++)
                {
                    int p = plan.Parents[t][i]; Need(p >= 0 && p < refs.Count, "PARENT_INDEX"); var row = refs[p]; string path = (string)row["mesh"];
                    if (!cache.TryGetValue(path, out var src)) { var m = AssetDatabase.LoadAssetAtPath<Mesh>(path); Need(m != null, "SOURCE_MESH"); src = (m.vertices, m.triangles); cache.Add(path, src); }
                    int index = (int)row["triangle"] * 3; Need(index >= 0 && index + 2 < src.T.Length, "SOURCE_TRIANGLE");
                    Vector3 a = src.V[src.T[index]], c = src.V[src.T[index + 1]], d = src.V[src.T[index + 2]];
                    double cx = c.x - (double)a.x, cz = c.z - (double)a.z, dx = d.x - (double)a.x, dz = d.z - (double)a.z, det = Cross(cx, cz, dx, dz); Need(det != 0, "SOURCE_PROJECTED_AREA");
                    for (int j = 0; j < 3; j++)
                    {
                        Vector3 v = verts[i * 3 + j]; double vx = v.x - (double)a.x, vz = v.z - (double)a.z;
                        double u = Cross(vx, vz, dx, dz) / det, w = Cross(cx, cz, vx, vz) / det;
                        double y = a.y + u * (c.y - (double)a.y) + w * (d.y - (double)a.y);
                        double outside = u >= 0 && w >= 0 && u + w <= 1 ? 0 : Math.Min(SegmentDistance(v, a, c), Math.Min(SegmentDistance(v, c, d), SegmentDistance(v, d, a)));
                        maxY = Math.Max(maxY, Math.Abs(v.y - y)); maxOutside = Math.Max(maxOutside, outside); checkedVertices++;
                        Need(Math.Abs(v.y - y) < .000001 && outside < .000004, "SOURCE_PLANE_OR_FOOTPRINT");
                    }
                }
            }
            return new JObject { ["verticesChecked"] = checkedVertices, ["sourceMeshes"] = cache.Count, ["maximumYErrorMetres"] = maxY, ["maximumProjectedDistanceMetres"] = maxOutside };
        }
        static float? GroundHit(PhysicsScene physics, Vector2 p, HashSet<Mesh> ground)
        {
            var hits = new RaycastHit[256]; int count = physics.Raycast(new Vector3(p.x, 100, p.y), Vector3.down, hits, 200, ~0, QueryTriggerInteraction.Ignore); Need(count < hits.Length, "RAY_CAPACITY"); float? y = null;
            for (int i = 0; i < count; i++) if (hits[i].collider is MeshCollider m && (ground == null || ground.Contains(m.sharedMesh)) && hits[i].normal.y > 0 && (!y.HasValue || hits[i].point.y > y.Value)) y = hits[i].point.y;
            return y;
        }
        static JArray DescribeHits(PhysicsScene physics, Vector2 p)
        {
            var hits = new RaycastHit[256]; int count = physics.Raycast(new Vector3(p.x,100,p.y), Vector3.down, hits, 200, ~0, QueryTriggerInteraction.Ignore); var result = new JArray();
            for(int i=0;i<count;i++) result.Add(new JObject { ["type"] = hits[i].collider?.GetType().Name, ["name"] = hits[i].collider?.name, ["mesh"] = hits[i].collider is MeshCollider m ? AssetDatabase.GetAssetPath(m.sharedMesh) : "", ["y"] = hits[i].point.y, ["normalY"] = hits[i].normal.y });
            return result;
        }
        public static void DiagnosePreview()
        {
            EditorGuard(); var b = Load(true); using var plan = ReadPlan(b); EditorSceneManager.OpenScene(Scratch, OpenSceneMode.Single); var scene = EditorSceneManager.NewPreviewScene(); var report = new JObject();
            try {
                var physics = scene.GetPhysicsScene(); var cols = new List<MeshCollider>(); var rows = new JArray();
                foreach(var mesh in plan.Meshes) { var g = new GameObject("Preview diagnostic"); SceneManager.MoveGameObjectToScene(g,scene); var c = g.AddComponent<MeshCollider>(); c.sharedMesh=mesh; cols.Add(c); }
                UnityEngine.Physics.SyncTransforms(); physics.Simulate(.001f);
                foreach(var c in cols) { var mesh=c.sharedMesh; bool direct=c.Raycast(new Ray(new Vector3(-47.5f,100,-72.5f),Vector3.down),out var hit,200); rows.Add(new JObject { ["name"]=mesh.name,["vertices"]=mesh.vertexCount,["bounds"]=mesh.bounds.ToString(),["colliderBounds"]=c.bounds.ToString(),["active"]=c.gameObject.activeInHierarchy,["enabled"]=c.enabled,["convex"]=c.convex,["directRay"]=direct,["y"]=direct?new JValue(hit.point.y):JValue.CreateNull(),["options"]=c.cookingOptions.ToString() }); }
                report["colliders"]=rows;
                var queries=new JArray(); foreach(var p in new[]{new Vector2(-47.5f,-72.5f),new Vector2(-47.4f,-72.4f),new Vector2(-40.123f,-30.321f),new Vector2(41.045536f,-13.1289091f)}) queries.Add(new JObject{["xz"]=new JArray(p.x,p.y),["hits"]=DescribeHits(physics,p)}); report["queries"]=queries;
                var box=new GameObject("Preview diagnostic box");SceneManager.MoveGameObjectToScene(box,scene);box.transform.position=new Vector3(80,0,0);box.AddComponent<BoxCollider>();UnityEngine.Physics.SyncTransforms();physics.Simulate(.001f);report["boxHits"]=DescribeHits(physics,new Vector2(80,0));
                var method=typeof(HandleUtility).GetMethods(BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public).SingleOrDefault(m=>m.Name=="IntersectRayMesh"&&m.GetParameters().Length==4);report["editorRayMeshMethod"]=method?.ToString();if(method!=null){var args=new object[]{new Ray(new Vector3(-47.5f,100,-72.5f),Vector3.down),plan.Meshes[0],Matrix4x4.identity,new RaycastHit()};report["editorRayMeshHit"]=(bool)method.Invoke(null,args);report["editorRayMeshY"]=((RaycastHit)args[3]).point.y;}
                Json(Work+"/PREVIEW-DIAGNOSTIC.json",report);
            } finally { Need(EditorSceneManager.ClosePreviewScene(scene),"DIAGNOSTIC_CLOSE"); }
        }
        public static void RunPreflight()
        {
            EditorGuard(); var b = Load(true); Need(!Directory.Exists(Disk(Execution)) && !Directory.Exists(Disk(Repair)), "PREFLIGHT_CREATE_ONLY");
            var parent = S4GarageGroundClipRepair78.ValidateForBuild((string)b["baseRuntime"]["path"]);
            Create(Preimage, Read((string)b["mainPath"])); JObject parentProof = null; var probes = new JArray(); var sources = new JArray(); Exception failure = null; double maxDelta = 0;
            try
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>((string)b["shader"]["path"]); Need(shader != null && !ShaderUtil.ShaderHasError(shader), "SHADER_COMPILES");
                EditorSceneManager.OpenScene(Scratch, OpenSceneMode.Single);
                var type = typeof(S4WorldPolishRepair77).GetNestedType("MeasurementWorld", BindingFlags.NonPublic); Need(type != null, "PARENT_MEASUREMENT_WORLD");
                using var world = (IDisposable)Activator.CreateInstance(type, new object[] { JObject.Parse(Read((string)b["baseRuntime"]["path"])), JObject.Parse(Read((string)b["baseFull"]["path"])), Vector3.zero });
                var physics = (PhysicsScene)type.GetProperty("Physics").GetValue(world); sources = (JArray)((JArray)type.GetField("Sources").GetValue(world)).DeepClone(); Need(sources.Count == 9, "NINE_COLLISION_TILES");
                var ground = new HashSet<Mesh>(JArray.Parse(Read((string)b["sourceMapPath"])).Select(r => (string)r["mesh"]).Distinct().Select(p => AssetDatabase.LoadAssetAtPath<Mesh>(p))); Need(!ground.Contains(null), "GROUND_FILTER");
                // Open/close saved source scenes before allocating owned transient meshes.
                using var plan = ReadPlan(b); parentProof = ValidateParents(b, plan);
                var preview = EditorSceneManager.NewPreviewScene();
                try
                {
                    Need(plan.Meshes.All(m => m != null), "TRANSIENT_MESHES_ALIVE"); var afterPhysics = preview.GetPhysicsScene(); Need(afterPhysics.IsValid() && afterPhysics != physics && afterPhysics != UnityEngine.Physics.defaultPhysicsScene, "ISOLATED_PREVIEW");
                    foreach (var mesh in plan.Meshes) { var g = new GameObject("Measured visual surface only"); SceneManager.MoveGameObjectToScene(g, preview); g.AddComponent<MeshCollider>().sharedMesh = mesh; }
                    UnityEngine.Physics.SyncTransforms(); afterPhysics.Simulate(.001f); var points = new List<Vector2>();
                    for (float x = -47.5f; x < 50; x += 5) for (float z = -72.5f; z < 460; z += 5) points.Add(new Vector2(x, z));
                    points.AddRange(new[] { new Vector2(41.045536f, -13.1289091f), new Vector2(32.47469f, -24.3770313f), new Vector2(41.4319f, -12.738183f), new Vector2(-40, -30) });
                    foreach (var p in points) { var old = GroundHit(physics, p, ground); var next = GroundHit(afterPhysics, p, null); if (!old.HasValue || !next.HasValue) { probes.Add(new JObject { ["xz"] = new JArray(p.x, p.y), ["sourceY"] = old.HasValue ? new JValue(old.Value) : JValue.CreateNull(), ["newY"] = next.HasValue ? new JValue(next.Value) : JValue.CreateNull(), ["sourceHits"] = DescribeHits(physics, p), ["previewHits"] = DescribeHits(afterPhysics, p) }); } Need(old.HasValue && next.HasValue, "COVERED_REAL_RAY"); double delta = Math.Abs(old.Value - next.Value); maxDelta = Math.Max(maxDelta, delta); Need(delta <= .002, "REAL_RAY_HEIGHT"); probes.Add(new JObject { ["xz"] = new JArray(p.x, p.y), ["sourceY"] = old.Value, ["newY"] = next.Value }); }
                    foreach (var p in new[] { new Vector2(-51, 0), new Vector2(51, 0), new Vector2(0, -76), new Vector2(0, 461) }) Need(!GroundHit(afterPhysics, p, null).HasValue, "OUTSIDE_NEGATIVE_CONTROL");
                }
                finally { Need(EditorSceneManager.ClosePreviewScene(preview), "PREVIEW_CLOSED"); }
                Load(true); Need(Hash(Preimage) == (string)b["mainBeforeSha256"], "UNCHANGED_PREIMAGE");
            }
            catch (Exception e) { failure = e; }
            Json(Census, new JObject { ["schema"] = "devgame-unified-ground81-preflight-v1", ["status"] = failure == null ? "MEASURED_EDITOR_NOT_GAME_PASS" : "INCOMPLETE_NOT_GAME_PASS", ["requiresReview"] = failure != null, ["error"] = failure?.ToString(), ["helperSha256"] = Hash(Helper), ["bindingsSha256"] = BindingsSha, ["parentReceipt"] = parent, ["collisionSources"] = sources, ["parentSourceValidation"] = parentProof, ["maximumPhysicsDeltaMetres"] = maxDelta, ["rayCount"] = probes.Count, ["rays"] = probes, ["outsideNegativeControls"] = 4, ["authorSaved"] = false, ["DBAccessed"] = false, ["mainCurrentSha256"] = Hash((string)b["mainPath"]) });
            if (failure != null) throw new InvalidDataException("S5_GROUND81_PREFLIGHT_INCOMPLETE", failure); Debug.Log("S5_GROUND81_PREFLIGHT_MEASURED_NOT_GAME_PASS");
        }
        static string MainText(string before, string guid, string hash)
        {
            var method = typeof(S4GarageGroundClipRepair78).GetMethod("MainText", BindingFlags.Static | BindingFlags.NonPublic); Need(method != null, "PINNED_MAIN_TEXT_TRANSFORM"); return (string)method.Invoke(null, new object[] { before, guid, hash });
        }
        static string VisualText(JObject b, JToken t, int n)
        {
            string before = Read((string)t["visual"]["path"]), modified = before; var rendererTemplate = (Match)null;
            foreach (var row in (JArray)t["groundRenderers"])
            {
                var rx = new Regex(@"(?ms)^--- !u!23 &" + (long)row["rendererFileId"] + @"\r?\n.*?(?=^--- !u!|\z)"); var m = rx.Matches(modified); Need(m.Count == 1 && m[0].Value.Contains("  m_GameObject: {fileID: " + (long)row["goFileId"] + "}"), "EXACT_RENDERER_ID");
                var flag = new Regex(@"(?m)^  m_Enabled: 1$"); Need(flag.Matches(m[0].Value).Count == 1, "ENABLED_SOURCE_RENDERER"); rendererTemplate ??= m[0]; modified = modified.Substring(0, m[0].Index) + flag.Replace(m[0].Value, "  m_Enabled: 0", 1) + modified.Substring(m[0].Index + m[0].Length);
            }
            long id = 8100000001L + n * 10; for (long i = id; i < id + 4; i++) Need(!Regex.IsMatch(before, @"(?m)^--- !u!\d+ &" + i + @"(?:\s|$)"), "NEW_ID_COLLISION");
            string meshGuid = AssetDatabase.AssetPathToGUID(MeshPath(t)), matGuid = AssetDatabase.AssetPathToGUID(MaterialPath); Need(Regex.IsMatch(meshGuid, "^[0-9a-f]{32}$") && Regex.IsMatch(matGuid, "^[0-9a-f]{32}$"), "NEW_ASSET_GUIDS");
            string renderer = rendererTemplate.Value; renderer = Regex.Replace(renderer, @"^--- !u!23 &\d+", "--- !u!23 &" + (id + 3)); renderer = Regex.Replace(renderer, @"(?m)^  m_GameObject: \{fileID: \d+\}", "  m_GameObject: {fileID: " + id + "}"); renderer = Regex.Replace(renderer, @"(?ms)(^  m_Materials:\r?\n).*?(?=^  m_StaticBatchInfo:)", "$1  - {fileID: 2100000, guid: " + matGuid + ", type: 2}\n");
            string objects = $"--- !u!1 &{id}\nGameObject:\n  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {{fileID: 0}}\n  m_PrefabInstance: {{fileID: 0}}\n  m_PrefabAsset: {{fileID: 0}}\n  serializedVersion: 6\n  m_Component:\n  - component: {{fileID: {id+1}}}\n  - component: {{fileID: {id+2}}}\n  - component: {{fileID: {id+3}}}\n  m_Layer: 0\n  m_Name: Unified measured legacy ground / {t["id"]}\n  m_TagString: Untagged\n  m_Icon: {{fileID: 0}}\n  m_NavMeshLayer: 0\n  m_StaticEditorFlags: 0\n  m_IsActive: 1\n--- !u!4 &{id+1}\nTransform:\n  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {{fileID: 0}}\n  m_PrefabInstance: {{fileID: 0}}\n  m_PrefabAsset: {{fileID: 0}}\n  m_GameObject: {{fileID: {id}}}\n  serializedVersion: 2\n  m_LocalRotation: {{x: 0, y: 0, z: 0, w: 1}}\n  m_LocalPosition: {{x: 0, y: 0, z: 0}}\n  m_LocalScale: {{x: 1, y: 1, z: 1}}\n  m_ConstrainProportionsScale: 0\n  m_Children: []\n  m_Father: {{fileID: 0}}\n  m_LocalEulerAnglesHint: {{x: 0, y: 0, z: 0}}\n--- !u!33 &{id+2}\nMeshFilter:\n  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {{fileID: 0}}\n  m_PrefabInstance: {{fileID: 0}}\n  m_PrefabAsset: {{fileID: 0}}\n  m_GameObject: {{fileID: {id}}}\n  m_Mesh: {{fileID: 4300000, guid: {meshGuid}, type: 2}}\n" + renderer;
            var rootRx = new Regex(@"(?ms)^--- !u!1660057539 &\d+\r?\nSceneRoots:\r?\n.*?\z"); var roots = rootRx.Matches(modified); Need(roots.Count == 1 && roots[0].Value.Contains("  m_Roots:\n"), "SCENE_ROOTS_FORMAT"); return modified.Substring(0, roots[0].Index) + objects + roots[0].Value + "  - {fileID: " + (id + 1) + "}\n";
        }
        static JObject Derive(JObject b, JObject baseline, JArray rows, JArray assets, bool full)
        {
            var doc = (JObject)baseline.DeepClone(); int tiles = 0, builds = 0;
            foreach (var row in rows) { foreach (JObject t in (JArray)doc["Surface"]["Tiles"]) if ((string)t["VisualScene"] == (string)row["oldPath"]) { t["VisualScene"] = row["newPath"]; tiles++; } var scenes = (JArray)doc["BuildScenes"]; for (int i = 0; i < scenes.Count; i++) if ((string)scenes[i] == (string)row["oldPath"]) { scenes[i] = row["newPath"]; builds++; } }
            Need(tiles == 4 && builds == 4 && ((JArray)doc["BuildScenes"]).Count == 2049, "EXACT_FOUR_REMAPS");
            if (full) foreach (var p in assets) ((JArray)doc["SourcePins"]).Add(new JObject { ["Path"] = p["path"], ["Sha256"] = p["sha256"], ["Guid"] = p["guid"], ["Role"] = "unified-ground81-derived-visual" });
            doc["UnifiedGroundRepair"] = new JObject { ["schema"] = "devgame-unified-ground81-v1", ["baseRuntime"] = b["baseRuntime"]["path"], ["baseRuntimeSha256"] = b["baseRuntime"]["sha256"], ["baseFull"] = b["baseFull"]["path"], ["baseFullSha256"] = b["baseFull"]["sha256"], ["receipt"] = Receipt, ["bindingsSha256"] = BindingsSha }; return doc;
        }
        static void EnsureFolder(string asset) { if (AssetDatabase.IsValidFolder(asset)) return; string parent = Path.GetDirectoryName(asset).Replace('\\', '/'); EnsureFolder(parent); Need(!string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, Path.GetFileName(asset))), "CREATE_ASSET_FOLDER"); }
        public static void Apply()
        {
            EditorGuard(); var b = Load(true); Need(!Directory.Exists(Disk(Repair)) && !File.Exists(Disk(Repair + ".meta")), "APPLY_CREATE_ONLY"); var census = JObject.Parse(Read(Census));
            Need((string)census["status"] == "MEASURED_EDITOR_NOT_GAME_PASS" && !(bool)census["requiresReview"] && (string)census["helperSha256"] == Hash(Helper) && (string)census["bindingsSha256"] == BindingsSha && Hash(Preimage) == (string)b["mainBeforeSha256"], "CLEAR_PREFLIGHT_REQUIRED");
            EditorSceneManager.OpenScene(Scratch, OpenSceneMode.Single); using var plan = ReadPlan(b); ValidateParents(b, plan); var rows = new JArray(); var assets = new JArray();
            try
            {
                EnsureFolder(Repair + "/Meshes"); EnsureFolder(Repair + "/Visual"); EnsureFolder(Repair + "/Materials");
                var material = new Material(AssetDatabase.LoadAssetAtPath<Material>((string)b["baseMaterial"]["path"])); material.name = "Unified measured legacy ground"; material.shader = AssetDatabase.LoadAssetAtPath<Shader>((string)b["shader"]["path"]); var road = AssetDatabase.LoadAssetAtPath<Material>((string)b["roadMaterial"]["path"]);
                foreach (var pair in new[] { ("_MainTex", "_RoadBase"), ("_BumpMap", "_RoadNormal"), ("_MetallicGlossMap", "_RoadSurface"), ("_OcclusionMap", "_RoadAO") }) { var tex = road.GetTexture(pair.Item1); if (tex != null) material.SetTexture(pair.Item2, tex); }
                material.SetColor("_RoadTint", road.HasProperty("_Color") ? road.GetColor("_Color") : Color.white); AssetDatabase.CreateAsset(material, MaterialPath); AssetDatabase.SaveAssetIfDirty(material);
                assets.Add(Pin(MaterialPath)); assets.Add(Pin(MaterialPath + ".meta")); assets.Add(Pin((string)b["shader"]["path"])); assets.Add(Pin((string)b["shader"]["path"] + ".meta"));
                int n = 0; foreach (var t in (JArray)b["targets"]) { string mesh = MeshPath(t), visual = VisualPath(t); plan.Meshes[n].hideFlags = HideFlags.None; AssetDatabase.CreateAsset(plan.Meshes[n], mesh); AssetDatabase.SaveAssetIfDirty(plan.Meshes[n]); Create(visual, VisualText(b, t, n)); AssetDatabase.ImportAsset(visual, ImportAssetOptions.ForceSynchronousImport); foreach (string p in new[] { mesh, mesh + ".meta", visual, visual + ".meta" }) assets.Add(Pin(p)); rows.Add(new JObject { ["id"] = t["id"], ["oldPath"] = t["oldRuntimeVisual"], ["newPath"] = visual, ["meshPath"] = mesh, ["disabledGroundRenderers"] = ((JArray)t["groundRenderers"]).Count, ["addedRenderers"] = 1 }); n++; }
                Json(Full, Derive(b, JObject.Parse(Read((string)b["baseFull"]["path"])), rows, assets, true)); var runtime = Derive(b, JObject.Parse(Read((string)b["baseRuntime"]["path"])), rows, assets, false); runtime["EvidenceManifest"] = Full; runtime["EvidenceManifestSha256"] = Hash(Full); Json(Runtime, runtime); AssetDatabase.ImportAsset(Full, ImportAssetOptions.ForceSynchronousImport); AssetDatabase.ImportAsset(Runtime, ImportAssetOptions.ForceSynchronousImport); Load(true);
                string runtimeGuid = AssetDatabase.AssetPathToGUID(Runtime); Need(Regex.IsMatch(runtimeGuid, "^[0-9a-f]{32}$"), "RUNTIME_GUID"); string tmp = (string)b["mainPath"] + ".ground81.tmp"; Create(tmp, MainText(Read(Preimage), runtimeGuid, Hash(Runtime))); File.Replace(Disk(tmp), Disk((string)b["mainPath"]), null); AssetDatabase.ImportAsset((string)b["mainPath"], ImportAssetOptions.ForceSynchronousImport);
                Json(Receipt, new JObject { ["schema"] = "devgame-unified-ground81-v1", ["status"] = "APPLIED_EDITOR_NOT_GAME_PASS", ["helperSha256"] = Hash(Helper), ["bindingsSha256"] = BindingsSha, ["preflightSha256"] = Hash(Census), ["mainBeforeSha256"] = Hash(Preimage), ["mainAfterSha256"] = Hash((string)b["mainPath"]), ["runtime"] = Pin(Runtime), ["full"] = Pin(Full), ["runtimeMeta"] = Pin(Runtime + ".meta"), ["fullMeta"] = Pin(Full + ".meta"), ["assets"] = assets, ["visuals"] = rows, ["authorSaved"] = false, ["DBAccessed"] = false, ["collisionOrNavChanged"] = false, ["allowedMainFields"] = new JArray("bootstrap.OriginalManifest", "bootstrap.ExpectedManifestSha256") });
                ValidateForBuild(Runtime); Debug.Log("S5_GROUND81_APPLIED_EDITOR_NOT_GAME_PASS");
            }
            catch (Exception e) { if (!File.Exists(Disk(Repair + "/FAILED.json"))) Json(Repair + "/FAILED.json", new JObject { ["status"] = "PARTIAL_NOT_GAME_PASS", ["error"] = e.ToString(), ["mainSha256"] = Hash((string)b["mainPath"]), ["rerun"] = "refused; inspect preserved outputs" }); throw; }
        }
        public static JObject ValidateForBuild(string manifestPath)
        {
            Need(manifestPath == Runtime, "BUILD_MANIFEST"); var b = Load(false); var receipt = JObject.Parse(Read(Receipt)); var census = JObject.Parse(Read(Census));
            Need((string)receipt["status"] == "APPLIED_EDITOR_NOT_GAME_PASS" && (string)receipt["helperSha256"] == Hash(Helper) && (string)receipt["bindingsSha256"] == BindingsSha && Hash(Census) == (string)receipt["preflightSha256"] && (string)census["helperSha256"] == Hash(Helper) && !(bool)census["requiresReview"] && Hash(Preimage) == (string)b["mainBeforeSha256"], "BUILD_PREFLIGHT_CHAIN");
            foreach (string k in new[] { "runtime", "full", "runtimeMeta", "fullMeta" }) CheckPin(receipt[k]); foreach (var pin in (JArray)receipt["assets"]) CheckPin(pin);
            using var plan = ReadPlan(b); int n = 0; foreach (var t in (JArray)b["targets"]) { Need(Read(VisualPath(t)) == VisualText(b, t, n), "BUILD_VISUAL_BYTE_WHITELIST"); var actual = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath(t)); var expected = plan.Meshes[n++]; Need(actual != null && actual.vertices.SequenceEqual(expected.vertices) && actual.normals.SequenceEqual(expected.normals) && actual.uv.SequenceEqual(expected.uv) && actual.colors.SequenceEqual(expected.colors) && actual.triangles.SequenceEqual(expected.triangles), "BUILD_MESH_EXACT_BINARY"); }
            var rows = (JArray)receipt["visuals"]; var assets = (JArray)receipt["assets"]; Need(JToken.DeepEquals(Derive(b, JObject.Parse(Read((string)b["baseFull"]["path"])), rows, assets, true), JObject.Parse(Read(Full))), "BUILD_FULL_WHITELIST"); var runtime = Derive(b, JObject.Parse(Read((string)b["baseRuntime"]["path"])), rows, assets, false); runtime["EvidenceManifest"] = Full; runtime["EvidenceManifestSha256"] = Hash(Full); Need(JToken.DeepEquals(runtime, JObject.Parse(Read(Runtime))), "BUILD_RUNTIME_WHITELIST");
            Need(Hash((string)b["mainPath"]) == (string)receipt["mainAfterSha256"] && Read((string)b["mainPath"]) == MainText(Read(Preimage), AssetDatabase.AssetPathToGUID(Runtime), Hash(Runtime)), "BUILD_MAIN_TWO_FIELDS"); return (JObject)census["parentReceipt"].DeepClone();
        }
        public static string[] BuildEvidencePaths() => S4GarageGroundClipRepair78.BuildEvidencePaths().Concat(new[] { Helper, Helper + ".meta", "repo:" + Bindings, "repo:" + Work + "/MESH-PLAN.bin", "repo:" + Work + "/SOURCE-MAP.json", "repo:" + Work + "/MESH-PLAN-PROOF.json", "repo:" + Census, "repo:" + Preimage, Receipt, Runtime, Runtime + ".meta", Full, Full + ".meta" }).Concat(((JArray)JObject.Parse(Read(Receipt))["assets"]).Select(p => (string)p["path"])).Distinct(StringComparer.Ordinal).ToArray();
    }
}
