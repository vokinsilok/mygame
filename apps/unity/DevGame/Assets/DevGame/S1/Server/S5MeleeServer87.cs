using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        readonly Dictionary<Session, Guid> s5MeleeVisualOperations = new Dictionary<Session, Guid>();
        const double S5MaximumUnacceptedMeleeSeconds = 1.5;
        bool S5MeleeTargetValid(CombatHit hit)
        {
            if (!hit.IsMelee) return true;
            double age = Time.realtimeSinceStartupAsDouble - hit.AcceptedAt;
            var actor = hit.Actor;
            if (age < 0 || age > S5MaximumUnacceptedMeleeSeconds || actor == null || !CurrentS3Admission(actor) ||
                !actor.Player.Avatar.HasServerAuthority() || actor.State.BodyId != hit.ActorBody ||
                actor.State.Vitals.Life != S2LifeState.Conscious || actor.State.Vitals.Sleeping || actor.State.HandsId != hit.Knife ||
                hit.BareHands && (actor.Detector || actor.State.Vitals.Stamina < S2CombatCatalog.FistStamina)) return false;
            string space = S4CharacterSpace(actor.Character);
            Vector3 origin = actor.Player.Avatar.ServerEyePosition, point;
            S1Player expected = null;
            if (S4PlayerProtected(actor.Player.transform.position, space)) return false;
            if (hit.Victim != null)
            {
                if (!Vulnerable(hit.Victim) || hit.Victim.State.BodyId != hit.VictimBody || hit.Victim.State.Vitals.Life == S2LifeState.Dead ||
                    S4CharacterSpace(hit.Victim.Character) != space || S4PlayerProtected(hit.Victim.Player.transform.position, space)) return false;
                expected = hit.Victim.Player; var controller = expected.GetComponent<CharacterController>();
                point = expected.transform.position + Vector3.up * (controller != null ? controller.height * .55f : .9f);
            }
            else if (hit.PopulationAgent != Guid.Empty)
            {
                if (!S4WorldEnabled || space != S4InterestIndex.Surface || s4Population == null || s4PopulationFailed) return false;
                var target = s4Population.Agents.FirstOrDefault(a => a.Id == hit.PopulationAgent);
                if (target == null || !target.Materialized || target.Health <= 0 || !s4PopulationReplicas.ContainsKey(target.Id)) return false;
                point = V(target.Position) + Vector3.up * s4PopulationProfiles[target.Profile].Height * .5f;
                if (S4PopulationProtected(point)) return false;
            }
            else if (hit.Mutant && !S4WorldEnabled && mutantHealth > 0) point = mutantPosition + Vector3.up * .65f;
            else return false;
            float range = hit.BareHands ? S2CombatCatalog.FistRange : S2CombatCatalog.KnifeRange;
            Vector3 flat = point - origin; flat.y = 0;
            if (Vector3.Distance(origin, point) > range || flat.sqrMagnitude < .001f ||
                Vector3.Dot(Quaternion.Euler(0, actor.Player.Avatar.Yaw.Value, 0) * Vector3.forward, flat.normalized) < .65f) return false;
            return hit.PopulationAgent != Guid.Empty
                ? s4PopulationWorld.ClearLine(Guid.Empty, S4PopulationContent.Point(origin), S4PopulationContent.Point(point), hit.PopulationAgent)
                : KnifeLine(origin, point, expected, space);
        }
        void PublishS5FistAttempt(Session actor, Guid operation, bool bareHands)
        {
            if (!CurrentS3Admission(actor) || actor.State.BodyId == Guid.Empty) return;
            var knife = bareHands ? null : actor.State.Items.FirstOrDefault(i => i.Id == actor.State.HandsId && i.Template == S1ItemTemplate.Knife && i.H > 0);
            if (!bareHands && knife == null) return;
            if (s5MeleeVisualOperations.TryGetValue(actor, out var old) && old == operation) return;
            s5MeleeVisualOperations[actor] = operation;
            actor.Player.ProjectMeleeAttempt(actor.State.BodyId, knife?.Id ?? Guid.Empty, bareHands ? (byte)1 : (byte)2, game.Network.ServerTime.Time);
        }
        void AckS5MeleeImpact(CombatHit hit, bool rejected)
        {
            if (!hit.IsMelee || hit.Actor == null || !CurrentS3Admission(hit.Actor) || hit.Actor.State.BodyId != hit.ActorBody) return;
            AckS3UiAction(hit.Actor, hit.SourceOperation, S2Action.Melee, rejected);
        }
    }
}
