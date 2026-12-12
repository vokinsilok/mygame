using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using DevGame.S1;
public sealed class OldPreview {
 const int S3ItemReasonLimit=160;
public JArray Project(ExpeditionState state,string blocked) {state.Validate();var result=new JArray();foreach(var item in state.Items)result.Add(new JObject{["id"]=item.Id.ToString("D"),["actions"]=S3ProjectItemActions(state,item,blocked)});return result;}
        JArray S3ProjectItemActions(ExpeditionState state, S1InventoryItem item, string blocked)
        {
            var actions = new JArray();
            actions.Add(S3ProbeInventoryAction("TakeInHands", blocked, () =>
            {
                if (state.HandsId == item.Id)
                    throw new InvalidOperationException("Предмет уже в руках");
                var next = S2Rules.ProposeHands(state.Copy(), item.Id);
                if (next.HandsId != item.Id || !S3InventorySlotChanged(state, next, item.Id))
                    throw new InvalidOperationException("Это действие не меняет положение предмета");
            }));
            actions.Add(S3ProbeInventoryAction("StowHands", blocked, () =>
            {
                if (state.HandsId != item.Id)
                    throw new InvalidOperationException("Этот предмет сейчас не в руках");
                var next = S2Rules.ProposeHands(state.Copy(), Guid.Empty);
                if (!S3InventorySlotChanged(state, next, item.Id))
                    throw new InvalidOperationException("Предмет уже убран из рук");
            }));
            actions.Add(S3ProbeInventoryAction("Equip", blocked, () =>
            {
                var next = S2Rules.ProposeEquip(state.Copy(), item.Id, true);
                if (!S3InventorySlotChanged(state, next, item.Id))
                    throw new InvalidOperationException("Предмет уже экипирован");
            }));
            actions.Add(S3ProbeInventoryAction("Unequip", blocked, () =>
            {
                var next = S2Rules.ProposeEquip(state.Copy(), item.Id, false);
                if (!S3InventorySlotChanged(state, next, item.Id))
                    throw new InvalidOperationException("Предмет уже снят");
            }));
            var use = S3ProbeInventoryAction("Use", blocked, () =>
            {
                string ignored;
                S2Rules.ProposeUse(state.Copy(), item.Id, S2BodyPart.Chest, out ignored);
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
