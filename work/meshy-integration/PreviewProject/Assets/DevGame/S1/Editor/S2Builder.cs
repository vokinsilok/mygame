using System;
using System.IO;
using DevGame.Prototype.Core;
using DevGame.S2.Content.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
namespace DevGame.S1.Editor
{
    public static class S2Builder
    {
        public const string ScenePath="Assets/DevGame/S2/Scenes/ZastavaSurvival.unity";
        const string Content="Assets/DevGame/S2/Content/Generated/";
        public static void Prepare()
        {
            S2ContentBuilder.BuildAll();
            if(File.Exists(ScenePath)){Debug.Log("S2_AUTHOR_SCENE_PRESERVED");return;}
            for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("S2_UNSAVED_SCENE");
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));AssetDatabase.Refresh();
            if(!AssetDatabase.CopyAsset(S1Builder.ScenePath,ScenePath))throw new InvalidOperationException("S2_SCENE_COPY_FAILED");
            DevGame.S2.Content.Editor.S2ContentBuilder.BuildAll();
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            var game=UnityEngine.Object.FindFirstObjectByType<S1Game>();if(game==null)throw new InvalidOperationException("S2_GAME_MISSING");
            var presentation=game.gameObject.AddComponent<S2PresentationController>();presentation.Game=game;
            presentation.Food=Prefab("HeldFood");presentation.Water=Prefab("HeldWater");presentation.Bandage=Prefab("HeldBandage");presentation.Medkit=Prefab("HeldMedkit");presentation.RepairKit=Prefab("HeldRepairKit");
            presentation.Radio=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DevGame/S1/Content/Generated/DetectorFeedback.prefab");
            var root=new GameObject("S2 — выживание и мастерская");
            Instance("Workbench",new Vector3(-4,0,8),root.transform,"Верстак / медицинское место");
            Instance("SalvagePile",new Vector3(-8,0,-12),root.transform,"Источник ткани");
            Instance("SalvagePile",new Vector3(8,0,-15),root.transform,"Источник металла");
            Instance("RepairKit",new Vector3(11,.15f,-18),root.transform,"Ремонтный набор в ящике");
            var earth=Material("S2 Earth",new Color(.24f,.23f,.16f));var timber=Material("S2 Timber",new Color(.24f,.17f,.10f));var metal=Material("S2 Steel",new Color(.22f,.27f,.28f));var blue=Material("S2 Water",new Color(.05f,.24f,.29f));
            Box("Продолжение дороги / грунт",new Vector3(0,-.55f,230),new Vector3(90,1,420),earth,root.transform);
            // Два лагеря разнесены на380м: смерть у насосной не помещает новое тело внутрь300м NLR.
            Instance("Workbench",new Vector3(-4,0,388),root.transform,"Верстак запасного лагеря");
            Box("Настил запасного лагеря",new Vector3(0,.03f,380),new Vector3(8,.06f,8),timber,root.transform);
            var trader=game.trader.childCount>0?game.trader.GetChild(0).gameObject:null;
            if(trader!=null){var copy=UnityEngine.Object.Instantiate(trader,root.transform);copy.name="Оператор запасного лагеря";copy.transform.position=new Vector3(0,0,386);}
            // Низкое препятствие, доступная лестница и резервуар — реальная геометрия для режимаS2.
            Box("Барьер перелезания",new Vector3(-8,.45f,15),new Vector3(3,.9f,.45f),timber,root.transform);
            Box("Площадка лестницы",new Vector3(12,2.9f,16),new Vector3(4,.2f,4),metal,root.transform);
            var ladder=new GameObject("Лестница / F");ladder.transform.SetParent(root.transform);ladder.transform.position=new Vector3(12,.05f,13.2f);
            var volume=ladder.AddComponent<PrototypeLadderVolume>();volume.LocalBottom=Vector3.zero;volume.LocalTop=new Vector3(0,3,0);
            for(int side=-1;side<=1;side+=2)Box("Стойка лестницы",new Vector3(12+side*.45f,1.55f,13.65f),new Vector3(.09f,3,.09f),metal,root.transform);
            for(int rung=0;rung<10;rung++)Box("Ступень",new Vector3(12,.25f+rung*.3f,13.65f),new Vector3(.9f,.06f,.08f),metal,root.transform);
            Box("Борт резервуара слева",new Vector3(-10,.75f,34),new Vector3(.3f,1.5f,10),metal,root.transform);
            Box("Борт резервуара справа",new Vector3(0,.75f,34),new Vector3(.3f,1.5f,10),metal,root.transform);
            Box("Дальний борт резервуара",new Vector3(-5,.75f,39),new Vector3(10,1.5f,.3f),metal,root.transform);
            Box("Ступень входа в резервуар",new Vector3(-5,.35f,28),new Vector3(3,.7f,2),timber,root.transform);
            var water=new GameObject("Вода резервуара");water.transform.SetParent(root.transform);water.transform.position=new Vector3(-5,0,34);
            var bounds=water.AddComponent<BoxCollider>();bounds.center=new Vector3(0,.9f,0);bounds.size=new Vector3(9.6f,3,9.6f);bounds.isTrigger=true;var wet=water.AddComponent<PrototypeWaterVolume>();wet.SurfaceLocalY=1.65f;
            var surface=GameObject.CreatePrimitive(PrimitiveType.Plane);surface.name="Поверхность воды";surface.transform.SetParent(water.transform,false);surface.transform.localPosition=new Vector3(0,1.65f,0);surface.transform.localScale=new Vector3(.96f,1,.96f);surface.GetComponent<Renderer>().sharedMaterial=blue;UnityEngine.Object.DestroyImmediate(surface.GetComponent<Collider>());
            EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();Debug.Log("S2_SCENE_CREATED "+ScenePath);
        }
        public static void FinishSurvivalDetails()
        {
            for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("S2_UNSAVED_SCENE");
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            var root=GameObject.Find("S2 — выживание и мастерская");if(root==null)throw new InvalidOperationException("S2_AUTHOR_ROOT_MISSING");
            if(GameObject.Find("Перегородка мастерской S2")==null){
                var material=Material("S2 Workshop Acoustic Timber",new Color(.28f,.20f,.12f));
                Box("Перегородка мастерской S2",new Vector3(-9.5f,1.5f,8),new Vector3(.25f,3,5),material,root.transform);
                var panel=GameObject.Find("Перегородка мастерской S2");var surface=panel.AddComponent<S2BallisticSurface>();surface.Kind=S2SurfaceKind.Wood;surface.ThicknessMetres=.25f;
            }
            if(GameObject.Find("Пища у дороги S2")==null)Instance("HeldFood",new Vector3(15,.25f,-12),root.transform,"Пища у дороги S2");
            EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();Debug.Log("S2_SURVIVAL_DETAILS_SAVED "+ScenePath);
        }
        public static void ConfigurePresentation()
        {
            DevGame.S2.Content.Editor.S2ContentBuilder.BuildAll();
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            var game=UnityEngine.Object.FindFirstObjectByType<S1Game>();
            var presentation=game.GetComponent<S2PresentationController>();
            presentation.CharacterTemplate=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DevGame/VisualSlice/Content/ModelPorting/OwnerKolyaRunV1/RunSample.prefab");
            presentation.ArmorVest=Prefab("ArmorVest");presentation.Helmet=Prefab("Helmet");
            foreach(var name in new[]{"Барьер перелезания","Настил запасного лагеря","Ступень входа в резервуар"}){var go=GameObject.Find(name);if(go!=null){var surface=go.GetComponent<S2BallisticSurface>()??go.AddComponent<S2BallisticSurface>();surface.Kind=S2SurfaceKind.Wood;surface.ThicknessMetres=.1f;}}
            if(presentation.CharacterTemplate==null)throw new InvalidOperationException("S2_CHARACTER_TEMPLATE_MISSING");
            EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
        }
        static GameObject Prefab(string name)=>AssetDatabase.LoadAssetAtPath<GameObject>(Content+name+".prefab")??throw new InvalidOperationException("S2_PREFAB_MISSING "+name);
        static void Instance(string prefab,Vector3 point,Transform parent,string name){var instance=(GameObject)PrefabUtility.InstantiatePrefab(Prefab(prefab));instance.name=name;instance.transform.SetParent(parent,false);instance.transform.position=point;}
        static Material Material(string name,Color color){Directory.CreateDirectory("Assets/DevGame/S2/Content/Generated/Materials");string path="Assets/DevGame/S2/Content/Generated/Materials/"+name+".mat";var material=AssetDatabase.LoadAssetAtPath<Material>(path);if(material==null){material=new Material(Shader.Find("Universal Render Pipeline/Lit")??Shader.Find("Standard"));AssetDatabase.CreateAsset(material,path);}material.color=color;return material;}
        static void Box(string name,Vector3 point,Vector3 size,Material material,Transform parent){var box=GameObject.CreatePrimitive(PrimitiveType.Cube);box.name=name;box.transform.SetParent(parent,false);box.transform.position=point;box.transform.localScale=size;box.GetComponent<Renderer>().sharedMaterial=material;}
        static void Select(){if(!File.Exists(ScenePath))throw new InvalidOperationException("S2_PREPARE_SCENE_FIRST");S1Builder.ActiveScenePath=ScenePath;}
        public static void BuildMacClient(){Select();S1Builder.BuildMacClient();}
        public static void BuildLinuxArm64Server(){Select();S1Builder.BuildLinuxArm64Server();}
        public static void BuildWindowsClient(){Select();S1Builder.BuildWindowsClient();}
    }
}
