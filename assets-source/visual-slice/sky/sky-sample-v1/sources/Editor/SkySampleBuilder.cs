using System;
using System.IO;
using DevGame.SkySampleV1;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DevGame.SkySampleV1.EditorTools
{
 public static class SkySampleBuilder
 {
  private const string Root="Assets/DevGame/SkySampleV1/";
  private static string Output=>Path.GetFullPath("../../../work/v01/sky-sample/r1");
  public static void Create()
  {
   if(File.Exists(Root+"SkyObservation.unity") || UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty)throw new InvalidOperationException("SKY_SAMPLE_SCENE_GUARD");
   var importer=(TextureImporter)AssetImporter.GetAtPath(Root+"CloudField.png");importer.textureShape=TextureImporterShape.Texture2D;importer.sRGBTexture=false;importer.wrapMode=TextureWrapMode.Repeat;importer.mipmapEnabled=true;importer.filterMode=FilterMode.Trilinear;importer.anisoLevel=4;importer.SaveAndReimport();
   var sky=new Material(Shader.Find("DevGame/SkySampleV1/LayeredSky"));sky.SetTexture("_Field",AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"CloudField.png"));AssetDatabase.CreateAsset(sky,Root+"Sky.mat");
   var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
   var groundMaterial=Surface("Ground",new Color(.24f,.265f,.22f));
   var mesh=Landscape();AssetDatabase.CreateAsset(mesh,Root+"Landscape.asset");var landscape=new GameObject("Own neutral terrain mesh");landscape.AddComponent<MeshFilter>().sharedMesh=mesh;landscape.AddComponent<MeshRenderer>().sharedMaterial=groundMaterial;
   var lightMat=Surface("ReferenceLight",new Color(.68f,.68f,.66f));var darkMat=Surface("ReferenceDark",new Color(.10f,.11f,.115f));
   Cube("Light target",new Vector3(-6,1,15),new Vector3(2,2,2),lightMat);Cube("Dark target",new Vector3(-3,1,15),new Vector3(2,2,2),darkMat);
   Cube("Shadow pole",new Vector3(3,4,14),new Vector3(.35f,8,.35f),darkMat);
   Cube("Shelter roof",new Vector3(8,3,6),new Vector3(7,.35f,8),darkMat);Cube("Shelter back",new Vector3(8,1.5f,10),new Vector3(7,3,.3f),groundMaterial);
   foreach(float distance in new[]{100,500,1000})Cube("Visibility target "+distance,new Vector3(-distance*.04f,4,distance),new Vector3(2,8,2),lightMat);
   var sun=new GameObject("Sample sun").AddComponent<Light>();sun.type=LightType.Directional;sun.shadows=LightShadows.Soft;sun.shadowStrength=.7f;
   var camera=new GameObject("Observation camera").AddComponent<Camera>();camera.transform.position=new Vector3(0,2,0);camera.transform.rotation=Quaternion.Euler(-12,-115,0);camera.fieldOfView=66;camera.nearClipPlane=.15f;camera.farClipPlane=10000;camera.clearFlags=CameraClearFlags.Skybox;camera.allowHDR=false;
   var driver=new GameObject("Local sky sample - not server clock").AddComponent<SkyPreview>();driver.observer=camera;driver.sunlight=sun;driver.skyMaterial=sky;
   RenderSettings.skybox=sky;RenderSettings.fog=true;RenderSettings.reflectionIntensity=0;
   EditorSceneManager.SaveScene(scene,Root+"SkyObservation.unity");AssetDatabase.SaveAssets();
   SelfCheck();
  }
  private static Material Surface(string name,Color color)
  {var m=new Material(Shader.Find("Standard"));m.color=color;m.SetFloat("_Glossiness",.08f);AssetDatabase.CreateAsset(m,Root+name+".mat");return m;}
  private static void Cube(string name,Vector3 position,Vector3 scale,Material material)
  {var g=GameObject.CreatePrimitive(PrimitiveType.Cube);g.name=name;g.transform.position=Quaternion.Euler(0,-115,0)*position;g.transform.rotation=Quaternion.Euler(0,-115,0);g.transform.localScale=scale;g.GetComponent<Renderer>().sharedMaterial=material;}
  private static Mesh Landscape()
  {
   const int n=96;var vertices=new Vector3[(n+1)*(n+1)];var triangles=new int[n*n*6];var uv=new Vector2[vertices.Length];
   for(int z=0;z<=n;z++)for(int x=0;x<=n;x++)
   {
    float px=(x/(float)n-.5f)*16000,pz=(z/(float)n-.5f)*16000;float radius=Mathf.Sqrt(px*px+pz*pz);
    float height=Mathf.SmoothStep(0,1,Mathf.InverseLerp(700,1900,radius))*(120+130*Mathf.Sin(px*.0006f+pz*.0002f)+80*Mathf.Sin(pz*.0011f-px*.0003f));
    vertices[z*(n+1)+x]=new Vector3(px,Mathf.Max(0,height),pz);uv[z*(n+1)+x]=new Vector2(x/(float)n,z/(float)n);
   }
   int i=0;for(int z=0;z<n;z++)for(int x=0;x<n;x++){int a=z*(n+1)+x;triangles[i++]=a;triangles[i++]=a+n+1;triangles[i++]=a+1;triangles[i++]=a+1;triangles[i++]=a+n+1;triangles[i++]=a+n+2;}
   var mesh=new Mesh {name="Own sky sample landscape",vertices=vertices,triangles=triangles,uv=uv};mesh.RecalculateNormals();mesh.RecalculateBounds();return mesh;
  }
  public static void RepairOwnTexture()
  {
   var importer=(TextureImporter)AssetImporter.GetAtPath(Root+"CloudField.png");importer.textureShape=TextureImporterShape.Texture2D;importer.sRGBTexture=false;importer.SaveAndReimport();
   var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"CloudField.png");if(texture==null)throw new Exception("SKY_FIELD_TEXTURE2D_REQUIRED");
   var material=AssetDatabase.LoadAssetAtPath<Material>(Root+"Sky.mat");material.SetTexture("_Field",texture);EditorUtility.SetDirty(material);AssetDatabase.SaveAssets();SelfCheck();
  }
  public static void SelfCheck()
  {
   var equinox=SkyPreview.SolarDirection(new DateTime(2026,3,20,12,0,0,DateTimeKind.Utc),0,0);
   var night=SkyPreview.SolarDirection(new DateTime(2026,3,20,0,0,0,DateTimeKind.Utc),0,0);
   if(equinox.y<.99f || night.y>-.99f)throw new Exception("SKY_SOLAR_CONTROL_FAILED");
   if(AssetDatabase.LoadAssetAtPath<Material>(Root+"Sky.mat").GetTexture("_Field")==null)throw new Exception("SKY_FIELD_BINDING_REQUIRED");
   var shader=AssetDatabase.LoadAssetAtPath<Shader>(Root+"LayeredSky.shader");if(ShaderUtil.ShaderHasError(shader))throw new Exception("SKY_SHADER_IMPORT_FAILED");
   File.WriteAllText(Output+"/self-check.json",$"{{\"solarNoonY\":{equinox.y.ToString(System.Globalization.CultureInfo.InvariantCulture)},\"solarMidnightY\":{night.y.ToString(System.Globalization.CultureInfo.InvariantCulture)},\"shaderErrors\":false}}");
  }
  public static void Build()
  {
   string path="../../../work/v01/sky-sample/r1/Client2/SkySample.app";
   if(Directory.Exists(path))throw new InvalidOperationException("SKY_BUILD_EXISTS");
   SelfCheck();var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {scenes=new[]{Root+"SkyObservation.unity"},locationPathName=path,target=BuildTarget.StandaloneOSX,subtarget=(int)StandaloneBuildSubtarget.Player,options=BuildOptions.Development});
   var s=report.summary;File.WriteAllText(Output+"/build.json",$"{{\"result\":\"{s.result}\",\"errors\":{s.totalErrors},\"warnings\":{s.totalWarnings},\"bytes\":{s.totalSize}}}");
   if(s.result!=BuildResult.Succeeded)throw new Exception("SKY_BUILD_FAILED");
  }
 }
}
