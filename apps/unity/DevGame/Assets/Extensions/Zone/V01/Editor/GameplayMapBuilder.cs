using System;
using System.IO;
using DevGame.Prototype.Integration;
using DevGame.V01.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
namespace DevGame.Zone.V01.EditorTools
{
    [InitializeOnLoad]
    public static class GameplayMapBuilder
    {
        const string ScenePath="Assets/Extensions/Zone/V01/GameplayComposition.unity";
        const string ProofKey="DevGame.Gameplay.MapProof";
        static bool closing;
        static GameplayMapBuilder(){EditorApplication.playModeStateChanged+=Changed;}
        public static void CreateAndProof()
        {
            if(File.Exists(ScenePath)||UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty)throw new InvalidOperationException("GAMEPLAY_SCENE_EXISTS_OR_DIRTY");
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var root=new GameObject("Gameplay composition");var bridge=root.AddComponent<PrototypeWorldBridge>();bridge.catalogAsset=AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Extensions/Zone/Blockout/Data/blockout-world.json");
            var world=root.AddComponent<ZoneGameplayWorld>();world.bridge=bridge;world.catalog=bridge.catalogAsset;world.mapId="zone-blockout";world.mapRevision="MAP-006-v1";world.mapSha256="6336908218675c738beeb613e93c579c02db4882c16809050aa31487830d46a6";
            var entry=root.AddComponent<GameplayEntry>();entry.worldProvider=world;
            var camera=new GameObject("Map technical observer").AddComponent<Camera>();camera.tag="MainCamera";camera.farClipPlane=2000;
            var light=new GameObject("Map technical sun").AddComponent<Light>();light.type=LightType.Directional;light.transform.rotation=Quaternion.Euler(45,-30,0);
            EditorSceneManager.SaveScene(scene,ScenePath);AssetDatabase.SaveAssets();
            SessionState.SetString(ProofKey,Environment.GetEnvironmentVariable("DEVGAME_MAP_PROOF_OUT"));
            EditorWindow.GetWindow(Type.GetType("UnityEditor.GameView,UnityEditor")).Focus();EditorApplication.EnterPlaymode();
        }
        public static void ProofExisting()
        {
            if(UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty)throw new InvalidOperationException("GAMEPLAY_DIRTY_SCENE");
            EditorSceneManager.OpenScene(ScenePath);SessionState.SetString(ProofKey,Environment.GetEnvironmentVariable("DEVGAME_MAP_PROOF_OUT"));
            EditorWindow.GetWindow(Type.GetType("UnityEditor.GameView,UnityEditor")).Focus();EditorApplication.EnterPlaymode();
        }
        static void Changed(PlayModeStateChange state)
        {
            if(state!=PlayModeStateChange.EnteredPlayMode)return;string output=SessionState.GetString(ProofKey,"");if(output=="")return;SessionState.EraseString(ProofKey);
            var entry=UnityEngine.Object.FindFirstObjectByType<GameplayEntry>();var proof=entry.gameObject.AddComponent<MapProof>();proof.entry=entry;proof.world=(ZoneGameplayWorld)entry.worldProvider;proof.output=output;EditorApplication.update+=Monitor;
        }
        static void Monitor()
        {
            var proof=UnityEngine.Object.FindFirstObjectByType<MapProof>();if(closing||proof==null||!proof.Complete)return;closing=true;EditorApplication.update-=Monitor;EditorApplication.Exit(proof.Passed?0:1);
        }
    }
}
