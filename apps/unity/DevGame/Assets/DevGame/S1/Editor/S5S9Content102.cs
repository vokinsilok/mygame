using System;
using System.IO;
using System.Linq;
using DevGame.S1.Content;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DevGame.S1.Editor
{
    public static class S5S9Content102
    {
        const string Folder="Assets/DevGame/S1/Content/S9";
        const string Resource="Assets/Resources/DevGameWeapons/S9";
        const string Textures="Assets/DevGame/S3/Content/Approved/ItemsV2/textures/";
        static Material Mat(string name)
        {
            string path=Folder+"/"+name+".mat";var existing=AssetDatabase.LoadAssetAtPath<Material>(path);if(existing!=null)return existing;
            var m=new Material(Shader.Find("Universal Render Pipeline/Lit")??Shader.Find("Standard"));m.name=name;
            string prefix=name=="S9_Steel"?"Steel":name=="S9_Polymer"?"Rubber":null;
            if(prefix!=null)
            {
                Texture2D Load(string file)=>AssetDatabase.LoadAssetAtPath<Texture2D>(Textures+file+".png")??throw new InvalidOperationException("S5_S9_APPROVED_MAP_REQUIRED");
                var colour=Load(prefix+"_BaseColor");m.SetTexture("_BaseMap",colour);m.SetTexture("_MainTex",colour);
                Color tint=prefix=="Steel"?new Color(.16f,.19f,.23f):new Color(.38f,.4f,.42f);m.SetColor("_BaseColor",tint);m.SetColor("_Color",tint);
                m.SetTexture("_MetallicGlossMap",Load(prefix+"_MetallicSmoothness"));m.EnableKeyword("_METALLICSPECGLOSSMAP");m.EnableKeyword("_METALLICGLOSSMAP");
                m.SetTexture("_BumpMap",Load(prefix=="Steel"?"Metal_NormalGL":"Fine_NormalGL"));m.EnableKeyword("_NORMALMAP");m.SetFloat("_BumpScale",.35f);
                m.SetTexture("_OcclusionMap",Load(prefix=="Steel"?"Metal_AO":"Neutral_AO"));m.SetFloat("_Smoothness",1);m.SetFloat("_GlossMapScale",1);
            }
            else
            {
                var colour=name=="S9_SightPaint"?new Color(.74f,.81f,.63f):name=="S9_Bore"?new Color(.012f,.014f,.016f):new Color(.045f,.055f,.065f);
                m.SetColor("_BaseColor",colour);m.SetColor("_Color",colour);m.SetFloat("_Metallic",name=="S9_SightPaint"?0:name=="S9_Bore"?.3f:.75f);m.SetFloat("_Smoothness",name=="S9_SightPaint"?.4f:.62f);
            }
            AssetDatabase.CreateAsset(m,path);return m;
        }
        // The imported original Blender forward axis is -Z. Normalize this render asset once.
        static void NormalizeForward(Transform root)
        {
            var muzzle=root.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="Muzzle");
            if(root.InverseTransformPoint(muzzle.position).z>=-.05f)throw new InvalidOperationException("S5_S9_UNNORMALIZED_AXIS_REQUIRED");
            var turn=Quaternion.Euler(0,180,0);
            foreach(Transform child in root){child.localPosition=turn*child.localPosition;child.localRotation=turn*child.localRotation;}
            var left=root.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="LeftHandGrip");
            var contact=root.InverseTransformPoint(left.position);contact.x=-Mathf.Abs(contact.x);left.position=root.TransformPoint(contact);
            if(root.InverseTransformPoint(muzzle.position).z<.1f)throw new InvalidOperationException("S5_S9_FORWARD_NORMALIZATION_FAILED");
        }
        public static void NormalizeExisting102()
        {
            foreach(string path in new[]{Resource+"/S9Visual.prefab",Resource+"/S9View.prefab"})
            {
                var asset=PrefabUtility.LoadPrefabContents(path);
                try { var root=path.EndsWith("S9View.prefab",StringComparison.Ordinal)?asset.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="S9 model"):asset.transform;NormalizeForward(root);PrefabUtility.SaveAsPrefabAsset(asset,path); }
                finally{PrefabUtility.UnloadPrefabContents(asset);}
            }
            AssetDatabase.SaveAssets();Debug.Log("S5_S9_FORWARD_NORMALIZED100");
        }
        public static void FitFirstPerson102()
        {
            string path=Resource+"/S9View.prefab";
            var asset=PrefabUtility.LoadPrefabContents(path);
            try
            {
                var stocks=asset.GetComponentsInChildren<Transform>(true).Where(t=>t.name=="S9_Stock_LOD0"||t.name=="S9_Stock_LOD1").ToArray();
                if(stocks.Length!=2)throw new InvalidOperationException("S5_S9_EXACT_FP_STOCK_PARTS_REQUIRED");
                foreach(var stock in stocks)stock.gameObject.SetActive(false);
                PrefabUtility.SaveAsPrefabAsset(asset,path);AssetDatabase.SaveAssets();
            }
            finally{PrefabUtility.UnloadPrefabContents(asset);}
        }
        public static void Build()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode||File.Exists(Resource+"/S9Visual.prefab")||File.Exists(Resource+"/S9View.prefab"))throw new InvalidOperationException("S5_S9_IMPORT_CREATE_ONLY");
            EditorSceneManager.OpenScene("Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity",OpenSceneMode.Single);
            var game=UnityEngine.Object.FindFirstObjectByType<S1Game>();if(game?.m700Prefab==null)throw new InvalidOperationException("S5_S9_EXISTING_FP_SOURCE_REQUIRED");
            var fpSource=game.m700Prefab;var shotClip=fpSource.GetComponentInChildren<GunFeedback>(true)?.ShotClip;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            AssetDatabase.ImportAsset(Folder+"/S9.fbx",ImportAssetOptions.ForceSynchronousImport);
            var importer=(ModelImporter)AssetImporter.GetAtPath(Folder+"/S9.fbx");importer.importAnimation=false;importer.importCameras=false;importer.importLights=false;importer.addCollider=false;importer.materialImportMode=ModelImporterMaterialImportMode.ImportStandard;importer.bakeAxisConversion=true;importer.SaveAndReimport();
            var root=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Folder+"/S9.fbx"));root.name="S9Visual";GameObject owner=null;
            try
            {
                root.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
                NormalizeForward(root.transform);
                var materials=new[]{"S9_Steel","S9_Polymer","S9_Bore","S9_DarkSteel","S9_SightPaint"}.ToDictionary(n=>n,Mat);
                var renders=root.GetComponentsInChildren<MeshRenderer>(true);if(renders.Length!=10)throw new InvalidOperationException("S5_S9_TWO_LODS_FIVE_PARTS_REQUIRED");
                foreach(var renderer in renders)renderer.sharedMaterials=renderer.sharedMaterials.Select(m=>materials.TryGetValue(m.name,out var known)?known:throw new InvalidOperationException("S5_S9_UNKNOWN_MATERIAL:"+m.name)).ToArray();
                var high=renders.Where(r=>r.name.EndsWith("LOD0",StringComparison.Ordinal)).Cast<Renderer>().ToArray();var low=renders.Where(r=>r.name.EndsWith("LOD1",StringComparison.Ordinal)).Cast<Renderer>().ToArray();
                var bounds=high[0].bounds;foreach(var r in high.Skip(1))bounds.Encapsulate(r.bounds);
                if(bounds.size.y<.24f||bounds.size.y>.30f||bounds.size.z<.62f||bounds.size.z>.70f)throw new InvalidOperationException("S5_S9_METRIC_AXES_REQUIRED:"+bounds.size);
                var group=root.GetComponent<LODGroup>()??root.AddComponent<LODGroup>();group.SetLODs(new[]{new LOD(.15f,high),new LOD(.002f,low)});group.RecalculateBounds();
                foreach(string anchor in new[]{"RightHandGrip","LeftHandGrip","Muzzle"})if(!root.GetComponentsInChildren<Transform>(true).Any(t=>t.name==anchor))throw new InvalidOperationException("S5_S9_ANCHORS_REQUIRED");
                Directory.CreateDirectory(Resource);AssetDatabase.Refresh();PrefabUtility.SaveAsPrefabAsset(root,Resource+"/S9Visual.prefab");
                owner=new GameObject("S9View");var arms=UnityEngine.Object.Instantiate(fpSource,owner.transform,false);arms.name="S9 FP arms";arms.transform.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
                if(PrefabUtility.IsPartOfPrefabInstance(arms))PrefabUtility.UnpackPrefabInstance(arms,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
                foreach(var r in arms.GetComponentsInChildren<Renderer>(true).Where(r=>!r.name.StartsWith("FP_L_Sleeve_Glove",StringComparison.Ordinal)&&!r.name.StartsWith("FP_R_Sleeve_Glove",StringComparison.Ordinal)).ToArray())UnityEngine.Object.DestroyImmediate(r);
                foreach(var c in arms.GetComponentsInChildren<Component>(true).Where(c=>c!=null&&c is not Transform&&c is not Animator&&c is not SkinnedMeshRenderer).Reverse().ToArray())UnityEngine.Object.DestroyImmediate(c);
                foreach(var animator in arms.GetComponentsInChildren<Animator>(true)){animator.enabled=false;animator.applyRootMotion=false;}
                if(arms.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length!=2)throw new InvalidOperationException("S5_S9_EXACTLY_TWO_FP_ARMS_REQUIRED");
                var model=UnityEngine.Object.Instantiate(root,owner.transform,false);model.name="S9 model";
                foreach(var t in owner.GetComponentsInChildren<Transform>(true)){t.gameObject.layer=30;if(t.name=="S9_Stock_LOD0"||t.name=="S9_Stock_LOD1")t.gameObject.SetActive(false);}
                var feedbackNode=new GameObject("S9 confirmed shot FX");feedbackNode.transform.SetParent(owner.transform,false);var feedback=feedbackNode.AddComponent<GunFeedback>();feedback.ShotClip=shotClip;
                feedback.Muzzle=model.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="Muzzle");
                if(feedbackNode.transform.childCount!=0)throw new InvalidOperationException("S5_S9_FEEDBACK_MUST_NOT_OFFSET_ARMS_OR_BARREL");
                PrefabUtility.SaveAsPrefabAsset(owner,Resource+"/S9View.prefab");AssetDatabase.SaveAssets();
                string repo=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../.."));
                foreach(string name in new[]{"S9","S9Magazine"})
                {
                    string image=Path.Combine(repo,"work/s5-completion/s9-102/icons/"+name+".png"),destination="Assets/Resources/DevGameItems/"+name+".png";
                    if(File.Exists(destination))throw new InvalidOperationException("S5_S9_ICON_CREATE_ONLY");File.Copy(image,destination);AssetDatabase.ImportAsset(destination,ImportAssetOptions.ForceSynchronousImport);
                    var texture=(TextureImporter)AssetImporter.GetAtPath(destination);texture.textureType=TextureImporterType.Sprite;texture.spriteImportMode=SpriteImportMode.Single;texture.alphaIsTransparency=true;texture.mipmapEnabled=false;texture.wrapMode=TextureWrapMode.Clamp;texture.textureCompression=TextureImporterCompression.Uncompressed;texture.maxTextureSize=512;texture.SaveAndReimport();
                    if(AssetDatabase.LoadAssetAtPath<Sprite>(destination)==null)throw new InvalidOperationException("S5_S9_IMPORTED_ICON_REQUIRED");
                }
                File.WriteAllText(Path.Combine(repo,"work/s5-completion/s9-102/IMPORT.json"),new JObject{["status"]="ACTUAL_EDITOR_S9_TWO_LODS_OWNER_ARMS_AND_ICONS_IMPORTED_NOT_GAMEPLAY_PASS",["renderers"]=10,["lods"]=2,["heightMetres"]=bounds.size.y,["lengthMetres"]=bounds.size.z,["ownerArms"]=2,["authorSceneSaved"]=false,["savedGameOrDatabaseAccessed"]=false}.ToString());
                Debug.Log("S5_S9_CONTENT102_IMPORTED");
            }
            finally{UnityEngine.Object.DestroyImmediate(root);if(owner!=null)UnityEngine.Object.DestroyImmediate(owner);}
        }
    }
}
