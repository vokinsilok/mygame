using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using DevGame.S1;
using DevGame.S1.Zone;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace DevGame.S4.ContentAuthoring
{
    // Только явный вызов. Нет InitializeOnLoad/Postprocessor/world-seed;
    // SaveScene допустим лишь для нового собственного scratch, не авторской сцены.
    public static partial class S4ActorVehicleCreateNew
    {
        public const string Output="Assets/DevGame/S4/Content/ActorsVehicles/v5";
        public const string FrozenManifestSha="8e5e7fe774a9aecd563d9e31d6406a5d4170e66beaf25dd3f3d4a78c809c7a87";
        const string MaterialsSha="be341c1365f30a80c397390e9a6940ede1cdc05147de3dc3cf116c68bcf76544";
        const string ShaderPath="Assets/DevGame/S4/ActorsVehiclesBinding/Shaders/S4PopulationPbrDither.shader";
        const int QueryLayer=0;
        static string repo,source;
        static JObject manifest;
        static Dictionary<string,Material> materials;
        static Dictionary<string,JObject> rows;
        static Scene authoringScene;
        static readonly string[] Clips={"Idle","Walk","Run","Attack","Death"};

        [MenuItem("DevGame/S4/Actors and vehicles/CreateNew frozen v1")]
        public static void CreateNew()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("S4_BIND_EDITOR_ONLY");
            repo=FindRepo();source=Path.Combine(repo,"assets-source/s4/actors-and-vehicles");
            if(Directory.Exists(Full(Output))||File.Exists(Full(Output)+".meta")||AssetDatabase.IsValidFolder(Output))throw new InvalidOperationException("S4_BIND_OUTPUT_ALREADY_EXISTS:"+Output);
            if(GraphicsSettings.currentRenderPipeline!=null)throw new InvalidOperationException("S4_BIND_BUILTIN_RENDERER_REQUIRED");
            Pin(Path.Combine(source,"MANIFEST.json"),FrozenManifestSha);Pin(Path.Combine(source,"MATERIALS.json"),MaterialsSha);
            manifest=JObject.Parse(File.ReadAllText(Path.Combine(source,"MANIFEST.json")));
            var index=(JObject)manifest["files_index"];
            // Все входы проверяются до первой записи; BLEND читается только для SHA, не импортируется.
            foreach(var p in index.Properties())Pin(SourcePath(p.Name),p.Value.Value<string>());
            rows=((JArray)manifest["assets"]).Cast<JObject>().ToDictionary(Key,StringComparer.Ordinal);
            if(rows.Count!=25||rows.Values.Count(x=>S(x,"kind")=="actor")!=16||rows.Values.Count(x=>S(x,"kind")=="vehicle")!=9)throw new InvalidDataException("S4_BIND_MATRIX25_REQUIRED");
            if(!new HashSet<string>(ZonePopulationProfiles.Create().Keys).SetEquals(rows.Values.Where(x=>S(x,"kind")=="actor").Select(Key)))throw new InvalidDataException("S4_BIND_PROFILE_MATRIX_CHANGED");
            VerifyContractPins();
            RequireInitialPartsContract();
            var shader=AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            if(shader==null||ShaderUtil.ShaderHasError(shader))throw new InvalidOperationException("S4_BIND_SHADER_REQUIRED:"+ShaderPath);
            Scene entry=OpenSavedEntry();
            Directory.CreateDirectory(Full(Output));
            WriteJson(Output+"/BUILDING.json",new JObject{{"sourceManifestSha256",FrozenManifestSha},{"status","Создание начато; это ещё не готовый набор"}});
            try
            {
                // Startup untitled сначала заменён сохранённым Root-owned S4 entry.
                // Scratch сразу сохраняется только в новом собственном output:
                // Unity не допускает следующий additive import при unnamed scene.
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                authoringScene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
                try
                {
                string scratch=Output+"/_AuthoringScratch.unity";
                if(File.Exists(Full(scratch))||!EditorSceneManager.SaveScene(authoringScene,scratch,false))throw new IOException("S4_BIND_NEW_OWNED_SCRATCH_SAVE");
                SceneManager.SetActiveScene(authoringScene);
                if(!authoringScene.IsValid()||!authoringScene.isLoaded||SceneManager.GetActiveScene()!=authoringScene)
                    throw new InvalidOperationException("S4_BIND_TEMP_SCENE_ACTIVE:"+authoringScene.handle+":"+SceneManager.GetActiveScene().handle);
                CopyInputs(index);
                materials=CreateMaterials(shader);
                var roles=new JArray();var vehicles=new JArray();
                foreach(var row in rows.Values.OrderByDescending(r=>Key(r)=="zombified-stalker").ThenBy(Key,StringComparer.Ordinal))
                {
                    bool actor=S(row,"kind")=="actor";
                    string model=Output+"/Models/"+Key(row)+".fbx";
                    ImportModel(model,row,actor);
                    JObject result=actor?CreatePopulation(model,row):CreateVehicle(model,row);
                    if(actor)roles.Add(result);else vehicles.Add(result);
                }
                var bindings=new JObject{{"schema","devgame.s4.actor-vehicle-bindings.v1"},{"sourceManifestSha256",FrozenManifestSha},{"requiredPopulationOpaqueLayerMask",1<<QueryLayer},{"population",roles},{"vehicles",vehicles},{"status","Создано Editor; реальные игра/физика/art-T4 не проверены"},{"worldSeeded",false},{"authorSceneSaved",false},{"ownedScratchSaved",scratch},{"entrySceneReadOnly",entry.path}};
                WriteJson(Output+"/binding-index.json",bindings);
                AssetDatabase.SaveAssets();AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                WriteJson(Output+"/BINDING_COMPLETE.json",new JObject{{"sourceManifestSha256",FrozenManifestSha},{"roles",roles.Count},{"models",vehicles.Count},{"indexSha256",Hash(Full(Output+"/binding-index.json"))},{"status","Editor command завершён; не game/art PASS"}});
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                Debug.Log("S4_BIND_CREATED_NEW25:"+Output);
                }
                finally
                {
                    if(entry.IsValid()&&entry.isLoaded)SceneManager.SetActiveScene(entry);
                    if(authoringScene.IsValid())EditorSceneManager.CloseScene(authoringScene,true);
                }
            }
            catch(Exception e)
            {
                WriteJson(Output+"/BINDING_FAILED.json",new JObject{{"sourceManifestSha256",FrozenManifestSha},{"exception",e.GetType().Name},{"message",e.Message},{"status","Частичный новый output сохранён для разбора; не перезаписывается"}});
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);throw;
            }
        }

        static void CopyInputs(JObject index)
        {
            foreach(var row in rows.Values)
            {
                string src=SourcePath(S((JObject)row["files"],"fbx"));
                CopyNew(src,Output+"/Models/"+Key(row)+".fbx");
            }
            var defs=(JObject)JObject.Parse(File.ReadAllText(Path.Combine(source,"MATERIALS.json")))["materials"];
            var texturePaths=new HashSet<string>(StringComparer.Ordinal);
            foreach(var def in defs.Properties())foreach(var tex in ((JObject)def.Value["textures"]).Properties())texturePaths.Add(NormalizeSourceRelative(tex.Value.Value<string>()));
            foreach(string path in texturePaths.OrderBy(x=>x,StringComparer.Ordinal))
            {
                if(!path.StartsWith("materials/",StringComparison.Ordinal)||!path.EndsWith(".png",StringComparison.OrdinalIgnoreCase)||index[path]==null)throw new InvalidDataException("S4_BIND_TEXTURE_NOT_PINNED:"+path);
                CopyNew(SourcePath(path),Output+"/Textures/"+path.Substring("materials/".Length));
            }
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        }
        static Dictionary<string,Material> CreateMaterials(Shader shader)
        {
            var result=new Dictionary<string,Material>(StringComparer.Ordinal);
            var defs=(JObject)JObject.Parse(File.ReadAllText(Path.Combine(source,"MATERIALS.json")))["materials"];
            foreach(var prop in defs.Properties().OrderBy(p=>p.Name,StringComparer.Ordinal))
            {
                var def=(JObject)prop.Value;var textures=(JObject)def["textures"];
                string basePath=TexturePath(textures,"BaseColor"),normalPath=TexturePath(textures,"NormalGL"),roughPath=TexturePath(textures,"Roughness"),metalPath=TexturePath(textures,"Metallic");
                var material=new Material(shader){name=prop.Name};
                float alpha=F(def,"alpha");material.SetFloat("_PopulationOpacity",1);material.SetFloat("_SurfaceAlpha",alpha);
                material.SetFloat("_Metallic",1);material.SetFloat("_Glossiness",1);material.SetFloat("_BumpScale",normalPath==null?0:.65f);
                if(basePath!=null){material.SetTexture("_MainTex",ImportTexture(basePath,true,false));material.SetColor("_Color",Color.white);}
                else
                {
                    var c=(JArray)def["base_colour_rgba"];material.SetColor("_Color",new Color((float)c[0],(float)c[1],(float)c[2],1));
                }
                if(normalPath!=null)material.SetTexture("_BumpMap",ImportTexture(normalPath,false,true));
                var rough=roughPath==null?null:ImportTexture(roughPath,false,false,true);
                var metal=metalPath==null?null:ImportTexture(metalPath,false,false,true);
                int width=Mathf.Max(1,rough!=null?rough.width:1,metal!=null?metal.width:1),height=Mathf.Max(1,rough!=null?rough.height:1,metal!=null?metal.height:1);
                var packed=new Texture2D(width,height,TextureFormat.RGBA32,false,true);
                var pixels=new Color32[width*height];
                for(int y=0;y<height;y++)for(int x=0;x<width;x++)
                {
                    float u=(x+.5f)/width,v=(y+.5f)/height;
                    float r=rough!=null?rough.GetPixelBilinear(u,v).r:F(def,"roughness");float m=metal!=null?metal.GetPixelBilinear(u,v).r:F(def,"metallic");
                    pixels[y*width+x]=new Color(Mathf.Clamp01(m),1,0,1-Mathf.Clamp01(r));
                }
                packed.SetPixels32(pixels);packed.Apply();string packedPath=Output+"/Packed/"+prop.Name+"_MetallicSmoothness.png";
                Directory.CreateDirectory(Path.GetDirectoryName(Full(packedPath)));File.WriteAllBytes(Full(packedPath),packed.EncodeToPNG());Object.DestroyImmediate(packed);
                AssetDatabase.ImportAsset(packedPath,ImportAssetOptions.ForceSynchronousImport);material.SetTexture("_MetallicGlossMap",ImportTexture(packedPath,false,false));
                material.enableInstancing=true;material.SetOverrideTag("RenderType","TransparentCutout");
                CreateAsset(material,Output+"/Materials/"+prop.Name+".mat");result.Add(prop.Name,material);
            }
            return result;
        }
        static string TexturePath(JObject textures,string semantic)
        {
            var candidates=textures.Properties().Where(p=>p.Name==semantic||p.Name.EndsWith("_"+semantic,StringComparison.Ordinal)).ToArray();
            if(candidates.Length>1)throw new InvalidDataException("S4_BIND_AMBIGUOUS_TEXTURE:"+semantic);
            if(candidates.Length==0)return null;
            string relative=NormalizeSourceRelative(candidates[0].Value.Value<string>());
            if(!relative.StartsWith("materials/",StringComparison.Ordinal))throw new InvalidDataException("S4_BIND_TEXTURE_PATH:"+relative);
            return Output+"/Textures/"+relative.Substring("materials/".Length);
        }
        static Texture2D ImportTexture(string path,bool srgb,bool normal,bool readable=false)
        {
            var importer=AssetImporter.GetAtPath(path) as TextureImporter;if(importer==null)throw new InvalidDataException("S4_BIND_TEXTURE_MISSING:"+path);
            importer.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;importer.sRGBTexture=srgb;
            importer.convertToNormalmap=false;importer.isReadable=readable;importer.mipmapEnabled=true;importer.wrapMode=TextureWrapMode.Repeat;
            importer.textureCompression=TextureImporterCompression.Uncompressed;importer.maxTextureSize=2048;importer.SaveAndReimport();
            var result=AssetDatabase.LoadAssetAtPath<Texture2D>(path);if(result==null)throw new InvalidDataException("S4_BIND_TEXTURE_LOAD:"+path);return result;
        }
        static void ImportModel(string path,JObject row,bool actor)
        {
            var importer=AssetImporter.GetAtPath(path) as ModelImporter;if(importer==null)throw new InvalidDataException("S4_BIND_FBX_IMPORTER:"+path);
            importer.globalScale=1;importer.useFileScale=true;importer.bakeAxisConversion=true;importer.preserveHierarchy=true;
            importer.isReadable=true;importer.optimizeGameObjects=false;importer.meshCompression=ModelImporterMeshCompression.Off;
            importer.skinWeights=ModelImporterSkinWeights.Custom;importer.maxBonesPerVertex=4;importer.minBoneWeight=.001f;
            importer.importNormals=ModelImporterNormals.Import;importer.importTangents=ModelImporterTangents.CalculateMikk;
            importer.materialImportMode=ModelImporterMaterialImportMode.ImportStandard;
            importer.materialLocation=ModelImporterMaterialLocation.InPrefab;importer.addCollider=false;
            importer.importAnimation=actor;importer.animationType=actor?ModelImporterAnimationType.Generic:ModelImporterAnimationType.None;
            importer.animationCompression=ModelImporterAnimationCompression.Off;
            if(actor){importer.avatarSetup=ModelImporterAvatarSetup.CreateFromThisModel;importer.motionNodeName="Root";}
            importer.SaveAndReimport();
            if(actor)ImportActualClips(path,row);
        }
        static GameObject NewVisual(string path,JObject row,out GameObject visual)
        {
            var model=AssetDatabase.LoadAssetAtPath<GameObject>(path);if(model==null)throw new InvalidDataException("S4_BIND_MODEL_MISSING:"+path);
            var root=new GameObject(Key(row));root.layer=QueryLayer;
            try
            {
                visual=(GameObject)PrefabUtility.InstantiatePrefab(model,root.transform);visual.name="Visual";
                PrefabUtility.UnpackPrefabInstance(visual,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
                if(visual.transform.localPosition.magnitude>.0001f||Quaternion.Angle(visual.transform.localRotation,Quaternion.identity)>.01f||(visual.transform.localScale-Vector3.one).magnitude>.0001f)throw new InvalidDataException("S4_BIND_AXIS_SCALE_NOT_IDENTITY:"+Key(row));
                foreach(var t in visual.GetComponentsInChildren<Transform>(true)){t.gameObject.layer=QueryLayer;t.gameObject.SetActive(true);}
                foreach(var group in visual.GetComponentsInChildren<LODGroup>(true))Object.DestroyImmediate(group);
                foreach(var renderer in visual.GetComponentsInChildren<Renderer>(true))
                {
                    var assigned=renderer.sharedMaterials;if(assigned.Length==0)throw new InvalidDataException("S4_BIND_MATERIAL_SLOTS:"+renderer.name);
                    for(int i=0;i<assigned.Length;i++)
                    {
                        if(assigned[i]==null||!materials.TryGetValue(assigned[i].name,out var replacement))throw new InvalidDataException("S4_BIND_UNMAPPED_MATERIAL:"+renderer.name+":"+(assigned[i]==null?"null":assigned[i].name));
                        assigned[i]=replacement;
                    }
                    renderer.sharedMaterials=assigned;renderer.enabled=true;renderer.shadowCastingMode=ShadowCastingMode.On;renderer.receiveShadows=true;
                }
                NormalizeCoordinateBasis(root,visual,row);
                CreateLOD(root,visual,row);root.AddComponent<NetworkObject>();return root;
            }
            catch{Object.DestroyImmediate(root);throw;}
        }
        static void CreateLOD(GameObject root,GameObject visual,JObject row)
        {
            var remaining=new HashSet<Renderer>(visual.GetComponentsInChildren<Renderer>(true));var lods=new List<LOD>();var measured=new JArray();
            foreach(JObject lod in (JArray)row["lods"])
            {
                var renderers=new List<Renderer>();foreach(string name in ((JArray)lod["meshes"]).Values<string>())
                {
                    var candidates=remaining.Where(r=>r.name==name).ToArray();if(candidates.Length!=1)throw new InvalidDataException("S4_BIND_LOD_MESH_EXACT:"+Key(row)+":"+name);
                    renderers.Add(candidates[0]);remaining.Remove(candidates[0]);
                }
                Bounds actual=RendererBounds(root.transform,renderers);var expected=(JObject)lod["bounds_unity_m"];
                MatchBounds(Key(row)+"/LOD"+I(lod,"level"),actual,expected);
                measured.Add(new JObject{{"level",I(lod,"level")},{"actualMinMetres",Vec(actual.min)},{"actualMaxMetres",Vec(actual.max)},{"actualSizeMetres",Vec(actual.size)},{"sourceBounds",expected.DeepClone()},{"renderers",new JArray(renderers.Select(r=>Relative(root.transform,r.transform)))}});
                lods.Add(new LOD(F(lod,"screen_relative_transition_height"),renderers.ToArray()));
            }
            if(remaining.Count!=0||lods.Count!=3)throw new InvalidDataException("S4_BIND_STRAY_RENDERERS:"+Key(row));
            var group=root.AddComponent<LODGroup>();group.fadeMode=LODFadeMode.None;group.SetLODs(lods.ToArray());group.RecalculateBounds();
            WriteJson(Output+"/Inspection/"+Key(row)+"-bounds.json",new JObject{{"maximumAllowedRelativeError",.01f},{"visualRootLocalScale",Vec(visual.transform.localScale)},{"visualRootRotationErrorDegrees",Quaternion.Angle(visual.transform.localRotation,Quaternion.identity)},{"lods",measured}});
        }
        static Bounds RendererBounds(Transform root,IEnumerable<Renderer> renderers)
        {
            bool have=false;Bounds result=default;
            foreach(var renderer in renderers)
            {
                Mesh mesh=null;bool temporary=false;
                // При reflected ancestor Unity BakeMesh(false) исключает знак inherited scale.
                // skin20 сравнил оба режима с независимым bones*bindposes: true+full matrix совпадает.
                if(renderer is SkinnedMeshRenderer skinned){mesh=new Mesh();skinned.BakeMesh(mesh,renderer.transform.localToWorldMatrix.determinant<0);temporary=true;}
                else if(renderer.TryGetComponent<MeshFilter>(out var filter))mesh=filter.sharedMesh;
                if(mesh==null)throw new InvalidDataException("S4_BIND_RENDERER_MESH:"+renderer.name);
                foreach(var v in mesh.vertices){Vector3 p=root.InverseTransformPoint(renderer.transform.TransformPoint(v));if(have)result.Encapsulate(p);else{result=new Bounds(p,Vector3.zero);have=true;}}
                if(temporary)Object.DestroyImmediate(mesh);
            }
            if(!have)throw new InvalidDataException("S4_BIND_EMPTY_BOUNDS");return result;
        }
        static void MatchBounds(string key,Bounds actual,JObject expected)
        {
            Vector3 min=V(expected["min"]),max=V(expected["max"]),size=V(expected["size"]);
            for(int a=0;a<3;a++)if(Mathf.Abs(actual.min[a]-min[a])>Mathf.Max(.0001f,size[a]*.01f)||Mathf.Abs(actual.max[a]-max[a])>Mathf.Max(.0001f,size[a]*.01f))throw new InvalidDataException("S4_BIND_BOUNDS_OVER_1_PERCENT:"+key+":"+actual+":"+expected.ToString(Formatting.None));
        }
        static Transform Find(Transform root,string name)
        {
            var all=root.GetComponentsInChildren<Transform>(true).Where(t=>t.name==name).ToArray();if(all.Length!=1)throw new InvalidDataException("S4_BIND_TRANSFORM_EXACT:"+name+":"+all.Length);return all[0];
        }
        static string Relative(Transform root,Transform value)=>AnimationUtility.CalculateTransformPath(value,root);
        static GameObject SavePrefab(GameObject root,string folder)
        {
            string path=Output+"/Prefabs/"+folder+"/"+root.name+".prefab";Directory.CreateDirectory(Path.GetDirectoryName(Full(path)));AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            if(AssetDatabase.LoadAssetAtPath<Object>(path)!=null||File.Exists(Full(path)))throw new IOException("S4_BIND_PREFAB_EXISTS:"+path);
            var prefab=PrefabUtility.SaveAsPrefabAsset(root,path);if(prefab==null)throw new IOException("S4_BIND_PREFAB_SAVE:"+path);return prefab;
        }
        static void CreateAsset(Object asset,string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Full(path)));AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            if(File.Exists(Full(path))||AssetDatabase.LoadAssetAtPath<Object>(path)!=null)throw new IOException("S4_BIND_ASSET_EXISTS:"+path);AssetDatabase.CreateAsset(asset,path);
        }
        static string FindRepo()
        {
            var dir=new DirectoryInfo(Application.dataPath);for(int n=0;dir!=null&&n<9;n++,dir=dir.Parent)if(File.Exists(Path.Combine(dir.FullName,"CURRENT.md"))&&Directory.Exists(Path.Combine(dir.FullName,"assets-source/s4/actors-and-vehicles")))return dir.FullName;
            throw new DirectoryNotFoundException("S4_BIND_REPOSITORY_ROOT_REQUIRED");
        }
        static Scene OpenSavedEntry()
        {
            for(int i=0;i<SceneManager.sceneCount;i++)
            {
                var loaded=SceneManager.GetSceneAt(i);
                if(loaded.isDirty)throw new InvalidOperationException("S4_BIND_DIRTY_SCENE_NOT_SAVED:"+loaded.path);
                if(string.IsNullOrEmpty(loaded.path)&&loaded.rootCount>0&&!Application.isBatchMode)throw new InvalidOperationException("S4_BIND_OPEN_SAVED_S4_ENTRY_FIRST");
            }
            string path=Environment.GetEnvironmentVariable("DEVGAME_S4_BIND_ENTRY_SCENE");
            if(string.IsNullOrWhiteSpace(path))path="Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity";
            string allowed=Full("Assets/DevGame/S4")+Path.DirectorySeparatorChar;
            if(!Full(path).StartsWith(allowed,StringComparison.Ordinal)||!path.EndsWith(".unity",StringComparison.OrdinalIgnoreCase)||!File.Exists(Full(path)))throw new InvalidDataException("S4_BIND_SAVED_ROOT_S4_ENTRY_REQUIRED:"+path);
            return EditorSceneManager.OpenScene(path,OpenSceneMode.Single);
        }
        static string Full(string asset)=>Path.GetFullPath(Path.Combine(Application.dataPath,"..",asset));
        static string SourcePath(string relative)
        {
            string p=Path.GetFullPath(Path.Combine(source,relative));if(!p.StartsWith(source+Path.DirectorySeparatorChar,StringComparison.Ordinal))throw new InvalidDataException("S4_BIND_SOURCE_ESCAPE:"+relative);return p;
        }
        static string NormalizeSourceRelative(string relative)=>SourcePath(relative).Substring(source.Length+1).Replace('\\','/');
        static void CopyNew(string src,string asset){Directory.CreateDirectory(Path.GetDirectoryName(Full(asset)));File.Copy(src,Full(asset),false);}
        static void Pin(string path,string expected){if(!File.Exists(path)||!string.Equals(Hash(path),expected,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("S4_BIND_PIN_MISMATCH:"+path);}
        static string Hash(string path){using(var sha=SHA256.Create())using(var stream=File.OpenRead(path))return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();}
        static void WriteJson(string asset,JObject value){Directory.CreateDirectory(Path.GetDirectoryName(Full(asset)));File.WriteAllText(Full(asset),value.ToString(Formatting.Indented)+"\n");}
        static string Key(JObject row)=>(string)(row["profile_key"]??row["model_id"])??throw new InvalidDataException("S4_BIND_KEY");
        static string S(JObject row,string key)=>row[key]?.Value<string>()??throw new InvalidDataException("S4_BIND_FIELD:"+key);
        static float F(JObject row,string key)=>row[key]?.Value<float>()??throw new InvalidDataException("S4_BIND_FIELD:"+key);
        static int I(JObject row,string key)=>row[key]?.Value<int>()??throw new InvalidDataException("S4_BIND_FIELD:"+key);
        static Vector3 V(JToken a){if(!(a is JArray v)||v.Count!=3)throw new InvalidDataException("S4_BIND_VECTOR");return new Vector3((float)v[0],(float)v[1],(float)v[2]);}
        static JArray Vec(Vector3 v)=>new JArray(v.x,v.y,v.z);

        static void VerifyContractPins()
        {
            // Generated file accompanies this proposed Editor package. It pins only
            // contracts read for authoring, never writes their current contents.
            const string path="Assets/DevGame/S4/ActorsVehiclesBinding/Editor/ContractPins.json";
            var data=JObject.Parse(File.ReadAllText(Full(path)));
            foreach(var p in ((JObject)data["inputs"]).Properties())
            {
                string actual=Hash(Path.Combine(repo,p.Name));
                var accepted=p.Value is JArray list?list.Values<string>().ToArray():new[]{p.Value.Value<string>()};
                if(!accepted.Contains(actual,StringComparer.OrdinalIgnoreCase))throw new InvalidDataException("S4_BIND_CONTRACT_PIN_MISMATCH:"+p.Name+":"+actual);
            }
        }
    }
}
