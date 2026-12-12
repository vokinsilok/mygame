using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace DevGame.EnvironmentFacadeR7
{
    /// <summary>Изолированный импорт утверждённого OBJ; авторские источники не пересоздаются.</summary>
    public static class FacadeR7Sample
    {
        private const string Root = "Assets/DevGame/VisualSlice/EnvironmentFacadeR7";
        private const string Model = Root + "/Content/Facade_Window_3m_r7.obj";
        private static string Output => Path.GetFullPath("../../../work/visual-slice-unity/environment-facade-r7/r1");
        private static readonly List<object> TextureChecks = new List<object>();
        private static readonly List<object> Captures = new List<object>();

        public static void Run()
        {
            try
            {
                if (EditorApplication.isPlaying) throw new InvalidOperationException("FACADE_EDIT_MODE_REQUIRED");
                if (File.Exists(Root + "/FacadeR7Sample.unity")) throw new InvalidOperationException("FACADE_SAMPLE_EXISTS");
                Directory.CreateDirectory(Root + "/Materials");
                Directory.CreateDirectory(Root + "/Lighting");
                AssetDatabase.Refresh();
                ShaderUtil.allowAsyncCompilation = false;
                var materials = Materials();
                var importer = (ModelImporter)AssetImporter.GetAtPath(Model);
                importer.globalScale = 1;
                importer.importAnimation = false;
                importer.importNormals = ModelImporterNormals.Import;
                importer.importTangents = ModelImporterTangents.CalculateMikk;
                importer.meshCompression = ModelImporterMeshCompression.Off;
                importer.isReadable = true;
                importer.generateSecondaryUV = false;
                importer.addCollider = false;
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                foreach (var pair in materials)
                    importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), pair.Key), pair.Value);
                importer.SaveAndReimport();
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Model));
                model.name = "ENV-FACADE-007_r7_actual_OBJ_scale1";
                foreach (var renderer in model.GetComponentsInChildren<Renderer>())
                {
                    renderer.sharedMaterials = renderer.sharedMaterials.Select(m => materials[m.name]).ToArray();
                    renderer.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
                }
                object geometry = Inspect(model);
                var ground = Flat("Нейтральный стенд", new Color(.27f,.29f,.27f));
                Cube("Пол стенда", new Vector3(0,-.06f,-.7f), new Vector3(14,.1f,14), ground);
                Meter();
                var sky = new Material(Shader.Find("Skybox/Procedural")) { name = "SampleProceduralSky" };
                sky.SetFloat("_SunSize",.025f); sky.SetFloat("_AtmosphereThickness",1);
                sky.SetFloat("_Exposure",1); AssetDatabase.CreateAsset(sky,Root+"/Lighting/Sky.mat");
                RenderSettings.skybox = sky;
                RenderSettings.fog = false;
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientIntensity = 1;
                RenderSettings.reflectionIntensity = .85f;
                var sun = new GameObject("Дневной направленный свет").AddComponent<Light>();
                sun.type = LightType.Directional; sun.shadows = LightShadows.Soft;
                sun.shadowBias = .035f; sun.shadowNormalBias = .15f;
                RenderSettings.sun = sun;
                var fill = new GameObject("Свет от внутреннего проёма стенда").AddComponent<Light>();
                fill.type = LightType.Point; fill.transform.position = new Vector3(.1f,1.8f,-.7f);
                fill.range = 2; fill.intensity = .6f; fill.color = new Color(.94f,.93f,.86f);
                var probe = new GameObject("Фактический geometry reflection probe").AddComponent<ReflectionProbe>();
                probe.transform.position = new Vector3(0,1.65f,.8f);
                probe.size = new Vector3(8,6,8); probe.boxProjection = true;
                probe.resolution = 256; probe.hdr = true;
                probe.clearFlags = ReflectionProbeClearFlags.Skybox;
                var camera = new GameObject("Камера образца").AddComponent<Camera>();
                camera.nearClipPlane = .03f; camera.farClipPlane = 80;
                camera.allowHDR = false; camera.allowMSAA = true;
                camera.renderingPath = RenderingPath.Forward;
                // Нейтральный фон не содержит фотографий и не скрывает геометрию интерьера.
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.31f,.34f,.36f);
                Day(sun,sky,false);
                Bake(probe,"Daylight");
                Shot(camera,"daylight-neutral-full",new Vector3(4.5f,2.5f,7.6f),new Vector3(.1f,1.45f,0),36);
                Shot(camera,"daylight-front",new Vector3(0,1.55f,6.6f),new Vector3(0,1.52f,0),35);
                Shot(camera,"daylight-quarter",new Vector3(3.4f,2.25f,4.4f),new Vector3(0,1.55f,0),38);
                Shot(camera,"daylight-detail",new Vector3(-.74f,2.05f,1.25f),new Vector3(-.44f,1.8f,.09f),34);
                Day(sun,sky,true);
                Bake(probe,"Overcast");
                Shot(camera,"overcast-front",new Vector3(0,1.55f,6.6f),new Vector3(0,1.52f,0),35);
                Shot(camera,"overcast-quarter",new Vector3(3.4f,2.25f,4.4f),new Vector3(0,1.55f,0),38);
                Day(sun,sky,false);
                BindProbe(probe,"Daylight");
                camera.transform.position = new Vector3(3.4f,2.25f,4.4f);
                camera.transform.LookAt(new Vector3(0,1.55f,0)); camera.fieldOfView = 38;
                AssetDatabase.SaveAssets();
                EditorSceneManager.SaveScene(scene,Root+"/FacadeR7Sample.unity");
                File.WriteAllText(Output+"/import-render-report.json",JsonConvert.SerializeObject(new {
                    status="actual-Unity-import-and-camera-render / independent-QA-pending / owner-approval-pending",
                    unity=Application.unityVersion,device=SystemInfo.graphicsDeviceName,api=SystemInfo.graphicsDeviceType.ToString(),
                    colorSpace=QualitySettings.activeColorSpace.ToString(),renderPipeline="Built-in Standard",geometry,
                    textures=TextureChecks,captures=Captures,materialCount=materials.Count,missingMaterialBindings=0,
                    glass="Standard mode3 premultiplied alpha0; R metallic/A smoothness; no physical refraction",
                    scale="Рейка 3м; деления 0.5м; source/import scale1; персонаж не менялся",
                    pending=new[]{"Runtime LOD","Gameplay collision","UV2","Performance budget","Standalone client/dedicated builds N/A for isolated art sample","Independent QA","Owner Unity visual approval"}
                },Formatting.Indented));
                Debug.Log("FACADE_R7_IMPORT_RENDER_PASS");
                EditorApplication.Exit(0);
            }
            catch(Exception error)
            {
                File.WriteAllText(Output+"/failure.txt",error.ToString());
                Debug.LogException(error); EditorApplication.Exit(1);
            }
        }

        private static Dictionary<string,Material> Materials()
        {
            var registry = JObject.Parse(File.ReadAllText(Root+"/Content/registry-unity.json"));
            var result = new Dictionary<string,Material>();
            var imported = new HashSet<string>();
            foreach(var item in registry.Properties())
            {
                var value=item.Value;
                var material=new Material(Shader.Find("Standard")){name=item.Name};
                foreach(var map in ((JObject)value["maps"]).Properties())
                {
                    string path=(string)map.Value;
                    if(imported.Add(path))
                    {
                        var importer=(TextureImporter)AssetImporter.GetAtPath(path);
                        bool normal=map.Name=="Normal";
                        importer.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
                        importer.sRGBTexture=map.Name=="BaseColor";
                        importer.alphaSource=TextureImporterAlphaSource.FromInput;
                        importer.alphaIsTransparency=false;
                        importer.textureCompression=TextureImporterCompression.Uncompressed;
                        // Непрямоугольный crop256×1434 нельзя масштабировать: иначе меняются UV-детали и packed alpha.
                        importer.npotScale=TextureImporterNPOTScale.None;
                        importer.maxTextureSize=4096; importer.isReadable=true;
                        importer.wrapMode=TextureWrapMode.Repeat;
                        importer.SaveAndReimport();
                        int maxError=0; int pixels=0;
                        if(map.Name=="MetallicSmoothness")
                        {
                            var source=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
                            source.LoadImage(File.ReadAllBytes(path));
                            var expected=source.GetPixels32();
                            var actual=AssetDatabase.LoadAssetAtPath<Texture2D>(path).GetPixels32();
                            if(expected.Length!=actual.Length)throw new InvalidOperationException("FACADE_PACKED_SIZE");
                            for(int i=0;i<actual.Length;i++)
                                maxError=Math.Max(maxError,Math.Max(Math.Abs(expected[i].a-actual[i].a),Math.Abs(expected[i].r-actual[i].r)));
                            pixels=actual.Length; UnityEngine.Object.DestroyImmediate(source);
                            if(maxError>1)throw new InvalidOperationException("FACADE_PACKED_CHANNELS "+path);
                        }
                        TextureChecks.Add(new{path,channel=map.Name,sRGB=importer.sRGBTexture,normal,alphaSource=importer.alphaSource.ToString(),alphaTransparency=false,maxError,pixels});
                    }
                    string property=map.Name=="BaseColor"?"_MainTex":map.Name=="Normal"?"_BumpMap":map.Name=="AO"?"_OcclusionMap":map.Name=="MetallicSmoothness"?"_MetallicGlossMap":null;
                    if(property!=null)material.SetTexture(property,AssetDatabase.LoadAssetAtPath<Texture2D>(path));
                    if(map.Name=="Normal")material.EnableKeyword("_NORMALMAP");
                    if(map.Name=="MetallicSmoothness")material.EnableKeyword("_METALLICGLOSSMAP");
                }
                var tint=value["base_color_tint"];
                material.color=tint==null?Color.white:new Color((float)tint[0],(float)tint[1],(float)tint[2],(float)tint[3]);
                material.SetFloat("_Metallic",(float?)value["metallic"]??0);
                material.SetFloat("_Glossiness",1-((float?)value["roughness_fallback"]??.75f));
                material.SetFloat("_GlossMapScale",1);material.SetFloat("_SmoothnessTextureChannel",0);
                material.SetFloat("_BumpScale",(float?)value["normal_strength"]??1);
                material.SetFloat("_OcclusionStrength",1);
                if((string)value["alpha_mode"]=="Transparent")
                {
                    var color=material.color;color.a=(float)value["standard_alpha"];material.color=color;
                    material.SetFloat("_Mode",3);material.SetOverrideTag("RenderType","Transparent");
                    material.SetInt("_SrcBlend",(int)BlendMode.One);material.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
                    material.SetInt("_ZWrite",0);material.EnableKeyword("_ALPHAPREMULTIPLY_ON");material.renderQueue=3000;
                }
                AssetDatabase.CreateAsset(material,Root+"/Materials/"+item.Name+".mat");result.Add(item.Name,material);
            }
            return result;
        }

        private static object Inspect(GameObject model)
        {
            var renderers=model.GetComponentsInChildren<Renderer>();
            var bounds=renderers[0].bounds; foreach(var renderer in renderers)bounds.Encapsulate(renderer.bounds);
            var meshes=model.GetComponentsInChildren<MeshFilter>().Select(f=>f.sharedMesh).ToArray();
            int missingUV=0,missingNormals=0,missingTangents=0,degenerate=0;
            foreach(var mesh in meshes)
            {
                if(mesh.uv.Length!=mesh.vertexCount)missingUV++;
                if(mesh.normals.Length!=mesh.vertexCount)missingNormals++;
                if(mesh.tangents.Length!=mesh.vertexCount)missingTangents++;
                var vertices=mesh.vertices;var triangles=mesh.triangles;
                for(int i=0;i<triangles.Length;i+=3)
                    if(Vector3.Cross(vertices[triangles[i+1]]-vertices[triangles[i]],vertices[triangles[i+2]]-vertices[triangles[i]]).sqrMagnitude<1e-18f)degenerate++;
            }
            if(Math.Abs(bounds.size.y-3)>.005f||Math.Abs(bounds.size.x-3.025f)>.005f)throw new InvalidOperationException("FACADE_SCALE_BOUNDS "+bounds);
            if(missingUV+missingNormals+missingTangents+degenerate>0)throw new InvalidOperationException("FACADE_MESH_ATTRIBUTES");
            return new{meshCount=meshes.Length,rendererCount=renderers.Length,triangles=meshes.Sum(m=>m.triangles.Length/3),vertices=meshes.Sum(m=>m.vertexCount),materialSlots=renderers.Sum(r=>r.sharedMaterials.Length),boundsCenter=bounds.center.ToString("F6"),boundsSize=bounds.size.ToString("F6"),rootPosition=model.transform.position.ToString(),rootScale=model.transform.localScale.ToString(),missingUV,missingNormals,missingTangents,degenerate};
        }

        private static Material Flat(string name,Color color)
        {
            var material=new Material(Shader.Find("Standard")){name=name,color=color};material.SetFloat("_Glossiness",.15f);
            AssetDatabase.CreateAsset(material,Root+"/Materials/"+name+".mat");return material;
        }
        private static void Cube(string name,Vector3 position,Vector3 scale,Material material)
        {
            var cube=GameObject.CreatePrimitive(PrimitiveType.Cube);cube.name=name;cube.transform.position=position;cube.transform.localScale=scale;
            cube.GetComponent<Renderer>().sharedMaterial=material;UnityEngine.Object.DestroyImmediate(cube.GetComponent<Collider>());
        }
        private static void Meter()
        {
            var white=Flat("Рейка светлая",new Color(.83f,.82f,.72f));var black=Flat("Рейка тёмная",new Color(.07f,.08f,.07f));
            for(int i=0;i<6;i++)Cube("Метрическая рейка 0.5м "+i,new Vector3(-2,.25f+i*.5f,.1f),new Vector3(.07f,.5f,.07f),i%2==0?white:black);
            for(int i=0;i<=6;i++)Cube("Метка "+(i*.5f)+"м",new Vector3(-1.94f,i*.5f,.1f),new Vector3(.2f,.012f,.07f),white);
        }
        private static void Day(Light sun,Material sky,bool overcast)
        {
            sun.transform.rotation=Quaternion.Euler(overcast?new Vector3(58,120,0):new Vector3(43,152,0));
            sun.intensity=overcast?.3f:1.1f;sun.color=overcast?new Color(.86f,.91f,1):new Color(1,.95f,.85f);
            RenderSettings.ambientSkyColor=overcast?new Color(.48f,.53f,.58f):new Color(.38f,.48f,.61f);
            RenderSettings.ambientEquatorColor=overcast?new Color(.4f,.43f,.46f):new Color(.27f,.31f,.35f);
            RenderSettings.ambientGroundColor=new Color(.17f,.16f,.14f);
            sky.SetFloat("_SunSize",overcast?0:.025f);sky.SetFloat("_AtmosphereThickness",overcast?1.8f:1);
        }

        /// <summary>Минимальная коррекция собственного света после фактического просмотра первых кадров.</summary>
        public static void Relight()
        {
            try
            {
                var scene=EditorSceneManager.OpenScene(Root+"/FacadeR7Sample.unity",OpenSceneMode.Single);
                var camera=UnityEngine.Object.FindFirstObjectByType<Camera>();
                var sun=RenderSettings.sun;var sky=RenderSettings.skybox;
                var probe=UnityEngine.Object.FindFirstObjectByType<ReflectionProbe>();
                ShaderUtil.allowAsyncCompilation=false;
                Day(sun,sky,false);Bake(probe,"Daylight");PersistAmbient("Daylight");
                Shot(camera,"daylight-neutral-full",new Vector3(4.5f,2.5f,7.6f),new Vector3(.1f,1.45f,0),36);
                Shot(camera,"daylight-front",new Vector3(0,1.55f,6.6f),new Vector3(0,1.52f,0),35);
                Shot(camera,"daylight-quarter",new Vector3(3.4f,2.25f,4.4f),new Vector3(0,1.55f,0),38);
                Shot(camera,"daylight-detail",new Vector3(-.74f,2.05f,1.25f),new Vector3(-.44f,1.8f,.09f),34);
                Day(sun,sky,true);Bake(probe,"Overcast");PersistAmbient("Overcast");
                Shot(camera,"overcast-front",new Vector3(0,1.55f,6.6f),new Vector3(0,1.52f,0),35);
                Shot(camera,"overcast-quarter",new Vector3(3.4f,2.25f,4.4f),new Vector3(0,1.55f,0),38);
                Day(sun,sky,false);BindProbe(probe,"Daylight");
                Lightmapping.lightingDataAsset=AssetDatabase.LoadAssetAtPath<LightingDataAsset>(Root+"/Lighting/DaylightAmbient.asset");
                RenderSettings.ambientProbe=Lightmapping.lightingDataAsset.GetAmbientProbe();
                camera.transform.position=new Vector3(3.4f,2.25f,4.4f);camera.transform.LookAt(new Vector3(0,1.55f,0));camera.fieldOfView=38;
                AssetDatabase.SaveAssets();EditorSceneManager.SaveScene(scene);
                var report=JObject.Parse(File.ReadAllText(Output+"/import-render-report.json"));
                report["captures"]=JArray.FromObject(Captures);
                report["lightingCorrection"]="Исходные шесть PNG сохранены в initial-lighting; sun yaw−28→152°, явный сохраняемый ambient SH вместо ожидания неявного обновления Editor";
                report["daylight"]=JObject.FromObject(new{sunEuler=new[]{43f,152f,0f},intensity=1.1f,ambientLinear=new[]{.16f,.18f,.21f},probe="Actual baked geometry cubemap256"});
                report["overcast"]=JObject.FromObject(new{sunEuler=new[]{58f,120f,0f},intensity=.3f,ambientLinear=new[]{.20f,.22f,.24f},description="Диффузный пасмурный свет стенда; не погодная система",probe="Actual baked geometry cubemap256"});
                File.WriteAllText(Output+"/import-render-report.json",report.ToString());
                Debug.Log("FACADE_R7_RELIGHT_PASS");EditorApplication.Exit(0);
            }
            catch(Exception error){File.WriteAllText(Output+"/relight-failure.txt",error.ToString());Debug.LogException(error);EditorApplication.Exit(1);}
        }

        private static void PersistAmbient(string name)
        {
            // Явный diffuse SH обеспечивает одинаковый ambient при повторном открытии сцены.
            var sh=new SphericalHarmonicsL2();
            sh.AddAmbientLight(name=="Daylight"?new Color(.16f,.18f,.21f):new Color(.20f,.22f,.24f));
            var scene=EditorSceneManager.GetActiveScene();var data=new LightingDataAsset(scene);
            data.SetAmbientProbe(sh);data.SetDefaultReflectionCubemap(AssetDatabase.LoadAssetAtPath<Cubemap>(Root+"/Lighting/"+name+".exr"));
            AssetDatabase.CreateAsset(data,Root+"/Lighting/"+name+"Ambient.asset");
            Lightmapping.lightingDataAsset=data;RenderSettings.ambientProbe=sh;
        }
        private static void Bake(ReflectionProbe probe,string name)
        {
            probe.mode=ReflectionProbeMode.Baked;
            if(!Lightmapping.BakeReflectionProbe(probe,Root+"/Lighting/"+name+".exr"))throw new InvalidOperationException("FACADE_PROBE_BAKE");
            AssetDatabase.Refresh();BindProbe(probe,name);
        }
        private static void BindProbe(ReflectionProbe probe,string name)
        {
            var cube=AssetDatabase.LoadAssetAtPath<Cubemap>(Root+"/Lighting/"+name+".exr");
            if(cube==null)throw new InvalidOperationException("FACADE_PROBE_CUBE");
            probe.mode=ReflectionProbeMode.Custom;probe.customBakedTexture=cube;
            RenderSettings.defaultReflectionMode=DefaultReflectionMode.Custom;RenderSettings.customReflectionTexture=cube;
        }
        private static void Shot(Camera camera,string name,Vector3 position,Vector3 target,float fov)
        {
            camera.transform.position=position;camera.transform.LookAt(target);camera.fieldOfView=fov;
            const int width=1600,height=1400;
            var descriptor=new RenderTextureDescriptor(width,height,RenderTextureFormat.ARGB32,24){msaaSamples=4,sRGB=QualitySettings.activeColorSpace==ColorSpace.Linear};
            var render=new RenderTexture(descriptor);descriptor.msaaSamples=1;descriptor.depthBufferBits=0;
            var resolved=new RenderTexture(descriptor);var png=new Texture2D(width,height,TextureFormat.RGB24,false);
            try
            {
                if(!render.Create()||!resolved.Create())throw new InvalidOperationException("FACADE_RENDER_TARGET");
                camera.targetTexture=render;camera.Render();render.ResolveAntiAliasedSurface(resolved);RenderTexture.active=resolved;
                png.ReadPixels(new Rect(0,0,width,height),0,0);png.Apply();File.WriteAllBytes(Output+"/"+name+".png",png.EncodeToPNG());
                Captures.Add(new{name,width,height,position=position.ToString("F4"),target=target.ToString("F4"),fov,msaa=render.antiAliasing,renderSRGB=render.sRGB,source="Unity Camera.Render / no image postprocessing / no photograph background"});
            }
            finally
            {
                camera.targetTexture=null;RenderTexture.active=null;UnityEngine.Object.DestroyImmediate(render);UnityEngine.Object.DestroyImmediate(resolved);UnityEngine.Object.DestroyImmediate(png);
            }
        }
    }
}
