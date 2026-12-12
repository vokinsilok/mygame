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

namespace DevGame.EnvironmentFacadeR8
{
    /// <summary>Изолированный импорт утверждённого OBJ; авторские источники не пересоздаются.</summary>
    public static class FacadeR8Sample
    {
        private const string Root = "Assets/DevGame/VisualSlice/EnvironmentFacadeR8";
        private const string Previous = "Assets/DevGame/VisualSlice/EnvironmentFacadeR7";
        private const string Model = Root + "/Content/Facade_Window_3m_r8.obj";
        private static string Output => Path.GetFullPath("../../../work/visual-slice-unity/environment-facade-r8/r1");
        private static readonly List<object> TextureChecks = new List<object>();
        private static readonly List<object> Captures = new List<object>();

        public static void Run()
        {
            try
            {
                if (EditorApplication.isPlaying) throw new InvalidOperationException("FACADE_EDIT_MODE_REQUIRED");
                if (File.Exists(Root + "/FacadeR8Sample.unity")) throw new InvalidOperationException("FACADE_SAMPLE_EXISTS");
                Directory.CreateDirectory(Root + "/Lighting");
                AssetDatabase.Refresh();
                ShaderUtil.allowAsyncCompilation = false;
                var materials = Materials();
                var importer = (ModelImporter)AssetImporter.GetAtPath(Model);
                importer.globalScale = 1; importer.importAnimation = false;
                importer.importNormals = ModelImporterNormals.Import;
                importer.importTangents = ModelImporterTangents.CalculateMikk;
                importer.meshCompression = ModelImporterMeshCompression.Off;
                importer.isReadable = true; importer.generateSecondaryUV = false; importer.addCollider = false;
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                foreach(var pair in materials)
                    importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), pair.Key),pair.Value);
                importer.SaveAndReimport();
                // SaveAs выполняется до правок: исходная r7-сцена не сохраняется.
                var scene=EditorSceneManager.OpenScene(Previous+"/FacadeR7Sample.unity",OpenSceneMode.Single);
                EditorSceneManager.SaveScene(scene,Root+"/FacadeR8Sample.unity");
                var previous=scene.GetRootGameObjects().Single(g=>g.name=="ENV-FACADE-007_r7_actual_OBJ_scale1");
                UnityEngine.Object.DestroyImmediate(previous);
                var model=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Model));
                model.name="ENV-FACADE-009_r8_actual_OBJ_scale1";
                foreach(var renderer in model.GetComponentsInChildren<Renderer>())
                {
                    renderer.sharedMaterials=renderer.sharedMaterials.Select(m=>materials[m.name]).ToArray();
                    renderer.reflectionProbeUsage=ReflectionProbeUsage.BlendProbes;
                }
                object geometry = Inspect(model);
                var sky=UnityEngine.Object.Instantiate(RenderSettings.skybox);
                sky.name="SampleProceduralSkyR8";AssetDatabase.CreateAsset(sky,Root+"/Lighting/Sky.mat");
                RenderSettings.skybox=sky;
                var sun=RenderSettings.sun;
                var probe=UnityEngine.Object.FindFirstObjectByType<ReflectionProbe>();
                var camera=UnityEngine.Object.FindFirstObjectByType<Camera>();
                var targets=TargetMeshes(model);
                Day(sun,sky,false);
                Bake(probe,"Daylight");PersistAmbient("Daylight");
                Shot(camera,"daylight-neutral-full",new Vector3(4.5f,2.5f,7.6f),new Vector3(.1f,1.45f,0),36);
                Shot(camera,"daylight-front",new Vector3(0,1.55f,6.6f),new Vector3(0,1.52f,0),35);
                Shot(camera,"daylight-quarter",new Vector3(3.4f,2.25f,4.4f),new Vector3(0,1.55f,0),38);
                Shot(camera,"daylight-detail",new Vector3(-.74f,2.05f,1.25f),new Vector3(-.44f,1.8f,.09f),34);
                Day(sun,sky,true);
                Bake(probe,"Overcast");PersistAmbient("Overcast");
                Shot(camera,"overcast-front",new Vector3(0,1.55f,6.6f),new Vector3(0,1.52f,0),35);
                Shot(camera,"overcast-quarter",new Vector3(3.4f,2.25f,4.4f),new Vector3(0,1.55f,0),38);
                Day(sun,sky,false);
                BindProbe(probe,"Daylight");
                Lightmapping.lightingDataAsset=AssetDatabase.LoadAssetAtPath<LightingDataAsset>(Root+"/Lighting/DaylightAmbient.asset");
                RenderSettings.ambientProbe=Lightmapping.lightingDataAsset.GetAmbientProbe();
                camera.transform.position = new Vector3(3.4f,2.25f,4.4f);
                camera.transform.LookAt(new Vector3(0,1.55f,0)); camera.fieldOfView = 38;
                var visibility=VisibilityMasks(camera,model,targets);
                AssetDatabase.SaveAssets();
                EditorSceneManager.SaveScene(scene,Root+"/FacadeR8Sample.unity");
                File.WriteAllText(Output+"/import-render-report.json",JsonConvert.SerializeObject(new {
                    status="actual-Unity-import-and-camera-render / independent-QA-pending / owner-approval-pending",
                    unity=Application.unityVersion,device=SystemInfo.graphicsDeviceName,api=SystemInfo.graphicsDeviceType.ToString(),
                    colorSpace=QualitySettings.activeColorSpace.ToString(),renderPipeline="Built-in Standard",geometry,
                    textures=TextureChecks,captures=Captures,materialCount=materials.Count,missingMaterialBindings=0, targetVisibility=visibility, ordinaryCulling="Standard штатный Cull Back; материалы r7 не изменены",
                    glass="Standard mode3 premultiplied alpha0; R metallic/A smoothness; no physical refraction",
                    scale="Рейка 3м; деления 0.5м; source/import scale1; персонаж не менялся",
                    pending=new[]{"Runtime LOD","Gameplay collision","UV2","Performance budget","Standalone client/dedicated builds N/A for isolated art sample","Independent QA","Owner Unity visual approval"}
                },Formatting.Indented));
                Debug.Log("FACADE_R8_IMPORT_RENDER_PASS");
                EditorApplication.Exit(0);
            }
            catch(Exception error)
            {
                File.WriteAllText(Output+"/failure.txt",error.ToString());
                Debug.LogException(error); EditorApplication.Exit(1);
            }
        }

        public static void VerifyMasks()
        {
            try
            {
                EditorSceneManager.OpenScene(Root+"/FacadeR8Sample.unity",OpenSceneMode.Single);
                ShaderUtil.allowAsyncCompilation=false;
                var model=EditorSceneManager.GetActiveScene().GetRootGameObjects().Single(g=>g.name=="ENV-FACADE-009_r8_actual_OBJ_scale1");
                var report=JObject.Parse(File.ReadAllText(Output+"/import-render-report.json"));
                foreach(var shot in (JArray)report["captures"])Captures.Add(shot);
                var visibility=VisibilityMasks(UnityEngine.Object.FindFirstObjectByType<Camera>(),model,TargetMeshes(model));
                report["targetVisibility"]=JObject.FromObject(visibility);
                report["maskDecoderCorrection"]="Первый decoder ошибочно ожидал linear byte; Color property преобразуется sRGB→linear. Первичные маски/отчёт сохранены initial-mask-decoder. Исправлен только decoder, шесть Standard PNG и сцена не перезаписываются.";
                File.WriteAllText(Output+"/import-render-report.json",report.ToString());
                File.WriteAllText(Output+"/verification-scene-unsaved.json",JsonConvert.SerializeObject(new{sceneSaved=false,standardPNGsReplaced=false,allTenVisible=(bool)report["targetVisibility"]["allTenVisible"]},Formatting.Indented));
                Debug.Log("FACADE_R8_MASK_VERIFY_PASS");EditorApplication.Exit(0);
            }
            catch(Exception error){File.WriteAllText(Output+"/mask-failure.txt",error.ToString());Debug.LogException(error);EditorApplication.Exit(1);}
        }

        private static Dictionary<string,Material> Materials()
        {
            var registry=JObject.Parse(File.ReadAllText(Previous+"/Content/registry-unity.json"));
            var result=new Dictionary<string,Material>();
            foreach(var item in registry.Properties())
            {
                var material=AssetDatabase.LoadAssetAtPath<Material>(Previous+"/Materials/"+item.Name+".mat");
                if(material==null||material.shader.name!="Standard")throw new InvalidOperationException("FACADE_R8_MATERIAL_MISSING "+item.Name);
                result.Add(item.Name,material);
                foreach(var map in ((JObject)item.Value["maps"]).Properties())
                {
                    string path=(string)map.Value;
                    if(AssetDatabase.LoadAssetAtPath<Texture2D>(path)==null)throw new InvalidOperationException("FACADE_R8_TEXTURE_MISSING "+path);
                    var ti=(TextureImporter)AssetImporter.GetAtPath(path);
                    TextureChecks.Add(new{path,channel=map.Name,sRGB=ti.sRGBTexture,textureType=ti.textureType.ToString(),alphaSource=ti.alphaSource.ToString(),readOnlyReference=true});
                }
            }
            return result;
        }

        private sealed class Targets
        {
            public Mesh Mesh;
            public string[] Names;
            public int[][] Triangles;
            public object[] Checks;
            public string CoordinateMapping;
        }
        private static string VertexKey(Vector3 v)
        {
            return Math.Round(v.x,5).ToString("F5",System.Globalization.CultureInfo.InvariantCulture)+","+Math.Round(v.y,5).ToString("F5",System.Globalization.CultureInfo.InvariantCulture)+","+Math.Round(v.z,5).ToString("F5",System.Globalization.CultureInfo.InvariantCulture);
        }
        private static string TriangleKey(Vector3 a,Vector3 b,Vector3 c)
        {
            var keys=new[]{VertexKey(a),VertexKey(b),VertexKey(c)};Array.Sort(keys,StringComparer.Ordinal);return string.Join("|",keys);
        }
        private static Targets TargetMeshes(GameObject model)
        {
            var source=JObject.Parse(File.ReadAllText(Root+"/Content/target-triangles.json"));
            var names=source.Properties().Select(p=>p.Name).ToArray();
            var mesh=model.GetComponentInChildren<MeshFilter>().sharedMesh;
            var v=mesh.vertices;var all=mesh.triangles;
            Dictionary<string,int> best=null;int bestCount=-1;int selectedSign=0;
            foreach(int sign in new[]{1,-1})
            {
                var lookup=new Dictionary<string,int>();
                for(int k=0;k<names.Length;k++)
                    foreach(JArray tri in source[names[k]])
                    {
                        var p=tri.Select(q=>new Vector3(sign*(float)q[0],(float)q[1],(float)q[2])).ToArray();
                        lookup[TriangleKey(p[0],p[1],p[2])]=k;
                    }
                int count=0;for(int i=0;i<all.Length;i+=3)if(lookup.ContainsKey(TriangleKey(v[all[i]],v[all[i+1]],v[all[i+2]])))count++;
                if(count>bestCount){bestCount=count;best=lookup;selectedSign=sign;}
            }
            if(bestCount!=2912)throw new InvalidOperationException("FACADE_R8_TARGET_TRIANGLE_MATCH "+bestCount);
            var lists=names.Select(n=>new List<int>()).ToArray();
            for(int i=0;i<all.Length;i+=3)
                if(best.TryGetValue(TriangleKey(v[all[i]],v[all[i+1]],v[all[i+2]]),out int group))lists[group].AddRange(new[]{all[i],all[i+1],all[i+2]});
            var checks=new List<object>();var normals=mesh.normals;
            for(int k=0;k<names.Length;k++)
            {
                var indices=lists[k];double volume=0;int mismatched=0;
                for(int j=0;j<indices.Count;j+=3)
                {
                    int a=indices[j],b=indices[j+1],c=indices[j+2];
                    volume+=Vector3.Dot(v[a],Vector3.Cross(v[b],v[c]))/6.0;
                    if(Vector3.Dot(Vector3.Cross(v[b]-v[a],v[c]-v[a]),normals[a]+normals[b]+normals[c])<=0)mismatched++;
                }
                if(volume<=0||mismatched>0)throw new InvalidOperationException("FACADE_R8_TARGET_OUTWARD "+names[k]+" "+volume+" "+mismatched);
                checks.Add(new{name=names[k],triangles=indices.Count/3,signedVolumeM3=volume,normalWindingDisagreements=mismatched});
            }
            return new Targets{Mesh=mesh,Names=names,Triangles=lists.Select(l=>l.ToArray()).ToArray(),Checks=checks.ToArray(),CoordinateMapping="OBJ x multiplied by "+selectedSign+"; y/z unchanged; imported winding/normals checked"};
        }
        private static object VisibilityMasks(Camera camera,GameObject model,Targets target)
        {
            // Диагностика использует те же импортированные треугольники и Cull Back; основной Standard render не меняется.
            var sourceRenderer=model.GetComponentInChildren<Renderer>();
            var mesh=new Mesh{indexFormat=IndexFormat.UInt32,name="TemporaryVisibilityMask"};
            mesh.vertices=target.Mesh.vertices;mesh.subMeshCount=target.Names.Length+1;
            var keys=new HashSet<string>();var vertices=target.Mesh.vertices;
            foreach(var group in target.Triangles)for(int i=0;i<group.Length;i+=3)keys.Add(TriangleKey(vertices[group[i]],vertices[group[i+1]],vertices[group[i+2]]));
            var background=new List<int>();
            for(int s=0;s<target.Mesh.subMeshCount;s++)
            {
                if(sourceRenderer.sharedMaterials[s].name=="WindowGlass_3mm_r7")continue;
                var indices=target.Mesh.GetTriangles(s);
                for(int i=0;i<indices.Length;i+=3)
                    if(!keys.Contains(TriangleKey(vertices[indices[i]],vertices[indices[i+1]],vertices[indices[i+2]])))background.AddRange(new[]{indices[i],indices[i+1],indices[i+2]});
            }
            mesh.SetTriangles(background,0);
            for(int k=0;k<target.Names.Length;k++)mesh.SetTriangles(target.Triangles[k],k+1);
            mesh.RecalculateBounds();
            var diagnostic=new GameObject("TemporaryVisibilityMask");diagnostic.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=diagnostic.AddComponent<MeshRenderer>();
            var mats=Enumerable.Range(0,target.Names.Length+1).Select(i=>new Material(Shader.Find("Hidden/DevGame/FacadeR8Visibility"))).ToArray();
            for(int i=0;i<mats.Length;i++)mats[i].SetColor("_Color",new Color(i/16f,0,0,1));
            renderer.sharedMaterials=mats;
            var enabled=UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Where(r=>r!=renderer).Select(r=>(r,r.enabled)).ToArray();
            var originalPosition=camera.transform.position;var originalRotation=camera.transform.rotation;float originalFov=camera.fieldOfView;var originalColor=camera.backgroundColor;
            var results=new List<object>();var totals=new int[target.Names.Length];Directory.CreateDirectory(Output+"/visibility");
            try
            {
                foreach(var pair in enabled)pair.r.enabled=false;
                camera.backgroundColor=Color.black;
                foreach(var shot in Captures)
                {
                    var entry=JObject.FromObject(shot);string name=(string)entry["name"];
                    var position=((string)entry["position"]).Trim('(',')').Split(',').Select(x=>float.Parse(x,System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                    var aim=((string)entry["target"]).Trim('(',')').Split(',').Select(x=>float.Parse(x,System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                    camera.transform.position=new Vector3(position[0],position[1],position[2]);camera.transform.LookAt(new Vector3(aim[0],aim[1],aim[2]));camera.fieldOfView=(float)entry["fov"];
                    var rt=new RenderTexture(1600,1400,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear){antiAliasing=1};rt.Create();
                    var image=new Texture2D(1600,1400,TextureFormat.RGB24,false,true);
                    try
                    {
                        camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;image.ReadPixels(new Rect(0,0,1600,1400),0,0);image.Apply();
                        var counts=new int[target.Names.Length];
                        foreach(var px in image.GetPixels32())
                        {
                            int id=0;
                            for(int k=1;k<=target.Names.Length;k++)
                                if(px.r==(byte)Math.Round(Mathf.GammaToLinearSpace(k/16f)*255))id=k;
                            if(id>=1&&id<=counts.Length&&px.g==0&&px.b==0)counts[id-1]++;
                        }
                        for(int k=0;k<counts.Length;k++)totals[k]+=counts[k];
                        File.WriteAllBytes(Output+"/visibility/"+name+"-mask.png",image.EncodeToPNG());
                        results.Add(new{name,pixels=target.Names.Select((n,k)=>new{name=n,visiblePixels=counts[k]}).ToArray()});
                    }
                    finally{camera.targetTexture=null;RenderTexture.active=null;UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(rt);}
                }
            }
            finally
            {
                foreach(var pair in enabled)pair.r.enabled=pair.enabled;
                camera.transform.SetPositionAndRotation(originalPosition,originalRotation);camera.fieldOfView=originalFov;camera.backgroundColor=originalColor;
                UnityEngine.Object.DestroyImmediate(diagnostic);UnityEngine.Object.DestroyImmediate(mesh);foreach(var material in mats)UnityEngine.Object.DestroyImmediate(material);
            }
            return new{method="Actual GPU ID masks of imported triangles; Cull Back / ZWrite On, no MSAA, transparent glass excluded as opaque occluder; Standard final PNG kept separate",target.CoordinateMapping,importedChecks=target.Checks,captures=results,allTenVisible=totals.All(n=>n>0),totals=target.Names.Select((n,k)=>new{name=n,visiblePixels=totals[k]}).ToArray()};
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

        private static void Day(Light sun,Material sky,bool overcast)
        {
            sun.transform.rotation=Quaternion.Euler(overcast?new Vector3(58,120,0):new Vector3(43,152,0));
            sun.intensity=overcast?.3f:1.1f;sun.color=overcast?new Color(.86f,.91f,1):new Color(1,.95f,.85f);
            RenderSettings.ambientSkyColor=overcast?new Color(.48f,.53f,.58f):new Color(.38f,.48f,.61f);
            RenderSettings.ambientEquatorColor=overcast?new Color(.4f,.43f,.46f):new Color(.27f,.31f,.35f);
            RenderSettings.ambientGroundColor=new Color(.17f,.16f,.14f);
            sky.SetFloat("_SunSize",overcast?0:.025f);sky.SetFloat("_AtmosphereThickness",overcast?1.8f:1);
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
