using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using U = DevGame.Presentation.DraftUi;

namespace DevGame.Presentation
{
    public sealed class GroupDeskPresentation : MonoBehaviour
    {
        public event Action<GroupIntent> Requested;
        public event Action CloseRequested, RefreshRequested;
        public event Action<bool> ModalChanged;
        public bool IsOpen => frame != null && frame.Root.gameObject.activeSelf;
        public bool IsPending => pendingId != 0;
        enum Section { Members, Treasury, Recruitment, Browse }
        U.Frame frame;
        TMP_FontAsset font;
        GroupDeskSnapshot model = new GroupDeskSnapshot();
        Section section;
        string selected = "", amount = "1", recipient = "";
        GroupIntent? proposal;
        string proposalSummary = "";
        TextMeshProUGUI amountError;
        Button deposit, withdraw, invite;
        TextMeshProUGUI recipientError;
        readonly List<GameObject> proposalWidgets = new List<GameObject>();
        long nextId, pendingId;

        public void Initialize(RectTransform canvas, TMP_FontAsset cyrillicFont)
        {
            if (frame != null) throw new InvalidOperationException("Group desk already initialized.");
            font = cyrillicFont; frame = U.Window(canvas, font, "GroupDesk", "ОБЪЕДИНЕНИЕ  /  СОСТАВ И КАЗНА", () => CloseRequested?.Invoke()); Render();
        }
        public void Show(GroupDeskSnapshot snapshot)
        { Apply(snapshot); frame.Root.gameObject.SetActive(true); ModalChanged?.Invoke(true); PresentationNavigation.SelectFirst(frame.Root); }
        public void Apply(GroupDeskSnapshot snapshot)
        {
            RequireReady(); if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            // Denied не сохраняет прежние состав/казну. Отсутствующая группа — явный отзыв.
            string oldGroup = model.Current?.Id;
            model = snapshot.State == ViewState.Denied ? new GroupDeskSnapshot { State = ViewState.Denied, Message = snapshot.Message, Revision = snapshot.Revision } : snapshot;
            proposal = null; proposalSummary = ""; if (oldGroup != model.Current?.Id) selected = "";
            if (model.Current == null) { section = Section.Browse; recipient = ""; amount = "1"; }
            Render();
        }
        public bool Resolve(long localRequestId, GroupDeskSnapshot snapshot)
        {
            RequireReady(); if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            if (pendingId == 0 || localRequestId != pendingId) return false;
            pendingId = 0; Apply(snapshot); return true;
        }
        public void Close() { RequireReady(); frame.Root.gameObject.SetActive(false); ModalChanged?.Invoke(false); }
        void OnDisable() { if (frame != null) Close(); }
        void Render()
        {
            var saved = PresentationNavigation.Capture(frame.Root);
            proposalWidgets.Clear(); deposit = withdraw = invite = null; amountError = recipientError = null;
            var nav = U.List(frame.Left); var content = U.List(frame.Center); var commands = U.List(frame.Right);
            var group = model.Current;
            U.Row(nav, font, group == null ? "ВНЕ ОБЪЕДИНЕНИЯ" : "[" + group.Tag + "] " + group.Name, 84, 26, true);
            if (group != null)
            {
                U.Row(nav, font, group.Kind, 38, 19);
                Tab(nav, Section.Members, "Состав"); Tab(nav, Section.Treasury, "Казна"); Tab(nav, Section.Recruitment, "Набор и заявки");
            }
            Tab(nav, Section.Browse, "Поиск объединения");
            if (model.HasMore) U.Row(nav, font, "Показана часть доступных сведений.", 74, 19, true);
            if (section == Section.Browse) Browse(content, commands);
            else if (group == null) U.Row(content, font, "Членство завершено. Сведения прежней группы отозваны.", 110, 23);
            else if (section == Section.Members) Members(group, content, commands);
            else if (section == Section.Treasury) Treasury(group, content, commands);
            else Recruitment(group, content, commands);
            if (proposal.HasValue)
            {
                proposalWidgets.Add(U.Row(commands, font, "ПРОВЕРЬТЕ ДЕЙСТВИЕ", 46, 25, true).gameObject);
                proposalWidgets.Add(U.Row(commands, font, proposalSummary, 126, 22).gameObject);
                proposalWidgets.Add(U.Button(commands, font, "confirm", "Подтверждаю действие", Commit, !IsPending && U.Writable(model.State)).gameObject);
                proposalWidgets.Add(U.Button(commands, font, "cancel-proposal", "Отменить выбор", () => { proposal = null; Render(); }).gameObject);
            }
            U.Button(commands, font, "refresh", "Обновить сведения", () => RefreshRequested?.Invoke(), !IsPending);
            frame.Footer.text = U.Status(model.State) + "   " + model.Message + (IsPending ? "   Ожидаем ответ мира…" : "");
            PresentationNavigation.Restore(frame.Root, saved);
        }
        void Tab(Transform parent, Section value, string title)
        { U.Button(parent, font, "section:" + value, (section == value ? "• " : "") + title, () => { section = value; selected = ""; proposal = null; Render(); }); }
        void Browse(Transform content, Transform commands)
        {
            U.Row(content, font, "ОБЪЕДИНЕНИЯ СЕРВЕРА", 52, 25, true);
            PublicGroupSnapshot chosen = null;
            foreach (var group in model.PublicGroups ?? Array.Empty<PublicGroupSnapshot>())
            {
                if (group == null) continue; var captured = group;
                U.Button(content, font, "public-group:" + group.Id, (selected == group.Id ? "• " : "") + "[" + group.Tag + "] " + group.Name + "\n" + group.Kind + " · " + group.Recruitment, () => { selected = captured.Id; proposal = null; Render(); }, true, 84);
                if (selected == group.Id) chosen = group;
            }
            if (chosen == null) { U.Row(commands, font, "Выберите объединение. Вступление происходит только с вашим согласием.", 105); return; }
            U.Row(commands, font, chosen.Name, 66, 26, true); U.Row(commands, font, chosen.Message, 76, 20);
            var selectedGroup = chosen;
            ActionButton(commands, "join", "Вступить при открытом наборе", chosen.Join, () => Stage(GroupIntentKind.JoinOpen, selectedGroup.Id, "Вступить в «" + selectedGroup.Name + "»?"));
            ActionButton(commands, "apply", "Подать заявку", chosen.Apply, () => Stage(GroupIntentKind.ApplyToJoin, selectedGroup.Id, "Подать заявку в «" + selectedGroup.Name + "»?"));
            ActionButton(commands, "accept-invitation", "Принять приглашение", chosen.AcceptInvitation, () => Stage(GroupIntentKind.AcceptInvitation, selectedGroup.Id, "Принять приглашение в «" + selectedGroup.Name + "»?"));
        }
        void Members(CurrentGroupSnapshot group, Transform content, Transform commands)
        {
            U.Row(content, font, "СОСТАВ", 48, 25, true);
            GroupMemberSnapshot chosen = null;
            foreach (var member in group.Members ?? Array.Empty<GroupMemberSnapshot>())
            {
                if (member == null) continue; var captured = member;
                U.Button(content, font, "member:" + member.PublicId, (selected == member.PublicId ? "• " : "") + member.Callsign + "\n" + member.Rank + " · ID " + member.PublicId, () => { selected = captured.PublicId; proposal = null; Render(); }, true, 84);
                if (member.PublicId == selected) chosen = member;
            }
            if (chosen != null)
            {
                var target = chosen;
                U.Row(commands, font, target.Callsign + "\nID " + target.PublicId, 84, 24, true);
                ActionButton(commands, "kick", "Исключить из объединения", target.Kick, () => Stage(GroupIntentKind.Kick, group.Id, "Исключить «" + target.Callsign + "» (ID " + target.PublicId + ")? Доступ к общим ресурсам будет отозван.", target.PublicId));
                ActionButton(commands, "leadership", "Передать лидерство", target.TransferLeadership, () => Stage(GroupIntentKind.TransferLeadership, group.Id, "Передать лидерство «" + target.Callsign + "» (ID " + target.PublicId + ") немедленно? Подтверждение преемника не требуется.", target.PublicId));
            }
            else U.Row(commands, font, "Выберите участника для доступных действий.", 94);
            ActionButton(commands, "leave", "Выйти из объединения", group.Leave, () => Stage(GroupIntentKind.Leave, group.Id, "Выйти из «" + group.Name + "»? Доступ к группе и её содержимому будет отозван. Лидеру с другими участниками сначала нужен преемник."));
            ActionButton(commands, "dissolve", "Распустить объединение", group.Dissolve, () => Stage(GroupIntentKind.Dissolve, group.Id, "Распустить «" + group.Name + "»? Баланс казны и ожидающие возвраты аннулируются. Сервер проверит пустоту физических складов и отсутствие обязательств."));
        }
        void Treasury(CurrentGroupSnapshot group, Transform content, Transform commands)
        {
            U.Row(content, font, "КАЗНА", 48, 25, true); U.Row(content, font, U.Money(group.Treasury), 78, 36, true);
            if (!string.IsNullOrEmpty(group.TreasuryLimit)) U.Row(content, font, "Вместимость: " + group.TreasuryLimit, 58);
            if (!string.IsNullOrEmpty(group.PendingRefunds)) U.Row(content, font, "Ожидающие возвраты: " + group.PendingRefunds, 76);
            U.Row(content, font, "Оплата торговли из казны: " + (group.TradeFunding ? "разрешена" : "выключена"), 82, 24);
            U.Row(content, font, "Если личных денег достаточно, покупка оплачивается персонажем. Иначе при разрешении казна оплачивает всю покупку. Доплаты разницы нет. Ручное снятие — отдельное право.", 165);
            ActionButton(content, "funding", group.TradeFunding ? "Выключить оплату торговли" : "Разрешить оплату торговли", group.SetTradeFunding, () => Stage(GroupIntentKind.SetTradeFunding, group.Id, (group.TradeFunding ? "Запретить" : "Разрешить") + " оплату всей покупки из казны при нехватке личных денег?", enabled: !group.TradeFunding));
            U.Row(commands, font, "ДВИЖЕНИЕ СРЕДСТВ", 46, 25, true);
            U.Row(commands, font, "Сумма, ₽", 34, 19);
            // При вводе proposal скрывается немедленно, а не остаётся с прежней суммой.
            U.Input(commands, font, "treasury-amount", amount, value => { amount = value; InvalidateProposal(); UpdateAmount(); }, allowed: !IsPending);
            amountError = U.Row(commands, font, "", 74, 20);
            deposit = U.Button(commands, font, "deposit", "Внести с личного счёта", () =>
            { if (U.Positive(amount, out int count) && Allowed(group.Deposit)) Stage(GroupIntentKind.Deposit, group.Id, "Личный счёт «" + model.OwnCallsign + "» → казна «" + group.Name + "»\nСумма: " + U.Money(count), amount: count); });
            withdraw = U.Button(commands, font, "withdraw", "Снять на личный счёт", () =>
            { if (U.Positive(amount, out int count) && Allowed(group.Withdraw)) Stage(GroupIntentKind.Withdraw, group.Id, "Казна «" + group.Name + "» → личный счёт «" + model.OwnCallsign + "»\nСумма: " + U.Money(count), amount: count); });
            Permission(commands, group.Deposit); Permission(commands, group.Withdraw); UpdateAmount();
        }
        void Recruitment(CurrentGroupSnapshot group, Transform content, Transform commands)
        {
            U.Row(content, font, "ЗАЯВКИ", 48, 25, true);
            bool any = false;
            foreach (var application in group.Applications ?? Array.Empty<GroupApplicationSnapshot>())
            {
                if (application == null) continue; any = true; var target = application;
                U.Row(content, font, target.Callsign + "\nID " + target.PublicId, 72, 23);
                ActionButton(content, "approve:" + target.PublicId, "Принять заявку", target.Approve, () => Stage(GroupIntentKind.ApproveApplication, group.Id, "Принять «" + target.Callsign + "» (ID " + target.PublicId + ") в «" + group.Name + "»?", target.PublicId));
                ActionButton(content, "reject:" + target.PublicId, "Отклонить заявку", target.Reject, () => Stage(GroupIntentKind.RejectApplication, group.Id, "Отклонить заявку «" + target.Callsign + "» (ID " + target.PublicId + ")?", target.PublicId));
            }
            if (!any) U.Row(content, font, "Доступных заявок нет.", 78);
            U.Row(commands, font, "ПРИГЛАШЕНИЕ", 46, 25, true);
            U.Row(commands, font, "Публичный ID персонажа", 38, 19);
            U.Input(commands, font, "invite-recipient", recipient, value => { recipient = value; InvalidateProposal(); UpdateRecipient(); }, integer: false, allowed: !IsPending, maximumLength: 96);
            invite = U.Button(commands, font, "invite", "Отправить приглашение", () =>
            {
                var id = recipient.Trim(); if (id.Length == 0 || !Allowed(group.Invite)) return;
                Stage(GroupIntentKind.Invite, group.Id, "Пригласить персонажа ID " + id + " в «" + group.Name + "»? Вступление потребует его согласия.", id);
            });
            recipientError = U.Row(commands, font, "", 66, 19); UpdateRecipient(); Permission(commands, group.Invite);
            U.Row(commands, font, "Приглашение не делает адресата участником автоматически.", 84, 20);
        }
        // Proposal-контролы находятся в отдельных объектах, их можно немедленно скрыть при вводе.
        void InvalidateProposal()
        {
            proposal = null;
            foreach (var widget in proposalWidgets) if (widget != null) widget.SetActive(false);
            proposalWidgets.Clear();
        }
        void Stage(GroupIntentKind kind, string groupId, string summary, string target = "", int amount = 0, bool enabled = false)
        {
            if (IsPending || !U.Writable(model.State)) return;
            proposal = new GroupIntent(0, kind, model.Revision, groupId, target, amount, enabled); proposalSummary = summary; Render();
        }
        void Commit()
        {
            if (!proposal.HasValue || IsPending || !U.Writable(model.State)) return;
            var p = proposal.Value;
            pendingId = checked(++nextId);
            var intent = new GroupIntent(pendingId, p.Kind, p.Revision, p.GroupId, p.RecipientPublicId, p.Amount, p.Enabled);
            proposal = null; proposalSummary = ""; Render(); Requested?.Invoke(intent);
        }
        void UpdateRecipient()
        {
            bool valid = !string.IsNullOrWhiteSpace(recipient);
            if (invite != null) invite.interactable = valid && model.Current != null && Allowed(model.Current.Invite);
            if (recipientError != null) recipientError.text = valid ? "Публичный ID проверит сервер." : "Введите публичный ID адресата.";
        }
        void UpdateAmount()
        {
            bool valid = U.Positive(amount, out _); var group = model.Current;
            if (deposit != null) deposit.interactable = valid && group != null && Allowed(group.Deposit);
            if (withdraw != null) withdraw.interactable = valid && group != null && Allowed(group.Withdraw);
            if (amountError != null) amountError.text = valid ? "Баланс и лимит повторно проверит сервер." : "Укажите целую сумму от 1 до 2 147 483 647 ₽.";
        }
        void ActionButton(Transform parent, string key, string title, UiPermissionSnapshot permission, Action clicked)
        { U.Button(parent, font, key, title, () => { if (Allowed(permission)) clicked(); }, Allowed(permission)); Permission(parent, permission); }
        void Permission(Transform parent, UiPermissionSnapshot permission)
        { if (!Allowed(permission)) U.Row(parent, font, IsPending ? "Дождитесь ответа мира." : !U.Writable(model.State) ? U.Status(model.State) : string.IsNullOrEmpty(permission?.Reason) ? "Недоступно по текущим правам или состоянию." : permission.Reason, 70, 19); }
        bool Allowed(UiPermissionSnapshot permission) => !IsPending && U.Writable(model.State) && permission != null && permission.Allowed;
        void RequireReady() { if (frame == null) throw new InvalidOperationException("Call GroupDeskPresentation.Initialize first."); }
    }
}
