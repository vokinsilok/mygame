using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using U = DevGame.Presentation.DraftUi;

namespace DevGame.Presentation
{
    public sealed class GroupManagementPresentation : MonoBehaviour
    {
        public event Action<GroupManagementIntent> Requested;
        public event Action<GroupCreationDraft> CreateOfferRequested; // Переход к подтверждённому service offer; не бесплатная команда Create.
        public event Action CloseRequested, RefreshRequested;
        public event Action<bool> ModalChanged;
        public bool IsOpen => frame != null && frame.Root.gameObject.activeSelf;
        public bool IsPending => pendingId != 0;
        U.Frame frame; TMP_FontAsset font; GroupManagementSnapshot model = new GroupManagementSnapshot();
        string name = "", tag = "", rankId = "", rankName = "", memberId = "";
        int rankRights; bool newRank, ranks, identityDirty, rankDirty, modeDirty; UiGroupKind creationKind; UiGroupRecruitment mode;
        long nextId, pendingId;
        GroupManagementIntent? proposal; string summary = "";
        readonly List<GameObject> confirmControls = new List<GameObject>();
        readonly List<Button> liveButtons = new List<Button>();
        public void Initialize(RectTransform canvas, TMP_FontAsset cyrillicFont)
        { if (frame != null) throw new InvalidOperationException("Group management already initialized."); font = cyrillicFont; frame = U.Window(canvas, font, "GroupManagement", "ОБЪЕДИНЕНИЕ  /  НАСТРОЙКИ И РАНГИ", () => CloseRequested?.Invoke()); Render(); }
        public void Show(GroupManagementSnapshot snapshot)
        { Apply(snapshot); frame.Root.gameObject.SetActive(true); ModalChanged?.Invoke(true); PresentationNavigation.SelectFirst(frame.Root); }
        public void Apply(GroupManagementSnapshot snapshot)
        {
            RequireReady(); if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            string previous = model.GroupId;
            model = snapshot.State == ViewState.Denied ? new GroupManagementSnapshot { State = ViewState.Denied, Revision = snapshot.Revision, Message = snapshot.Message } : snapshot;
            Invalidate();
            if (model.GroupId != previous)
            {
                rankId = memberId = rankName = ""; rankRights = 0; newRank = false;
                identityDirty = rankDirty = modeDirty = false;
            }
            if (!identityDirty) { name = model.Name; tag = model.Tag; }
            if (!modeDirty) mode = model.Recruitment;
            if (!newRank && Rank() == null) { rankId = rankName = ""; rankRights = 0; rankDirty = false; }
            else if (!newRank && !rankDirty) { rankName = Rank().Name; rankRights = Rank().Permissions; }
            Render();
        }
        public bool Resolve(long id, GroupManagementSnapshot snapshot)
        { RequireReady(); if (snapshot == null) throw new ArgumentNullException(nameof(snapshot)); if (pendingId == 0 || pendingId != id) return false; pendingId = 0; Apply(snapshot); return true; }
        public void Close() { RequireReady(); frame.Root.gameObject.SetActive(false); ModalChanged?.Invoke(false); }
        void OnDisable() { if (frame != null) Close(); }
        void Render()
        {
            var saved = PresentationNavigation.Capture(frame.Root); confirmControls.Clear(); liveButtons.Clear();
            var nav = U.List(frame.Left); var content = U.List(frame.Center); var actions = U.List(frame.Right);
            bool member = !string.IsNullOrEmpty(model.GroupId);
            U.Row(nav, font, member ? "[" + model.Tag + "] " + model.Name : "СОЗДАНИЕ ОБЪЕДИНЕНИЯ", 84, 25, true);
            if (member)
            {
                U.Button(nav, font, "identity", ranks ? "Название и набор" : "• Название и набор", () => { ranks = false; Invalidate(); Render(); });
                U.Button(nav, font, "ranks", ranks ? "• Ранги и назначения" : "Ранги и назначения", () => { ranks = true; Invalidate(); Render(); });
                if (ranks) Ranks(content, actions); else Identity(content, actions);
            }
            else Creation(content, actions);
            if (model.HasMore) U.Row(nav, font, "Показана часть доступных рангов или состава.", 82, 19, true);
            if (proposal.HasValue)
            {
                confirmControls.Add(U.Row(actions, font, "ПРОВЕРЬТЕ ИЗМЕНЕНИЕ", 46, 25, true).gameObject);
                confirmControls.Add(U.Row(actions, font, summary, 140, 22).gameObject);
                confirmControls.Add(U.Button(actions, font, "group-management-confirm", "Подтверждаю изменение", Commit, !IsPending && U.Writable(model.State)).gameObject);
            }
            U.Button(nav, font, "refresh", "Обновить сведения", () => RefreshRequested?.Invoke(), !IsPending);
            frame.Footer.text = U.Status(model.State) + "   " + model.Message + (IsPending ? "   Ожидаем ответ мира…" : "");
            PresentationNavigation.Restore(frame.Root, saved);
        }
        void Identity(Transform content, Transform actions)
        {
            U.Row(content, font, "НАЗВАНИЕ И ТЕГ", 46, 25, true);
            U.Input(content, font, "group-name", name, text => { name = text; identityDirty = true; Invalidate(); ValidateFields(); }, integer: false, allowed: !IsPending, maximumLength: 64);
            U.Input(content, font, "group-tag", tag, text => { tag = text; identityDirty = true; Invalidate(); ValidateFields(); }, integer: false, allowed: !IsPending, maximumLength: 12);
            var rename = U.Button(content, font, "rename", "Проверить новое имя", () =>
            {
                if (!Named() || !Allowed(model.Rename)) return;
                Stage(new GroupManagementIntent(0, GroupManagementIntentKind.Rename, model.Revision, model.GroupId, name.Trim(), tag.Trim()), "Было: [" + model.Tag + "] " + model.Name + "\nСтало: [" + tag.Trim() + "] " + name.Trim() + "\nУникальность проверит сервер.");
            }); rename.interactable = Named() && Allowed(model.Rename); liveButtons.Add(rename); Policy(content, model.Rename);
            U.Row(actions, font, "СПОСОБ ВСТУПЛЕНИЯ", 46, 25, true);
            foreach (UiGroupRecruitment value in Enum.GetValues(typeof(UiGroupRecruitment))) { var captured = value; U.Button(actions, font, "recruitment:" + value, (mode == value ? "• " : "") + Recruitment(value), () => { mode = captured; modeDirty = true; Invalidate(); Render(); }, !IsPending); }
            U.Button(actions, font, "recruitment-preview", "Проверить новый набор", () =>
            { if (!Allowed(model.ChangeRecruitment) || mode == model.Recruitment) return; Stage(new GroupManagementIntent(0, GroupManagementIntentKind.Recruitment, model.Revision, model.GroupId, recruitment: mode), "Было: " + Recruitment(model.Recruitment) + "\nСтало: " + Recruitment(mode) + "\nСогласие вступающего остаётся обязательным."); }, Allowed(model.ChangeRecruitment) && mode != model.Recruitment); Policy(actions, model.ChangeRecruitment);
        }
        void Creation(Transform content, Transform actions)
        {
            U.Row(content, font, "ДОКУМЕНТЫ РЕГИСТРАТОРУ", 46, 25, true);
            U.Row(content, font, model.CreationRequirements, 120, 21);
            U.Button(content, font, "creation-kind", creationKind == UiGroupKind.Faction ? "Тип: группировка" : "Тип: отряд", () => { creationKind = creationKind == UiGroupKind.Faction ? UiGroupKind.Squad : UiGroupKind.Faction; Render(); }, !IsPending);
            U.Input(content, font, "creation-name", name, text => { name = text; identityDirty = true; ValidateFields(); }, integer: false, allowed: !IsPending, maximumLength: 64);
            U.Input(content, font, "creation-tag", tag, text => { tag = text; identityDirty = true; ValidateFields(); }, integer: false, allowed: !IsPending, maximumLength: 12);
            U.Row(actions, font, "Плата и условия создания будут показаны отдельно до подтверждения. Минимальный личный баланс и сама плата не складываются неявно.", 145, 22);
            var button = U.Button(actions, font, "creation-offer", "Получить предложение регистратора", () => { if (Named() && Allowed(model.CreateGroup) && CreateOfferRequested != null) CreateOfferRequested(new GroupCreationDraft(model.Revision, name.Trim(), tag.Trim(), creationKind)); });
            button.interactable = Named() && Allowed(model.CreateGroup) && CreateOfferRequested != null; liveButtons.Add(button); Policy(actions, model.CreateGroup);
        }
        void Ranks(Transform content, Transform actions)
        {
            U.Row(content, font, "РАНГИ", 46, 25, true);
            foreach (var rank in model.Ranks ?? Array.Empty<GroupRankSnapshot>())
            {
                if (rank == null) continue; var captured = rank;
                U.Button(content, font, "rank:" + rank.Id, (!newRank && rankId == rank.Id ? "• " : "") + rank.Name + "\n" + Rights(rank.Permissions), () => { rankId = captured.Id; rankName = captured.Name; rankRights = captured.Permissions; newRank = false; rankDirty = false; Invalidate(); Render(); }, !IsPending, 86);
            }
            U.Button(content, font, "new-rank", "Новый ранг без прав", () => { newRank = true; rankId = ""; rankName = ""; rankRights = 0; rankDirty = false; Invalidate(); Render(); }, Allowed(model.CreateRank));
            var chosen = Rank(); bool editable = newRank ? Allowed(model.CreateRank) : chosen != null && Allowed(chosen.Edit);
            U.Row(actions, font, newRank ? "НОВЫЙ РАНГ" : chosen?.Name ?? "Выберите ранг", 62, 25, true);
            U.Input(actions, font, "rank-name", rankName, text => { rankName = text; rankDirty = true; Invalidate(); ValidateFields(); }, integer: false, allowed: editable, maximumLength: 40);
            foreach (var option in model.Rights ?? Array.Empty<GroupRightOptionSnapshot>())
            {
                if (option == null || option.Bit <= 0 || (option.Bit & (option.Bit - 1)) != 0) continue; var captured = option;
                U.Button(actions, font, "group-right:" + option.Bit, ((rankRights & option.Bit) != 0 ? "• " : "") + option.Name, () => { if (!editable || !Allowed(captured.Change)) return; rankRights ^= captured.Bit; rankDirty = true; Invalidate(); Render(); }, editable && Allowed(option.Change));
            }
            var save = U.Button(actions, font, "rank-preview", "Проверить ранг и права", () =>
            {
                if (!editable || !CanSetRights() || string.IsNullOrWhiteSpace(rankName)) return;
                Stage(new GroupManagementIntent(0, GroupManagementIntentKind.DefineRank, model.Revision, model.GroupId, name: rankName.Trim(), rank: newRank ? "" : rankId, permissions: rankRights), (newRank ? "Создать новый ранг" : "Изменить ранг «" + chosen.Name + "»") + "\nИмя: " + rankName.Trim() + "\nБыло: " + (newRank ? "Нет прав" : Rights(chosen.Permissions)) + "\nСтало: " + Rights(rankRights) + "\nСервер проверит полномочия выдающего.");
            }, editable && CanSetRights() && !string.IsNullOrWhiteSpace(rankName)); liveButtons.Add(save);
            if (!CanSetRights()) U.Row(actions, font, "Нет разрешения на часть выбранных изменений прав. Обновите права и выбор.", 90, 19);
            U.Row(content, font, "НАЗНАЧЕНИЕ УЧАСТНИКУ", 46, 25, true);
            foreach (var member in model.Members ?? Array.Empty<GroupRankMemberSnapshot>())
            {
                if (member == null) continue; var captured = member;
                U.Button(content, font, "rank-member:" + member.PublicId, (memberId == member.PublicId ? "• " : "") + member.Callsign + "\nID " + member.PublicId, () => { memberId = captured.PublicId; Invalidate(); Render(); }, !IsPending, 80);
            }
            var target = Member();
            bool assign = !newRank && chosen != null && target != null && target.RankKnown && !string.IsNullOrEmpty(target.CurrentRankId) && !string.IsNullOrEmpty(target.CurrentRankName) && Allowed(chosen.Assign) && Allowed(target.Assign);
            U.Button(content, font, "assign-rank", "Проверить назначение ранга", () =>
            { if (!assign) return; Stage(new GroupManagementIntent(0, GroupManagementIntentKind.AssignRank, model.Revision, model.GroupId, rank: chosen.Id, recipient: target.PublicId), target.Callsign + " · ID " + target.PublicId + "\nБыло: " + target.CurrentRankName + "\nСтало: " + chosen.Name + "\nПрава: " + Rights(chosen.Permissions)); }, assign);
            if (!assign) U.Row(content, font, "Нужны выбранный существующий ранг, текущие данные участника и отдельное разрешение назначения.", 100, 19);
        }
        void ValidateFields()
        {
            foreach (var button in liveButtons)
            {
                if (button.name == "rename") button.interactable = Named() && Allowed(model.Rename);
                if (button.name == "creation-offer") button.interactable = Named() && Allowed(model.CreateGroup) && CreateOfferRequested != null;
                if (button.name == "rank-preview") button.interactable = !string.IsNullOrWhiteSpace(rankName) && CanSetRights() && (newRank ? Allowed(model.CreateRank) : Rank() != null && Allowed(Rank().Edit));
            }
        }
        void Invalidate() { proposal = null; foreach (var control in confirmControls) if (control != null) control.SetActive(false); confirmControls.Clear(); }
        void Stage(GroupManagementIntent intent, string text) { if (IsPending || !U.Writable(model.State)) return; proposal = intent; summary = text; Render(); }
        void Commit() { if (!proposal.HasValue || IsPending || !U.Writable(model.State)) return; var p = proposal.Value; pendingId = checked(++nextId); var intent = new GroupManagementIntent(pendingId, p.Kind, p.Revision, p.GroupId, p.Name, p.Tag, p.RankId, p.RecipientPublicId, p.Permissions, p.Recruitment); proposal = null; Render(); Requested?.Invoke(intent); }
        bool CanSetRights()
        {
            int changed = rankRights ^ (newRank ? 0 : Rank()?.Permissions ?? 0);
            foreach (var option in model.Rights ?? Array.Empty<GroupRightOptionSnapshot>())
            {
                if (option == null || (changed & option.Bit) == 0) continue;
                if (!Allowed(option.Change)) return false;
                changed &= ~option.Bit;
            }
            return changed == 0;
        }
        bool Named() => !string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(tag);
        GroupRankSnapshot Rank() { foreach (var rank in model.Ranks ?? Array.Empty<GroupRankSnapshot>()) if (rank != null && rank.Id == rankId) return rank; return null; }
        GroupRankMemberSnapshot Member() { foreach (var member in model.Members ?? Array.Empty<GroupRankMemberSnapshot>()) if (member != null && member.PublicId == memberId) return member; return null; }
        string RankName(string id) { foreach (var rank in model.Ranks ?? Array.Empty<GroupRankSnapshot>()) if (rank != null && rank.Id == id) return rank.Name; return "Текущий ранг"; }
        string Rights(int mask) { var parts = new List<string>(); foreach (var option in model.Rights ?? Array.Empty<GroupRightOptionSnapshot>()) if (option != null && (option.Bit & mask) != 0) parts.Add(option.Name); return parts.Count == 0 ? "Нет отображаемых прав" : string.Join(", ", parts); }
        bool Allowed(UiPermissionSnapshot policy) => !IsPending && U.Writable(model.State) && policy != null && policy.Allowed;
        void Policy(Transform parent, UiPermissionSnapshot policy) { if (!Allowed(policy)) U.Row(parent, font, IsPending ? "Дождитесь ответа мира." : !U.Writable(model.State) ? U.Status(model.State) : string.IsNullOrEmpty(policy?.Reason) ? "Нет достоверного разрешения для этого действия." : policy.Reason, 82, 19); }
        static string Recruitment(UiGroupRecruitment value) => new[] { "По приглашениям", "По заявкам", "Открытый набор" }[(int)value];
        void RequireReady() { if (frame == null) throw new InvalidOperationException("Initialize group management first."); }
    }
}
