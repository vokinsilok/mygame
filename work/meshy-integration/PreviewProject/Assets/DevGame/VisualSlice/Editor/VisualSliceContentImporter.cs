using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DevGame.Prototype.Composition;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.VisualSlice.EditorTools
{
    public static class VisualSliceContentImporter
    {
        private const string Root = VisualSliceBuilder.Root;
        private const string Env = Root + "/Content/environment/v1/";
        private static string Repository => Path.GetFullPath("../../..");

        public static void Import()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("VIS_IMPORT_EDIT_MODE_REQUIRED");
            Scene scene = EditorSceneManager.OpenScene(VisualSliceBuilder.ScenePath, OpenSceneMode.Single);
            if (scene.GetRootGameObjects().Any(g => g.name == "Поселение 100×100 / v1")) throw new InvalidOperationException("VIS_PLACEMENT_EXISTS");
            var materials = ImportEnvironmentMaterials();
            var prefabs = ImportEnvironmentPrefabs(materials);
            ImportCharacter("male"); ImportCharacter("female");
            var bootstrap = UnityEngine.Object.FindFirstObjectByType<PrototypeBootstrap>();
            bootstrap.avatarPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Prefabs/VisualMale.prefab");
            bootstrap.secondAvatarPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Prefabs/VisualFemale.prefab");
            Scene terrainScene = EditorSceneManager.OpenScene("Assets/Extensions/Zone/Blockout/Generated/Scenes/Chunk_x27_z2.unity", OpenSceneMode.Additive);
            try
            {
                MeshCollider terrain = terrainScene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MeshCollider>()).Single(c => c.name == "Рельеф 500 × 500 м");
                var placementRoot = new GameObject("Поселение 100×100 / v1");
                SceneManager.MoveGameObjectToScene(placementRoot, scene);
                var proposal = JObject.Parse(File.ReadAllText(Path.Combine(Repository, "assets-source/visual-slice/environment/v1/assembly-placement-proposal.json")));
                foreach (JToken placement in proposal["placements"])
                {
                    string id = (string)placement["asset"];
                    Vector3 local = new Vector3((float)placement["local_position_m"][0], 0, (float)placement["local_position_m"][2]);
                    // Третий дом переносится за дорогу, освобождая существующий диагональный маршрут R3.
                    if (id == "cottage_clay") local = new Vector3(17, 0, 28);
                    Vector3 position = new Vector3(780 + local.x, 0, -1380 + local.z);
                    if ((id.Contains("fence") || id.Contains("gate") || id == "utility_pole") && !ClearRoutes(local, 1.5f)) continue;
                    if ((id == "shrub_wild" || id == "birch_young") && !ClearRoutes(local, 2)) continue;
                    GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[id], placementRoot.transform);
                    instance.transform.SetPositionAndRotation(position, Quaternion.Euler(0, (float)placement["yaw_degrees"], 0));
                    instance.transform.localScale = Vector3.one * (float)placement["uniform_scale"];
                    position.y = Height(terrain, position);
                    instance.transform.position = position;
                    if (id.StartsWith("cottage") || id == "shed_timber") SeatFoundation(instance, terrain, materials["FoundationStone"]);
                    if (id == "road_asphalt_12m") ConformRoad(instance, terrain);
                }
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                AssetDatabase.SaveAssets();
                Debug.Log("VIS_CONTENT_IMPORTED placements=" + placementRoot.transform.childCount);
            }
            finally { EditorSceneManager.CloseScene(terrainScene, true); }
        }

        public static void ImportCharacterV2()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("VIS_IMPORT_EDIT_MODE_REQUIRED");
            Scene scene = EditorSceneManager.OpenScene(VisualSliceBuilder.ScenePath, OpenSceneMode.Single);
            ImportCharacter("male", 2); ImportCharacter("female", 2);
            EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            Debug.Log("VIS_CHARACTER_V2_IMPORTED");
        }

        private static bool ClearRoutes(Vector3 local, float radius)
        {
            if (Mathf.Abs(local.x) < 4 + radius) return false;
            // R3: направление из каталога (-.517,+.856), коридор 2.5 м + запас.
            float along = -local.x * .517f + local.z * .856f;
            float across = Mathf.Abs(local.x * .856f + local.z * .517f);
            return along < 0 || across > 1.25f + radius;
        }
        private static float Height(MeshCollider terrain, Vector3 point)
        {
            if (!terrain.Raycast(new Ray(new Vector3(point.x, 2000, point.z), Vector3.down), out RaycastHit hit, 4000))
                throw new InvalidOperationException("VIS_TERRAIN_SAMPLE_MISSING " + point);
            return hit.point.y;
        }

        private static Dictionary<string, Material> ImportEnvironmentMaterials()
        {
            var registry = JObject.Parse(File.ReadAllText(Path.Combine(Repository, "assets-source/visual-slice/environment/v1/materials.json")));
            Directory.CreateDirectory(Root + "/Materials/Environment"); AssetDatabase.Refresh();
            var result = new Dictionary<string, Material>();
            foreach (JProperty entry in registry.Properties())
            {
                string path = Root + "/Materials/Environment/" + entry.Name + ".mat";
                Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null) { material = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(material, path); }
                material.SetTexture("_MainTex", Texture(Env + (string)entry.Value["base_color"], true, false));
                material.SetTexture("_BumpMap", Texture(Env + (string)entry.Value["normal"], false, true));
                material.SetTexture("_MetallicGlossMap", Texture(Env + (string)entry.Value["metallic_smoothness"], false, false));
                material.SetFloat("_BumpScale", .35f); material.SetFloat("_GlossMapScale", 1);
                material.EnableKeyword("_NORMALMAP"); material.EnableKeyword("_METALLICGLOSSMAP");
                EditorUtility.SetDirty(material); result.Add(entry.Name, material);
            }
            return result;
        }
        private static Texture2D Texture(string path, bool srgb, bool normal)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = srgb; importer.wrapMode = TextureWrapMode.Repeat;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
        private static Dictionary<string, GameObject> ImportEnvironmentPrefabs(Dictionary<string, Material> materials)
        {
            Directory.CreateDirectory(Root + "/Prefabs/Environment"); AssetDatabase.Refresh();
            var handoff = JObject.Parse(File.ReadAllText(Path.Combine(Repository, "assets-source/visual-slice/environment/HANDOFF.json")));
            var result = new Dictionary<string, GameObject>();
            foreach (JToken entry in handoff["asset_index"])
            {
                string id = (string)entry["id"];
                var root = new GameObject(id);
                try
                {
                    var lods = new List<LOD>(); int index = 0;
                    foreach (JToken lod in entry["lods"])
                    {
                        string path = Root + "/Content/environment/" + (string)lod["path"];
                        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                        var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                        importer.globalScale = 1; importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard; importer.importAnimation = false;
                        importer.meshCompression = ModelImporterMeshCompression.Off; importer.SaveAndReimport();
                        var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path), root.transform);
                        Renderer[] renderers = visual.GetComponentsInChildren<Renderer>();
                        foreach (Renderer renderer in renderers) renderer.sharedMaterials = renderer.sharedMaterials.Select(m => materials[m.name]).ToArray();
                        lods.Add(new LOD(index++ == 0 ? .18f : .008f, renderers));
                    }
                    if (entry["collision"].Type != JTokenType.Null)
                    {
                        string path = Root + "/Content/environment/" + (string)entry["collision"]["path"];
                        GameObject collision = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                        var instance = (GameObject)PrefabUtility.InstantiatePrefab(collision, root.transform);
                        instance.name = "Collision";
                        foreach (MeshFilter filter in instance.GetComponentsInChildren<MeshFilter>())
                        {
                            var collider = filter.gameObject.AddComponent<MeshCollider>(); collider.sharedMesh = filter.sharedMesh; collider.convex = false;
                        }
                        foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>()) UnityEngine.Object.DestroyImmediate(renderer);
                    }
                    var group = root.AddComponent<LODGroup>(); group.SetLODs(lods.ToArray()); group.RecalculateBounds();
                    result.Add(id, PrefabUtility.SaveAsPrefabAsset(root, Root + "/Prefabs/Environment/" + id + ".prefab"));
                }
                finally { UnityEngine.Object.DestroyImmediate(root); }
            }
            return result;
        }
        private static void ImportCharacter(string variant, int version = 1)
        {
            string folder = Root + "/Content/characters/v" + version + "/" + variant + "/";
            string path = folder + variant + ".fbx";
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            importer.globalScale = 1; importer.animationType = ModelImporterAnimationType.Generic;
            importer.importAnimation = true; importer.SaveAndReimport();
            var clips = importer.defaultClipAnimations;
            foreach (ModelImporterClipAnimation clip in clips) clip.loopTime = clip.name.EndsWith("Idle");
            if (clips.Length > 0) { importer.clipAnimations = clips; importer.SaveAndReimport(); }
            Directory.CreateDirectory(Root + "/Materials/Characters/v" + version + "/" + variant); AssetDatabase.Refresh();
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var root = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Prefabs/PrototypeAvatar.prefab"));
            root.name = variant == "male" ? "VisualMale" : "VisualFemale";
            try
            {
                UnityEngine.Object.DestroyImmediate(root.transform.Find("TechnicalBody").gameObject);
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform); visual.name = "CharacterVisual";
                foreach (Renderer renderer in visual.GetComponentsInChildren<Renderer>())
                {
                    var mapped = new List<Material>();
                    foreach (Material original in renderer.sharedMaterials)
                    {
                        string materialPath = Root + "/Materials/Characters/v" + version + "/" + variant + "/" + original.name + ".mat";
                        var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                        if (material == null) { material = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(material, materialPath); }
                        material.SetTexture("_MainTex", Texture(folder + original.name + "_albedo.png", true, false));
                        if (version == 2)
                        {
                            material.SetTexture("_BumpMap", Texture(folder + original.name + "_normal.png", false, true));
                            material.SetTexture("_MetallicGlossMap", Texture(folder + original.name + "_metallic_smoothness.png", false, false));
                            material.SetFloat("_BumpScale", .7f); material.SetFloat("_GlossMapScale", 1);
                            material.EnableKeyword("_NORMALMAP"); material.EnableKeyword("_METALLICGLOSSMAP");
                        }
                        material.SetFloat("_Glossiness", original.name == "hardware" ? .32f : .13f);
                        material.SetFloat("_Metallic", original.name == "hardware" ? .65f : 0);
                        mapped.Add(material); EditorUtility.SetDirty(material);
                    }
                    renderer.sharedMaterials = mapped.ToArray();
                }
                // Только Idle: WalkProbe не является принятой игровой походкой.
                AnimationClip idle = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => c.name.EndsWith("Idle"));
                var animator = visual.GetComponent<Animator>();
                if (idle != null && animator != null)
                {
                    string controllerPath = Root + "/Content/characters/" + variant + "V" + version + "Idle.controller";
                    var controller = AnimatorController.CreateAnimatorControllerAtPathWithClip(controllerPath, idle);
                    animator.runtimeAnimatorController = controller; animator.applyRootMotion = false;
                }
                root.AddComponent<VisualSliceAvatarPresentation>();
                PrefabUtility.SaveAsPrefabAsset(root, Root + "/Prefabs/" + root.name + ".prefab");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
        private static void SeatFoundation(GameObject instance, MeshCollider terrain, Material material)
        {
            var bounds = new Bounds(instance.transform.position, Vector3.zero);
            foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(renderer.bounds);
            float min = float.PositiveInfinity, max = float.NegativeInfinity;
            foreach (float x in new[] { bounds.min.x, bounds.max.x }) foreach (float z in new[] { bounds.min.z, bounds.max.z })
            { float y = Height(terrain, new Vector3(x, 0, z)); min = Mathf.Min(min, y); max = Mathf.Max(max, y); }
            instance.transform.position = new Vector3(instance.transform.position.x, max, instance.transform.position.z);
            if (max - min < .12f) return;
            var support = GameObject.CreatePrimitive(PrimitiveType.Cube); support.name = "Фундамент по существующему склону";
            support.transform.SetParent(instance.transform, true);
            support.transform.position = new Vector3(bounds.center.x, (min + max) / 2 - .08f, bounds.center.z);
            support.transform.localScale = new Vector3(bounds.size.x * .89f, max - min + .16f, bounds.size.z * .80f);
            support.GetComponent<Renderer>().sharedMaterial = material;
        }
        private static void ConformRoad(GameObject instance, MeshCollider terrain)
        {
            int index = 0;
            foreach (MeshFilter filter in instance.GetComponentsInChildren<MeshFilter>())
            {
                Mesh mesh = UnityEngine.Object.Instantiate(filter.sharedMesh);
                Vector3[] vertices = mesh.vertices;
                for (int i = 0; i < vertices.Length; i++)
                {
                    Vector3 point = filter.transform.TransformPoint(vertices[i]);
                    point.y = Height(terrain, point) + .025f;
                    vertices[i] = filter.transform.InverseTransformPoint(point);
                }
                mesh.vertices = vertices; mesh.RecalculateNormals(); mesh.RecalculateBounds();
                string path = Root + "/Content/environment/Road_" + instance.transform.position.z.ToString("F0", System.Globalization.CultureInfo.InvariantCulture) + "_" + index++ + ".asset";
                AssetDatabase.CreateAsset(mesh, path); filter.sharedMesh = mesh;
            }
        }
    }
}
