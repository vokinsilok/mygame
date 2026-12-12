using System;using System.Collections.Generic;using System.Linq;using Newtonsoft.Json;using Newtonsoft.Json.Linq;using DevGame.S1;
public sealed class NewPreview {
 const int S3OwnedInventoryLimit=64,S3ItemReasonLimit=160;
 sealed class Session {public Guid Character;public ExpeditionState State;}
 sealed class S3Realm {public S3EconomyState Economy;}
 sealed class S3Work {public Guid Actor;public long Now;public S3Realm Realm;public Dictionary<Guid,ExpeditionState> Characters=new();public List<Session> Sessions=new();}
 readonly Dictionary<int,Session> sessions=new();string blocked;HashSet<Guid> reserved;S3TradeAccess access;
 static string S3Json(object value)=>JsonConvert.SerializeObject(value,Formatting.None);
 HashSet<Guid> S3ReservedInventoryIds(Session s,ExpeditionState state)=>new HashSet<Guid>(reserved);
 string S3InventoryBlockReason(Session s,ExpeditionState state)=>blocked;
 S3TradeAccess TradeAccess(S3Work work,Guid trader)=>S3CopyTradeAccess(access);
 public JArray Project(ExpeditionState state,S3EconomyState economy,Guid trader,long now,string gate,HashSet<Guid> locked,S3TradeAccess rights){blocked=gate;reserved=locked;access=rights;sessions.Clear();sessions[0]=new Session{Character=state.CharacterId,State=state};var work=new S3Work{Actor=state.CharacterId,Now=now,Realm=new S3Realm{Economy=economy},Characters=new Dictionary<Guid,ExpeditionState>{{state.CharacterId,state}}};return ProjectS3OwnedSaleItems(work,trader);}
        JArray ProjectS3OwnedSaleItems(S3Work work, Guid trader)
        {
            var rows = new JArray();
            ExpeditionState owner;
            if (work?.Realm == null || !work.Characters.TryGetValue(work.Actor, out owner) ||
                owner == null || owner.CharacterId != work.Actor)
                return rows;

            var state = owner.Copy();
            state.Validate();
            var session = work.Sessions.FirstOrDefault(s => s.Character == work.Actor) ??
                sessions.Values.FirstOrDefault(s => s.Character == work.Actor && s.State != null);
            var reserved = S3ReservedInventoryIds(session, state);
            string blocked = S3InventoryBlockReason(session, state);
            S3TradeAccess access = null;
            if (blocked.Length == 0)
            {
                try
                {
                    // TradeAccess only reads the work snapshot and current physical/service rights.
                    access = TradeAccess(work, trader);
                    if (!access.Allowed)
                        blocked = "Подойдите к доступному торговцу";
                }
                catch (InvalidOperationException error)
                {
                    blocked = S3InventoryReason(error.Message);
                }
                catch (Exception)
                {
                    blocked = "Доступ к торговцу обновляется. Повторите запрос";
                }
            }

            foreach (var item in state.Items.Where(i => i.ParentId == Guid.Empty).Take(S3OwnedInventoryLimit))
            {
                string reason = blocked;
                bool canQuote = false;
                if (reason.Length == 0)
                {
                    var treeIds = new HashSet<Guid>(state.S3ExportTree(item.Id).Items.Select(i => i.Id));
                    var tree = state.Items.Where(i => treeIds.Contains(i.Id)).ToList();
                    if (tree.Any(i => reserved.Contains(i.Id)))
                        reason = "Предмет или его часть закреплены за текущим действием";
                }

                if (reason.Length == 0)
                {
                    try
                    {
                        // A private economy and actor copy per selected root keep this preview isolated.
                        // Maintain is intentionally absent: a calendar pause may still reject a quote.
                        var economy = JsonConvert.DeserializeObject<S3EconomyState>(S3Json(work.Realm.Economy));
                        var characters = new Dictionary<Guid, ExpeditionState>
                        {
                            [work.Actor] = state.Copy()
                        };
                        var quote = S3Economy.QuoteSale(economy, characters, work.Actor, trader,
                            new[] { item.Id }, S3CopyTradeAccess(access), work.Now);
                        canQuote = quote.Lines.Any(line => line.Sold && line.Quantity > 0);
                        var returnedReasons = quote.Lines.Where(line => !line.Sold &&
                                !string.IsNullOrWhiteSpace(line.Reason))
                            .Select(line => line.Reason).Distinct().Take(2).ToArray();
                        if (!canQuote)
                            reason = returnedReasons.Length == 0
                                ? "Нет принимаемых частей для продажи"
                                : string.Join(". ", returnedReasons);
                        else if (returnedReasons.Length > 0)
                            reason = "Часть сборки вернётся: " + string.Join(". ", returnedReasons);
                    }
                    catch (InvalidOperationException error)
                    {
                        reason = S3InventoryReason(error.Message);
                    }
                    catch (Exception)
                    {
                        reason = "Условия продажи обновляются. Повторите запрос";
                    }
                }
                rows.Add(new JObject
                {
                    ["id"] = item.Id.ToString("D"),
                    ["name"] = S3ItemName(item.Template),
                    ["canQuote"] = canQuote,
                    ["reason"] = S3InventoryReason(reason, true)
                });
            }
            return rows;
        }

        static S3TradeAccess S3CopyTradeAccess(S3TradeAccess access)
        {
            return new S3TradeAccess
            {
                Allowed = access.Allowed,
                AccessRevision = access.AccessRevision,
                GroupId = access.GroupId,
                GroupBonusPercent = access.GroupBonusPercent,
                ReputationBonusPercent = access.ReputationBonusPercent,
                SkillBonusPercent = access.SkillBonusPercent,
                TreasuryFundingEnabled = access.TreasuryFundingEnabled,
                TreasuryFundingAllowed = access.TreasuryFundingAllowed,
                TreasuryBalance = access.TreasuryBalance
            };
        }

        static string S3InventoryReason(string message, bool allowEmpty = false)
        {
            if (string.IsNullOrWhiteSpace(message))
                return allowEmpty ? "" : "Действие пока недоступно. Обновите сведения";
            string text = string.Join(" ", message.Split(new[] { '\r', '\n', '\t' },
                StringSplitOptions.RemoveEmptyEntries)).Trim();
            bool technical = text.Contains("S1_") || text.Contains("S2_") ||
                text.Contains("S3_") || text.Contains("Exception");
            if (technical)
            {
                int colon = text.IndexOf(':');
                text = colon >= 0 ? text.Substring(colon + 1).Trim() : "";
            }
            if (!text.Any(c => c >= 'А' && c <= 'я' || c == 'ё' || c == 'Ё'))
                text = "Действие пока недоступно. Обновите сведения";
            return text.Length <= S3ItemReasonLimit ? text : text.Substring(0, S3ItemReasonLimit);
        }
        static string S3ItemName(S1ItemTemplate template)
        {
            switch(template)
            {
                case S1ItemTemplate.M700:case S1ItemTemplate.M700FixedMagazine:case S1ItemTemplate.Ammo308:return S3WeaponCatalog.Name(template);
                case S1ItemTemplate.Rifle:return "Карабин";case S1ItemTemplate.Magazine:return "Магазин";case S1ItemTemplate.Ammo:return "Патроны";
                case S1ItemTemplate.Torso:return "Куртка";case S1ItemTemplate.Pants:return "Брюки";case S1ItemTemplate.Boots:return "Ботинки";case S1ItemTemplate.Backpack:return "Рюкзак";case S1ItemTemplate.Knife:return "Нож";
                case S1ItemTemplate.Food:return "Еда";case S1ItemTemplate.Water:return "Вода";case S1ItemTemplate.Bandage:return "Бинт";case S1ItemTemplate.Medkit:return "Аптечка";
                case S1ItemTemplate.Detector:return "Детектор";case S1ItemTemplate.Battery:return "Батарея";case S1ItemTemplate.ArtifactCase:return "Защитный футляр";case S1ItemTemplate.Artifact:return "Артефакт";
                case S1ItemTemplate.Cloth:return "Ткань";case S1ItemTemplate.RepairKit:return "Ремонтный набор";case S1ItemTemplate.Metal:return "Металл";case S1ItemTemplate.Saline:return "Физраствор";
                case S1ItemTemplate.Sedative:return "Седативное";case S1ItemTemplate.Splint:return "Шина";case S1ItemTemplate.Painkiller:return "Обезболивающее";case S1ItemTemplate.Antiseptic:return "Антисептик";
                case S1ItemTemplate.Enterosorbent:return "Энтеросорбент";case S1ItemTemplate.Antibiotic:return "Антибиотик";case S1ItemTemplate.Radio:return "Рация";case S1ItemTemplate.ArmorVest:return "Бронежилет";case S1ItemTemplate.Helmet:return "Шлем";
                default:return "Предмет";
            }
        }
}
