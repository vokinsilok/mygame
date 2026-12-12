using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using U = DevGame.Presentation.DraftUi;

namespace DevGame.Presentation
{
    public sealed class JournalPresentation : MonoBehaviour
    {
        public event Action<QuestIntent> Requested;
        public event Action CloseRequested, RefreshRequested;
        public event Action<bool> ModalChanged;
        public bool IsOpen => frame != null && frame.Root.gameObject.activeSelf;
        public bool IsPending => pendingId != 0;
        U.Frame frame;
        TMP_FontAsset font;
        JournalSnapshot model = new JournalSnapshot();
        enum Section { Runs, Offers, Rewards }
        Section section;
        string selected = "", objectiveId = "", itemId = "", rewardItemId = "", quantity = "1";
        long nextId, pendingId;
        bool review;
        Button action;
        TextMeshProUGUI validation, reviewSummary;
        Button reviewConfirm;

        public void Initialize(RectTransform canvas, TMP_FontAsset cyrillicFont)
        {
            if (frame != null) throw new InvalidOperationException("Journal already initialized.");
            font = cyrillicFont; frame = U.Window(canvas, font, "Journal", "ЖУРНАЛ ЗАДАНИЙ", () => CloseRequested?.Invoke()); Render();
        }
        public void Show(JournalSnapshot snapshot)
        { Apply(snapshot); frame.Root.gameObject.SetActive(true); ModalChanged?.Invoke(true); PresentationNavigation.SelectFirst(frame.Root); }
        public void Apply(JournalSnapshot snapshot)
        { RequireReady(); if (snapshot == null) throw new ArgumentNullException(nameof(snapshot)); model = snapshot.State == ViewState.Denied ? new JournalSnapshot { State = ViewState.Denied, Revision = snapshot.Revision, Message = snapshot.Message } : snapshot; review = false; Render(); }
        public bool Resolve(long localRequestId, JournalSnapshot snapshot)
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
            action = reviewConfirm = null; validation = reviewSummary = null;
            frame.Title.text = section == Section.Rewards ? "НАГРАДЫ К ПОЛУЧЕНИЮ" : "ЖУРНАЛ ЗАДАНИЙ";
            var nav = U.List(frame.Left, font, section == Section.Rewards ? "НАГРАДЫ" : "ЖУРНАЛ");
            var content = U.List(frame.Center, font, section == Section.Rewards ? "ПРЕДМЕТЫ ОЖИДАЮТ ВЫДАЧИ" : "ЗАДАНИЕ / ЦЕЛИ");
            var commands = U.List(frame.Right, font, section == Section.Rewards ? "ПОЛУЧИТЬ ПО ЧАСТЯМ" : "СДАЧА / ЗАВЕРШЕНИЕ");
            if (!string.IsNullOrEmpty(model.Message)) U.Row(commands, font, model.Message, 72, 17);
            Tab(nav, Section.Runs, "Выполняемые"); Tab(nav, Section.Offers, "Доступные"); Tab(nav, Section.Rewards, "Награды к получению");
            if (!string.IsNullOrEmpty(model.QuestLimit)) U.Row(nav, font, model.QuestLimit, 58, 17);
            if (model.HasMore) U.Row(nav, font, "Показана часть записей. Обновите сведения для доступной выборки.", 90, 19, true);
            bool any = false;
            if (section == Section.Runs)
            {
                foreach (var run in model.Runs ?? Array.Empty<QuestRunSnapshot>()) if (run != null && (!run.Group || model.GroupAccess)) { any = true; SelectRow(nav, run.Id, run.Title, run.Status); }
            }
            else if (section == Section.Offers)
            {
                foreach (var offer in model.Offers ?? Array.Empty<QuestOfferSnapshot>()) if (offer != null && (!offer.Group || model.GroupAccess)) { any = true; SelectRow(nav, offer.Id, offer.Title, offer.Group ? "Групповое" : "Личное"); }
            }
            else
            {
                foreach (var reward in model.Rewards ?? Array.Empty<QuestRewardSnapshot>()) if (reward != null) { any = true; SelectRow(nav, reward.Id, reward.Title, "Предметы ожидают выдачи"); }
            }
            if (!any) U.Row(content, font, U.Writable(model.State) || model.State == ViewState.Empty ? "В этом разделе пока нет записей." : U.Status(model.State), 90, 24);
            if (section == Section.Offers) RenderOffer(content, commands);
            else if (section == Section.Runs) RenderRun(content, commands);
            else RenderReward(content, commands);
            U.Button(commands, font, "refresh", "Обновить сведения", () => RefreshRequested?.Invoke(), !IsPending);
            frame.Footer.text = U.Status(model.State) + "   " + model.Message + (IsPending ? "   Ожидаем ответ мира…" : "");
            PresentationNavigation.Restore(frame.Root, saved);
        }
        void Tab(Transform parent, Section value, string title)
        { U.Button(parent, font, "section:" + value, (section == value ? "• " : "") + title, () => { section = value; ResetSelection(); Render(); }); }
        void SelectRow(Transform parent, string id, string title, string subtitle)
        { U.Button(parent, font, "entry:" + id, (selected == id ? "• " : "") + title + "\n" + subtitle, () => { selected = id; objectiveId = itemId = rewardItemId = ""; quantity = "1"; review = false; Render(); }, true, 82); }
        void RenderOffer(Transform content, Transform commands)
        {
            var offer = FindOffer(); if (offer == null) { Hint(content); return; }
            U.Row(content, font, offer.Title, 74, 29, true);
            U.Row(content, font, offer.Group ? "Групповое задание" : "Личное задание", 40, 19);
            U.Row(content, font, offer.Description, 120); U.Row(content, font, offer.Requirements, 80, 20);
            U.Row(content, font, "Награда\n" + offer.RewardSummary, 90, 22);
            U.Row(commands, font, "ПОЛУЧЕНИЕ", 46, 25, true);
            Permission(commands, offer.Accept);
            U.Button(commands, font, "accept", IsPending ? "Ожидаем ответ…" : "Принять задание", () =>
            {
                var current = FindOffer(); if (current == null || !Allowed(current.Accept)) return;
                Emit(new QuestIntent(NewRequest(), QuestIntentKind.Accept, model.Revision, questId: current.Id, group: current.Group));
            }, Allowed(offer.Accept));
        }
        void RenderRun(Transform content, Transform commands)
        {
            var run = FindRun(); if (run == null) { Hint(content); return; }
            U.Row(content, font, run.Title, 74, 29, true); U.Row(content, font, run.Status, 42, 20);
            foreach (var objective in run.Objectives ?? Array.Empty<QuestObjectiveSnapshot>())
            {
                if (objective == null) continue;
                var captured = objective;
                U.DataRow(content, font, "objective:" + objective.Id, new[] { objective.Title, objective.Count + " / " + objective.Required }, new[] { .76f, .24f },
                    () => { objectiveId = captured.Id; review = false; Render(); }, objectiveId == objective.Id, objective.AcceptsItems, 72);
                if (!string.IsNullOrEmpty(objective.Requirements)) U.Row(content, font, objective.Requirements, 58, 17);

            }
            U.Row(content, font, "ОПИСАНИЕ", 36, 16, true); U.Row(content, font, run.Description, 94);
            U.Row(commands, font, "СДАЧА ПРЕДМЕТОВ", 46, 25, true);
            foreach (var item in model.SubmissionItems ?? Array.Empty<SubmissionItemSnapshot>())
            {
                if (item == null) continue; var captured = item;
                U.Button(commands, font, "item:" + item.Id, (itemId == item.Id ? "• " : "") + item.Name + " ×" + item.Quantity + "\n" + item.Provenance, () => { itemId = captured.Id; review = false; Render(); }, !IsPending, 78);
            }
            U.Row(commands, font, "Количество для сдачи", 34, 19);
            U.Input(commands, font, "submit-quantity", quantity, value => { quantity = value; InvalidateReview(); UpdateSubmit(); }, allowed: !IsPending);
            validation = U.Row(commands, font, "", 90, 20);
            action = U.Button(commands, font, "submit-review", "Проверить перед сдачей", () => { if (CanSubmit(out _, out _)) { review = true; Render(); } });
            UpdateSubmit();
            if (review && CanSubmit(out var selectedObjective, out var selectedItem))
            {
                reviewSummary = U.Row(commands, font, "Будет передано:\n" + selectedItem.Name + " ×" + quantity + "\nДля цели: " + selectedObjective.Title, 108, 22, true);
                reviewConfirm = U.Button(commands, font, "submit-confirm", "Подтверждаю сдачу", () =>
                {
                    if (!review || !CanSubmit(out var objective, out var item)) return;
                    Emit(new QuestIntent(NewRequest(), QuestIntentKind.Submit, model.Revision, runId: run.Id, objectiveId: objective.Id, itemId: item.Id, quantity: int.Parse(quantity, System.Globalization.CultureInfo.InvariantCulture)));
                }, !IsPending);
            }
            U.Row(commands, font, "ЗАВЕРШЕНИЕ", 46, 25, true); Permission(commands, run.Complete);
            U.Button(commands, font, "complete", "Завершить задание", () =>
            {
                var current = FindRun(); if (current == null || !Allowed(current.Complete)) return;
                Emit(new QuestIntent(NewRequest(), QuestIntentKind.Complete, model.Revision, runId: current.Id));
            }, Allowed(run.Complete));
        }
        void RenderReward(Transform content, Transform commands)
        {
            var reward = FindReward(); if (reward == null) { Hint(content); return; }
            U.Row(content, font, reward.Title, 74, 29, true);
            U.Row(content, font, reward.Settlement, 88, 21);
            U.Row(content, font, "Предметная награда выдаётся отдельно. Невместившиеся предметы остаются здесь; деньги и опыт повторно не начисляются.", 120, 21);
            var grid = U.Grid(content, 400, 142);
            foreach (var item in reward.Items ?? Array.Empty<RewardItemSnapshot>())
            {
                if (item == null) continue; var captured = item;
                U.Tile(grid, font, "reward-item:" + item.Id, item.Name, "Осталось: " + item.Remaining,
                    () => { rewardItemId = captured.Id; quantity = "1"; Render(); }, rewardItemId == item.Id);
                if (rewardItemId == item.Id) { U.Row(commands, font, item.Name, 74, 27, true); U.Row(commands, font, "Осталось: " + item.Remaining, 40, 18); }
            }
            U.Row(commands, font, "ПОЛУЧЕНИЕ ПО ЧАСТЯМ", 46, 25, true);
            U.Row(commands, font, "Количество", 34, 19);
            U.Input(commands, font, "claim-quantity", quantity, value => { quantity = value; UpdateClaim(); }, allowed: !IsPending);
            validation = U.Row(commands, font, "", 90, 20);
            action = U.Button(commands, font, "claim", "Получить выбранное", () =>
            {
                if (!CanClaim(out var item)) return;
                Emit(new QuestIntent(NewRequest(), QuestIntentKind.Claim, model.Revision, rewardId: reward.Id, itemId: item.Id, quantity: int.Parse(quantity, System.Globalization.CultureInfo.InvariantCulture)));
            }); UpdateClaim();
        }
        void UpdateSubmit()
        {
            bool allowed = CanSubmit(out var objective, out var item);
            if (action != null) action.interactable = allowed;
            if (validation != null) validation.text = allowed ? "Проверьте предмет, количество и условия перед подтверждением." : IsPending ? "Дождитесь ответа мира." : !U.Writable(model.State) ? U.Status(model.State) : objective == null ? "Выберите цель сдачи." : item == null ? "Выберите собственный предмет." : !U.Positive(quantity, out int count) || count > item.Quantity ? "Проверьте количество выбранного предмета." : Reason(objective.Submit);
        }
        bool CanSubmit(out QuestObjectiveSnapshot objective, out SubmissionItemSnapshot item)
        {
            objective = null; item = null; var run = FindRun();
            if (run != null) foreach (var row in run.Objectives ?? Array.Empty<QuestObjectiveSnapshot>()) if (row != null && row.Id == objectiveId) objective = row;
            foreach (var row in model.SubmissionItems ?? Array.Empty<SubmissionItemSnapshot>()) if (row != null && row.Id == itemId) item = row;
            return objective != null && item != null && objective.AcceptsItems && Allowed(objective.Submit) && U.Positive(quantity, out int count) && count <= item.Quantity;
        }
        void UpdateClaim()
        {
            bool allowed = CanClaim(out var item); if (action != null) action.interactable = allowed;
            if (validation != null) validation.text = allowed ? "Неполученный остаток награды сохранится здесь." : IsPending ? "Дождитесь ответа мира." : !U.Writable(model.State) ? U.Status(model.State) : item == null ? "Выберите строку награды." : !U.Positive(quantity, out int count) || count > item.Remaining ? "Количество должно быть в пределах остатка награды." : Reason(item.Claim);
        }
        bool CanClaim(out RewardItemSnapshot item)
        {
            item = null; var reward = FindReward();
            if (reward != null) foreach (var row in reward.Items ?? Array.Empty<RewardItemSnapshot>()) if (row != null && row.Id == rewardItemId) item = row;
            return item != null && Allowed(item.Claim) && U.Positive(quantity, out int count) && count <= item.Remaining;
        }
        void InvalidateReview()
        {
            review = false;
            if (reviewSummary != null) reviewSummary.gameObject.SetActive(false);
            if (reviewConfirm != null) reviewConfirm.gameObject.SetActive(false);
        }
        bool Allowed(UiPermissionSnapshot permission) => !IsPending && U.Writable(model.State) && permission != null && permission.Allowed;
        static string Reason(UiPermissionSnapshot permission) => string.IsNullOrEmpty(permission?.Reason) ? "Действие недоступно в текущем состоянии." : permission.Reason;
        void Permission(Transform parent, UiPermissionSnapshot permission) { if (!Allowed(permission)) U.Row(parent, font, !U.Writable(model.State) ? U.Status(model.State) : Reason(permission), 72, 19); }
        void Hint(Transform parent) { U.Row(parent, font, "Выберите запись слева.", 68, 22); }
        QuestOfferSnapshot FindOffer() { foreach (var value in model.Offers ?? Array.Empty<QuestOfferSnapshot>()) if (value != null && value.Id == selected && (!value.Group || model.GroupAccess)) return value; return null; }
        QuestRunSnapshot FindRun() { foreach (var value in model.Runs ?? Array.Empty<QuestRunSnapshot>()) if (value != null && value.Id == selected && (!value.Group || model.GroupAccess)) return value; return null; }
        QuestRewardSnapshot FindReward() { foreach (var value in model.Rewards ?? Array.Empty<QuestRewardSnapshot>()) if (value != null && value.Id == selected) return value; return null; }
        long NewRequest() { return checked(++nextId); }
        void Emit(QuestIntent intent) { pendingId = intent.LocalRequestId; review = false; Render(); Requested?.Invoke(intent); }
        void ResetSelection() { selected = objectiveId = itemId = rewardItemId = ""; quantity = "1"; review = false; }
        void RequireReady() { if (frame == null) throw new InvalidOperationException("Call JournalPresentation.Initialize first."); }
    }
}
