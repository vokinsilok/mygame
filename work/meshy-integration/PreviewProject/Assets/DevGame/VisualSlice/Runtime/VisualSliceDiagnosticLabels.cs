using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.VisualSlice
{
    public sealed class VisualSliceDiagnosticLabels : MonoBehaviour
    {
#if !UNITY_SERVER
        private void OnEnable()
        {
            SceneManager.sceneLoaded += Loaded;
            for (int i = 0; i < SceneManager.sceneCount; i++) Hide(SceneManager.GetSceneAt(i));
        }
        private void OnDisable() => SceneManager.sceneLoaded -= Loaded;
        private void Loaded(Scene scene, LoadSceneMode mode) => Hide(scene);
        private static void Hide(Scene scene)
        {
            // Это текстовые маркеры blockout; геометрия и все коллизии остаются на месте.
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (TextMesh label in root.GetComponentsInChildren<TextMesh>())
                    label.GetComponent<Renderer>().enabled = false;
        }
#endif
    }
}
