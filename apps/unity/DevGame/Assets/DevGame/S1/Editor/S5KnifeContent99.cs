using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace DevGame.S1.Editor
{
    public static class S5KnifeContent99
    {
        const string Folder="Assets/DevGame/S1/Content/Knife99";
        const string Textures="Assets/DevGame/S3/Content/Approved/ItemsV2/textures/";
        const string Resource="Assets/Resources/DevGameWeapons/Knife99";
        static Material Material(string name)
        {
            string path=Folder+"/"+name+".mat";
            // Retry may encounter only these three assets created by this importer before prefab save.
            var existing=AssetDatabase.LoadAssetAtPath<Material>(path);if(existing!=null)return existing;
            var m=new Material(Shader.Find("Universal Render Pipeline/Lit")??Shader.Find("Standard"));m.name=name;
            if(name=="SharpenedSteel")
            {m.SetColor("_BaseColor",new Color(.57f,.6f,.61f));m.SetColor("_Color",new Color(.57f,.6f,.61f));m.SetFloat("_Metallic",.9f);m.SetFloat("_Smoothness",.82f);m.SetFloat("_Glossiness",.82f);}
            else
            {
                string prefix=name=="Legacy_Steel"?"Steel":"Rubber";
                Texture2D Load(string file)=>AssetDatabase.LoadAssetAtPath<Texture2D>(Textures+file+".png")??throw new InvalidOperationException("S5_KNIFE_EXISTING_PBR_TEXTURE_REQUIRED");
                var colour=Load(prefix+"_BaseColor");m.SetTexture("_BaseMap",colour);m.SetTexture("_MainTex",colour);
                m.SetTexture("_MetallicGlossMap",Load(prefix+"_MetallicSmoothness"));m.EnableKeyword("_METALLICSPECGLOSSMAP");m.EnableKeyword("_METALLICGLOSSMAP");
                m.SetTexture("_BumpMap",Load(prefix=="Steel"?"Metal_NormalGL":"Fine_NormalGL"));m.EnableKeyword("_NORMALMAP");m.SetFloat("_BumpScale",.5f);
                m.SetTexture("_OcclusionMap",Load(prefix=="Steel"?"Metal_AO":"Neutral_AO"));m.SetFloat("_Smoothness",1);m.SetFloat("_GlossMapScale",1);
            }
            AssetDatabase.CreateAsset(m,path);return m;
        }
        public static void Build()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode||File.Exists(Resource+"/KnifeVisual.prefab"))throw new InvalidOperationException("S5_KNIFE_IMPORT_CREATE_ONLY");
            AssetDatabase.ImportAsset(Folder+"/Knife.fbx",ImportAssetOptions.ForceSynchronousImport);
            var importer=(ModelImporter)AssetImporter.GetAtPath(Folder+"/Knife.fbx");
            importer.importAnimation=false;importer.importCameras=false;importer.importLights=false;importer.addCollider=false;
            importer.materialImportMode=ModelImporterMaterialImportMode.ImportStandard;importer.bakeAxisConversion=true;importer.SaveAndReimport();
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(Folder+"/Knife.fbx");
            var root=UnityEngine.Object.Instantiate(source);root.name="KnifeVisual";
            try
            {
                root.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
                var mats=new[]{"Legacy_Steel","Legacy_Rubber","SharpenedSteel"}.ToDictionary(n=>n,Material);
                var renders=root.GetComponentsInChildren<MeshRenderer>(true);
                if(renders.Length!=2)throw new InvalidOperationException("S5_KNIFE_TWO_LODS_REQUIRED");
                foreach(var renderer in renders)
                {
                    renderer.sharedMaterials=renderer.sharedMaterials.Select(m=>mats.TryGetValue(m.name,out var known)?known:throw new InvalidOperationException("S5_KNIFE_UNKNOWN_MATERIAL:"+m.name)).ToArray();
                    if(renderer.GetComponent<MeshFilter>().sharedMesh==null)throw new InvalidOperationException("S5_KNIFE_MESH_REQUIRED");
                }
                var high=renders.Single(r=>r.name=="Knife_LOD0");var low=renders.Single(r=>r.name=="Knife_LOD1");
                if(high.bounds.size.y<.33f||high.bounds.size.y>.35f||high.bounds.size.x>.08f)throw new InvalidOperationException("S5_KNIFE_METRIC_AXIS_REQUIRED:"+high.bounds.size);
                var group=root.GetComponent<LODGroup>()??root.AddComponent<LODGroup>();group.SetLODs(new[]{new LOD(.12f,new Renderer[]{high}),new LOD(.015f,new Renderer[]{low})});group.RecalculateBounds();
                var grip=new GameObject("RightHandGrip").transform;grip.SetParent(root.transform,false);grip.localPosition=new Vector3(0,.067f,0);
                Directory.CreateDirectory(Resource);AssetDatabase.Refresh();PrefabUtility.SaveAsPrefabAsset(root,Resource+"/KnifeVisual.prefab");AssetDatabase.SaveAssets();
                string repo=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../.."));
                File.WriteAllText(Path.Combine(repo,"work/s5-completion/knife99/IMPORT.json"),new JObject{
                    ["status"]="ACTUAL_EDITOR_KNIFE_ASSET_IMPORT_NOT_GAMEPLAY_PASS",["resource"]=Resource+"/KnifeVisual.prefab",
                    ["renderers"]=2,["lod0Triangles"]=high.GetComponent<MeshFilter>().sharedMesh.triangles.Length/3,
                    ["lod1Triangles"]=low.GetComponent<MeshFilter>().sharedMesh.triangles.Length/3,
                    ["heightMetres"]=high.bounds.size.y,["widthMetres"]=high.bounds.size.x,["sourceSceneSaved"]=false}.ToString());
                Debug.Log("S5_KNIFE99_ASSET_IMPORTED");
            }
            finally{UnityEngine.Object.DestroyImmediate(root);}
        }
    }
}
