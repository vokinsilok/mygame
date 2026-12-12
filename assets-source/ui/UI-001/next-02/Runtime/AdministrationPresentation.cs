using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using U = DevGame.Presentation.DraftUi;

namespace DevGame.Presentation
{
    public sealed class AdministrationPresentation : MonoBehaviour
    {
        public event Action<AdministrationIntent> Requested;
        // Источник сведений об адресате ещё требует согласованной разрешённой проекции, не сканирования чужих объектов.
        public event Action<long, string> TargetReviewRequested;
        public event Action CloseRequested, RefreshRequested;
        public event Action<bool> ModalChanged;
        public bool IsOpen => frame != null && frame.Root.gameObject.activeSelf;
        public bool IsPending => pendingId != 0;
        enum Section { Settings, Roles, Money, Audit }
        U.Frame frame; TMP_FontAsset font; AdministrationSnapshot model = new AdministrationSnapshot();
        Section section; string key = "", value = "", reason = "", recipient = "", balance = "";
        int rights; long nextId, pendingId, targetRequestId, targetRevision;
        string requestedRecipient = ""; AdminTargetSnapshot target;
        AdministrationIntent? proposal; string summary = "";
        readonly List<GameObject> proposalControls = new List<GameObject>();
        TextMeshProUGUI validation; Button preview, lookup;
        public void Initialize(RectTransform canvas, TMP_FontAsset cyrillicFont)
        { if (frame != null) throw new InvalidOperationException("Administration already initialized."); font = cyrillicFont; frame = U.Window(canvas, font, "Administration", "УПРАВЛЕНИЕ  /  ТЕКУЩИЙ ИГРОВОЙ МИР", () => CloseRequested?.Invoke()); Render(); }
        public void Show(AdministrationSnapshot snapshot)
        { Apply(snapshot); frame.Root.gameObject.SetActive(true); ModalChanged?.Invoke(true); PresentationNavigation.SelectFirst(frame.Root); }
        public void Apply(AdministrationSnapshot snapshot)
        { RequireReady(); if (snapshot == null) throw new ArgumentNullException(nameof(snapshot)); model = snapshot.State == ViewState.Denied ? new AdministrationSnapshot { State = ViewState.Denied, Message = snapshot.Message, WorldName = snapshot.WorldName, Revision = snapshot.Revision } : snapshot; Invalidate(); target = null; targetRequestId = 0; Render(); }
        public bool Resolve(long id, AdministrationSnapshot snapshot)
        { RequireReady(); if (snapshot == null) throw new ArgumentNullException(nameof(snapshot)); if (pendingId == 0 || pendingId != id) return false; pendingId = 0; Apply(snapshot); return true; }
        public bool ApplyTarget(long id, long revision, AdminTargetSnapshot snapshot)
        {
            RequireReady(); if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            if (targetRequestId == 0 || targetRequestId != id || revision != targetRevision || revision != model.Revision || recipient.Trim() != requestedRecipient || snapshot.PublicId != requestedRecipient) return false;
            targetRequestId = 0; target = snapshot; rights = snapshot.Rights; balance = snapshot.Balance.ToString(CultureInfo.InvariantCulture); Invalidate(); Render(); return true;
        }
        public void Close() { RequireReady(); frame.Root.gameObject.SetActive(false); ModalChanged?.Invoke(false); }
        void OnDisable() { if (frame != null) Close(); }
        void Render()
        {
            var saved = PresentationNavigation.Capture(frame.Root); proposalControls.Clear(); preview = lookup = null; validation = null;
            var nav = U.List(frame.Left); var content = U.List(frame.Center); var actions = U.List(frame.Right);
            U.Row(nav, font, model.WorldName, 72, 25, true); U.Row(nav, font, "Версия настроек: " + model.Revision, 44, 19);
            foreach (Section choice in Enum.GetValues(typeof(Section))) { var captured = choice; U.Button(nav, font, "admin-section:" + choice, (section == choice ? "• " : "") + new[] { "Параметры мира", "Локальные права", "Баланс персонажа", "Аудит" }[(int)choice], () => { section = captured; Invalidate(); Render(); }); }
            U.Row(nav, font, "Локальные права этого мира отделены от глобальных ролей и управления аккаунтами. Изменение требует основания и повторной проверки полномочий сервером.", 155, 19);
            if (model.HasMore) U.Row(nav, font, "Показана часть разрешённых записей.", 72, 19, true);
            if (section == Section.Settings) Settings(content, actions);
            else if (section == Section.Audit)
            {
                if (!Allowed(model.AuditRead)) U.Row(content, font, Reason(model.AuditRead), 100, 22);
                else foreach (var entry in model.Audit ?? Array.Empty<AdminAuditSnapshot>()) if (entry != null)
                { U.Row(content, font, entry.Time + " · " + entry.Actor + "\n" + entry.Action, 82, 23, true); U.Row(content, font, "Было: " + entry.Before + "\nСтало: " + entry.After + "\nОснование: " + entry.Reason, 120, 20); }
            }
            else TargetForm(content, actions);
            if (proposal.HasValue)
            {
                proposalControls.Add(U.Row(actions, font, "ПРОВЕРЬТЕ ИЗМЕНЕНИЕ", 46, 25, true).gameObject);
                proposalControls.Add(U.Row(actions, font, summary, 150, 22).gameObject);
                proposalControls.Add(U.Button(actions, font, "admin-confirm", "Подтверждаю публикацию изменения", Commit, !IsPending && U.Writable(model.State)).gameObject);
            }
            U.Button(nav, font, "refresh", "Обновить сведения", () => RefreshRequested?.Invoke(), !IsPending);
            frame.Footer.text = U.Status(model.State) + "   " + model.Message + (IsPending ? "   Ожидаем ответ мира…" : "");
            PresentationNavigation.Restore(frame.Root, saved);
        }
        void Settings(Transform content, Transform actions)
        {
            foreach (var setting in model.Settings ?? Array.Empty<AdminSettingSnapshot>())
            {
                if (setting == null) continue; var captured = setting;
                U.Button(content, font, "setting:" + setting.Key, (key == setting.Key ? "• " : "") + setting.Name + "\n" + setting.Value + " " + setting.Unit, () => { key = captured.Key; value = captured.Value.ToString(CultureInfo.InvariantCulture); Invalidate(); Render(); }, true, 84);
            }
            var current = Setting(); if (current == null) { U.Row(actions, font, "Выберите разрешённый параметр.", 90, 23); return; }
            U.Row(actions, font, current.Name, 72, 27, true);
            U.Row(actions, font, "Было: " + current.Value + " " + current.Unit + "\nДопустимо: " + current.Minimum + "…" + current.Maximum + " " + current.Unit, 95, 21);
            U.Row(actions, font, current.Effect, 100, 20);
            U.Input(actions, font, "setting-value", value, text => { value = text; Invalidate(); Validate(); }, integer: false, allowed: !IsPending, maximumLength: 32);
            ReasonInput(actions);
            validation = U.Row(actions, font, "", 82, 20);
            preview = U.Button(actions, font, "setting-preview", "Проверить различие", () =>
            {
                if (!CanChangeSetting(out decimal number, out _)) return;
                Stage(new AdministrationIntent(0, AdministrationIntentKind.ChangeSetting, model.Revision, current.Key, "", reason.Trim(), value: number), current.Name + "\nБыло: " + current.Value + " " + current.Unit + "\nСтало: " + number + " " + current.Unit + "\n" + current.Effect + "\nОснование: " + reason.Trim());
            }); Validate();
        }
        void TargetForm(Transform content, Transform actions)
        {
            U.Row(content, font, "АДРЕСАТ ИЗМЕНЕНИЯ", 46, 25, true);
            U.Row(content, font, "Публичный ID персонажа", 34, 19);
            U.Input(content, font, "admin-recipient", recipient, text => { recipient = text; target = null; targetRequestId = 0; Invalidate(); Validate(); }, integer: false, allowed: !IsPending, maximumLength: 96);
            lookup = U.Button(content, font, "target-review", "Получить текущие данные адресата", () =>
            {
                if (!Allowed(model.TargetReview) || TargetReviewRequested == null || string.IsNullOrWhiteSpace(recipient) || targetRequestId != 0) return;
                targetRequestId = checked(++nextId); targetRevision = model.Revision; requestedRecipient = recipient.Trim(); Render(); TargetReviewRequested?.Invoke(targetRequestId, requestedRecipient);
            }, Allowed(model.TargetReview) && TargetReviewRequested != null && !string.IsNullOrWhiteSpace(recipient) && targetRequestId == 0);
            if (target == null) U.Row(actions, font, targetRequestId != 0 ? "Ожидаем разрешённые сведения об адресате…" : "Для проверки изменения нужны текущие сведения об адресате. Обновите данные или проверьте полномочия.", 120, 22);
            else
            {
                U.Row(actions, font, target.Callsign + "\nID " + target.PublicId, 88, 26, true);
                if (section == Section.Roles)
                {
                    U.Row(actions, font, "Сейчас: " + RightsText(target.Rights), 90, 21);
                    foreach (var option in model.RoleOptions ?? Array.Empty<AdminRoleOptionSnapshot>())
                    {
                        if (option == null || option.Bit <= 0 || (option.Bit & (option.Bit - 1)) != 0) continue; var captured = option;
                        U.Button(content, font, "role:" + option.Bit, ((rights & option.Bit) != 0 ? "• " : "") + option.Name, () => { if (!Allowed(captured.Change)) return; rights ^= captured.Bit; Invalidate(); Render(); }, Allowed(option.Change));
                    }
                }
                else
                { U.Row(actions, font, target.BalanceKnown ? "Сейчас: " + U.Money(target.Balance) : "Текущий баланс не передан.", 74, 23); U.Row(actions, font, "Новый полный баланс, ₽", 35, 19); U.Input(actions, font, "new-balance", balance, text => { balance = text; Invalidate(); Validate(); }, allowed: !IsPending); }
            }
            ReasonInput(actions); validation = U.Row(actions, font, "", 90, 20);
            preview = U.Button(actions, font, "target-preview", "Проверить различие", () =>
            {
                if (!CanChangeTarget(out int number, out _)) return;
                if (section == Section.Roles) Stage(new AdministrationIntent(0, AdministrationIntentKind.ChangeRoles, model.Revision, "", target.PublicId, reason.Trim(), rights: rights), target.Callsign + " · ID " + target.PublicId + "\nБыло: " + RightsText(target.Rights) + "\nСтало: " + RightsText(rights) + "\nТолько локальные права текущего мира.\nОснование: " + reason.Trim());
                else Stage(new AdministrationIntent(0, AdministrationIntentKind.ChangeBalance, model.Revision, "", target.PublicId, reason.Trim(), balance: number), target.Callsign + " · ID " + target.PublicId + "\nБыло: " + U.Money(target.Balance) + "\nСтало: " + U.Money(number) + "\nОснование: " + reason.Trim());
            }); Validate();
        }
        void ReasonInput(Transform parent)
        { U.Row(parent, font, "Основание изменения", 35, 19); U.Input(parent, font, "admin-reason", reason, text => { reason = text; Invalidate(); Validate(); }, integer: false, allowed: !IsPending, maximumLength: 256); }
        bool CanChangeSetting(out decimal number, out string error)
        {
            number = 0; var current = Setting();
            if (current == null) { error = "Выберите параметр."; return false; }
            if (!Allowed(current.Change)) { error = Reason(current.Change); return false; }
            if (string.IsNullOrWhiteSpace(current.Effect)) { error = "Нет описания последствий изменения. Обновите сведения."; return false; }
            if (!decimal.TryParse(value.Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out number) || number < current.Minimum || number > current.Maximum || number == current.Value)
            { error = "Нужно новое значение в указанных границах."; return false; }
            if (string.IsNullOrWhiteSpace(reason)) { error = "Укажите основание изменения."; return false; }
            error = "Перед публикацией проверьте различие и последствия."; return true;
        }
        bool CanChangeTarget(out int number, out string error)
        {
            number = 0;
            if (target == null || target.PublicId != recipient.Trim()) { error = "Нужны текущие разрешённые данные этого адресата."; return false; }
            if (section == Section.Roles && (!target.RightsKnown || !Allowed(target.ChangeRights))) { error = Reason(target.ChangeRights); return false; }
            if (section == Section.Money && (!target.BalanceKnown || !Allowed(target.ChangeBalance))) { error = Reason(target.ChangeBalance); return false; }
            if (section == Section.Roles && rights == target.Rights) { error = "Права не изменены."; return false; }
            if (section == Section.Money && (!int.TryParse(balance, NumberStyles.None, CultureInfo.InvariantCulture, out number) || number < 0 || number == target.Balance)) { error = "Нужен новый неотрицательный целый баланс."; return false; }
            if (string.IsNullOrWhiteSpace(reason)) { error = "Укажите основание изменения."; return false; }
            error = "Перед публикацией проверьте адресата и различие."; return true;
        }
        void Validate()
        {
            string error; bool valid = section == Section.Settings ? CanChangeSetting(out _, out error) : CanChangeTarget(out _, out error);
            if (preview != null) preview.interactable = valid; if (validation != null) validation.text = error;
            if (lookup != null) lookup.interactable = Allowed(model.TargetReview) && TargetReviewRequested != null && !string.IsNullOrWhiteSpace(recipient) && targetRequestId == 0;
        }
        void Invalidate() { proposal = null; foreach (var control in proposalControls) if (control != null) control.SetActive(false); proposalControls.Clear(); }
        void Stage(AdministrationIntent change, string text) { if (IsPending || !U.Writable(model.State)) return; proposal = change; summary = text; Render(); }
        void Commit() { if (!proposal.HasValue || IsPending || !U.Writable(model.State)) return; var p = proposal.Value; pendingId = checked(++nextId); var intent = new AdministrationIntent(pendingId, p.Kind, p.Revision, p.Key, p.RecipientPublicId, p.Reason, p.Value, p.Rights, p.Balance); proposal = null; Render(); Requested?.Invoke(intent); }
        AdminSettingSnapshot Setting() { foreach (var setting in model.Settings ?? Array.Empty<AdminSettingSnapshot>()) if (setting != null && setting.Key == key) return setting; return null; }
        string RightsText(int mask) { var names = new List<string>(); int known = 0; foreach (var option in model.RoleOptions ?? Array.Empty<AdminRoleOptionSnapshot>()) if (option != null && (mask & option.Bit) != 0) { names.Add(option.Name); known |= option.Bit; } if ((mask & ~known) != 0) names.Add("Другие текущие полномочия"); return names.Count == 0 ? "Нет локальных прав" : string.Join(", ", names); }
        bool Allowed(UiPermissionSnapshot policy) => !IsPending && U.Writable(model.State) && policy != null && policy.Allowed;
        string Reason(UiPermissionSnapshot policy) => IsPending ? "Дождитесь ответа мира." : !U.Writable(model.State) ? U.Status(model.State) : string.IsNullOrEmpty(policy?.Reason) ? "Нет достоверного разрешения или данных текущего мира." : policy.Reason;
        void RequireReady() { if (frame == null) throw new InvalidOperationException("Initialize administration first."); }
    }
}
