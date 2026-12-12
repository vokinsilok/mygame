using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace DevGame.LockerPort.EditorTools
{
    public static class LockerPort
    {
        public const string Root="Assets/DevGame/Content/ZoneV01/Props/PersonalLockerGameV1";
        public const string Visual="Assets/DevGame/VisualSlice/PersonalLockerGameV1";
        public const string Scene=Visual+"/LockerLookdev.unity";
        public static string Output=>Path.GetFullPath("../../../work/model-porting/personal-locker-game-v1");
        public static Vector3 Convert(JToken v)=>new Vector3(-(float)v[0],(float)v[2],-(float)v[1]);
        public static void Create()
        {
            if(EditorApplication.isPlaying||EditorSceneManager.GetActiveScene().isDirty||File.Exists(Scene)||File.Exists(Root+"/LockerClosed.prefab"))throw new InvalidOperationException("LOCKER_NEW_CLEAN_TARGET_REQUIRED");
            var modelPath=Root+"/export/PersonalLocker_game_v1.fbx";
            var importer=(ModelImporter)AssetImporter.GetAtPath(modelPath);
            importer.importNormals=ModelImporterNormals.Import;importer.importTangents=ModelImporterTangents.CalculateMikk;
            importer.importAnimation=false;importer.isReadable=true;importer.materialImportMode=ModelImporterMaterialImportMode.None;importer.SaveAndReimport();
            var binding=JObject.Parse(File.ReadAllText(Root+"/MATERIAL_BINDING.json"));
            Directory.CreateDirectory(Root+"/Materials");AssetDatabase.Refresh();
            var materials=new Dictionary<string,Material>();
            foreach(var entry in (JObject)binding["materials"])
            {
                var spec=entry.Value;var rgba=spec["baseColorLinear"];
                var mat=new Material(Shader.Find("Standard")){name=entry.Key};
                mat.color=new Color((float)rgba[0],(float)rgba[1],(float)rgba[2],1).gamma;
                mat.SetFloat("_Metallic",(float)spec["metallic"]);mat.SetFloat("_Glossiness",1-(float)spec["roughness"]);
                if(spec["textures"]["baseColor"]!=null)
                {
                    // Карты заменяют константы Blender, а не умножаются на них.
                    mat.color=Color.white;mat.mainTexture=Texture((string)spec["textures"]["baseColor"]["file"],true,false,false);
                    Texture((string)spec["textures"]["metallic"]["file"],false,false,false);Texture((string)spec["textures"]["roughness"]["file"],false,false,false);
                    mat.SetTexture("_BumpMap",Texture((string)spec["textures"]["normal"]["file"],false,true,false));mat.SetFloat("_BumpScale",1);mat.EnableKeyword("_NORMALMAP");
                    mat.SetTexture("_MetallicGlossMap",Texture("Derived/Paint_MetalSmooth.png",false,false,true));mat.EnableKeyword("_METALLICGLOSSMAP");mat.SetFloat("_Metallic",1);mat.SetFloat("_GlossMapScale",1);mat.SetFloat("_SmoothnessTextureChannel",0);
                }
                AssetDatabase.CreateAsset(mat,Root+"/Materials/"+entry.Key+".mat");materials.Add(entry.Key,mat);
            }
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var locker=new GameObject("LockerClosed");
            var model=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(modelPath));model.transform.SetParent(locker.transform,false);
            // FBX importer создаёт собственный LODGroup по суффиксам; единственный владелец уровней — wrapper.
            foreach(var importedGroup in model.GetComponentsInChildren<LODGroup>())UnityEngine.Object.DestroyImmediate(importedGroup);
            var renderers=model.GetComponentsInChildren<MeshRenderer>();
            foreach(var r in renderers)r.sharedMaterials=((JArray)binding["meshes"][r.name]).Select(n=>materials[(string)n]).ToArray();
            var group=locker.AddComponent<LODGroup>();var thresholds=new[]{.5f,.2f,.03f};var lods=new LOD[3];
            for(int n=0;n<3;n++)lods[n]=new LOD(thresholds[n],renderers.Where(r=>r.name.EndsWith("LOD"+n)).Cast<Renderer>().ToArray());
            group.SetLODs(lods);group.RecalculateBounds();group.fadeMode=LODFadeMode.None;
            var pivot=model.GetComponentsInChildren<Transform>().Single(t=>t.name=="Door_Pivot");
            var proposals=JObject.Parse(File.ReadAllText(Root+"/COLLISION_PROPOSALS.json"));
            foreach(var box in proposals["volumes"])
            {
                var go=new GameObject((string)box["name"]);go.transform.SetParent((bool)box["movingWithDoor"]?pivot:locker.transform,false);
                go.transform.position=locker.transform.TransformPoint(Convert(box["center"]));go.transform.rotation=locker.transform.rotation;
                var c=go.AddComponent<BoxCollider>();var size=box["size"];c.size=new Vector3((float)size[0],(float)size[2],(float)size[1]);
            }
            PrefabUtility.SaveAsPrefabAsset(locker,Root+"/LockerClosed.prefab");
            pivot.rotation=Quaternion.AngleAxis(105,Vector3.up)*pivot.rotation;locker.name="LockerOpen";
            PrefabUtility.SaveAsPrefabAsset(locker,Root+"/LockerOpen.prefab");
            UnityEngine.Object.DestroyImmediate(locker);
            var closed=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Root+"/LockerClosed.prefab"));closed.name="LockerClosed";closed.transform.position=new Vector3(-.65f,0,0);
            var open=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Root+"/LockerOpen.prefab"));open.name="LockerOpen";open.transform.position=new Vector3(.65f,0,0);
            var owner=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DevGame/VisualSlice/Content/ModelPorting/OwnerKolyaRigV1/OwnerKolyaRigV1.prefab");
            if(owner!=null){var character=(GameObject)PrefabUtility.InstantiatePrefab(owner);character.name="ScaleReference / статичная копия";character.transform.position+=new Vector3(2.2f,0,0);}
            var camera=new GameObject("Locker source camera").AddComponent<Camera>();camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.13f,.15f,.17f);camera.nearClipPlane=.03f;camera.farClipPlane=100;camera.fieldOfView=35;
            camera.transform.position=new Vector3(4,2.2f,6);camera.transform.LookAt(new Vector3(.65f,.95f,0));
            var ground=GameObject.CreatePrimitive(PrimitiveType.Plane);ground.name="NeutralFloor";ground.transform.localScale=Vector3.one*4;UnityEngine.Object.DestroyImmediate(ground.GetComponent<Collider>());
            var floor=new Material(Shader.Find("Standard")){color=new Color(.23f,.24f,.25f),name="NeutralFloor"};floor.SetFloat("_Glossiness",.15f);AssetDatabase.CreateAsset(floor,Visual+"/NeutralFloor.mat");ground.GetComponent<Renderer>().sharedMaterial=floor;
            Light("Key",1.2f,new Color(1,.95f,.88f),new Vector3(40,145,0),true);Light("Fill",.55f,new Color(.78f,.86f,1),new Vector3(30,-30,0),false);
            RenderSettings.ambientMode=AmbientMode.Trilight;RenderSettings.ambientSkyColor=new Color(.42f,.45f,.5f);RenderSettings.ambientEquatorColor=new Color(.24f,.25f,.27f);RenderSettings.ambientGroundColor=new Color(.12f,.12f,.12f);RenderSettings.skybox=null;
            AssetDatabase.SaveAssets();EditorSceneManager.SaveScene(scene,Scene);
        }
        private static Texture2D Texture(string relative,bool srgb,bool normal,bool alpha)
        {
            var path=Root+"/"+relative;var i=(TextureImporter)AssetImporter.GetAtPath(path);if(i==null)throw new InvalidOperationException("LOCKER_TEXTURE_MISSING");
            i.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;i.sRGBTexture=srgb;i.wrapMode=TextureWrapMode.Repeat;
            i.alphaSource=alpha?TextureImporterAlphaSource.FromInput:TextureImporterAlphaSource.None;i.alphaIsTransparency=false;i.convertToNormalmap=false;i.flipGreenChannel=false;i.textureCompression=TextureImporterCompression.Uncompressed;i.maxTextureSize=2048;i.SaveAndReimport();return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
        private static void Light(string name,float intensity,Color color,Vector3 angles,bool shadow)
        {var light=new GameObject(name).AddComponent<Light>();light.type=LightType.Directional;light.intensity=intensity;light.color=color;light.transform.rotation=Quaternion.Euler(angles);light.shadows=shadow?LightShadows.Soft:LightShadows.None;}
        public static void BuildClient()
        {
            const string path="Builds/V01/LockerLookdev/LockerLookdev.app";if(Directory.Exists(path))throw new InvalidOperationException("LOCKER_BUILD_EXISTS");
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{Scene},locationPathName=path,target=BuildTarget.StandaloneOSX,subtarget=(int)StandaloneBuildSubtarget.Player,options=BuildOptions.Development});
            var s=report.summary;File.WriteAllText(Output+"/build.json",JsonConvert.SerializeObject(new{result=s.result.ToString(),s.totalErrors,s.totalWarnings,bytes=s.totalSize,seconds=s.totalTime.TotalSeconds},Formatting.Indented));
            if(s.result!=BuildResult.Succeeded)throw new InvalidOperationException("LOCKER_BUILD_FAILED");
        }
    }
}
