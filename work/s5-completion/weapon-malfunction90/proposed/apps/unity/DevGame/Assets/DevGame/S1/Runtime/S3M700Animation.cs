using System;
using System.Linq;
using DevGame.Art.SourceOnly;
using UnityEngine;

namespace DevGame.S1
{
    // Owner presentation follows the server's accepted action timeline.
    // Ammo, chamber and bolt state are never changed here.
    [DefaultExecutionOrder(500)]
    public sealed class S3M700Animation : MonoBehaviour
    {
        S1Game game;
        S1Player actor;
        M700SourceActionPlayer player;
        bool wasPlaying;
        public bool Ready => player != null;

        public void Configure(S1Game source, S1Player owner)
        {
            game = source; actor = owner;
            var data = Resources.Load<TextAsset>("DevGameFP/M700Actions");
            var lookup = GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.Find("FP_ArmsRig") != null && t.Find("WeaponRoot") != null);
            var roundPrefab = Resources.Load<GameObject>("DevGameFP/LoadRoundVisual");
            if (data == null || lookup == null || roundPrefab == null)
            { Debug.LogError("S3_M700_ANIMATION_ASSETS_MISSING"); enabled = false; return; }
            var round = Instantiate(roundPrefab, transform, false).transform;
            foreach (var node in round.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = 30;
            try
            {
                player = new M700SourceActionPlayer(transform, lookup, data.text, round);
                player.SetRest(actor.WeaponBolt.Value == (byte)S3BoltState.Open);
            }
            catch (Exception error)
            { Debug.LogError("S3_M700_ANIMATION_BIND_FAILED " + error.Message); Destroy(round.gameObject); enabled = false; }
        }

        void LateUpdate()
        {
            if (player == null || actor == null || game?.Network == null) return;
            var action = (ExpeditionAction)actor.WeaponAction.Value;
            double remaining = actor.ActionEnds.Value - game.Network.ServerTime.Time;
            string clip = action == ExpeditionAction.OpenBolt || action == ExpeditionAction.ClearWeaponMalfunction ? "OpenBolt" : action == ExpeditionAction.CloseBolt ? "CloseBolt" : action == ExpeditionAction.LoadFixedRound ? "LoadFixedRound" : null;
            bool playing = clip != null && remaining > 0 && actor.ActionDuration.Value > 0 && actor.Life.Value == (int)S2LifeState.Conscious;
            bool open = actor.WeaponBolt.Value == (byte)S3BoltState.Open;
            if (playing)
            {
                player.SampleNormalized(clip, Mathf.Clamp01(1 - (float)remaining / actor.ActionDuration.Value));
                wasPlaying = true;
            }
            else if (wasPlaying)
            {
                player.StopBlendBack(open); wasPlaying = false;
            }
            else if (player.IsBlendingBack) player.TickBlendBack(Time.unscaledDeltaTime);
            else player.SetRest(open);
        }
    }
}
