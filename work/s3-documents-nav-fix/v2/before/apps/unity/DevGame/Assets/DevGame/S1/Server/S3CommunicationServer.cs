using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DevGame.S2.Communication;
using DevGame.World.Server;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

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
            if (!s3Ready || !game.Network.IsListening) return;
            SyncS3NavigationMemberships();
            if (communication == null) return;
            foreach (var clientId in game.Network.ConnectedClientsIds) communication.SyncGroupChannels(clientId);
        }

        sealed class S3NavigationContext
        {
            public readonly string Scope=Guid.NewGuid().ToString("N");
            public string Membership,ClientContext="";
            public S1Player ClientPlayer;
            public long Epoch;
        }
        readonly Dictionary<Session,S3NavigationContext> s3NavigationContexts=new Dictionary<Session,S3NavigationContext>();
        bool S3SessionBound(Session session)=>game.Network!=null&&game.Network.IsListening&&game.Network.IsServer&&session?.Player!=null&&sessions.TryGetValue(session.Player.OwnerClientId,out var current)&&ReferenceEquals(session,current)&&game.Network.ConnectedClients.ContainsKey(session.Player.OwnerClientId);
        bool CurrentS3Admission(Session session)=>S3SessionBound(session)&&!session.Closing&&!session.Detached&&session.State!=null&&session.Character==session.State.CharacterId&&session.Authority!=null&&session.Authority.IsActive(Time.realtimeSinceStartupAsDouble);
        void BindS3ClientProjection(Session session,JObject request)
        {
            string clientContext=(string)S3Args(request)["clientContext"];
            if(!CurrentS3Admission(session)||!Guid.TryParseExact(clientContext,"N",out var parsed)||parsed==Guid.Empty)
                throw new InvalidOperationException("Обновите сведения текущего персонажа");
            var context=S3NavigationContextFor(session,out _);context.ClientContext=clientContext;context.ClientPlayer=session.Player;
        }
        string S3ClientProjectionContext(Session session)=>CurrentS3Admission(session)&&s3NavigationContexts.TryGetValue(session,out var context)&&ReferenceEquals(context.ClientPlayer,session.Player)?context.ClientContext:"";
        S3NavigationContext S3NavigationContextFor(Session session,out bool changed)
        {
            var group=S3SocietyRules.Membership(s3Realm.Society,session.Character);
            // Изменение roster отзывает ушедшего и у остальных участников; rank/XP сюда не входят.
            string membership=group==null?"":S3Hash(group.Id.ToString("D")+":"+string.Join(";",group.Members.OrderBy(m=>m.CharacterId).Select(m=>m.CharacterId.ToString("D")+":"+m.MembershipId.ToString("D"))));
            if(!s3NavigationContexts.TryGetValue(session,out var context)){context=new S3NavigationContext();s3NavigationContexts.Add(session,context);}
            changed=context.Epoch==0||context.Membership!=membership;
            if(changed){context.Epoch=checked(context.Epoch+1);context.Membership=membership;}
            return context;
        }
        JObject S3NavigationEnvelope(Session session)
        {
            if(!CurrentS3Admission(session))return new JObject();
            var context=S3NavigationContextFor(session,out _);
            return new JObject{["owner"]=session.State.PublicCharacterId,["scope"]=context.Scope,["epoch"]=context.Epoch,["clientContext"]=S3ClientProjectionContext(session)};
        }
        void SyncS3NavigationMemberships()
        {
            foreach(var stale in s3NavigationContexts.Keys.Where(s=>!S3SessionBound(s)).ToArray())s3NavigationContexts.Remove(stale);
            long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            foreach(var session in sessions.Values.Where(CurrentS3Admission))
            {
                S3NavigationContextFor(session,out bool changed);if(!changed)continue;
                var group=S3SocietyRules.Membership(s3Realm.Society,session.Character);var budget=new S3ProjectionBudget();
                // Единственный push при переходе membership/roster, без сброса warnings/pending.
                SendS3(session,new JObject{["type"]="navigation-update",["navigation"]=S3NavigationEnvelope(session),
                    ["group"]=S3ProjectGroup(group,session.Character,now,budget),["map"]=S3ProjectMap(s3Realm,session.Character,group,now,budget)});
            }
        }

        sealed class S3DocumentDelivery
        {
            public Guid Operation,Token;
            public Session Owner,Recipient;
            public string Intent,OwnerContext,RecipientContext,RecipientPublicId,Error="";
            public JObject Document;
            public double Created;
            public bool Confirmed;
        }
        const int S3DocumentDeliveryLimit=256;
        readonly Dictionary<Guid,S3DocumentDelivery> s3DocumentDeliveries=new Dictionary<Guid,S3DocumentDelivery>();
        bool S3DocumentAlive(Session session)=>CurrentS3Admission(session)&&session.State.Vitals.Life==S2LifeState.Conscious&&!session.State.Vitals.Sleeping&&session.State.Health>0;
        bool S3DocumentNear(Session owner,Session recipient)=>S3DocumentAlive(owner)&&S3DocumentAlive(recipient)&&!ReferenceEquals(owner,recipient)&&S3ClientProjectionContext(owner).Length>0&&S3ClientProjectionContext(recipient).Length>0&&Vector3.SqrMagnitude(owner.Player.transform.position-recipient.Player.transform.position)<=9f;
        IEnumerable<Session> S3DocumentRecipients(Session owner)=>!S3DocumentAlive(owner)?Enumerable.Empty<Session>():sessions.Values.Where(peer=>S3DocumentNear(owner,peer)).OrderBy(peer=>peer.State.PublicCharacterId,StringComparer.Ordinal);
        void RejectS3DocumentOperationReuse(Guid operation,string action)
        {
            if(action!="show-documents"&&s3DocumentDeliveries.ContainsKey(operation))throw new InvalidOperationException("Идентификатор операции уже принадлежит показу документов");
        }
        void ShowS3OwnDocuments(Session owner,Guid operation,JObject request,string intent)
        {
            ExpireS3DocumentDeliveries();
            if(!S3DocumentAlive(owner))throw new InvalidOperationException("Показать документы может только присутствующий живой персонаж в сознании");
            var args=request["args"] as JObject;
            if(request.Properties().Any(p=>p.Name!="server"&&p.Name!="operation"&&p.Name!="action"&&p.Name!="args")||args==null||args.Count!=2||args["recipient"]?.Type!=JTokenType.String||args["clientContext"]?.Type!=JTokenType.String)
                throw new InvalidOperationException("Выберите одного получателя рядом");
            if((string)args["clientContext"]!=S3ClientProjectionContext(owner))throw new InvalidOperationException("Обновите сведения текущего персонажа");
            string publicId=(string)args["recipient"];
            if(string.IsNullOrEmpty(publicId)||publicId.Length>96||publicId.Any(char.IsControl))throw new InvalidOperationException("Выберите получателя по публичному ID");
            if(s3DocumentDeliveries.TryGetValue(operation,out var existing))
            {
                if(!ReferenceEquals(existing.Owner,owner)||existing.Intent!=intent||existing.OwnerContext!=S3ClientProjectionContext(owner))throw new InvalidOperationException("Идентификатор операции уже принадлежит другому действию");
                if(existing.Error.Length>0)throw new InvalidOperationException(existing.Error);
                if(existing.Confirmed){ConfirmS3OwnDocuments(existing,true);return;}
                if(!S3DocumentNear(owner,existing.Recipient))throw new InvalidOperationException("Получатель больше не находится рядом");
                OfferS3OwnDocuments(existing);return;
            }
            var recipient=S3DocumentRecipients(owner).SingleOrDefault(peer=>peer.State.PublicCharacterId==publicId);
            if(recipient==null)throw new InvalidOperationException("Получатель должен находиться в этом мире рядом, не далее 3 м");
            if(s3DocumentDeliveries.Count>=S3DocumentDeliveryLimit)throw new InvalidOperationException("Слишком много ожидающих показов документов. Повторите позже");
            // Только собственные добровольные поля. Domain viewer→target read здесь не вызывается.
            var document=new JObject{["publicId"]=owner.State.PublicCharacterId,["callsign"]=owner.State.Identity.Callsign,["biography"]=owner.State.Identity.Biography??""};
            var delivery=new S3DocumentDelivery{Owner=owner,Recipient=recipient,Operation=operation,Token=Guid.NewGuid(),Intent=intent,
                OwnerContext=S3ClientProjectionContext(owner),RecipientContext=S3ClientProjectionContext(recipient),RecipientPublicId=publicId,Document=document,Created=Time.realtimeSinceStartupAsDouble};
            s3DocumentDeliveries.Add(operation,delivery);OfferS3OwnDocuments(delivery);
        }
        void OfferS3OwnDocuments(S3DocumentDelivery delivery)
        {
            if(!S3DocumentNear(delivery.Owner,delivery.Recipient)||delivery.OwnerContext!=S3ClientProjectionContext(delivery.Owner)||delivery.RecipientContext!=S3ClientProjectionContext(delivery.Recipient))throw new InvalidOperationException("Получатель больше не находится рядом");
            SendS3(delivery.Recipient,new JObject{["type"]="documents-offer",["operation"]=delivery.Operation.ToString("D"),
                ["delivery"]=delivery.Token.ToString("N"),["recipient"]=delivery.RecipientPublicId,["clientContext"]=delivery.RecipientContext,["document"]=delivery.Document.DeepClone()});
        }
        void ConfirmS3OwnDocuments(S3DocumentDelivery delivery,bool replayed)
        {
            if(!CurrentS3Admission(delivery.Owner))return;
            SendS3(delivery.Owner,new JObject{["operation"]=delivery.Operation.ToString("D"),["message"]="Документы переданы клиенту адресата. Это не подтверждение прочтения.",
                ["replayed"]=replayed,["detail"]=new JObject{["documents"]=new JObject{["recipient"]=delivery.RecipientPublicId,["receivedByClient"]=true}}});
        }
        void ExpireS3DocumentDeliveries()
        {
            double now=Time.realtimeSinceStartupAsDouble;
            foreach(var pair in s3DocumentDeliveries.ToArray())
            {
                var delivery=pair.Value;
                if(!delivery.Confirmed&&delivery.Error.Length==0&&(now-delivery.Created>15||!CurrentS3Admission(delivery.Owner)||!CurrentS3Admission(delivery.Recipient)||delivery.OwnerContext!=S3ClientProjectionContext(delivery.Owner)||delivery.RecipientContext!=S3ClientProjectionContext(delivery.Recipient)))
                {
                    delivery.Error="Клиент адресата не подтвердил получение документов. Можно начать новый показ рядом";
                    if(CurrentS3Admission(delivery.Owner))SendS3(delivery.Owner,new JObject{["operation"]=delivery.Operation.ToString("D"),["error"]=delivery.Error});
                }
                if(now-delivery.Created>300||!S3SessionBound(delivery.Owner))s3DocumentDeliveries.Remove(pair.Key);
            }
        }
        void InstallS3DocumentAcknowledgements()
        {
            game.Network.CustomMessagingManager.RegisterNamedMessageHandler("s3-documents-ack",(sender,reader)=>{
                if(!s3Ready||reader.Length-reader.Position>2048||!sessions.TryGetValue(sender,out var recipient)||!CurrentS3Admission(recipient))return;
                try
                {
                    reader.ReadValueSafe(out string json);if(string.IsNullOrEmpty(json)||json.Length>1024)return;
                    var ack=JObject.Parse(json);
                    if(ack.Count!=3||(string)ack["server"]!=serverId||!Guid.TryParseExact((string)ack["operation"],"D",out var operation)||
                        !Guid.TryParseExact((string)ack["delivery"],"N",out var token)||!s3DocumentDeliveries.TryGetValue(operation,out var delivery)||
                        token!=delivery.Token||!ReferenceEquals(delivery.Recipient,recipient)||delivery.Error.Length>0||
                        !CurrentS3Admission(delivery.Owner)||delivery.OwnerContext!=S3ClientProjectionContext(delivery.Owner)||delivery.RecipientContext!=S3ClientProjectionContext(recipient)||delivery.Confirmed||Time.realtimeSinceStartupAsDouble-delivery.Created>15)return;
                    // Подтверждается только приём карточки приложением, не внимание/прочтение человека.
                    delivery.Confirmed=true;ConfirmS3OwnDocuments(delivery,false);
                }
                catch(Exception){ }
            });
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
