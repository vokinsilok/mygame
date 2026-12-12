using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        const int S3OwnedInventoryLimit = 64;
        const int S3ItemReasonLimit = 160;

        JObject ProjectS3Inventory(Session actor)
        {
            var result = new JObject
            {
                ["version"] = actor?.Version ?? 0,
                ["items"] = new JArray()
            };
            if (actor?.State == null || actor.Character != actor.State.CharacterId)
                return result;

            var state = actor.State.Copy();
            state.Validate();
            var reserved = S3ReservedInventoryIds(actor, state);
            string blocked = S3InventoryBlockReason(actor, state);
            var rows = (JArray)result["items"];
            var equipmentCache=new Dictionary<S1ItemTemplate,S3InventoryEquipmentPreview>();

            foreach (var item in state.Items.Take(S3OwnedInventoryLimit))
            {
                var treeIds = new HashSet<Guid>{item.Id};bool expanded;
                do{expanded=false;foreach(var child in state.Items)if(treeIds.Contains(child.ParentId)&&treeIds.Add(child.Id))expanded=true;}while(expanded);
                var tree = state.Items.Where(i => treeIds.Contains(i.Id)).ToList();
                bool isReserved = tree.Any(i => reserved.Contains(i.Id));
                string reason = blocked;
                if(reason.Length==0&&item.ParentId!=Guid.Empty)reason="Сначала снимите часть из сборки через доступное действие с предметом";
                if (reason.Length == 0 && isReserved)
                    reason = "Предмет или его часть закреплены за текущим действием";

                rows.Add(new JObject
                {
                    ["id"] = item.Id.ToString("D"),
                    ["parent"] = item.ParentId.ToString("D"),
                    ["template"] = (int)item.Template,
                    ["slot"] = (int)item.Slot,
                    ["quantity"] = item.Quantity,
                    ["condition"] = item.H,
                    ["maximum"] = item.M,
                    ["charge"] = item.Template == S1ItemTemplate.Water ? item.WaterMl : item.ChargeSeconds,
                    ["weightGrams"] = S3InventoryTreeWeight(tree),
                    ["waterMl"] = item.WaterMl,
                    ["contaminated"] = item.Contaminated,
                    ["boltState"]=(int)item.BoltState,["chamberState"]=(int)item.ChamberState,
                    ["weapon"] = S3ProjectWeapon(state,item,reason),
                    ["reserved"] = isReserved,
                    ["actions"] = S3ProjectItemActions(state, item, reason,equipmentCache)
                });
            }
            return result;
        }

        JObject S3ProjectWeapon(ExpeditionState state,S1InventoryItem item,string blocked)
        {
            if(!S3WeaponCatalog.IsFirearm(item.Template))return null;
            var profile=S3WeaponCatalog.Profile(item.Template);var actions=new JArray();
            if(S3WeaponCatalog.IsFirearm(item.Template))foreach(var action in (item.Template==S1ItemTemplate.M700?new[]{ExpeditionAction.OpenBolt,ExpeditionAction.CloseBolt,ExpeditionAction.LoadFixedRound,ExpeditionAction.ClearWeaponMalfunction,ExpeditionAction.Fire}:new[]{ExpeditionAction.OpenBolt,ExpeditionAction.CloseBolt,ExpeditionAction.ClearWeaponMalfunction,ExpeditionAction.Fire}))
                actions.Add(S3ProbeInventoryAction(action.ToString(),blocked,()=>{if(state.HandsId!=item.Id)throw new InvalidOperationException("Возьмите оружие в руки");S3WeaponRules.Propose(state,action,Guid.NewGuid());}));
            return new JObject{["capacity"]=profile.Capacity,["ammoTemplate"]=(int)profile.Ammunition,["boltState"]=(int)item.BoltState,["chamberState"]=(int)item.ChamberState,["actions"]=actions};
        }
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

        struct S3InventoryEquipmentPreview
        {
            public bool Supported;public S1ItemSlot Slot;public string Reason;
        }
        static S3InventoryEquipmentPreview S3InventoryEquipmentFor(S1ItemTemplate template,Dictionary<S1ItemTemplate,S3InventoryEquipmentPreview> cache)
        {
            if(cache.TryGetValue(template,out var preview))return preview;
            try{preview=new S3InventoryEquipmentPreview{Supported=true,Slot=S2CombatCatalog.EquipmentSlot(template),Reason=""};}
            catch(InvalidOperationException error){preview=new S3InventoryEquipmentPreview{Reason=S3InventoryReason(error.Message)};}
            cache.Add(template,preview);return preview;
        }

        JArray S3ProjectItemActions(ExpeditionState state, S1InventoryItem item, string blocked,Dictionary<S1ItemTemplate,S3InventoryEquipmentPreview> equipmentCache)
        {
            var actions = new JArray();
            string takeBlocked=blocked,stowBlocked=blocked,equipBlocked=blocked,unequipBlocked=blocked,useBlocked=blocked;
            // ProjectS3Inventory уже Validate проверил собственный неизменяемый snapshot.
            // При Craft==null смена корневых Storage/Weapon/Hands сохраняет slot/tree/weight invariants.
            // Быстрый preview не выполняет действие: authority всё равно вызывает полный S2 proposal.
            bool validatedHandsPreview=blocked.Length==0&&state.Vitals.Life==S2LifeState.Conscious&&!state.Vitals.Sleeping&&state.Craft==null;
            if(validatedHandsPreview)
            {
                if(state.HandsId==item.Id)takeBlocked="Предмет уже в руках";
                else if(item.ParentId!=Guid.Empty||item.Slot!=S1ItemSlot.Storage&&item.Slot!=S1ItemSlot.Weapon)takeBlocked="Сначала снимите предмет с крепления";
                if(state.HandsId!=item.Id){stowBlocked="Этот предмет сейчас не в руках";useBlocked="Вещь нужно взять в руки";}
                var equipment=S3InventoryEquipmentFor(item.Template,equipmentCache);
                if(item.ParentId!=Guid.Empty){equipBlocked=unequipBlocked="Нельзя экипировать вложенную вещь";}
                else if(!equipment.Supported){equipBlocked=unequipBlocked=equipment.Reason;}
                else
                {
                    if(item.Slot==equipment.Slot)equipBlocked="Вещь уже экипирована";
                    else if(item.H<=0)equipBlocked="Разрушенное снаряжение недоступно";
                    else if(state.Items.Any(i=>i.Id!=item.Id&&i.Slot==equipment.Slot))equipBlocked="Слот занят; сначала снимите прежнюю вещь";
                    if(item.Slot!=equipment.Slot&&item.Slot!=S1ItemSlot.Hands)unequipBlocked="Вещь не экипирована";
                }
            }
            actions.Add(S3ProbeInventoryAction("TakeInHands", takeBlocked, () =>
            {
                if (state.HandsId == item.Id)
                    throw new InvalidOperationException("Предмет уже в руках");
                if(validatedHandsPreview)return;
                var next = S2Rules.ProposeHands(state, item.Id);
                if (next.HandsId != item.Id || !S3InventorySlotChanged(state, next, item.Id))
                    throw new InvalidOperationException("Это действие не меняет положение предмета");
            }));
            actions.Add(S3ProbeInventoryAction("StowHands", stowBlocked, () =>
            {
                if (state.HandsId != item.Id)
                    throw new InvalidOperationException("Этот предмет сейчас не в руках");
                if(validatedHandsPreview)return;
                var next = S2Rules.ProposeHands(state, Guid.Empty);
                if (!S3InventorySlotChanged(state, next, item.Id))
                    throw new InvalidOperationException("Предмет уже убран из рук");
            }));
            actions.Add(S3ProbeInventoryAction("Equip", equipBlocked, () =>
            {
                var next = S2Rules.ProposeEquip(state, item.Id, true);
                if (!S3InventorySlotChanged(state, next, item.Id))
                    throw new InvalidOperationException("Предмет уже экипирован");
            }));
            actions.Add(S3ProbeInventoryAction("Unequip", unequipBlocked, () =>
            {
                var next = S2Rules.ProposeEquip(state, item.Id, false);
                if (!S3InventorySlotChanged(state, next, item.Id))
                    throw new InvalidOperationException("Предмет уже снят");
            }));
            var use = S3ProbeInventoryAction("Use", useBlocked, () =>
            {
                string ignored;
                S2Rules.ProposeUse(state, item.Id, S2BodyPart.Chest, out ignored);
            });
            if (S3InventoryMedicalItem(item.Template))
            {
                string actual = (string)use["reason"] ?? "";
                use["reason"] = S3InventoryReason("Для груди; другое лечение — F8. " + actual, true);
            }
            actions.Add(use);
            return actions;
        }

        static JObject S3ProbeInventoryAction(string kind, string blocked, Action propose)
        {
            bool allowed = false;
            string reason = blocked;
            if (reason.Length == 0)
            {
                try
                {
                    propose();
                    allowed = true;
                }
                catch (InvalidOperationException error)
                {
                    reason = S3InventoryReason(error.Message);
                }
                catch (Exception)
                {
                    reason = "Состояние предмета обновляется. Повторите действие";
                }
            }
            return new JObject
            {
                ["kind"] = kind,
                ["can"] = allowed,
                ["reason"] = S3InventoryReason(reason, true)
            };
        }

        string S3InventoryBlockReason(Session actor, ExpeditionState state)
        {
            if (actor == null || actor.Player == null || actor.Closing || actor.Detached || actor.Freezing ||
                actor.Character != state.CharacterId || actor.Authority == null ||
                !actor.Authority.IsActive(Time.realtimeSinceStartupAsDouble))
                return "Дождитесь восстановления игровой сессии";
            if (state.Vitals.Life == S2LifeState.Dead)
                return "После смерти действия с вещами недоступны";
            if (state.Vitals.Life != S2LifeState.Conscious)
                return "Действие требует сознания";
            if (state.Vitals.Sleeping)
                return "Сначала проснитесь";
            if (actor.Player.ArrivalSelectionAllowed.Value)
                return "Сначала выберите место входа";
            if (actor.Player.S3ControlBlocked.Value || s3Realm != null &&
                S3Auction.RequiresStorageWarningBeforeControl(s3Realm.Auction, actor.Character,
                    DateTimeOffset.UtcNow.ToUnixTimeSeconds()))
                return "Сначала дождитесь доставки обязательного предупреждения";
            if (state.Craft != null)
                return "Завершите или отмените текущее изготовление";
            if (actor.SurvivalJob != null)
                return "Завершите или прервите начатое действие";
            if (actor.Pending != null)
                return "Дождитесь завершения подготовленного действия";
            // Busy is the transient commit lock. It is checked again by the next authoritative intent.
            return "";
        }

        static HashSet<Guid> S3ReservedInventoryIds(Session actor, ExpeditionState state)
        {
            var result = new HashSet<Guid>();
            if (state.Craft != null)
                result.Add(state.Craft.IngredientId);
            var job = actor?.SurvivalJob;
            if (job != null)
            {
                result.Add(job.Item);
                result.Add(job.FieldMetal);
                result.Add(job.FieldRifle);
                var repair = job.RepairPlan;
                if (repair != null && repair.CharacterId == state.CharacterId && repair.BodyId == state.BodyId)
                {
                    result.Add(repair.TargetUid);
                    result.Add(repair.ToolUid);
                    result.Add(repair.ClothUid);
                    result.Add(repair.MetalUid);
                }
                var recipe = job.RecipePlan;
                if (recipe != null && recipe.CharacterId == state.CharacterId && recipe.BodyId == state.BodyId)
                {
                    result.Add(recipe.ClothUid);
                    result.Add(recipe.MetalUid);
                }
            }
            result.Remove(Guid.Empty);
            return result;
        }

        static int S3InventoryTreeWeight(IEnumerable<S1InventoryItem> items)
        {
            return items.Sum(item => checked(item.Template == S1ItemTemplate.Water
                ? 100 * item.Quantity + item.WaterMl
                : S1InventoryCatalog.UnitGrams(item.Template) * item.Quantity));
        }

        static bool S3InventorySlotChanged(ExpeditionState before, ExpeditionState after, Guid item)
        {
            var original = before.Items.Single(i => i.Id == item);
            var changed = after.Items.SingleOrDefault(i => i.Id == item);
            return changed != null && (original.Slot != changed.Slot || original.ParentId != changed.ParentId);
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

        static bool S3InventoryMedicalItem(S1ItemTemplate template)
        {
            switch (template)
            {
                case S1ItemTemplate.Bandage:
                case S1ItemTemplate.Medkit:
                case S1ItemTemplate.Saline:
                case S1ItemTemplate.Sedative:
                case S1ItemTemplate.Splint:
                case S1ItemTemplate.Painkiller:
                case S1ItemTemplate.Antiseptic:
                case S1ItemTemplate.Enterosorbent:
                case S1ItemTemplate.Antibiotic:
                    return true;
                default:
                    return false;
            }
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
    }
}
