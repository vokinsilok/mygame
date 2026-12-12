using System;
using System.Linq;
using DevGame.Prototype.Core;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Profiling;
namespace DevGame.S1
{
    // Ограниченное кольцо с фактическими интервалами кадров; не нагрузочный генератор.
    public sealed class S1RuntimeMetrics : MonoBehaviour
    {
        public S1Game Game;
        readonly float[] frames = new float[512];
        int at, count;
        void Update()
        {
            if (Time.unscaledDeltaTime <= 0) return;
            frames[at] = Time.unscaledDeltaTime * 1000; at = (at + 1) % frames.Length;
            count = Math.Min(count + 1, frames.Length);
        }
        [Serializable] sealed class Sample
        {
            public string version, role, cpu_tick_note;
            public string[] appearance_diagnostics=Array.Empty<string>(),appearance_material_names=Array.Empty<string>(),appearance_renderer_materials=Array.Empty<string>();
            public int frame_samples, configured_network_hz, replicated_avatars,screen_width,screen_height;
            public bool hud_open,presentation_blocked,cursor_locked;
            public bool input_focused,input_armed,avatar_ready;
            public string input_source;
            public uint input_sent_sequence,input_accepted_sequence,input_rejections;
            public Vector3 own_position;
            public Vector2 input_desired;
            public int own_life;
            public float mouse_x,mouse_y;
            public float frame_ms_p50, frame_ms_p95, frame_ms_max, configured_physics_seconds;
            public long unity_allocated_bytes, process_working_set_bytes, transport_rtt_ms;
        }
        public string CaptureJson()
        {
            var sorted = new float[count]; Array.Copy(frames, sorted, count); Array.Sort(sorted);
            long resident = 0, rtt = -1;
            try { using (var process = System.Diagnostics.Process.GetCurrentProcess()) resident = process.WorkingSet64; } catch (Exception) { }
            if (Game.Network != null && Game.Network.IsConnectedClient)
                rtt = (long)Game.Network.NetworkConfig.NetworkTransport.GetCurrentRtt(NetworkManager.ServerClientId);
            var sample = new Sample {
                version = S1Game.Version, role = Game.IsDedicated ? "dedicated" : "client", frame_samples = count,
                frame_ms_p50 = count == 0 ? 0 : sorted[(count - 1) / 2],
                frame_ms_p95 = count == 0 ? 0 : sorted[(int)((count - 1) * .95f)], frame_ms_max = count == 0 ? 0 : sorted[count - 1],
                configured_network_hz = Game.Network == null ? 0 : (int)Game.Network.NetworkConfig.TickRate,
                configured_physics_seconds = Time.fixedDeltaTime,
                replicated_avatars = UnityEngine.Object.FindObjectsByType<PrototypeAvatar>(FindObjectsSortMode.None).Length,
                unity_allocated_bytes = Profiler.GetTotalAllocatedMemoryLong(), process_working_set_bytes = resident, transport_rtt_ms = rtt,
                cpu_tick_note = "Frame intervals include pacing; configured tick/physics frequency is not measured tick CPU cost. Working set 0 means unavailable."
            };
#if !UNITY_SERVER
            sample.screen_width=Screen.width;sample.screen_height=Screen.height;
            sample.hud_open=Game.GetComponent<S2Hud>()?.Open==true;
            sample.presentation_blocked=Game.LocalPlayer!=null&&Game.LocalPlayer.Avatar.PresentationBlocked;
            if(Game.LocalPlayer!=null){var avatar=Game.LocalPlayer.Avatar;var diagnostic=avatar.NativeDiagnostics;sample.own_life=Game.LocalPlayer.Life.Value;sample.input_focused=diagnostic.focused;sample.input_armed=diagnostic.armed;sample.input_source=diagnostic.source;sample.input_desired=diagnostic.desired;sample.input_sent_sequence=diagnostic.lastSentSequence;sample.input_accepted_sequence=avatar.LastAcceptedInputSequence.Value;sample.input_rejections=avatar.RejectedInputCount.Value;sample.avatar_ready=avatar.Ready.Value;sample.own_position=avatar.Position.Value;}
            sample.cursor_locked=Cursor.lockState==CursorLockMode.Locked;
            sample.mouse_x=Input.mousePosition.x;sample.mouse_y=Input.mousePosition.y;
            sample.appearance_renderer_materials=UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Where(r=>r.gameObject.layer==31).Take(32).Select(r=>r.GetType().Name+" readable="+((r as SkinnedMeshRenderer)?.sharedMesh??r.GetComponent<MeshFilter>()?.sharedMesh)?.isReadable+" materials="+string.Join("|",r.sharedMaterials.Take(8).Select(m=>m==null?"None":m.name))).ToArray();
            sample.appearance_material_names=UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Where(r=>r.gameObject.layer==31).SelectMany(r=>r.sharedMaterials).Where(m=>m!=null).Select(m=>m.name).Distinct().Take(64).ToArray();
            sample.appearance_diagnostics=UnityEngine.Object.FindObjectsByType<DevGame.S2.Content.S2AvatarCosmetics>(FindObjectsSortMode.None).Where(c=>!string.IsNullOrEmpty(c.LastDiagnostic)).Take(16).Select(c=>c.LastDiagnostic).ToArray();
#endif
            return JsonUtility.ToJson(sample, true);
        }
    }
}
