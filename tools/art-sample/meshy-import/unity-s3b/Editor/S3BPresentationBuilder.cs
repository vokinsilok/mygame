using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using DevGame.S2.Content;
using DevGame.V01.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S1.Editor
{
    // Конкретный S3B: existing Generic rig + 3 garments; статические Visual заранее импортируются.
    public static class S3BPresentationBuilder
    {
        const string Project = "/Users/vokinsilok/DevGame/work/meshy-integration/PreviewProject";
        const string Root = "Assets/DevGame/S3/Content/Meshy/S3B/";
        const string ConfigPath = "MESHY_S3B_BUILD.json";
        [Serializable] public sealed class Config
        {
            public string sourceBody, sourceProfile, playerPrefab, sourceScene, outputScene;
            public string bodyPrefab, profileAsset;
            public Garment[] garments;
            public string[] removeBakedPrefixes;
            public bool maskLegacyFace;
            public Equipment[] equipment;
            public Prop[] props;
            public Icon[] icons;
        }
        [Serializable] public sealed class Garment
        {
            public string name, fallbackName, visualPrefab;
            public string[] basePrefixes;
            public S3BMeshSkinTransfer.Fit fit;
        }
        [Serializable] public sealed class Equipment
        {
            public string templateName, visualPrefab, equippedPrefab;
            public Vector3 position, euler, scale = Vector3.one;
        }
        [Serializable] public sealed class Prop { public string name, visualPrefab; public Vector3 position, euler, scale = Vector3.one; }
        [Serializable] public sealed class Icon { public string templateName, visualPrefab; public Vector3 viewEuler; }
        [Serializable] sealed class BoneRow { public string name, path; public Vector3 position; }
        [Serializable] sealed class SlotRow { public string material; public int triangles; public Vector3 minimum, maximum; public string[] boneMass; }
        [Serializable] sealed class Inspection { public string source, bodyRenderer; public int skeletonBones, animatorCount; public BoneRow[] bindBones; public SlotRow[] slots; }
        struct Pose { public Transform transform; public Vector3 position, scale; public Quaternion rotation; }
        static Config Read()
        {
            if (Path.GetFullPath(Application.dataPath + "/..") != Project) throw new InvalidOperationException("S3B_ISOLATED_PROJECT_REQUIRED");
            return JsonUtility.FromJson<Config>(File.ReadAllText(ConfigPath));
        }
        static string Hash(string p) { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(p))).Replace("-", "").ToLowerInvariant(); }
        static bool Matches(string material, string[] prefixes) => prefixes.Any(p => material.StartsWith(p, StringComparison.Ordinal));
        static SkinnedMeshRenderer SourceSkin(GameObject model) => model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(s => s.sharedMaterials.Any(m => m != null && m.name.StartsWith("MI_tor_ban_01_a_01", StringComparison.Ordinal)));
        static string PathOf(Transform t, Transform root) => t == root ? root.name : PathOf(t.parent, root) + "/" + t.name;

        public static void InspectBindSource()
        {
            var c = Read(); var preview = EditorSceneManager.NewPreviewScene();
            Directory.CreateDirectory("MeshyPreviewEvidence/S3B");
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(c.sourceBody), preview);
            try
            {
                var body = SourceSkin(model); if (!body.sharedMesh.isReadable) throw new InvalidOperationException("S3B_BODY_NOT_READABLE");
                S2RenderClone.RestoreBindPose(model);
                var report = new Inspection { source = c.sourceBody, bodyRenderer = PathOf(body.transform, model.transform), skeletonBones = body.bones.Length,
                    animatorCount = model.GetComponentsInChildren<Animator>(true).Length,
                    bindBones = body.bones.Select(b => new BoneRow { name = b.name, path = PathOf(b, model.transform), position = b.position }).ToArray(),
                    slots = Enumerable.Range(0, body.sharedMesh.subMeshCount).Select(i => InspectSlot(body,i)).ToArray() };
                Directory.CreateDirectory("MeshyPreviewEvidence/S3B"); File.WriteAllText("MeshyPreviewEvidence/S3B/BIND_SOURCE.json", JsonUtility.ToJson(report, true) + "\n");
            }
            finally { EditorSceneManager.ClosePreviewScene(preview); }
        }
        public static void DumpGarmentPoints()
        {
            var c=Read();var scene=EditorSceneManager.NewPreviewScene();try{foreach(var garment in c.garments){var model=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(garment.visualPrefab),scene);try{var high=model.GetComponent<LODGroup>().GetLODs()[0].renderers.Single();var points=high.GetComponent<MeshFilter>().sharedMesh.vertices;var output=new System.Text.StringBuilder("x,y,z\n");foreach(var v in points){var p=high.transform.TransformPoint(v);output.AppendLine(p.x+","+p.y+","+p.z);}File.WriteAllText("MeshyPreviewEvidence/S3B/"+garment.name+"-SOURCE.csv",output.ToString());}finally{UnityEngine.Object.DestroyImmediate(model);}}}finally{EditorSceneManager.ClosePreviewScene(scene);}
        }
        static SlotRow InspectSlot(SkinnedMeshRenderer body,int slot)
        {
            var mesh=body.sharedMesh;var indices=mesh.GetTriangles(slot);var points=mesh.vertices;var weights=mesh.boneWeights;var mass=new Dictionary<string,float>();var bounds=new Bounds();bool first=true;
            foreach(int i in indices.Distinct()) {var p=body.transform.TransformPoint(points[i]);if(first){bounds=new Bounds(p,Vector3.zero);first=false;}else bounds.Encapsulate(p);var b=weights[i];int[] ids={b.boneIndex0,b.boneIndex1,b.boneIndex2,b.boneIndex3};float[] ws={b.weight0,b.weight1,b.weight2,b.weight3};for(int k=0;k<4;k++){string name=body.bones[ids[k]].name;mass[name]=(mass.TryGetValue(name,out float old)?old:0)+ws[k];}}
            return new SlotRow{material=body.sharedMaterials[slot].name,triangles=indices.Length/3,minimum=bounds.min,maximum=bounds.max,boneMass=mass.OrderByDescending(p=>p.Value).Take(20).Select(p=>p.Key+":"+p.Value.ToString("F1")).ToArray()};
        }

        public static void BuildFittedBody()
        {
            var c = Read(); var preview = EditorSceneManager.NewPreviewScene();
            Directory.CreateDirectory("MeshyPreviewEvidence/S3B");
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(c.sourceBody), preview);
            try
            {
                PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                var body = SourceSkin(model); var allSkins = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                if (allSkins[0] != body || body.sharedMaterials.Any(m => m == null)) throw new InvalidOperationException("S3B_BODY_MUST_REMAIN_FIRST");
                var sourceMesh = body.sharedMesh;
                foreach (var garment in c.garments) if (!body.sharedMaterials.Any(m => Matches(m.name, garment.basePrefixes))) throw new InvalidOperationException("S3B_FALLBACK_SUBMESH_NOT_FOUND " + garment.fallbackName);
                var calibration = body.bones.Select(t => new Pose { transform = t, position = t.localPosition, rotation = t.localRotation, scale = t.localScale }).ToArray();
                S2RenderClone.RestoreBindPose(model);
                var lf=S2RenderClone.FindBone(model.transform,"jnt_l_foot");var lt=S2RenderClone.FindBone(model.transform,"jnt_l_toe_base");var rf=S2RenderClone.FindBone(model.transform,"jnt_r_foot");var rt=S2RenderClone.FindBone(model.transform,"jnt_r_toe_base");
                var forward=Vector3.ProjectOnPlane((lt.position-lf.position)+(rt.position-rf.position),model.transform.up).normalized;
                var marker=new GameObject("MeshyBodyForward").transform;marker.SetParent(model.transform,false);marker.rotation=Quaternion.LookRotation(forward,model.transform.up);
                foreach (var garment in c.garments)
                {
                    if (garment.fit.cages == null || !garment.fit.cages.Any(r => r.side == -1) || !garment.fit.cages.Any(r => r.side == 1)) throw new InvalidOperationException("S3B_CALIBRATE_BOTH_ANATOMICAL_CAGES " + garment.name);
                    var source = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(garment.visualPrefab), preview);
                    try
                    {
                        var group = source.GetComponent<LODGroup>(); var high = group != null ? group.GetLODs()[0].renderers : source.GetComponentsInChildren<Renderer>(true).Where(r => r.name.EndsWith("_LOD0", StringComparison.Ordinal)).ToArray();
                        if (high.Length != 1 || !(high[0] is MeshRenderer)) throw new InvalidOperationException("S3B_ONE_STATIC_LOD0_REQUIRED " + garment.name);
                        var target = new GameObject(garment.name).AddComponent<SkinnedMeshRenderer>(); target.transform.SetParent(body.transform.parent, false); target.transform.localPosition=body.transform.localPosition; target.transform.localRotation=body.transform.localRotation; target.transform.localScale=body.transform.localScale;
                        var input = high[0].GetComponent<MeshFilter>().sharedMesh;
                        var derived = S3BMeshSkinTransfer.Bind(input, high[0].transform.localToWorldMatrix, body, target.transform, garment.fit, out var metrics);
                        target.sharedMesh = SaveMesh(derived, Root + "Meshes/" + garment.name + ".asset");
                        target.sharedMaterials = high[0].sharedMaterials; target.bones = body.bones; target.rootBone = body.rootBone; target.localBounds = body.localBounds; target.updateWhenOffscreen = body.updateWhenOffscreen;
                        File.WriteAllText("MeshyPreviewEvidence/S3B/" + garment.name + "-TRANSFER.json", JsonUtility.ToJson(metrics, true) + "\n");
                    }
                    finally { UnityEngine.Object.DestroyImmediate(source); }
                }
                // Только производные mesh. BodyBase сохраняет голову/кисти; старый outfit — отдельные fallback skins.
                var excluded = c.garments.SelectMany(g => g.basePrefixes).Concat(c.removeBakedPrefixes).Concat(c.maskLegacyFace?new[]{"MI_fac_20_00_a"}:Array.Empty<string>()).ToArray();
                foreach (var garment in c.garments)
                {
                    var fallback = new GameObject(garment.fallbackName).AddComponent<SkinnedMeshRenderer>(); fallback.transform.SetParent(body.transform.parent, false);
                    fallback.transform.localPosition = body.transform.localPosition; fallback.transform.localRotation = body.transform.localRotation; fallback.transform.localScale = body.transform.localScale;
                    fallback.sharedMesh = SaveMesh(Subset(sourceMesh, body.sharedMaterials, garment.basePrefixes, false), Root + "Meshes/" + garment.fallbackName + ".asset");
                    fallback.sharedMaterials = body.sharedMaterials; fallback.bones = body.bones; fallback.rootBone = body.rootBone; fallback.localBounds = body.localBounds;
                }
                body.sharedMesh = SaveMesh(Subset(sourceMesh, body.sharedMaterials, excluded, true), Root + "Meshes/BodyBase.asset");
                body.name = "BodyBase";
                // Вернуть авторскую calibration после вычисления bindposes; это не анимационный frame.
                foreach (var pose in calibration) { pose.transform.localPosition = pose.position; pose.transform.localRotation = pose.rotation; pose.transform.localScale = pose.scale; }
                if (model.GetComponentsInChildren<SkinnedMeshRenderer>(true)[0] != body || model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Any(s => !s.sharedMesh.isReadable)) throw new InvalidOperationException("S3B_READABLE_FIRST_BODY_CONTRACT");
                Directory.CreateDirectory(Path.GetDirectoryName(c.bodyPrefab)); AssetDatabase.Refresh();
                if (PrefabUtility.SaveAsPrefabAsset(model, c.bodyPrefab) == null) throw new IOException("S3B_BODY_SAVE");
                var sourceProfile = AssetDatabase.LoadAssetAtPath<CharacterPresentationProfile>(c.sourceProfile);
                var profile = UnityEngine.Object.Instantiate(sourceProfile); profile.name = "FirstServerMaleMeshyS3B"; profile.modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(c.bodyPrefab);
                if (AssetDatabase.LoadMainAssetAtPath(c.profileAsset) == null) AssetDatabase.CreateAsset(profile, c.profileAsset);
                else { EditorUtility.CopySerialized(profile, AssetDatabase.LoadMainAssetAtPath(c.profileAsset)); UnityEngine.Object.DestroyImmediate(profile); }
                AssetDatabase.SaveAssets();
            }
            finally { EditorSceneManager.ClosePreviewScene(preview); }
        }
        static Mesh SaveMesh(Mesh mesh, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)); AssetDatabase.Refresh(); var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            EditorUtility.CopySerialized(mesh, existing); UnityEngine.Object.DestroyImmediate(mesh); return existing;
        }
        static Mesh Subset(Mesh source, Material[] materials, string[] prefixes, bool invert)
        {
            var mesh = UnityEngine.Object.Instantiate(source);
            for (int slot = 0; slot < source.subMeshCount; slot++) if (Matches(materials[slot].name, prefixes) == invert) mesh.SetTriangles(Array.Empty<int>(), slot, false);
            mesh.UploadMeshData(false);var compact=S3BSubsetCompactor.Compact(mesh);UnityEngine.Object.DestroyImmediate(mesh);return compact;
        }

        public static void BuildEquipmentWrappers()
        {
            var c = Read(); var preview = EditorSceneManager.NewPreviewScene();
            try { foreach (var item in c.equipment)
            {
                var wrapper = new GameObject(item.templateName); SceneManager.MoveGameObjectToScene(wrapper, preview);
                try
                {
                    var pose = new GameObject("GeometryPose").transform; pose.SetParent(wrapper.transform, false); pose.localPosition = item.position; pose.localRotation = Quaternion.Euler(item.euler); pose.localScale = item.scale;
                    var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(item.visualPrefab), pose);
                    PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                    foreach (var group in visual.GetComponentsInChildren<LODGroup>(true)) UnityEngine.Object.DestroyImmediate(group);
                    foreach (var node in visual.GetComponentsInChildren<Transform>(true).Where(t => t.name.EndsWith("_LOD2", StringComparison.Ordinal)).ToArray()) if (node != null) UnityEngine.Object.DestroyImmediate(node.gameObject);
                    var renderers = visual.GetComponentsInChildren<MeshRenderer>(true); var low = renderers.Where(r => InLod(r.transform, "_LOD1")).ToArray(); var high = renderers.Where(r => InLod(r.transform, "_LOD0")).ToArray();
                    if (high.Length == 0 || low.Length == 0 || high.Length + low.Length != renderers.Length || visual.GetComponentsInChildren<Collider>(true).Length != 0 || visual.GetComponentsInChildren<MonoBehaviour>(true).Length != 0) throw new InvalidOperationException("S3B_EQUIPPED_TWO_STATIC_LODS_ONLY");
                    var lod = wrapper.AddComponent<LODGroup>(); lod.SetLODs(new[] { new LOD(.12f, high), new LOD(.018f, low) }); lod.RecalculateBounds();
                    Directory.CreateDirectory(Path.GetDirectoryName(item.equippedPrefab)); AssetDatabase.Refresh(); if (PrefabUtility.SaveAsPrefabAsset(wrapper, item.equippedPrefab) == null) throw new IOException("S3B_EQUIPPED_SAVE");
                }
                finally { UnityEngine.Object.DestroyImmediate(wrapper); }
            } } finally { EditorSceneManager.ClosePreviewScene(preview); }
        }
        static bool InLod(Transform node, string suffix) { for(var t=node;t!=null;t=t.parent)if(t.name.EndsWith(suffix,StringComparison.Ordinal))return true;return false; }

        public static void BuildIcons()
        {
            var c = Read(); if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) throw new InvalidOperationException("S3B_ICON_GRAPHICS_REQUIRED");
            string[] templates = { "Torso", "Pants", "Boots", "ArmorVest", "Helmet" };
            if (c.icons.Length != 5 || templates.Any(t => c.icons.Count(i => i.templateName == t) != 1)) throw new InvalidOperationException("S3B_FIVE_EXISTING_ICON_TEMPLATES");
            Directory.CreateDirectory("MeshyPreviewEvidence/S3B");
            foreach (var spec in c.icons)
            {
                string output = "Assets/Resources/DevGameItems/" + spec.templateName + ".png", metaHash = Hash(output + ".meta");
                var preview = EditorSceneManager.NewPreviewScene(); RenderTexture target = null; Texture2D pixels = null; var old = RenderTexture.active;
                try
                {
                    var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(spec.visualPrefab), preview);
                    foreach (var group in model.GetComponentsInChildren<LODGroup>(true)) group.ForceLOD(0);
                    var high = model.GetComponentsInChildren<Renderer>(true).Where(r => InLod(r.transform, "_LOD0")).ToArray();
                    if (high.Length == 0) throw new InvalidOperationException("S3B_ICON_LOD0");
                    var bounds = high[0].bounds; foreach (var r in high.Skip(1)) bounds.Encapsulate(r.bounds);
                    var go = new GameObject("Icon camera"); SceneManager.MoveGameObjectToScene(go, preview); var camera = go.AddComponent<Camera>(); camera.scene = preview; camera.orthographic = true;
                    camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.08f,.095f,.11f,0); camera.nearClipPlane = .01f; camera.farClipPlane = 20;
                    camera.transform.rotation = Quaternion.Euler(spec.viewEuler); camera.transform.position = bounds.center - camera.transform.forward * 3;
                    float extent = 0; foreach(int x in new[]{-1,1})foreach(int y in new[]{-1,1})foreach(int z in new[]{-1,1}) { var corner = camera.transform.InverseTransformVector(Vector3.Scale(bounds.extents,new Vector3(x,y,z))); extent=Mathf.Max(extent,Mathf.Abs(corner.x),Mathf.Abs(corner.y)); }
                    camera.orthographicSize = Mathf.Max(.03f,extent*1.13f); camera.aspect = 1;
                    for(int i=0;i<2;i++){var lightObject=new GameObject("Icon light");SceneManager.MoveGameObjectToScene(lightObject,preview);var light=lightObject.AddComponent<Light>();light.type=LightType.Directional;light.intensity=i==0?1.25f:.65f;light.shadows=LightShadows.None;light.transform.rotation=camera.transform.rotation*Quaternion.Euler(i==0?new Vector3(30,-30,0):new Vector3(-10,125,0));}
                    target = new RenderTexture(512,512,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){antiAliasing=4};target.Create();camera.targetTexture=target;camera.aspect=1;
                    float s=camera.orthographicSize;camera.projectionMatrix=Matrix4x4.Ortho(-s,s,-s,s,.01f,20);camera.Render();RenderTexture.active=target;
                    pixels=new Texture2D(512,512,TextureFormat.RGBA32,false,false);pixels.ReadPixels(new Rect(0,0,512,512),0,0);pixels.Apply();var bytes=pixels.EncodeToPNG();
                    File.WriteAllBytes(output,bytes);File.WriteAllBytes("MeshyPreviewEvidence/S3B/ICON-"+spec.templateName+".png",bytes);AssetDatabase.ImportAsset(output,ImportAssetOptions.ForceSynchronousImport);
                    if(Hash(output+".meta")!=metaHash)throw new InvalidOperationException("S3B_ICON_META_CHANGED "+output);
                }
                finally {RenderTexture.active=old;if(target!=null){target.Release();UnityEngine.Object.DestroyImmediate(target);}if(pixels!=null)UnityEngine.Object.DestroyImmediate(pixels);EditorSceneManager.ClosePreviewScene(preview);}
            }
        }

        static void CounterBox(Transform parent,string name,Vector3 position,Vector3 scale,Material material){var box=GameObject.CreatePrimitive(PrimitiveType.Cube);box.name=name;UnityEngine.Object.DestroyImmediate(box.GetComponent<Collider>());box.transform.SetParent(parent,false);box.transform.localPosition=position;box.transform.localScale=scale;box.GetComponent<Renderer>().sharedMaterial=material;}
        public static void FinalizeSceneAndContract()
        {
            var c=Read();var model=PrefabUtility.LoadPrefabContents(c.bodyPrefab);try{var body=model.GetComponentsInChildren<SkinnedMeshRenderer>(true)[0];foreach(var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))if(skin.name.StartsWith("Meshy",StringComparison.Ordinal))skin.localBounds=body.localBounds;PrefabUtility.SaveAsPrefabAsset(model,c.bodyPrefab);}finally{PrefabUtility.UnloadPrefabContents(model);}
            AssembleScene();S3MeshySceneContractAudit.RunS3B();
        }
        public static void AddLateDisplay()
        {
            var c=Read();var scene=EditorSceneManager.OpenScene(c.outputScene,OpenSceneMode.Single);var display=scene.GetRootGameObjects().Single(o=>o.name=="Товары торговца");if(display.transform.Find("Полевые брюки")!=null)throw new InvalidOperationException("S3B_LATE_ALREADY_APPLIED");
            var prop=c.props.Single(p=>p.name=="Полевые брюки");var item=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(prop.visualPrefab),display.transform);item.name=prop.name;item.transform.localPosition=prop.position;item.transform.localRotation=Quaternion.Euler(prop.euler);item.transform.localScale=prop.scale;
            if(item.GetComponentsInChildren<Collider>(true).Length!=0||item.GetComponentsInChildren<MonoBehaviour>(true).Length!=0)throw new InvalidOperationException("S3B_LATE_DISPLAY_ONLY");
            string path=Root+"Materials/DisplayHanger.mat";var material=AssetDatabase.LoadAssetAtPath<Material>(path);if(material==null){material=new Material(Shader.Find("Standard")){color=new Color(.07f,.08f,.09f)};material.SetFloat("_Metallic",.5f);material.SetFloat("_Glossiness",.35f);AssetDatabase.CreateAsset(material,path);}
            CounterBox(display.transform,"Вешалка",new Vector3(3.35f,.60f,-.30f),new Vector3(.035f,1.2f,.035f),material);CounterBox(display.transform,"Перекладина",new Vector3(3.35f,1.20f,-.24f),new Vector3(.64f,.025f,.025f),material);CounterBox(display.transform,"Основание",new Vector3(3.35f,.025f,-.30f),new Vector3(.75f,.05f,.5f),material);
            CounterBox(display.transform,"Зажим",new Vector3(3.12f,1.185f,-.19f),new Vector3(.025f,.05f,.10f),material);CounterBox(display.transform,"Зажим",new Vector3(3.58f,1.185f,-.19f),new Vector3(.025f,.05f,.10f),material);
            if(!EditorSceneManager.SaveScene(scene,c.outputScene))throw new IOException("S3B_LATE_SCENE_SAVE");AssetDatabase.SaveAssets();
        }
        public static void AssembleScene()
        {
            var c = Read(); if (File.Exists(c.outputScene)) throw new IOException("S3B_NEW_DERIVATIVE_EXISTS");
            string originalHash = Hash(c.sourceScene), playerMetaHash = Hash(c.playerPrefab + ".meta"), playerBeforeText=File.ReadAllText(c.playerPrefab);
            var player = PrefabUtility.LoadPrefabContents(c.playerPrefab);
            try
            {
                var before = player.GetComponents<Unity.Netcode.NetworkBehaviour>().Select(n => n.GetType().FullName).ToArray();
                var remote = player.GetComponent<RemoteCharacterPresentation>(); remote.profile = AssetDatabase.LoadAssetAtPath<CharacterPresentationProfile>(c.profileAsset);
                if (remote.profile == null) throw new InvalidOperationException("S3B_DERIVED_PROFILE_REQUIRED");
                if (!before.SequenceEqual(player.GetComponents<Unity.Netcode.NetworkBehaviour>().Select(n => n.GetType().FullName))) throw new InvalidOperationException("S3B_NETWORK_ORDER_CHANGED");
                // Сохраняем толькооднуссылкупрофиля: SavePrefab сериализуетлишниеNGO NetworkList defaults.
                if(System.Text.RegularExpressions.Regex.Matches(playerBeforeText,@"(?m)^  profile:.*$").Count!=1)throw new InvalidOperationException("S3B_SINGLE_PROFILE_FIELD_REQUIRED");
            }
            finally { PrefabUtility.UnloadPrefabContents(player); }
            string reference="  profile: {fileID: 11400000, guid: "+AssetDatabase.AssetPathToGUID(c.profileAsset)+", type: 2}";File.WriteAllText(c.playerPrefab,System.Text.RegularExpressions.Regex.Replace(playerBeforeText,@"(?m)^  profile:.*$",reference));AssetDatabase.ImportAsset(c.playerPrefab,ImportAssetOptions.ForceSynchronousImport);
            var author = EditorSceneManager.OpenScene(c.sourceScene, OpenSceneMode.Single);
            if (!EditorSceneManager.SaveScene(author, c.outputScene, true)) throw new IOException("S3B_SCENE_COPY");
            var scene = EditorSceneManager.OpenScene(c.outputScene, OpenSceneMode.Single); var game = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<S1Game>(true)).Single();
            var presentation = game.GetComponent<S2PresentationController>(); presentation.CharacterTemplate = AssetDatabase.LoadAssetAtPath<GameObject>(c.bodyPrefab);
            presentation.ArmorVest = AssetDatabase.LoadAssetAtPath<GameObject>(c.equipment.Single(e => e.templateName == "ArmorVest").equippedPrefab);
            presentation.Helmet = AssetDatabase.LoadAssetAtPath<GameObject>(c.equipment.Single(e => e.templateName == "Helmet").equippedPrefab);
            var display = new GameObject("Товары торговца"); SceneManager.MoveGameObjectToScene(display, scene); display.transform.position = game.trader.position;
            string counterPath=Root+"Materials/DisplayCounter.mat";Directory.CreateDirectory(Path.GetDirectoryName(counterPath));AssetDatabase.Refresh();var counterMaterial=AssetDatabase.LoadAssetAtPath<Material>(counterPath);if(counterMaterial==null){counterMaterial=new Material(Shader.Find("Standard")){color=new Color(.17f,.12f,.08f)};counterMaterial.SetFloat("_Glossiness",.18f);AssetDatabase.CreateAsset(counterMaterial,counterPath);}CounterBox(display.transform,"Прилавок",new Vector3(1.6f,.82f,0),new Vector3(2.4f,.08f,.8f),counterMaterial);CounterBox(display.transform,"Опора",new Vector3(.6f,.4f,0),new Vector3(.08f,.8f,.7f),counterMaterial);CounterBox(display.transform,"Опора",new Vector3(2.6f,.4f,0),new Vector3(.08f,.8f,.7f),counterMaterial);
            foreach (var prop in c.props)
            {
                var item = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(prop.visualPrefab), display.transform); item.name = prop.name;
                item.transform.localPosition = prop.position; item.transform.localRotation = Quaternion.Euler(prop.euler); item.transform.localScale = prop.scale;
                if (item.GetComponentsInChildren<Collider>(true).Length != 0 || item.GetComponentsInChildren<MonoBehaviour>(true).Length != 0) throw new InvalidOperationException("S3B_DISPLAY_ONLY_PROP_CONTRACT");
            }
            EditorUtility.SetDirty(presentation); if (!EditorSceneManager.SaveScene(scene, c.outputScene)) throw new IOException("S3B_SCENE_SAVE");
            if (Hash(c.sourceScene) != originalHash || Hash(c.playerPrefab + ".meta") != playerMetaHash) throw new InvalidOperationException("S3B_SOURCE_OR_PLAYER_GUID_CHANGED");
            AssetDatabase.SaveAssets();
        }
    }
}
