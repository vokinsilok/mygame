using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.VisualSlice
{
    public sealed class VisualSliceBlockoutFinish : MonoBehaviour
    {
        public Material plaster, secondaryPlaster, roof, stone, wood, glass, trim;
        public Mesh cubeMesh;
        private sealed class Surface
        {
            public Renderer renderer;
            public Material[] originals;
            public Material material;
        }
        private readonly Dictionary<int, List<Surface>> applied = new Dictionary<int, List<Surface>>();
        private void OnEnable()
        {
#if !UNITY_SERVER
            if (!PresentationPolicy.CanCreateInterface) return;
            SceneManager.sceneLoaded += Loaded; SceneManager.sceneUnloaded += Unloaded;
            for (int i = 0; i < SceneManager.sceneCount; i++) Apply(SceneManager.GetSceneAt(i));
#endif
        }
        private void Loaded(Scene scene, LoadSceneMode mode) => Apply(scene);
        private void Unloaded(Scene scene) => Release(scene.handle);
        private void OnDisable()
        {
            SceneManager.sceneLoaded -= Loaded; SceneManager.sceneUnloaded -= Unloaded;
            var handles = new List<int>(applied.Keys); foreach (int handle in handles) Release(handle);
        }
        private void Release(int handle)
        {
            if (!applied.TryGetValue(handle, out List<Surface> surfaces)) return;
            foreach (Surface surface in surfaces)
            {
                if (surface.renderer != null) surface.renderer.sharedMaterials = surface.originals;
                if (surface.material != null)
                {
                    if (Application.isPlaying) Destroy(surface.material); else DestroyImmediate(surface.material);
                }
            }
            applied.Remove(handle);
        }
        public void Apply(Scene scene)
        {
            if (!scene.name.StartsWith("Chunk_") || applied.ContainsKey(scene.handle)) return;
            var surfaces = new List<Surface>(); applied.Add(scene.handle, surfaces);
            foreach (GameObject root in scene.GetRootGameObjects())
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>())
            {
                Bounds bounds = renderer.bounds;
                if (Mathf.Abs(bounds.center.x - 780) > 50 || Mathf.Abs(bounds.center.z + 1380) > 50) continue;
                string name = renderer.name;
                if (renderer.GetComponent<TextMesh>() != null || name.StartsWith("Рельеф")) continue;
                Material material = null;
                if (name.Contains("стена") || name.Contains("фасад")) material = name.StartsWith("Жилой объём B") ? secondaryPlaster : plaster;
                else if (name.Contains("крыша")) material = roof;
                else if (name.Contains("фундамент") || name.Contains("пандус")) material = stone;
                else if (name.Contains("пол") || name.Contains("контейнер") || name.Contains("Стол") || name.Contains("Габарит")) material = wood;
                if (material == null) continue;
                var copy = new Material(material);
                copy.mainTextureScale = new Vector2(Mathf.Max(bounds.size.x, bounds.size.z) / 2.5f, Mathf.Max(bounds.size.y, 1) / 2.5f);
                surfaces.Add(new Surface { renderer = renderer, originals = renderer.sharedMaterials, material = copy });
                renderer.sharedMaterial = copy;
                // Только глухие боковые/задние стены: существующий вход не закрывается декором.
                if ((name.Contains("боковая стена") || name.Contains("задняя стена")) && cubeMesh != null)
                    Windows(renderer.transform, bounds);
            }
        }
        private void Windows(Transform parent, Bounds bounds)
        {
            if (parent.Find("VisualSlice окна / без коллизии") != null) return;
            bool alongX = bounds.size.x > bounds.size.z;
            float length = alongX ? bounds.size.x : bounds.size.z;
            if (length < 5 || bounds.size.y < 2) return;
            var root = new GameObject("VisualSlice окна / без коллизии"); root.transform.SetParent(parent, true);
            int count = Mathf.Clamp(Mathf.FloorToInt(length / 3.2f), 1, 4);
            for (int face = -1; face <= 1; face += 2)
            for (int i = 0; i < count; i++)
            {
                float offset = (i - (count - 1) * .5f) * 3.0f;
                Vector3 center = bounds.center + Vector3.up * .1f;
                if (alongX) { center.x += offset; center.z += face * (bounds.extents.z + .03f); }
                else { center.z += offset; center.x += face * (bounds.extents.x + .03f); }
                Vector3 size = alongX ? new Vector3(1.05f, 1.25f, .035f) : new Vector3(.035f, 1.25f, 1.05f);
                Part(root.transform, center, size, glass);
                for (int edge = -1; edge <= 1; edge += 2)
                {
                    Vector3 horizontal = new Vector3(alongX ? 1.21f : .08f, .08f, alongX ? .08f : 1.21f);
                    Part(root.transform, center + Vector3.up * edge * .66f, horizontal, trim);
                    Vector3 vertical = new Vector3(alongX ? .08f : .08f, 1.4f, .08f);
                    Part(root.transform, center + (alongX ? Vector3.right : Vector3.forward) * edge * .57f, vertical, trim);
                }
            }
        }
        private void Part(Transform parent, Vector3 position, Vector3 scale, Material material)
        {
            var part = new GameObject("Оконная деталь", typeof(MeshFilter), typeof(MeshRenderer));
            part.transform.SetParent(parent, true); part.transform.position = position; part.transform.localScale = scale;
            // У родителя blockout может быть масштаб куба: задаём мировые размеры явно.
            Vector3 parentScale = parent.lossyScale;
            part.transform.localScale = new Vector3(scale.x / Mathf.Abs(parentScale.x), scale.y / Mathf.Abs(parentScale.y), scale.z / Mathf.Abs(parentScale.z));
            part.GetComponent<MeshFilter>().sharedMesh = cubeMesh; part.GetComponent<MeshRenderer>().sharedMaterial = material;
        }
    }
}
