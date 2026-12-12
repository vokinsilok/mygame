using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace DevGame.VisualSlice.EditorTools
{
    // Отдельный статический стенд: сетевые аватары и исходные сцены не затрагиваются.
    public static class RealismLookdevBuilder
    {
        private const string Root = "Assets/DevGame/VisualSlice/Content/RealismV1";
        public const string ScenePath = "Assets/DevGame/VisualSlice/Scenes/RealismLookdev.unity";
        private const string EnvironmentGroup = "EnvironmentR5";
        private const string CharacterGroup = "CharacterR2";
        private static string Evidence => Path.GetFullPath("../../../work/visual-slice-unity/realism-lookdev");

        public static void Create()
        {
            if (EditorApplication.isPlaying || File.Exists(ScenePath)) throw new InvalidOperationException("REALISM_NEW_SCENE_REQUIRED");
            AssetDatabase.Refresh();
            Directory.CreateDirectory(Root + "/Materials"); AssetDatabase.Refresh();
            var environment = EnvironmentMaterials();
            var character = CharacterMaterials();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            foreach (string name in new[] { "Facade_Window_3m", "Context_Ground", "Bucket_32cm" })
                Instance(Root + "/" + EnvironmentGroup + "/export/r5/" + name + ".obj", environment, Vector3.zero);
            Instance(Root + "/" + CharacterGroup + "/REALISM-CHAR-001-r2-short04.fbx", character, new Vector3(2.5f, 0, .5f));
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.38f,.43f,.5f);
            RenderSettings.ambientEquatorColor = new Color(.25f,.27f,.3f);
            RenderSettings.ambientGroundColor = new Color(.12f,.11f,.10f);
            RenderSettings.reflectionIntensity = .65f;
            var key = new GameObject("Ключевой свет").AddComponent<Light>();
            key.type=LightType.Directional; key.intensity=1.15f; key.color=new Color(1,.94f,.86f);
            key.shadows=LightShadows.Soft; key.transform.rotation=Quaternion.Euler(42,148,0);
            var fill = new GameObject("Заполняющий свет").AddComponent<Light>();
            fill.type=LightType.Directional; fill.intensity=.35f; fill.color=new Color(.73f,.83f,1);
            fill.transform.rotation=Quaternion.Euler(30,-35,0);
            var probe = new GameObject("Отражения стенда").AddComponent<ReflectionProbe>();
            probe.mode=ReflectionProbeMode.Realtime; probe.refreshMode=ReflectionProbeRefreshMode.OnAwake;
            probe.size=new Vector3(14,8,14); probe.transform.position=new Vector3(0,1.5f,0);
            probe.clearFlags=ReflectionProbeClearFlags.SolidColor; probe.backgroundColor=new Color(.32f,.37f,.43f); probe.resolution=128;
            Camera camera = new GameObject("Lookdev Camera").AddComponent<Camera>();
            camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=new Color(.16f,.18f,.2f);
            camera.nearClipPlane=.03f; camera.farClipPlane=50; camera.fieldOfView=38;
            camera.transform.position=new Vector3(4,2,6); camera.transform.LookAt(new Vector3(.6f,1.3f,0));
            EditorSceneManager.SaveScene(scene, ScenePath); AssetDatabase.SaveAssets();
            Verify();
        }
        public static void ImportCharacterR3()
        {
            if(EditorApplication.isPlaying || EditorSceneManager.GetActiveScene().path!=ScenePath)
                throw new InvalidOperationException("REALISM_CHARACTER_SCENE_REQUIRED");
            if(GameObject.Find("REALISM-CHAR-001-r3-bust")!=null)throw new InvalidOperationException("REALISM_CHARACTER_R3_EXISTS");
            AssetDatabase.Refresh();var materials=CharacterMaterials("CharacterR3");
            Instance(Root+"/CharacterR3/REALISM-CHAR-001-r3-bust.fbx",materials,new Vector3(2.5f,0,.5f));
            var previous=GameObject.Find("REALISM-CHAR-001-r2-short04");if(previous!=null)UnityEngine.Object.DestroyImmediate(previous);
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());AssetDatabase.SaveAssets();
        }
        public static void ImportBucketR6()
        {
            if(EditorApplication.isPlaying || EditorSceneManager.GetActiveScene().path!=ScenePath)
                throw new InvalidOperationException("REALISM_BUCKET_SCENE_REQUIRED");
            AssetDatabase.Refresh();const string group="EnvironmentR6";
            var registry=JObject.Parse(File.ReadAllText(Root+"/"+group+"/materials-r6.json"));
            var materials=new Dictionary<string,Material>();
            foreach(string name in new[]{"Bucket_BareZinc_r6","Bucket_GalvanizedPaint_r6"})
            {
                var v=registry[name];var maps=v["maps"];var m=NewMaterial(name,"Standard","BucketR6");
                Bind(m,"_MainTex",maps["BaseColor"],group,true,false);
                Bind(m,"_BumpMap",maps["Normal"],group,false,true);
                Bind(m,"_OcclusionMap",maps["AO"],group,false,false);
                Bind(m,"_MetallicGlossMap",maps["MetallicSmoothness"],group,false,false);
                m.color=ColorValue(v["base_color_tint"]);m.SetFloat("_BumpScale",(float)v["normal_strength"]);
                m.SetFloat("_Metallic",(float)v["metallic"]);m.SetFloat("_Glossiness",1-(float)v["roughness_fallback"]);
                m.SetFloat("_GlossMapScale",1);m.SetFloat("_SmoothnessTextureChannel",0);m.SetFloat("_OcclusionStrength",.5f);
                EditorUtility.SetDirty(m);materials.Add(name,m);
            }
            var timber=AssetDatabase.LoadAssetAtPath<Material>(Root+"/Materials/EnvironmentR5/Weathered_WindowTimber.mat");
            if(timber==null)throw new InvalidOperationException("REALISM_BUCKET_TIMBER_REQUIRED");
            materials.Add(timber.name,timber);
            var previous=GameObject.Find("Bucket_32cm");
            var next=Instance(Root+"/EnvironmentR6/export/r6/Bucket_32cm.obj",materials,Vector3.zero);
            if(previous!=null)UnityEngine.Object.DestroyImmediate(previous);next.name="Bucket_32cm";
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());AssetDatabase.SaveAssets();
        }
        public static void ImportEnvironmentR5()
        {
            if(EditorApplication.isPlaying || EditorSceneManager.GetActiveScene().path!=ScenePath)
                throw new InvalidOperationException("REALISM_ENVIRONMENT_SCENE_REQUIRED");
            AssetDatabase.Refresh();var materials=EnvironmentMaterials();
            foreach(string name in new[]{"Facade_Window_3m","Context_Ground","Bucket_32cm"})
            {
                var previous=GameObject.Find(name);
                var next=Instance(Root+"/"+EnvironmentGroup+"/export/r5/"+name+".obj",materials,Vector3.zero);
                if(previous!=null)UnityEngine.Object.DestroyImmediate(previous);
                next.name=name;
            }
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());AssetDatabase.SaveAssets();Verify();
        }
        public static void ImportCharacterR2()
        {
            if(EditorApplication.isPlaying || EditorSceneManager.GetActiveScene().path!=ScenePath)
                throw new InvalidOperationException("REALISM_CHARACTER_SCENE_REQUIRED");
            if(GameObject.Find("REALISM-CHAR-001-r2-short04")!=null)throw new InvalidOperationException("REALISM_CHARACTER_R2_EXISTS");
            AssetDatabase.Refresh();
            var materials=CharacterMaterials();
            Instance(Root+"/"+CharacterGroup+"/REALISM-CHAR-001-r2-short04.fbx",materials,new Vector3(2.5f,0,.5f));
            var previous=GameObject.Find("REALISM-CHAR-001-static");
            if(previous!=null)UnityEngine.Object.DestroyImmediate(previous);
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());AssetDatabase.SaveAssets();Verify();
        }
        private static Dictionary<string,Material> EnvironmentMaterials()
        {
            var result=new Dictionary<string,Material>();
            foreach (var p in JObject.Parse(File.ReadAllText(Root+"/"+EnvironmentGroup+"/materials-r2.json")).Properties())
            {
                JToken v=p.Value; var m=NewMaterial(p.Name,"Standard",EnvironmentGroup); var maps=v["maps"];
                Bind(m,"_MainTex",maps["BaseColor"],EnvironmentGroup,true,false);
                Bind(m,"_BumpMap",maps["Normal"],EnvironmentGroup,false,true);
                Bind(m,"_OcclusionMap",maps["AO"],EnvironmentGroup,false,false);
                Bind(m,"_MetallicGlossMap",maps["MetallicSmoothness"],EnvironmentGroup,false,false);
                m.SetColor("_Color",v["base_color_tint"] == null ? Color.white : ColorValue(v["base_color_tint"]));
                m.SetFloat("_BumpScale",(float)v["normal_strength"]); m.SetFloat("_OcclusionStrength",.5f);
                m.SetFloat("_GlossMapScale",1); m.SetFloat("_SmoothnessTextureChannel",0);
                m.SetFloat("_Metallic",(float)v["metallic"]); m.SetFloat("_Glossiness",1-(float)(v["roughness_fallback"] ?? .75f));
                if ((string)v["alpha_mode"]=="Transparent")
                {
                    // Старые WIP-пакеты не содержат standard_alpha и сохраняют прежний alpha0.24.
                    float alpha=(float?)v["standard_alpha"] ?? .24f;
                    if(float.IsNaN(alpha) || float.IsInfinity(alpha) || alpha<0 || alpha>1)
                        throw new InvalidOperationException("REALISM_STANDARD_ALPHA_INVALID "+p.Name);
                    Transparent(m,alpha);
                }
                EditorUtility.SetDirty(m); result.Add(p.Name,m);
            }
            return result;
        }
        private static Dictionary<string,Material> CharacterMaterials(string group = CharacterGroup)
        {
            var result=new Dictionary<string,Material>();
            foreach(var v in JObject.Parse(File.ReadAllText(Root+"/"+group+"/MATERIAL_BINDING.json"))["bindings"])
            {
                string name=(string)v["material"]; bool cutout=(string)v["mode"]=="Cutout";
                var m=NewMaterial(name,cutout && (bool?)v["double_sided_required"]==true?"DevGame/Realism/DoubleSidedCutout":(string)v["shader"],group);
                Bind(m,"_MainTex",v["albedo"],group,true,false,cutout || (bool?)v["alpha_is_transparency"]==true);
                Bind(m,"_BumpMap",v["normal"],group,false,true);
                Bind(m,"_OcclusionMap",v["occlusion"],group,false,false);
                Bind(m,"_MetallicGlossMap",v["metallic_smoothness"],group,false,false);
                m.SetFloat("_GlossMapScale",1);m.SetFloat("_Metallic",0);
                if(v["normal_scale"]!=null)m.SetFloat("_BumpScale",(float)v["normal_scale"]);
                if(v["smoothness"]!=null)m.SetFloat("_Glossiness",(float)v["smoothness"]);
                if(cutout)
                {
                    m.SetFloat("_Cutoff",(float)v["cutoff"]);
                    if(m.shader.name=="Standard")
                    {
                        m.SetFloat("_Mode",1);m.SetOverrideTag("RenderType","TransparentCutout");
                        m.EnableKeyword("_ALPHATEST_ON");m.renderQueue=2450;
                    }
                }
                if(v["color_rgb"]!=null){var c=v["color_rgb"];m.color=new Color((float)c[0],(float)c[1],(float)c[2],1);}
                if(v["metallic"]!=null)m.SetFloat("_Metallic",(float)v["metallic"]);
                if(v["color_rgba"]!=null)m.SetColor("_Color",ColorValue(v["color_rgba"]));
                if(v["specular_rgb"]!=null) { var c=v["specular_rgb"];m.SetColor("_SpecColor",new Color((float)c[0],(float)c[1],(float)c[2])); }
                if((string)v["mode"]=="Transparent")Transparent(m,(float)v["color_rgba"][3]);
                else if((string)v["mode"]=="Fade")
                {
                    m.SetFloat("_Mode",2);m.SetOverrideTag("RenderType","Transparent");
                    m.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);m.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
                    m.SetInt("_ZWrite",0);m.EnableKeyword("_ALPHABLEND_ON");m.renderQueue=3000;
                }
                else if(!cutout && (string)v["mode"]!="Opaque")throw new InvalidOperationException("REALISM_MATERIAL_MODE_UNSUPPORTED "+(string)v["mode"]);
                EditorUtility.SetDirty(m); result.Add(name,m);
            }
            return result;
        }
        private static Material NewMaterial(string name,string shader,string group = null)
        {
            Shader s=Shader.Find(shader);if(s==null)throw new InvalidOperationException("REALISM_SHADER_MISSING "+shader);
            string directory=Root+"/Materials"+(group==null?"":"/"+group);Directory.CreateDirectory(directory);
            string path=directory+"/"+name+".mat"; var m=AssetDatabase.LoadAssetAtPath<Material>(path); if(m==null) {m=new Material(s){name=name};AssetDatabase.CreateAsset(m,path);} else m.shader=s;
            // Повторная привязка не наследует Fade/Transparent или normal keywords старой версии.
            m.shaderKeywords=Array.Empty<string>();foreach(string property in m.GetTexturePropertyNames())m.SetTexture(property,null);m.renderQueue=-1;m.SetOverrideTag("RenderType","");m.color=Color.white;
            if(m.HasProperty("_Mode"))m.SetFloat("_Mode",0);
            if(m.HasProperty("_SrcBlend"))m.SetInt("_SrcBlend",(int)BlendMode.One);
            if(m.HasProperty("_DstBlend"))m.SetInt("_DstBlend",(int)BlendMode.Zero);
            if(m.HasProperty("_ZWrite"))m.SetInt("_ZWrite",1);
            return m;
        }
        private static Color ColorValue(JToken c) => new Color((float)c[0],(float)c[1],(float)c[2],(float)c[3]);
        private static void Bind(Material m,string property,JToken relative,string group,bool srgb,bool normal,bool alphaTransparency = false)
        {
            if(relative==null)return;
            string path=Root+"/"+group+"/"+(string)relative;
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            if(importer==null)throw new InvalidOperationException("REALISM_TEXTURE_MISSING "+path);
            importer.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
            importer.sRGBTexture=srgb;importer.alphaSource=TextureImporterAlphaSource.FromInput;importer.alphaIsTransparency=alphaTransparency;importer.wrapMode=TextureWrapMode.Repeat;
            importer.maxTextureSize=4096;importer.SaveAndReimport();
            m.SetTexture(property,AssetDatabase.LoadAssetAtPath<Texture2D>(path));
            if(property=="_BumpMap")m.EnableKeyword("_NORMALMAP");
            if(property=="_MetallicGlossMap")m.EnableKeyword("_METALLICGLOSSMAP");
        }
        private static void Transparent(Material m,float alpha)
        {
            var c=m.color;c.a=alpha;m.color=c;m.SetFloat("_Mode",3);
            m.SetOverrideTag("RenderType","Transparent"); m.SetInt("_SrcBlend",(int)BlendMode.One);
            m.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha); m.SetInt("_ZWrite",0);
            m.EnableKeyword("_ALPHAPREMULTIPLY_ON");m.DisableKeyword("_ALPHATEST_ON");m.DisableKeyword("_ALPHABLEND_ON");m.renderQueue=3000;
        }
        private static GameObject Instance(string path,Dictionary<string,Material> materials,Vector3 position)
        {
            var importer=(ModelImporter)AssetImporter.GetAtPath(path); importer.globalScale=1;
            importer.importNormals=ModelImporterNormals.Import;importer.importTangents=ModelImporterTangents.CalculateMikk;
            importer.importAnimation=false;importer.SaveAndReimport();
            var go=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            go.transform.position=position;
            foreach(var r in go.GetComponentsInChildren<Renderer>())r.sharedMaterials=r.sharedMaterials.Select(m=>{
                if(m==null || !materials.TryGetValue(m.name,out var bound))throw new InvalidOperationException("REALISM_SLOT_UNKNOWN "+(m==null?"null":m.name));return bound;
            }).ToArray();
            return go;
        }
        public static void Verify()
        {
            Directory.CreateDirectory(Evidence);
            var renderers=UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            var rows=renderers.Select(r=>new {name=r.name,boundsCentre=r.bounds.center.ToString("F5"),boundsSize=r.bounds.size.ToString("F5"),root=r.transform.root.name,materials=r.sharedMaterials.Select(m=>new {name=m.name,shader=m.shader.name,queue=m.renderQueue,textures=m.GetTexturePropertyNames().Where(p=>m.GetTexture(p)!=null).ToDictionary(p=>p,p=>AssetDatabase.GetAssetPath(m.GetTexture(p)))}).ToArray()}).ToArray();
            File.WriteAllText(Evidence+"/unity-bindings.json",Newtonsoft.Json.JsonConvert.SerializeObject(rows,Newtonsoft.Json.Formatting.Indented));
            var meshes=UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None).Select(f=>new {root=f.transform.root.name,vertices=f.sharedMesh.vertexCount,triangles=f.sharedMesh.triangles.Length/3,uvs=f.sharedMesh.uv.Length,normals=f.sharedMesh.normals.Length,tangents=f.sharedMesh.tangents.Length}).ToArray();
            File.WriteAllText(Evidence+"/unity-meshes.json",Newtonsoft.Json.JsonConvert.SerializeObject(meshes,Newtonsoft.Json.Formatting.Indented));
            var textures=AssetDatabase.FindAssets("t:Texture2D",new[]{Root}).Select(AssetDatabase.GUIDToAssetPath).Where(p=>AssetImporter.GetAtPath(p) is TextureImporter).Select(p=> {var i=(TextureImporter)AssetImporter.GetAtPath(p);return new {path=p,sRGB=i.sRGBTexture,type=i.textureType.ToString(),maxSize=i.maxTextureSize,wrap=i.wrapMode.ToString()};}).ToArray();
            File.WriteAllText(Evidence+"/unity-texture-import.json",Newtonsoft.Json.JsonConvert.SerializeObject(textures,Newtonsoft.Json.Formatting.Indented));
            Debug.Log("REALISM_BINDINGS_SAVED renderers="+rows.Length);
        }
        public static void Capture()
        {
            if(EditorSceneManager.GetActiveScene().path!=ScenePath)throw new InvalidOperationException("REALISM_SCENE_REQUIRED");
            var c=UnityEngine.Object.FindFirstObjectByType<Camera>();bool async=ShaderUtil.allowAsyncCompilation;ShaderUtil.allowAsyncCompilation=false;
            try {
                Shot(c,"environment-mid",new Vector3(3.8f,2.5f,6),new Vector3(0,1.3f,0),1600,1000,38);
                Shot(c,"facade-close",new Vector3(.8f,1.8f,2.8f),new Vector3(0,1.65f,0),1600,1000,38);
                Shot(c,"bucket-close",new Vector3(.35f,.65f,1.35f),new Vector3(.99f,.27f,.49f),1400,1000,35);
                Shot(c,"character-portrait",new Vector3(2.5f,1.65f,1.85f),new Vector3(2.5f,1.55f,.5f),1000,1400,30);
                Shot(c,"character-eye",new Vector3(2.5f,1.72f,1.05f),new Vector3(2.5f,1.69f,.5f),1400,1000,28);
            } finally {ShaderUtil.allowAsyncCompilation=async;c.targetTexture=null;RenderTexture.active=null;}
        }
        private static void Shot(Camera c,string name,Vector3 position,Vector3 target,int width,int height,float fov)
        {
            c.transform.position=position;c.transform.LookAt(target);c.fieldOfView=fov;
            var rt=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32);rt.antiAliasing=4;
            var image=new Texture2D(width,height,TextureFormat.RGB24,false);
            try {c.targetTexture=rt;c.Render();RenderTexture.active=rt;image.ReadPixels(new Rect(0,0,width,height),0,0);image.Apply();File.WriteAllBytes(Evidence+"/"+name+".png",image.EncodeToPNG());}
            finally{c.targetTexture=null;RenderTexture.active=null;UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(rt);}
        }
    }
}
