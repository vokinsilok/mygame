using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
using DevGame.RealismSample;
namespace DevGame.RealismSample.Editor {
 public static class RealismSampleBuilder {
  const string Package="Packages/com.devgame.realism-sample";
  const string Root=Package+"/Ready";
  const string SceneRoot="Assets/RealismYard/Scenes";
  [Serializable]sealed class Manifest{public string version,sky;public Mat[] materials;public Model[] models;public bool boltAction,optic;}
  [Serializable]sealed class Mat{public string name,alphaMode,baseTexture,normalTexture,maskTexture,aoTexture,macroTexture,macroMask,cleanBaseTexture,cleanNormalTexture,cleanMaskTexture,cleanAoTexture;public float[] color,emission,macroMean,textureScale;public float metallic,roughness,normalStrength,tileMeters,cutoff;}
  [Serializable]sealed class Model{public string kind,path;}
  [Serializable]sealed class Placement{public Spawn spawn;public Collision[] colliders;public Lods[] lodGroups;}
  [Serializable]sealed class Spawn{public float[] position,lookAt;public float eyeHeight,bodyRadius;}
  [Serializable]sealed class Collision{public string node,type;public float[] centerUnity,size;public float radius,height;public int direction;}
  [Serializable]sealed class Lods{public string lod0,lod1;public float[] screenRelativeTransitionHeight;}
  [Serializable]sealed class LightProfile{public string renderer="Built-in",colourSpace="Linear",skyMaterial;public float[] sunEuler={38,-48,0},sunColour={1,.98f,.94f},ambientSky={.34f,.40f,.48f},ambientEquator={.22f,.25f,.28f},ambientGround={.12f,.115f,.10f},fogColour={.48f,.54f,.60f};public float sunIntensity=1.15f,skyExposure=.85f,skyRotation=145,fogDensity=.0025f,exposure=.85f;}
  static Vector3 V(float[] a)=>new Vector3(a[0],a[1],a[2]);
  static string Key(string value)=>Regex.Replace(value.Replace(" (Instance)",""),"[^a-zA-Z0-9]","").ToLowerInvariant();
  static readonly Dictionary<string,Texture2D> textureCache=new Dictionary<string,Texture2D>();
  static Texture2D Texture(string path,bool normal=false,bool srgb=false,bool cutout=false){
   if(string.IsNullOrEmpty(path))return null;
   if(textureCache.TryGetValue(path,out var cached))return cached;
   var importer=AssetImporter.GetAtPath(path) as TextureImporter;if(importer==null)throw new Exception("Missing texture "+path);
   int max=path.Contains("8k.hdr")?8192:path.Contains("YardGround")?4096:2048;var type=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
   bool hero=path.Contains("FP_")||path.Contains("M700")||path.Contains("SniperR700")||path.Contains("gravel_floor")||path.Contains("YardGround")||path.Contains("_T_tor")||path.Contains("_T_glo")||path.Contains("_T_han");var compression=hero?TextureImporterCompression.Uncompressed:TextureImporterCompression.CompressedHQ;
   if(importer.textureType!=type||importer.sRGBTexture!=srgb||importer.maxTextureSize!=max||!importer.mipmapEnabled||importer.anisoLevel!=16||importer.textureCompression!=compression||importer.filterMode!=FilterMode.Trilinear||importer.mipMapsPreserveCoverage!=cutout){
    importer.textureType=type;importer.sRGBTexture=srgb;importer.maxTextureSize=max;importer.mipmapEnabled=true;importer.anisoLevel=16;importer.textureCompression=compression;importer.filterMode=FilterMode.Trilinear;importer.mipMapsPreserveCoverage=cutout;if(cutout)importer.alphaTestReferenceValue=.38f;importer.SaveAndReimport();
   }
   var result=AssetDatabase.LoadAssetAtPath<Texture2D>(path);if(result==null)throw new Exception("Texture failed "+path);textureCache[path]=result;return result;
  }
  static Material Material(Mat source){
   string path=Root+"/Materials/"+source.name+".mat";var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
   bool foliage=source.name=="TreeV3_Foliage";var shader=Shader.Find(!string.IsNullOrEmpty(source.cleanBaseTexture)?"DevGame/RealismSample/WallWeathering":source.tileMeters>0?"DevGame/RealismSample/GroundDetail":"Standard");if(shader==null)throw new Exception("Material shader unavailable");
   if(mat==null){mat=new Material(shader);AssetDatabase.CreateAsset(mat,path);}else mat.shader=shader;
   mat.color=new Color(source.color[0],source.color[1],source.color[2],source.color.Length>3?source.color[3]:1);
   mat.SetFloat("_Metallic",source.metallic);mat.SetFloat("_Glossiness",1-source.roughness);
   if(source.emission!=null&&source.emission[0]+source.emission[1]+source.emission[2]>0){mat.SetColor("_EmissionColor",new Color(source.emission[0],source.emission[1],source.emission[2]));mat.EnableKeyword("_EMISSION");}
   mat.SetTexture("_MainTex",Texture(source.baseTexture,false,true,source.alphaMode.Equals("Cutout",StringComparison.OrdinalIgnoreCase)));
   if(!string.IsNullOrEmpty(source.normalTexture)){mat.SetTexture("_BumpMap",Texture(source.normalTexture,true));mat.SetFloat("_BumpScale",source.tileMeters>0?.7f:source.normalStrength);mat.EnableKeyword("_NORMALMAP");}
   if(!string.IsNullOrEmpty(source.maskTexture)){mat.SetTexture("_MetallicGlossMap",Texture(source.maskTexture));mat.SetFloat("_GlossMapScale",1);mat.EnableKeyword("_METALLICGLOSSMAP");}
   if(source.name.StartsWith("MI_tor")||source.name.StartsWith("MI_thr")){mat.SetFloat("_GlossMapScale",.28f);mat.SetFloat("_BumpScale",.55f);}else if(source.name.StartsWith("MI_glo")){mat.SetFloat("_GlossMapScale",.45f);mat.SetFloat("_BumpScale",.7f);}
   if(!string.IsNullOrEmpty(source.aoTexture)){mat.SetTexture("_OcclusionMap",Texture(source.aoTexture));mat.SetFloat("_OcclusionStrength",.8f);}
   if(!string.IsNullOrEmpty(source.cleanBaseTexture)){mat.SetTexture("_CleanTex",Texture(source.cleanBaseTexture,false,true));mat.SetTexture("_CleanNormal",Texture(source.cleanNormalTexture,true));mat.SetTexture("_CleanMask",Texture(source.cleanMaskTexture));mat.SetTexture("_CleanAO",Texture(source.cleanAoTexture));}
   var repeat=source.textureScale!=null&&source.textureScale.Length==2?new Vector2(source.textureScale[0],source.textureScale[1]):Vector2.one;
   foreach(string map in new[]{"_MainTex","_BumpMap","_MetallicGlossMap","_OcclusionMap"}){mat.SetTextureScale(map,repeat);mat.SetTextureOffset(map,Vector2.zero);}
   if(source.tileMeters>0){mat.SetFloat("_TileMeters",source.tileMeters);mat.SetTexture("_MacroTex",Texture(source.macroTexture,false,true));mat.SetTexture("_MacroMask",Texture(source.macroMask));mat.SetVector("_MacroMean",new Vector4(source.macroMean[0],source.macroMean[1],source.macroMean[2],1));}
   if(source.alphaMode.Equals("Cutout",StringComparison.OrdinalIgnoreCase)){mat.SetFloat("_Mode",1);mat.SetFloat("_Cutoff",foliage?.38f:source.cutoff>0?source.cutoff:.42f);mat.SetOverrideTag("RenderType","TransparentCutout");mat.SetInt("_SrcBlend",(int)BlendMode.One);mat.SetInt("_DstBlend",(int)BlendMode.Zero);mat.SetInt("_ZWrite",1);mat.DisableKeyword("_ALPHABLEND_ON");mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");mat.EnableKeyword("_ALPHATEST_ON");mat.renderQueue=2450;}
   if(source.alphaMode.Equals("Blend",StringComparison.OrdinalIgnoreCase)||source.alphaMode.Equals("Transparent",StringComparison.OrdinalIgnoreCase)){
    mat.SetFloat("_Mode",3);mat.SetInt("_SrcBlend",(int)BlendMode.One);mat.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);mat.SetInt("_ZWrite",0);mat.EnableKeyword("_ALPHAPREMULTIPLY_ON");mat.renderQueue=3000;
   }
   if(source.name=="FP_Optic1x_Lens"){
    mat.shader=Shader.Find("DevGame/RealismSample/Optic1xReticle");if(mat.shader==null)throw new Exception("Optic lens shader unavailable");
    mat.SetColor("_GlassColor",new Color(.07f,.18f,.20f,.07f));mat.SetColor("_ReticleColor",new Color(5,.025f,.01f,1));mat.SetFloat("_AngularRadius",.00058f);mat.renderQueue=3010;
   }
   EditorUtility.SetDirty(mat);return mat;
  }
  static GameObject Import(Model source,Dictionary<string,Material> materials){
   var importer=AssetImporter.GetAtPath(source.path) as ModelImporter;
   if(importer==null)throw new Exception("Missing FBX "+source.path);
   importer.globalScale=1;importer.useFileScale=true;importer.importCameras=false;importer.importLights=false;
   importer.importNormals=ModelImporterNormals.Import;importer.importTangents=ModelImporterTangents.CalculateMikk;
   importer.materialImportMode=ModelImporterMaterialImportMode.ImportStandard;
   importer.isReadable=true;importer.importAnimation=source.kind=="first-person";importer.animationType=source.kind=="first-person"?ModelImporterAnimationType.Generic:ModelImporterAnimationType.None;importer.SaveAndReimport();
   if(source.kind=="first-person"){importer.skinWeights=ModelImporterSkinWeights.Custom;importer.maxBonesPerVertex=8;importer.SaveAndReimport();}
   var asset=AssetDatabase.LoadAssetAtPath<GameObject>(source.path);var obj=(GameObject)PrefabUtility.InstantiatePrefab(asset);PrefabUtility.UnpackPrefabInstance(obj,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);obj.name=source.kind=="environment"?"RealismYard":source.kind=="first-person"?"FirstPerson":source.kind=="optic"?"Optic1x":"VegetationTemplate";
   foreach(var automaticLod in obj.GetComponentsInChildren<LODGroup>(true))UnityEngine.Object.DestroyImmediate(automaticLod);
   var unresolved=new HashSet<string>();
   foreach(var renderer in obj.GetComponentsInChildren<Renderer>(true)){
    var original=renderer.sharedMaterials;var next=new Material[original.Length];
    for(int i=0;i<original.Length;i++){string name=original[i]!=null?original[i].name:"<null>";if(!materials.TryGetValue(Key(name),out next[i]))unresolved.Add(name);}
    renderer.sharedMaterials=next;
    if(source.kind=="first-person"||source.kind=="optic"){renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=true;renderer.gameObject.layer=30;}
    else {GameObjectUtility.SetStaticEditorFlags(renderer.gameObject,StaticEditorFlags.BatchingStatic);if(next.Any(m=>m!=null&&m.renderQueue>=3000))renderer.shadowCastingMode=ShadowCastingMode.Off;}
    if(renderer.name.StartsWith("COL_")){renderer.enabled=false;continue;}
   }
   if(unresolved.Count>0)throw new Exception("Unbound materials "+source.kind+": "+string.Join(", ",unresolved));
   if(source.kind=="environment")CorrectWallUvs(obj);
   return obj;
  }
  static void CorrectWallUvs(GameObject environment){
   var names=new HashSet<string>{"Building_WeatheredPlaster","Building_ExposedBrick","Building_Concrete","Concrete_Plinth"};int count=0;
   foreach(var filter in environment.GetComponentsInChildren<MeshFilter>(true)){
    var renderer=filter.GetComponent<Renderer>();var original=filter.sharedMesh;
    if(renderer==null||original==null||renderer.sharedMaterials.Length==0||!renderer.sharedMaterials.All(m=>m!=null&&names.Contains(m.name)))continue;
    var mesh=UnityEngine.Object.Instantiate(original);var vertices=mesh.vertices;var normals=mesh.normals;var uv=new Vector2[vertices.Length];
    if(normals.Length!=vertices.Length)throw new Exception("Wall mesh has no authored normals: "+filter.name);
    for(int i=0;i<vertices.Length;i++){
     Vector3 p=filter.transform.TransformPoint(vertices[i]),n=filter.transform.TransformDirection(normals[i]).normalized;
     // Source box UVs used a different axis on each face. Keep masonry horizontal
     // and height vertical, with the original two-metre physical material repeat.
     if(Mathf.Abs(n.y)>Mathf.Max(Mathf.Abs(n.x),Mathf.Abs(n.z)))uv[i]=new Vector2(p.x,-Mathf.Sign(n.y)*p.z)*.5f;
     else if(Mathf.Abs(n.x)>Mathf.Abs(n.z))uv[i]=new Vector2(Mathf.Sign(n.x)*p.z,p.y)*.5f;
     else uv[i]=new Vector2(-Mathf.Sign(n.z)*p.x,p.y)*.5f;
    }
    mesh.uv=uv;mesh.RecalculateTangents();mesh.name=original.name+"_PhysicalWallUV";
    string path=Root+"/Meshes/WallUV_"+Key(filter.name)+".asset";var existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);
    if(existing==null)AssetDatabase.CreateAsset(mesh,path);else{EditorUtility.CopySerialized(mesh,existing);UnityEngine.Object.DestroyImmediate(mesh);mesh=existing;}
    filter.sharedMesh=mesh;count++;
   }
   Debug.Log("ART_PHYSICAL_WALL_UV meshes="+count+" repeatMetres=2 sourceFBXUnchanged=true");
  }
  static void ConfigureEnvironment(GameObject env,Placement placement){
   Transform markerX=Find(env.transform,"Marker_PositiveX"),markerZ=Find(env.transform,"Marker_PositiveZ");
   if(markerX!=null&&markerZ!=null){
    if(markerX.position.x<0)env.transform.localScale=new Vector3(-1,1,1);
    Debug.Log("ART_AXIS_MARKERS X="+markerX.position+" Z="+markerZ.position);
    if(Vector3.Distance(markerX.position,new Vector3(3,0,0))>.05f||Vector3.Distance(markerZ.position,new Vector3(0,0,3))>.05f)throw new Exception("Environment axis/scale mismatch");
   }
   var nodes=env.GetComponentsInChildren<Transform>(true).GroupBy(t=>t.name).ToDictionary(g=>g.Key,g=>g.First());
   var collisions=new GameObject("Yard collision volumes");collisions.transform.SetParent(env.transform,false);
   foreach(var item in placement.colliders){
    if(item.type=="Box"&&item.centerUnity!=null&&item.size!=null){var go=new GameObject(item.node+" Collision");go.transform.SetParent(collisions.transform,false);go.transform.position=V(item.centerUnity);go.AddComponent<BoxCollider>().size=V(item.size);}
    else if(item.type=="Capsule"&&item.centerUnity!=null){var go=new GameObject(item.node+" Collision");go.transform.SetParent(collisions.transform,false);go.transform.position=V(item.centerUnity);var c=go.AddComponent<CapsuleCollider>();c.radius=item.radius;c.height=item.height;c.direction=item.direction;}
    else if(item.type=="Mesh"&&nodes.TryGetValue(item.node,out var node)){var filter=node.GetComponent<MeshFilter>();if(filter!=null&&filter.sharedMesh!=null)node.gameObject.AddComponent<MeshCollider>().sharedMesh=filter.sharedMesh;}
   }
   foreach(var item in placement.lodGroups){
    if(!nodes.TryGetValue(item.lod0,out var a)||!nodes.TryGetValue(item.lod1,out var b))continue;
    a.gameObject.SetActive(true);b.gameObject.SetActive(true);var go=new GameObject(item.lod0+" Group");go.transform.SetParent(env.transform,false);a.SetParent(go.transform,true);b.SetParent(go.transform,true);
    var group=go.AddComponent<LODGroup>();group.SetLODs(new[]{new LOD(item.screenRelativeTransitionHeight[0],a.GetComponentsInChildren<Renderer>()),new LOD(item.screenRelativeTransitionHeight[1],b.GetComponentsInChildren<Renderer>())});group.RecalculateBounds();
   }
  }
  static Transform Find(Transform root,params string[] terms){var all=root.GetComponentsInChildren<Transform>(true);foreach(var t in all)if(terms.Any(s=>t.name.Equals(s,StringComparison.OrdinalIgnoreCase)))return t;foreach(var t in all)if(terms.Any(s=>t.name.IndexOf(s,StringComparison.OrdinalIgnoreCase)>=0))return t;return null;}
  static void ReplaceVegetation(GameObject env,GameObject template,GameObject lodTemplate){
   if(template==null)return;var forest=new GameObject("Photographic fir grove");forest.transform.SetParent(env.transform,false);
   var referenceRenderers=template.GetComponentsInChildren<Renderer>(true);Bounds reference=referenceRenderers[0].bounds;foreach(var r in referenceRenderers)reference.Encapsulate(r.bounds);float referenceHeight=reference.size.y;
   if(referenceHeight<.0001f||reference.size.y<Mathf.Max(reference.size.x,reference.size.z)*.6f)throw new Exception("Tree template needs upright scale check: "+reference.size);
   var anchors=env.GetComponentsInChildren<Transform>(true).Where(t=>Regex.IsMatch(t.name,@"^VEG_Tree_\d+_LOD0$")||t.name.StartsWith("VEG_Sapling_")).ToArray();int count=0;
   foreach(var anchor in anchors){
    if(anchor==null)continue;
    var oldRenderers=anchor.GetComponentsInChildren<Renderer>(true);if(oldRenderers.Length==0)continue;Bounds oldBounds=oldRenderers[0].bounds;foreach(var r in oldRenderers)oldBounds.Encapsulate(r.bounds);float ratio=oldBounds.size.y/referenceHeight;
    var tree=new GameObject("Photo fir "+count++);tree.transform.SetParent(forest.transform,false);tree.transform.position=anchor.position;tree.transform.rotation=Quaternion.Euler(0,count*137.508f,0);tree.transform.localScale=Vector3.one*ratio;
    var a=UnityEngine.Object.Instantiate(template,tree.transform,false);a.name="Fir LOD0";
    if(lodTemplate!=null){var b=UnityEngine.Object.Instantiate(lodTemplate,tree.transform,false);b.name="Fir LOD1";var group=tree.AddComponent<LODGroup>();group.SetLODs(new[]{new LOD(.18f,a.GetComponentsInChildren<Renderer>()),new LOD(.018f,b.GetComponentsInChildren<Renderer>())});group.RecalculateBounds();}
    Transform oldParent=anchor.parent;var oldGroup=oldParent.GetComponent<LODGroup>();bool ownGroup=oldGroup!=null&&oldParent!=env.transform&&oldParent.name==anchor.name+" Group";UnityEngine.Object.DestroyImmediate(ownGroup?oldParent.gameObject:anchor.gameObject);
   }
   Debug.Log("ART_PHOTO_TREES "+count+" referenceHeight="+referenceHeight);UnityEngine.Object.DestroyImmediate(template);if(lodTemplate!=null)UnityEngine.Object.DestroyImmediate(lodTemplate);
  }
  static void AlignFirstPerson(GameObject fp){
   Transform weapon=Find(fp.transform,"WeaponRoot"),muzzle=Find(fp.transform,"Muzzle");if(weapon==null||muzzle==null)throw new Exception("FP sockets missing");
   if(muzzle.position.z<weapon.position.z)fp.transform.rotation=Quaternion.Euler(0,180,0)*fp.transform.rotation;
   if(weapon.position.x<0)fp.transform.localScale=Vector3.Scale(fp.transform.localScale,new Vector3(-1,1,1));
   foreach(var r in fp.GetComponentsInChildren<SkinnedMeshRenderer>())r.updateWhenOffscreen=true;
   Debug.Log("ART_FP_IMPORT Weapon="+weapon.position+" Muzzle="+muzzle.position+" scale="+fp.transform.localScale);
   if(weapon.position.x<0||muzzle.position.z<=weapon.position.z||Mathf.Abs(weapon.position.y)>1)throw new Exception("FP orientation mismatch");
  }
  static void CombineWeapon(GameObject fp){
   var weapon=Find(fp.transform,"WeaponRoot");if(weapon==null)return;
   var pivots=new[]{weapon,Find(weapon,"MagazinePivot"),Find(weapon,"BoltPivot")}.Where(t=>t!=null).ToArray();
   foreach(var pivot in pivots){
    var groups=new Dictionary<Material,List<CombineInstance>>();var originals=new HashSet<MeshRenderer>();
    foreach(var filter in pivot.GetComponentsInChildren<MeshFilter>(true)){
     var renderer=filter.GetComponent<MeshRenderer>();if(renderer==null||!renderer.enabled||filter.sharedMesh==null)continue;
     if(pivots.Any(other=>other!=pivot&&other.IsChildOf(pivot)&&filter.transform.IsChildOf(other)))continue;
     for(int i=0;i<filter.sharedMesh.subMeshCount;i++){
      var mat=renderer.sharedMaterials[Mathf.Min(i,renderer.sharedMaterials.Length-1)];if(!groups.TryGetValue(mat,out var list))groups[mat]=list=new List<CombineInstance>();
      list.Add(new CombineInstance{mesh=filter.sharedMesh,subMeshIndex=i,transform=pivot.worldToLocalMatrix*filter.transform.localToWorldMatrix});originals.Add(renderer);
     }
    }
    foreach(var entry in groups){
     var mesh=new Mesh{indexFormat=IndexFormat.UInt32};mesh.CombineMeshes(entry.Value.ToArray(),true,true);mesh.name=pivot.name+"_"+entry.Key.name;
     string meshPath=Root+"/Meshes/"+mesh.name+".asset";var existing=AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
     if(existing!=null){EditorUtility.CopySerialized(mesh,existing);UnityEngine.Object.DestroyImmediate(mesh);mesh=existing;}else AssetDatabase.CreateAsset(mesh,meshPath);
     var go=new GameObject("Batched "+entry.Key.name);go.layer=30;go.transform.SetParent(pivot,false);go.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=entry.Key;renderer.shadowCastingMode=ShadowCastingMode.Off;
    }
    foreach(var renderer in originals)renderer.enabled=false;
   }
  }
  public static void Build(){
   string project=Path.GetFullPath(Application.dataPath).Replace('\\','/');if(!project.EndsWith("/work/art-sample/PreviewProject/Assets",StringComparison.Ordinal))throw new InvalidOperationException("ART builder is limited to its isolated PreviewProject; it must not change the gameplay project");
   textureCache.Clear();
   string packagePath=UnityEditor.PackageManager.PackageInfo.FindForAssetPath(Package+"/package.json").resolvedPath;foreach(string folder in new[]{"Materials","Prefabs","Meshes"})Directory.CreateDirectory(Path.Combine(packagePath,"Ready",folder));Directory.CreateDirectory(SceneRoot);AssetDatabase.Refresh();
   PlayerSettings.companyName="DevGame";PlayerSettings.productName="Realism Yard";PlayerSettings.bundleVersion="0.1.0";PlayerSettings.colorSpace=ColorSpace.Linear;
   PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone,ScriptingImplementation.Mono2x);
   UnityEditor.OSXStandalone.UserBuildSettings.architecture=UnityEditor.Build.OSArchitecture.ARM64;
   PlayerSettings.defaultScreenWidth=1600;PlayerSettings.defaultScreenHeight=900;PlayerSettings.fullScreenMode=FullScreenMode.Windowed;
   PlayerSettings.runInBackground=true;PlayerSettings.macOS.buildNumber="1";
   QualitySettings.antiAliasing=4;QualitySettings.shadows=ShadowQuality.All;QualitySettings.shadowResolution=ShadowResolution.VeryHigh;QualitySettings.shadowDistance=85;
   QualitySettings.shadowCascades=4;QualitySettings.lodBias=1.2f;QualitySettings.anisotropicFiltering=AnisotropicFiltering.ForceEnable;QualitySettings.vSyncCount=1;
   QualitySettings.skinWeights=SkinWeights.Unlimited;QualitySettings.realtimeReflectionProbes=true;
   var manifestAsset=AssetDatabase.LoadAssetAtPath<TextAsset>(Package+"/Content/ImportManifest.json");if(manifestAsset==null)throw new Exception("Import manifest unavailable");
   var manifest=JsonUtility.FromJson<Manifest>(manifestAsset.text);
   PlayerSettings.bundleVersion=manifest.version.Contains("v4")?"0.4.0":manifest.version.Contains("v3")?"0.3.0":manifest.version.Contains("v2")?"0.2.0":"0.1.0";PlayerSettings.macOS.buildNumber=manifest.version.Contains("v4")?"4":manifest.version.Contains("v3")?"3":manifest.version.Contains("v2")?"2":"1";
   var materials=new Dictionary<string,Material>();foreach(var m in manifest.materials)materials[Key(m.name)]=Material(m);
   var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
   GameObject env=null,fp=null,vegetation=null,vegetationLod=null,optic=null,gravel=null;foreach(var model in manifest.models){var obj=Import(model,materials);if(model.kind=="environment")env=obj;else if(model.kind=="first-person")fp=obj;else if(model.kind=="vegetation")vegetation=obj;else if(model.kind=="vegetation-lod1")vegetationLod=obj;else if(model.kind=="optic")optic=obj;else if(model.kind=="gravel")gravel=obj;}
   var placement=JsonUtility.FromJson<Placement>(AssetDatabase.LoadAssetAtPath<TextAsset>(Package+"/Content/EnvironmentPlacement.json").text);ConfigureEnvironment(env,placement);
   ReplaceVegetation(env,vegetation,vegetationLod);
   YardDressing.Build(env);
   if(gravel!=null){foreach(var r in env.GetComponentsInChildren<Renderer>())if(r.name.StartsWith("GEO_Ground_GravelScatter_"))r.enabled=false;gravel.name="Outward-facing gravel scatter";gravel.transform.SetParent(env.transform,true);}
   foreach(var r in env.GetComponentsInChildren<Renderer>())if(r.name.StartsWith("GEO_Ground_Puddle_"))r.enabled=false;
   env.AddComponent<WallWeatheringOrigin>().Targets=env.GetComponentsInChildren<Renderer>().Where(r=>r.sharedMaterials.Any(m=>m!=null&&m.shader.name=="DevGame/RealismSample/WallWeathering")).ToArray();
   AlignFirstPerson(fp);CombineWeapon(fp);
   if(optic!=null){
    var weapon=Find(fp.transform,"WeaponRoot");Vector3 originalScale=optic.transform.lossyScale;Quaternion originalRotation=optic.transform.rotation;
    // FBX WeaponRoot has a basis-conversion rotation: its Transform axes are
    // not the authored weapon-local Unity axes described by the source contract.
    optic.transform.SetParent(weapon,true);optic.transform.position=weapon.position;optic.transform.rotation=fp.transform.rotation*originalRotation;
    Vector3 parentScale=weapon.lossyScale;optic.transform.localScale=new Vector3(originalScale.x/parentScale.x,originalScale.y/parentScale.y,originalScale.z/parentScale.z);
    foreach(var r in optic.GetComponentsInChildren<Renderer>())if(r.sharedMaterials.Any(m=>m.name=="FP_Optic1x_Lens")){var binder=r.gameObject.AddComponent<OpticReticleDirection>();binder.SightOrigin=Find(optic.transform,"ADS_Optic");binder.SightForward=Find(optic.transform,"Optic1x_ReticleAnchor");}
   }
   var sky=AssetDatabase.LoadAssetAtPath<Material>(Root+"/Materials/YardSky.mat");if(sky==null){sky=new Material(Shader.Find("Skybox/Panoramic"));AssetDatabase.CreateAsset(sky,Root+"/Materials/YardSky.mat");}sky.SetTexture("_MainTex",Texture(manifest.sky));sky.SetFloat("_Exposure",.85f);sky.SetFloat("_Rotation",145);EditorUtility.SetDirty(sky);RenderSettings.skybox=sky;
   RenderSettings.ambientMode=AmbientMode.Trilight;RenderSettings.ambientSkyColor=new Color(.34f,.40f,.48f);RenderSettings.ambientEquatorColor=new Color(.22f,.25f,.28f);RenderSettings.ambientGroundColor=new Color(.12f,.115f,.10f);RenderSettings.ambientIntensity=1;RenderSettings.reflectionIntensity=.7f;RenderSettings.fog=true;RenderSettings.fogMode=FogMode.ExponentialSquared;RenderSettings.fogColor=new Color(.48f,.54f,.60f);RenderSettings.fogDensity=.0025f;
   var sun=new GameObject("Afternoon sun").AddComponent<Light>();sun.type=LightType.Directional;sun.transform.rotation=Quaternion.Euler(38,-48,0);sun.color=new Color(1,.98f,.94f);sun.intensity=1.15f;sun.shadows=LightShadows.Soft;sun.shadowBias=.025f;sun.shadowNormalBias=.2f;RenderSettings.sun=sun;
   var probe=new GameObject("Yard reflections").AddComponent<ReflectionProbe>();probe.transform.position=new Vector3(-2,3,0);probe.size=new Vector3(90,25,90);probe.resolution=256;probe.hdr=true;probe.boxProjection=true;probe.mode=ReflectionProbeMode.Realtime;probe.refreshMode=ReflectionProbeRefreshMode.OnAwake;probe.timeSlicingMode=ReflectionProbeTimeSlicingMode.AllFacesAtOnce;probe.cullingMask=~(1<<30);
   var indoorProbe=new GameObject("Workshop reflections").AddComponent<ReflectionProbe>();indoorProbe.transform.position=new Vector3(-3.5f,2.2f,8.8f);indoorProbe.size=new Vector3(12.8f,5.8f,10);indoorProbe.importance=5;indoorProbe.blendDistance=.8f;indoorProbe.resolution=128;indoorProbe.hdr=true;indoorProbe.boxProjection=true;indoorProbe.mode=ReflectionProbeMode.Realtime;indoorProbe.refreshMode=ReflectionProbeRefreshMode.OnAwake;indoorProbe.cullingMask=~(1<<30);
   var bounce=new GameObject("Door daylight bounce").AddComponent<Light>();bounce.type=LightType.Point;bounce.transform.position=new Vector3(-.4f,2.5f,5.1f);bounce.color=new Color(.78f,.86f,1);bounce.intensity=.8f;bounce.range=6;bounce.shadows=LightShadows.Soft;bounce.shadowBias=.03f;
   var lampMaterial=AssetDatabase.LoadAssetAtPath<Material>(Root+"/Materials/Workshop lamp.mat");if(lampMaterial==null){lampMaterial=new Material(Shader.Find("Standard"));AssetDatabase.CreateAsset(lampMaterial,Root+"/Materials/Workshop lamp.mat");}lampMaterial.color=new Color(.8f,.85f,.87f);lampMaterial.SetColor("_EmissionColor",new Color(2,2.2f,2.3f));lampMaterial.EnableKeyword("_EMISSION");
   for(int i=0;i<2;i++){var tube=GameObject.CreatePrimitive(PrimitiveType.Cylinder);tube.name="Workshop fluorescent tube "+i;tube.transform.position=new Vector3(-3.5f,2.95f,8.4f+i*.16f);tube.transform.rotation=Quaternion.Euler(0,0,90);tube.transform.localScale=new Vector3(.025f,.65f,.025f);tube.GetComponent<Renderer>().sharedMaterial=lampMaterial;UnityEngine.Object.DestroyImmediate(tube.GetComponent<Collider>());}
   var workLight=new GameObject("Workshop light").AddComponent<Light>();workLight.type=LightType.Point;workLight.transform.position=new Vector3(-3.5f,2.65f,8.5f);workLight.color=new Color(.88f,.94f,1);workLight.intensity=2.2f;workLight.range=8;workLight.shadows=LightShadows.Soft;workLight.shadowBias=.025f;
   var player=new GameObject("Preview visitor");Vector3 start=V(placement.spawn.position)-Vector3.up*placement.spawn.eyeHeight;player.transform.position=start+Vector3.up*.05f;Vector3 look=V(placement.spawn.lookAt)-V(placement.spawn.position);player.transform.rotation=Quaternion.Euler(0,Quaternion.LookRotation(look).eulerAngles.y,0);
   var capsule=player.AddComponent<CharacterController>();capsule.height=1.8f;capsule.radius=.28f;capsule.center=new Vector3(0,.9f,0);capsule.stepOffset=.25f;capsule.slopeLimit=48;
   var camera=new GameObject("First person camera").AddComponent<Camera>();camera.tag="MainCamera";camera.transform.SetParent(player.transform,false);camera.transform.localPosition=new Vector3(0,1.72f,0);camera.fieldOfView=70;camera.nearClipPlane=.025f;camera.farClipPlane=400;camera.renderingPath=RenderingPath.Forward;camera.allowHDR=true;camera.allowMSAA=true;camera.gameObject.AddComponent<AudioListener>();
   var grade=camera.gameObject.AddComponent<RealismGrade>();grade.Shader=Shader.Find("DevGame/RealismSample/NeutralGrade");grade.Exposure=.85f;
   var viewRoot=new GameObject("Camera relative first person");viewRoot.transform.SetParent(camera.transform,false);fp.transform.SetParent(viewRoot.transform,false);
   var controller=player.AddComponent<RealismWalkthrough>();controller.WorldCamera=camera;controller.ViewModel=viewRoot.transform;controller.Sun=sun;controller.Version=manifest.version;controller.BoltAction=manifest.boltAction;
   controller.WeaponRoot=Find(fp.transform,"WeaponRoot");controller.Magazine=manifest.boltAction?null:Find(fp.transform,"MagazinePivot");controller.Bolt=manifest.boltAction?Find(fp.transform,"BOLT"):Find(fp.transform,"BoltPivot");controller.Muzzle=Find(fp.transform,"Muzzle");
   var ads=Find(fp.transform,optic!=null?"ADS_Optic":"ADS");if(ads!=null){Vector3 a=camera.transform.InverseTransformPoint(ads.position);float depth=optic!=null?.18f-camera.transform.InverseTransformPoint(controller.WeaponRoot.position).z:-.06f;controller.AdsPosition=new Vector3(-a.x,-a.y,depth);Debug.Log("ART_ADS "+ads.name+" camera="+a+" delta="+controller.AdsPosition);}
   var flash=new GameObject("Local recoil light").AddComponent<Light>();flash.type=LightType.Point;flash.color=new Color(1,.48f,.13f);flash.range=2;flash.intensity=2;flash.enabled=false;flash.transform.SetParent(fp.transform,false);controller.MuzzleLight=flash;
   var lightRig=new GameObject("Yard lighting");foreach(var go in scene.GetRootGameObjects())if(go!=lightRig&&(go.GetComponent<Light>()!=null||go.GetComponent<ReflectionProbe>()!=null||go.name.StartsWith("Workshop fluorescent tube")))go.transform.SetParent(lightRig.transform,true);
   PrefabUtility.SaveAsPrefabAsset(lightRig,Root+"/Prefabs/YardLighting.prefab");File.WriteAllText(Path.Combine(packagePath,"Ready","LIGHTING_PROFILE.json"),JsonUtility.ToJson(new LightProfile{skyMaterial=Root+"/Materials/YardSky.mat"},true));AssetDatabase.ImportAsset(Root+"/LIGHTING_PROFILE.json");
   PrefabUtility.SaveAsPrefabAsset(env,Root+"/Prefabs/Yard.prefab");PrefabUtility.SaveAsPrefabAsset(viewRoot,Root+"/Prefabs/FirstPerson.prefab");
   string scenePath=SceneRoot+"/RealismYard.unity";EditorSceneManager.SaveScene(scene,scenePath);EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene(scenePath,true)};AssetDatabase.SaveAssets();
   var output=Path.GetFullPath("../Builds/RealismYard.app");Directory.CreateDirectory(Path.GetDirectoryName(output));
   var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{scenePath},locationPathName=output,target=BuildTarget.StandaloneOSX,options=BuildOptions.None});
   Debug.Log("ART_SAMPLE_BUILD "+report.summary.result+" bytes="+report.summary.totalSize+" output="+output);
   if(report.summary.result!=BuildResult.Succeeded)throw new Exception("Native build failed "+report.summary.result);
  }
 }
}
