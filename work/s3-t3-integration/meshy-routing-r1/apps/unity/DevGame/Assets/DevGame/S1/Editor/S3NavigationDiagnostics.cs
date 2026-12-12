using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S1.Editor
{
    // Только явный QA вызов: чтение сцены/physics bounds, без сохранения Unity assets.
    public static class S3NavigationDiagnostics
    {
        const string Repository = "/Users/vokinsilok/DevGame";
        const string Project = Repository + "/apps/unity/DevGame";
        static object V(Vector3 p) => new { x = p.x, y = p.y, z = p.z };
        static string Hierarchy(Transform t)
        {
            string path = t.name + "[" + t.GetSiblingIndex() + "]";
            while (t.parent != null) { t = t.parent; path = t.name + "[" + t.GetSiblingIndex() + "]/" + path; }
            return "/" + path;
        }
        static Dictionary<string, string> Hashes()
        {
            return new[] { S2Builder.ScenePath, S3Builder.ScenePath, S3ApprovedVisualBuilder.ScenePath, S3Builder.PresentationScenePath }
                .ToDictionary(p => p, p => {
                    using (var sha = SHA256.Create())
                        return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(Path.Combine(Project, p))))
                            .Replace("-", "").ToLowerInvariant();
                }, StringComparer.Ordinal);
        }
        static void AssertHashes(Dictionary<string, string> before, Dictionary<string, string> after)
        {
            if (before.Any(p => !after.TryGetValue(p.Key, out var value) || value != p.Value))
                throw new InvalidOperationException("S3_NAV_PROTECTED_SCENE_CHANGED");
        }
        public static void Dump() => DumpTo("scene-colliders.json", -5);
        public static void DumpSouth() => DumpTo("scene-colliders-south.json", -20);
        const float LoadHeight=1.8f,LoadRadius=.35f,LoadSkin=.03f,LoadAmplitude=.3f,LoadTolerance=.08f;
        sealed class LoadPoint
        {
            public float x,z;
            public float? y,ground_y,slope;
            public bool supported;
            public string reason="",support="",support_type="";
            public string[] blockers=Array.Empty<string>();
        }
        static LoadPoint ProbeLoadPoint(Scene scene,float x,float z)
        {
            var result=new LoadPoint{x=x,z=z};
            var hits=Physics.RaycastAll(new Vector3(x,8,z),Vector3.down,12,~0,QueryTriggerInteraction.Ignore)
                .Where(h=>h.collider!=null).OrderBy(h=>h.distance).ThenBy(h=>Hierarchy(h.collider.transform),StringComparer.Ordinal).ToArray();
            if(hits.Length==0){result.reason="NO_GROUND";return result;}
            var hit=hits[0];var support=hit.collider;float slope=Vector3.Angle(hit.normal,Vector3.up);
            result.ground_y=hit.point.y;result.slope=slope;result.support=Hierarchy(support.transform);result.support_type=support.GetType().Name;
            if(support.gameObject.scene!=scene||support.attachedRigidbody!=null||support.GetComponentInParent<CharacterController>()!=null||support.GetComponentInParent<DevGame.S1.S1Player>()!=null)
            {result.reason="DYNAMIC_AVATAR_OR_FOREIGN_SUPPORT";return result;}
            if(!(support is MeshCollider)&&!(support is TerrainCollider)){result.reason="SUPPORT_NOT_GROUND_MESH";return result;}
            if(float.IsNaN(hit.point.y)||float.IsInfinity(hit.point.y)||float.IsNaN(slope)||float.IsInfinity(slope)||hit.normal.sqrMagnitude<.5f||hit.point.y<-.1f||hit.point.y>.4f||slope>45)
            {result.reason="GROUND_HEIGHT_OR_SLOPE";return result;}
            // Y получен из настоящего raycast. Дополнительный1см оставляет skin вне support.
            float y=hit.point.y+LoadSkin+.01f;result.y=y;
            var bottom=new Vector3(x,y+LoadRadius,z);var top=new Vector3(x,y+LoadHeight-LoadRadius,z);
            var blockers=Physics.OverlapCapsule(bottom,top,LoadRadius+LoadSkin,~0,QueryTriggerInteraction.Ignore)
                .Where(c=>c!=null).Select(c=>Hierarchy(c.transform)).Distinct().OrderBy(p=>p,StringComparer.Ordinal).ToArray();
            if(blockers.Length>0){result.reason="CAPSULE_BLOCKED";result.blockers=blockers;return result;}
            if(Vector3.Distance(new Vector3(x,y,z),new Vector3(0,0,6))>12)
            {result.reason="OUTSIDE_TRADER_CAMP_RADIUS";return result;}
            result.supported=true;return result;
        }
        static string LoadCorridorBlocker(LoadPoint from,LoadPoint to)
        {
            var start=new Vector3(from.x,from.y.Value,from.z);var delta=new Vector3(to.x,to.y.Value,to.z)-start;
            if(Physics.CapsuleCast(start+Vector3.up*LoadRadius,start+Vector3.up*(LoadHeight-LoadRadius),LoadRadius+LoadSkin,
                delta.normalized,out var hit,delta.magnitude,~0,QueryTriggerInteraction.Ignore))return Hierarchy(hit.collider.transform);
            return "";
        }
        public static void DumpLoadSites()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode||Path.GetFullPath(Application.dataPath)!=Project+"/Assets")
                throw new InvalidOperationException("S3_NAV_EXACT_EDITOR_PROJECT_REQUIRED");
            for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("S3_NAV_DIRTY_SCENE");
            string output=Path.Combine(Repository,"work/s3-t3-load/load-sites-meshy-r1.json");
            if(File.Exists(output)||Directory.Exists(output))throw new IOException("S3_NAV_OUTPUT_EXISTS");
            var before=Hashes();var passed=new List<object>();var failed=new List<object>();
            try
            {
                var scene=EditorSceneManager.OpenScene(S3Builder.PresentationScenePath,OpenSceneMode.Single);
                if(!scene.IsValid()||!scene.isLoaded)throw new InvalidOperationException("S3_NAV_SCENE_NOT_LOADED");
                Physics.SyncTransforms();int candidate=0;
                foreach(float z in new[]{-3f,-1.5f,0f,1.5f,3f})foreach(float x in new[]{-7.5f,-6f,-4.5f,-3f,-1.5f,0f,1.5f,3f,4.5f,6f,7.5f})
                {
                    var center=ProbeLoadPoint(scene,x,z);var minus=ProbeLoadPoint(scene,x-LoadAmplitude,z);var plus=ProbeLoadPoint(scene,x+LoadAmplitude,z);
                    string reason="",blocker="";
                    if(!center.supported||!minus.supported||!plus.supported)reason="POINT_REJECTED";
                    else if(new[]{center.y.Value,minus.y.Value,plus.y.Value}.Max()-new[]{center.y.Value,minus.y.Value,plus.y.Value}.Min()>.35f)reason="STEP_HEIGHT";
                    else{blocker=LoadCorridorBlocker(minus,center);if(blocker.Length==0)blocker=LoadCorridorBlocker(center,plus);
                        if(blocker.Length==0)blocker=LoadCorridorBlocker(plus,center);if(blocker.Length==0)blocker=LoadCorridorBlocker(center,minus);if(blocker.Length>0)reason="CORRIDOR_BLOCKED";}
                    var row=new{candidate=candidate++,center,minus,plus,reason,corridor_blocker=blocker};
                    if(reason.Length==0)passed.Add(row);else failed.Add(row);
                }
                if(scene.isDirty)throw new InvalidOperationException("S3_NAV_SCENE_DIRTIED_DURING_READ");
                var after=Hashes();AssertHashes(before,after);bool sufficient=passed.Count>=50;
                var payload=new{purpose="devgame-s3-qa-v1",kind="editor-load-sites-v1",scene=scene.path,
                    unity_version=Application.unityVersion,unix_ms=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                    editor_physics_checked=true,corridor_checked_bidirectional=true,runtime_verified=false,status=sufficient?"supported50":"insufficient_sites",
                    author_sha_before=before,author_sha_after=after,
                    contract=new{height=LoadHeight,radius=LoadRadius,skin=LoadSkin,amplitude=LoadAmplitude,tolerance=LoadTolerance,
                        center_spacing=1.5f,ground_min=-.1f,ground_max=.4f,maximum_slope=45,maximum_step=.35f,trader_radius=12,
                        cluster_x=0,cluster_z=0,cluster_radius=10},candidate_count=candidate,
                    poses=sufficient?passed.Take(50).ToArray():Array.Empty<object>(),passed_candidates=passed,failed_candidates=failed};
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                using(var file=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var writer=new StreamWriter(file,new UTF8Encoding(false)))writer.Write(JsonConvert.SerializeObject(payload,Formatting.Indented));
                Debug.Log("S3_LOAD_SITES status="+payload.status+" supported="+passed.Count+" selected="+payload.poses.Length+" path="+output);
                if(!sufficient)throw new InvalidOperationException("S3_LOAD_SITES_FEWER_THAN_50");
            }
            finally{AssertHashes(before,Hashes());}
        }
        static void DumpTo(string outputName, int minZ)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || Path.GetFullPath(Application.dataPath) != Project + "/Assets")
                throw new InvalidOperationException("S3_NAV_EXACT_EDITOR_PROJECT_REQUIRED");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("S3_NAV_DIRTY_SCENE");
            string output = Path.Combine(Repository, "work/s3-t3-navigation", outputName);
            if (File.Exists(output) || Directory.Exists(output)) throw new IOException("S3_NAV_OUTPUT_EXISTS");
            var before = Hashes();
            var rows = new List<object>();
            try
            {
                var scene = EditorSceneManager.OpenScene(S3ApprovedVisualBuilder.ScenePath, OpenSceneMode.Single);
                if (!scene.IsValid() || !scene.isLoaded) throw new InvalidOperationException("S3_NAV_SCENE_NOT_LOADED");
                Physics.SyncTransforms();
                var colliders = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Collider>(true))
                    .Where(c => c.enabled && !c.isTrigger && c.gameObject.activeInHierarchy && c.gameObject.scene == scene)
                    .OrderBy(c => Hierarchy(c.transform), StringComparer.Ordinal);
                foreach (var c in colliders)
                {
                    var b = c.bounds;
                    if (new[] { b.min.x, b.min.y, b.min.z, b.max.x, b.max.y, b.max.z }.Any(v => float.IsNaN(v) || float.IsInfinity(v)))
                        throw new InvalidOperationException("S3_NAV_NONFINITE_BOUNDS");
                    if (b.max.x < -18 || b.min.x > 18 || b.max.z < minZ || b.min.z > 22) continue;
                    var t = c.transform; var r = t.rotation; var box = c as BoxCollider;
                    rows.Add(new { path = Hierarchy(t), type = c.GetType().Name, layer = c.gameObject.layer,
                        layer_name = LayerMask.LayerToName(c.gameObject.layer),
                        component_index = Array.IndexOf(c.gameObject.GetComponents<Collider>(), c),
                        collision_type = c.attachedRigidbody == null ? "static" : c.attachedRigidbody.isKinematic ? "kinematic" : "dynamic",
                        min = V(b.min), max = V(b.max), center = V(b.center), size = V(b.size),
                        box = box == null ? null : new { center = V(box.center), size = V(box.size) },
                        transform = new { position = V(t.position), rotation = new { x = r.x, y = r.y, z = r.z, w = r.w }, lossyScale = V(t.lossyScale) } });
                }
                if (scene.isDirty) throw new InvalidOperationException("S3_NAV_SCENE_DIRTIED_DURING_READ");
                var after = Hashes(); AssertHashes(before, after);
                var payload = new { scene = scene.path, author_sha_before = before, author_sha_after = after,
                    selection = new { min_x = -18, max_x = 18, min_z = minZ, max_z = 22, y_unfiltered = true }, colliders = rows };
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                using (var file = new FileStream(output, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(file, new UTF8Encoding(false)))
                    writer.Write(JsonConvert.SerializeObject(payload, Formatting.Indented));
            }
            finally { AssertHashes(before, Hashes()); }
            Debug.Log("S3_NAV_COLLIDERS count=" + rows.Count + " path=" + output);
        }
    }
}
