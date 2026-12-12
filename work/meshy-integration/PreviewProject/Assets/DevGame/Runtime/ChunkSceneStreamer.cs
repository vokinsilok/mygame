using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.Prototype
{
    public sealed class ChunkSceneStreamer : MonoBehaviour
    {
        public TextAsset catalogAsset;
        public Transform target;
        public int loadRadius = 1;
        public int unloadRadius = 2;
        public int maxConcurrent = 1;
        public bool showDiagnostics = true;

        private readonly Dictionary<string, Vector2Int> available = new Dictionary<string, Vector2Int>();
        private readonly HashSet<string> owned = new HashSet<string>();
        private readonly HashSet<string> failed = new HashSet<string>();
        private ChunkCatalog catalog;
        private Vector2Int current;
        private bool hasPosition;
        private bool explicitTargets;
        private readonly List<Transform> targets = new List<Transform>();
        private readonly List<Vector2Int> positions = new List<Vector2Int>();
        private bool shuttingDown;
        private bool applicationQuitting;
        private AsyncOperation pending;
        private string pendingName;
        private bool pendingLoad;

        public int LoadedCount => owned.Count;
        public int PendingCount => pending == null ? 0 : 1;
        public int FailedCount => failed.Count;
        public Vector2Int CurrentSourceChunk => current;
        public bool IsTargetChunkLoaded => hasPosition && SceneManager.GetSceneByName($"Chunk_x{current.x}_z{current.y}").isLoaded;
        public bool IsShutdownComplete => shuttingDown && pending == null && owned.Count == 0;

        public void Configure(TextAsset asset, Transform followTarget)
        {
            if (catalog != null) throw new InvalidOperationException("MAP_STREAM_ALREADY_STARTED");
            catalogAsset = asset;
            target = followTarget;
        }

        public void SetTargets(IReadOnlyList<Transform> followTargets)
        {
            if (followTargets == null) throw new ArgumentNullException(nameof(followTargets));
            if (followTargets.Count > 2) throw new ArgumentOutOfRangeException(nameof(followTargets), "MAP_STREAM_TARGET_LIMIT");
            targets.Clear();
            for (int i = 0; i < followTargets.Count; i++)
                if (followTargets[i] != null && !targets.Contains(followTargets[i])) targets.Add(followTargets[i]);
            explicitTargets = true;
        }

        private void Start()
        {
            if (catalogAsset == null || (!explicitTargets && target == null))
            {
                Debug.LogError("MAP_STREAM_CONFIGURATION_MISSING", this);
                enabled = false;
                return;
            }
            try { catalog = JsonUtility.FromJson<ChunkCatalog>(catalogAsset.text); }
            catch (ArgumentException exception)
            {
                Debug.LogError($"MAP_STREAM_CATALOG_INVALID {exception.Message}", this);
                enabled = false;
                return;
            }
            if (catalog == null || catalog.chunkSize <= 0 || !float.IsFinite(catalog.chunkSize) ||
                !float.IsFinite(catalog.originX) || !float.IsFinite(catalog.originZ) || catalog.tiles == null)
            {
                Debug.LogError("MAP_STREAM_CATALOG_INVALID", this);
                enabled = false;
                return;
            }
            loadRadius = Mathf.Clamp(loadRadius, 0, 2);
            unloadRadius = Mathf.Clamp(unloadRadius, loadRadius, 3);
            // Один последовательный запрос ограничивает I/O и не удерживает устаревшую очередь.
            maxConcurrent = 1;
            foreach (ChunkTile tile in catalog.tiles)
                if (tile != null && !string.IsNullOrEmpty(tile.id)) available[tile.SceneName] = new Vector2Int(
                    Mathf.FloorToInt(tile.sourceX / catalog.chunkSize), Mathf.FloorToInt(tile.sourceZ / catalog.chunkSize));
            RefreshPosition();
            Pump();
        }

        private void Update()
        {
            if (applicationQuitting || shuttingDown || catalog == null || (!explicitTargets && target == null)) return;
            RefreshPosition();
            Pump();
        }

        private void RefreshPosition()
        {
            positions.Clear();
            if (explicitTargets)
            {
                foreach (Transform follow in targets)
                    if (follow != null) positions.Add(catalog.SourceChunk(follow.position));
            }
            else if (target != null) positions.Add(catalog.SourceChunk(target.position));
            hasPosition = positions.Count != 0;
            if (hasPosition) current = positions[0];
        }

        private int Distance(Vector2Int position)
        {
            int distance = int.MaxValue;
            foreach (Vector2Int follow in positions)
                distance = Mathf.Min(distance, Mathf.Max(Mathf.Abs(position.x - follow.x), Mathf.Abs(position.y - follow.y)));
            return distance;
        }

        private void Pump()
        {
            if (applicationQuitting || pending != null) return;
            string unload = null;
            foreach (string name in owned)
                if (!failed.Contains(name) && (shuttingDown || Distance(available[name]) > unloadRadius)) { unload = name; break; }
            if (unload != null) { Begin(unload, false); return; }
            if (shuttingDown || !hasPosition) return;
            string nearest = null;
            int nearestDistance = int.MaxValue;
            foreach (KeyValuePair<string, Vector2Int> tile in available)
            {
                int distance = Distance(tile.Value);
                if (distance > loadRadius || distance >= nearestDistance || owned.Contains(tile.Key) || failed.Contains(tile.Key)) continue;
                if (SceneManager.GetSceneByName(tile.Key).isLoaded) continue;
                nearest = tile.Key;
                nearestDistance = distance;
            }
            if (nearest != null) Begin(nearest, true);
        }

        private void Begin(string name, bool load)
        {
            pendingName = name;
            pendingLoad = load;
            try
            {
                pending = load ? SceneManager.LoadSceneAsync(name, LoadSceneMode.Additive) : SceneManager.UnloadSceneAsync(name);
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
            {
                failed.Add(name);
                Debug.LogError($"MAP_STREAM_OPERATION_FAILED {name} {exception.Message}", this);
                if (shuttingDown) Pump();
                return;
            }
            if (pending == null)
            {
                failed.Add(name);
                Debug.LogError($"MAP_STREAM_OPERATION_MISSING {name}", this);
                if (shuttingDown) Pump();
                return;
            }
            pending.completed += Complete;
        }

        private void Complete(AsyncOperation operation)
        {
            operation.completed -= Complete;
            if (applicationQuitting) return;
            bool loaded = SceneManager.GetSceneByName(pendingName).isLoaded;
            if (loaded == pendingLoad)
            {
                if (pendingLoad) owned.Add(pendingName);
                else owned.Remove(pendingName);
            }
            else
            {
                failed.Add(pendingName);
                Debug.LogError($"MAP_STREAM_OPERATION_FAILED {pendingName}");
            }
            pending = null;
            // Завершение работает и после отключения компонента; bootstrap не принадлежит owned.
            Pump();
        }

        public void BeginShutdown()
        {
            if (applicationQuitting) return;
            shuttingDown = true;
            Pump();
        }

        public void NotifyApplicationStopping()
        {
            // При выходе сцены выгружает движок; новые операции конфликтуют с его очисткой.
            applicationQuitting = true;
            if (pending != null) pending.completed -= Complete;
        }

        private void OnApplicationQuit() => NotifyApplicationStopping();

        private void OnDisable() => BeginShutdown();

        private void OnGUI()
        {
#if !UNITY_SERVER
            if (!showDiagnostics) return;
            GUI.Label(new Rect(12, 12, 640, 72), $"Прототип карты — локальная диагностика\nУчасток {current.x}:{current.y}; загружено {LoadedCount}; операций {PendingCount}; ошибок {FailedCount}\nWASD — ходьба, Shift — быстрее, мышь — обзор, Esc — курсор");
#endif
        }
    }
}
