using System;using System.Collections.Generic;using System.Linq;using Newtonsoft.Json.Linq;using DevGame.S1;
public sealed class NewPreview {const int S3ItemReasonLimit=160;public JArray Project(ExpeditionState state,string blocked){state.Validate();var cache=new Dictionary<S1ItemTemplate,S3InventoryEquipmentPreview>();var result=new JArray();foreach(var item in state.Items)result.Add(new JObject{["id"]=item.Id.ToString("D"),["actions"]=S3ProjectItemActions(state,item,blocked,cache)});return result;}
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

        static bool S3InventorySlotChanged(ExpeditionState before, ExpeditionState after, Guid item)
        {
            var original = before.Items.Single(i => i.Id == item);
            var changed = after.Items.SingleOrDefault(i => i.Id == item);
            return changed != null && (original.Slot != changed.Slot || original.ParentId != changed.ParentId);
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
