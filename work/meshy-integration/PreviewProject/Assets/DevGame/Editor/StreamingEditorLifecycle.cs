using UnityEditor;
using UnityEngine;

namespace DevGame.Prototype.Editor
{
    [InitializeOnLoad]
    internal static class StreamingEditorLifecycle
    {
        static StreamingEditorLifecycle()
        {
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.ExitingPlayMode) return;
            // Раннее уведомление предшествует очистке сцен и позднему OnApplicationQuit.
            foreach (ChunkSceneStreamer streamer in Object.FindObjectsByType<ChunkSceneStreamer>(
                FindObjectsInactive.Include, FindObjectsSortMode.None))
                streamer.NotifyApplicationStopping();
        }
    }
}
