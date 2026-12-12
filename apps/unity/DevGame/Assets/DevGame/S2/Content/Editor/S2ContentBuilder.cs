#if UNITY_EDITOR
using System;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DevGame.S2.Content.Editor
{
    /// <summary>Генерирует только новые S2 prefab/material assets; сцены не открывает и не сохраняет.</summary>
    public static class S2ContentBuilder
    {
        const string Root = "Assets/DevGame/S2/Content";
        static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();
        static readonly string[] Names = { "Olive", "Steel", "Edge", "Cloth", "White", "Red", "Wood", "Dark", "Blue" };
        static readonly Color[] Colors = {
            new Color(.21f,.26f,.14f), new Color(.27f,.31f,.32f), new Color(.54f,.56f,.48f),
            new Color(.69f,.63f,.45f), new Color(.82f,.81f,.69f), new Color(.62f,.11f,.055f),
            new Color(.28f,.17f,.085f), new Color(.065f,.075f,.065f), new Color(.14f,.32f,.38f) };
        [MenuItem("DevGame/S2/Build survival content")]
        public static void BuildAll()
        {
            Directory.CreateDirectory(Root + "/Generated/Materials"); AssetDatabase.Refresh(); Materials.Clear();
            for (int i=0;i<Names.Length;i++)
            {
                string p = Root + "/Generated/Materials/" + Names[i] + ".mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(p);
                if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")); AssetDatabase.CreateAsset(m,p); }
                m.color = Colors[i];
                if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", Names[i] == "Steel" || Names[i] == "Edge" ? .65f : 0);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", .26f);
                Materials.Add(Names[i],m); EditorUtility.SetDirty(m);
            }
            foreach (string path in Directory.GetFiles(Root + "/Models", "*.obj"))
            {
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null) throw new InvalidOperationException("Не импортирована модель: " + path);
                importer.globalScale = 1; importer.importNormals = ModelImporterNormals.Import; importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                foreach (string key in Names) importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), key), Materials[key]);
                importer.SaveAndReimport();
            }
            foreach (string id in new[]{"Food","Water","Bandage","Medkit","RepairKit","Workbench","SalvagePile","ArmorVest","Helmet"})
            {
                var obj = Model(id, id == "Workbench" || id == "SalvagePile");
                try { PrefabUtility.SaveAsPrefabAsset(obj, Root + "/Generated/" + id + ".prefab"); }
                finally { UnityEngine.Object.DestroyImmediate(obj); }
            }
            foreach (string id in new[]{"Food","Water","Bandage","Medkit","RepairKit"}) BuildHeld(id);
            AssetDatabase.SaveAssets(); Debug.Log("S2_CONTENT_WRITTEN " + Root + "/Generated");
        }
        static GameObject Import(string id, int lod, Transform parent)
        {
            string path = Root + "/Models/" + id + "_LOD" + lod + ".obj";
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset == null) throw new InvalidOperationException("Отсутствует " + path);
            var instance = UnityEngine.Object.Instantiate(asset, parent, false); instance.name = id + "_LOD" + lod;
            // OBJ material slots retain exported names even when automatic external material creation is disabled.
            foreach (var renderer in instance.GetComponentsInChildren<MeshRenderer>())
            {
                var original = renderer.sharedMaterials; var mapped = new Material[original.Length];
                for (int i=0;i<original.Length;i++)
                {
                    string name = original[i] == null ? "Steel" : original[i].name;
                    Material material = null;
                    foreach (string key in Names) if (name == key || name.EndsWith("-"+key, StringComparison.Ordinal)) { material = Materials[key]; break; }
                    mapped[i] = material ?? Materials["Steel"];
                }
                renderer.sharedMaterials = mapped;
            }
            return instance;
        }
        static GameObject Model(string id, bool world)
        {
            var root = new GameObject(id); var high = Import(id,0,root.transform);
            bool equipment = id == "ArmorVest" || id == "Helmet";
            if (world || equipment)
            {
                var low = Import(id,1,root.transform); var group = root.AddComponent<LODGroup>();
                group.SetLODs(new[]{ new LOD(.14f,high.GetComponentsInChildren<Renderer>()), new LOD(.025f,low.GetComponentsInChildren<Renderer>()) }); group.RecalculateBounds();
                if (equipment) return root; // Носимые визуалы: LOD, без collider/hitbox.
                if (id == "Workbench")
                {
                    Collider(root,new Vector3(0,.90f,0),new Vector3(1.55f,.065f,.66f));
                    foreach(float x in new[]{-.67f,.67f}) foreach(float z in new[]{-.26f,.26f}) Collider(root,new Vector3(x,.43f,z),new Vector3(.065f,.86f,.065f));
                    Collider(root,new Vector3(0,.66f,.03f),new Vector3(.69f,.19f,.53f));
                }
                else Collider(root,new Vector3(0,.09f,0),new Vector3(.65f,.18f,.50f));
            }
            return root;
        }
        static void Collider(GameObject root,Vector3 center,Vector3 size) { var c=root.AddComponent<BoxCollider>();c.center=center;c.size=size; }
        static void BuildHeld(string id)
        {
            var root = new GameObject("Held"+id); var p = root.AddComponent<S2UsePresentation>();
            try
            {
                var item = Model(id,false);item.transform.SetParent(root.transform,false);item.transform.localPosition = new Vector3(.09f,-.19f,.42f);p.ItemRoot=item.transform;
                p.LeftArm=Import("LeftArm",0,root.transform).transform;p.RightArm=Import("RightArm",0,root.transform).transform;
                foreach(var arm in new[]{p.LeftArm,p.RightArm}) { arm.localPosition=new Vector3(0,-.39f,.32f);arm.localRotation=Quaternion.Euler(68,0,0); }
                p.Pose = id=="Food" ? S2UsePresentation.UsePose.Eat : id=="Water" ? S2UsePresentation.UsePose.Drink : id=="Bandage" ? S2UsePresentation.UsePose.Wrap : id=="Medkit" ? S2UsePresentation.UsePose.Treat : S2UsePresentation.UsePose.Repair;
                PrefabUtility.SaveAsPrefabAsset(root,Root+"/Generated/Held"+id+".prefab");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
    }
}
#endif
