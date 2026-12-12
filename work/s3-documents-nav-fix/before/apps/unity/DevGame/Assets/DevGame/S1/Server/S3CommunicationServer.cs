using System;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DevGame.S2.Communication;
using DevGame.World.Server;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated : IS2FormationPublicationAuthority
    {
        const long S3AnonymousRetentionSeconds = 90 * 86400L;

        public bool TryGetFormationPublisher(ulong clientId, out string formationName)
        {
            formationName = "";
            if (!s3Ready || s3Realm == null || !IsAllowed(clientId)) return false;
            var actor = sessions[clientId].Character;
            var group = S3SocietyRules.Membership(s3Realm.Society, actor);
            if (group == null || group.Dissolved) return false;
            var member = group.Members.SingleOrDefault(m => m.CharacterId == actor);
            var rank = member == null ? null : group.Ranks.SingleOrDefault(r => r.Id == member.RankId);
            var rights = group.LeaderId == actor ? S3SocietyPermission.All : rank?.Permissions ?? S3SocietyPermission.None;
            if (member == null || (rights & S3SocietyPermission.Publish) == 0 ||
                string.IsNullOrWhiteSpace(group.Name) || group.Name.Length > 96 || group.Name.Any(char.IsControl)) return false;
            formationName = group.Name;
            return true;
        }

        public bool TryGetGroupChannelContext(ulong clientId, S2TextChannel channel,
            out string server, out string scope, out string stamp)
        {
            server = scope = stamp = "";
            if (!s3Ready || s3Realm == null || !IsAllowed(clientId) ||
                (channel != S2TextChannel.Squad && channel != S2TextChannel.Faction)) return false;
            var session = sessions[clientId];
            if (session.Ticket == null) return false;
            server = worldId.ToString("D");
            scope = S2Communication.AdmissionScope((string)session.Ticket["session_id"], (string)session.Ticket["generation"]);
            if (scope.Length == 0) return false;
            var group = S3SocietyRules.Membership(s3Realm.Society, session.Character);
            if (group == null || group.Dissolved ||
                (channel == S2TextChannel.Squad ? group.Kind != S3SocietyKind.Squad : group.Kind != S3SocietyKind.Faction)) return true;
            var member = group.Members.SingleOrDefault(m => m.CharacterId == session.Character);
            if (member == null || member.MembershipId == Guid.Empty) return true;
            // Клиент получает только отпечаток собственного tenure, без group/character/membership GUID.
            stamp = S3Hash("s3-chat:" + server + ":" + scope + ":" + group.Id.ToString("D") + ":" + member.MembershipId.ToString("D"));
            return true;
        }

        // После принятия durable society state, включая kick/dissolve, независимо от инициатора.
        void SyncS3CommunicationMemberships()
        {
            if (communication == null || !s3Ready || !game.Network.IsListening) return;
            foreach (var clientId in game.Network.ConnectedClientsIds) communication.SyncGroupChannels(clientId);
        }

        static Guid S3AnonymousReference(JObject args)
        {
            if (args?["reference"]?.Type != JTokenType.String ||
                !Guid.TryParseExact((string)args["reference"], "N", out var reference) || reference == Guid.Empty)
                throw new InvalidOperationException("Скопируйте номер доставленного анонимного сообщения");
            return reference;
        }

        async Task<JObject> ReadS3AnonymousAuthor(Guid reference, long now)
        {
            var record = await store.ReadEntityAsync(worldId, reference, lifetime.Token);
            if (record == null || record.Kind != "anonymous-audit" || record.Tombstone || record.FormatVersion != 1 ||
                (record.ExpiresAt.HasValue && record.ExpiresAt.Value.ToUnixTimeSeconds() <= now))
                throw new InvalidOperationException("Анонимная публикация отсутствует или срок аудита истёк");
            var payload = JObject.Parse(Encoding.UTF8.GetString(record.Payload));
            long at = (long?)payload["at"] ?? 0;
            string publicId = (string)payload["public_id"] ?? "", callsign = (string)payload["callsign"] ?? "", digest = (string)payload["hash"] ?? "";
            if (at <= 0 || at > now || at <= now - S3AnonymousRetentionSeconds)
                throw new InvalidOperationException("Срок сведений об анонимном авторстве истёк");
            if (!Guid.TryParse((string)payload["sender"], out var sender) || sender == Guid.Empty ||
                publicId.Length == 0 || publicId.Length > 96 || publicId.Any(char.IsControl) || callsign.Length > 96 || callsign.Any(char.IsControl) ||
                digest.Length != 44 || Convert.FromBase64String(digest).Length != 32)
                throw new InvalidOperationException("Повреждён аудит анонимной публикации");
            return new JObject { ["reference"] = reference.ToString("N"), ["public_id"] = publicId,
                ["callsign"] = callsign, ["hash"] = digest, ["at"] = at };
        }

        // Root вызывает до общих игровых maintenance/ограничений. Изменяется только аудит в этом S3Work.
        async Task ApplyS3AnonymousReveal(S3Work work, JObject args)
        {
            string reason = RequireS3DataEditor(work, args, S3WorldPermission.Audit, new[] { "reference", "revision", "reason" });
            var reference = S3AnonymousReference(args);
            var author = await ReadS3AnonymousAuthor(reference, work.Now);
            if (!S3Administration.Has(s3Realm.Administration, worldId, work.Actor, S3WorldPermission.Audit))
                throw new InvalidOperationException("Локальное право аудита отозвано");
            var admin = work.Realm.Administration;
            admin.Revision = checked(admin.Revision + 1);
            // Audit365 фиксирует основание/исход, но не продлевает сведения об авторстве за Audit90.
            var entry = new S3AuditEntry { Id = work.Operation, Actor = work.Actor, Subject = Guid.Empty,
                Unix = work.Now, Revision = admin.Revision, Action = "Раскрытие анонимного автора", Reason = reason,
                Before = new JObject { ["reference"] = reference.ToString("N"), ["hash"] = author["hash"], ["at"] = author["at"] }.ToString(Formatting.None),
                After = new JObject { ["disclosed"] = true }.ToString(Formatting.None) };
            admin.RecentAudit.Add(entry);
            while (admin.RecentAudit.Count > 200) admin.RecentAudit.RemoveAt(0);
            work.AdditionalEntities.Add(new EntityWrite(S1InventoryCatalog.DeterministicId(work.Operation, "audit"), "s3-audit", 0, 1,
                S3Bytes(entry), false, DateTimeOffset.FromUnixTimeSeconds(work.Now).AddDays(365)));
            work.Detail["anonymous_author"] = author;
            work.Message = "Автор раскрыт. Основание и результат записаны в аудит";
        }

        // В replay-ветке ПОСЛЕ проверки actor+intent receipt. Ничего повторно не коммитит.
        async Task<JObject> ReplayS3AnonymousReveal(Session actor, Guid operation, JObject request)
        {
            if (actor.Player == null || !IsAllowed(actor.Player.OwnerClientId) ||
                !S3Administration.Has(s3Realm.Administration, worldId, actor.Character, S3WorldPermission.Audit))
                throw new InvalidOperationException("Нет локального права аудита");
            var reference = S3AnonymousReference(S3Args(request));
            var record = await store.ReadEntityAsync(worldId, S1InventoryCatalog.DeterministicId(operation, "audit"), lifetime.Token);
            if (record == null || record.Tombstone || record.Kind != "s3-audit" || record.FormatVersion != 1)
                throw new InvalidOperationException("Подтверждение раскрытия не найдено");
            var entry = JsonConvert.DeserializeObject<S3AuditEntry>(Encoding.UTF8.GetString(record.Payload));
            if (entry == null || entry.Id != operation || entry.Actor != actor.Character || entry.Action != "Раскрытие анонимного автора" ||
                (string)JObject.Parse(entry.Before)["reference"] != reference.ToString("N"))
                throw new InvalidOperationException("Подтверждение относится к другому действию");
            return await ReadS3AnonymousAuthor(reference, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        }

        // Перед любым SendS3: ожидание commit/чтения не продлевает authority и право Audit.
        void SanitizeS3CommunicationReply(Session actor, JObject reply)
        {
            if (!(reply["detail"] is JObject detail) || detail["anonymous_author"] == null) return;
            if (actor.Player == null || !IsAllowed(actor.Player.OwnerClientId) ||
                !S3Administration.Has(s3Realm?.Administration, worldId, actor.Character, S3WorldPermission.Audit) ||
                ((long?)detail["anonymous_author"]?["at"] ?? 0) <= DateTimeOffset.UtcNow.ToUnixTimeSeconds() - S3AnonymousRetentionSeconds)
            { detail.Remove("anonymous_author"); reply["error"] = "Доступ к сведениям об авторе завершён"; }
        }
    }
}
