using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using U = DevGame.Presentation.DraftUi;

namespace DevGame.Presentation
{
    public sealed class ContactsPresentation : MonoBehaviour
    {
        public event Action<ContactIntent> Requested;
        // Только локальный переход к существующей форме банка; не новый сетевой command.
        public event Action<string> TransferRecipientSelected;
        public event Action CloseRequested, RefreshRequested;
        public event Action<bool> ModalChanged;
        public bool IsOpen => frame != null && frame.Root.gameObject.activeSelf;
        public bool IsPending => pendingId != 0;
        U.Frame frame; TMP_FontAsset font; ContactsSnapshot model = new ContactsSnapshot();
        string selected = "", recipient = ""; bool incoming;
        long nextId, pendingId;
        Button requestButton; TextMeshProUGUI requestReason;
        public void Initialize(RectTransform canvas, TMP_FontAsset cyrillicFont)
        { if (frame != null) throw new InvalidOperationException("Contacts already initialized."); font = cyrillicFont; frame = U.Window(canvas, font, "Contacts", "КОНТАКТЫ  /  ПУБЛИЧНЫЕ ДОКУМЕНТЫ", () => CloseRequested?.Invoke()); Render(); }
        public void Show(ContactsSnapshot snapshot)
        { Apply(snapshot); frame.Root.gameObject.SetActive(true); ModalChanged?.Invoke(true); PresentationNavigation.SelectFirst(frame.Root); }
        public void Apply(ContactsSnapshot snapshot)
        { RequireReady(); if (snapshot == null) throw new ArgumentNullException(nameof(snapshot)); model = snapshot.State == ViewState.Denied ? new ContactsSnapshot { State = ViewState.Denied, Revision = snapshot.Revision, Message = snapshot.Message } : snapshot; Render(); }
        public bool Resolve(long id, ContactsSnapshot snapshot)
        { RequireReady(); if (snapshot == null) throw new ArgumentNullException(nameof(snapshot)); if (pendingId == 0 || pendingId != id) return false; pendingId = 0; Apply(snapshot); return true; }
        public void Close() { RequireReady(); frame.Root.gameObject.SetActive(false); ModalChanged?.Invoke(false); }
        void OnDisable() { if (frame != null) Close(); }
        void Render()
        {
            var saved = PresentationNavigation.Capture(frame.Root);
            var nav = U.List(frame.Left); var content = U.List(frame.Center); var actions = U.List(frame.Right);
            U.Row(nav, font, "АДРЕСНАЯ КНИГА", 48, 25, true);
            U.Button(nav, font, "contacts", !incoming ? "• Контакты" : "Контакты", () => { incoming = false; selected = ""; Render(); });
            U.Button(nav, font, "requests", incoming ? "• Предложения знакомства" : "Предложения знакомства", () => { incoming = true; selected = ""; Render(); });
            U.Row(nav, font, "Контакт появляется у обоих после согласия адресата. Позывной может меняться, публичный ID сохраняется.", 130, 20);
            if (model.HasMore) U.Row(nav, font, "Показана часть доступного списка.", 72, 19, true);
            var entries = incoming ? model.Requests : model.Contacts;
            foreach (var contact in entries ?? Array.Empty<ContactSnapshot>())
            {
                if (contact == null) continue; var captured = contact;
                U.Button(content, font, "contact:" + contact.PublicId, (selected == contact.PublicId ? "• " : "") + contact.Callsign + "\nID " + contact.PublicId, () => { selected = captured.PublicId; Render(); }, true, 82);
            }
            if ((entries?.Length ?? 0) == 0) U.Row(content, font, incoming ? "Нет доступных предложений знакомства." : "Контактов пока нет.", 92, 23);
            var chosen = Find();
            if (chosen != null)
            {
                U.Row(actions, font, chosen.Callsign + "\nID " + chosen.PublicId, 84, 26, true);
                if (incoming) U.Button(actions, font, "accept", "Согласен добавить в контакты", () => Send(ContactIntentKind.AcceptContact, chosen.PublicId, chosen.Accept), Allowed(chosen.Accept));
                else
                {
                    U.Button(actions, font, "transfer", "Выбрать для перевода", () => { if (!IsPending) TransferRecipientSelected?.Invoke(chosen.PublicId); }, !IsPending);
                    U.Button(actions, font, "remove", "Удалить из контактов", () => Send(ContactIntentKind.RemoveContact, chosen.PublicId, chosen.Remove), Allowed(chosen.Remove));
                }
                var policy = incoming ? chosen.Accept : chosen.Remove; if (!Allowed(policy)) U.Row(actions, font, Reason(policy), 76, 19);
            }
            U.Row(actions, font, "ПРЕДЛОЖИТЬ ЗНАКОМСТВО", 48, 25, true);
            U.Row(actions, font, "Публичный ID адресата", 36, 19);
            U.Input(actions, font, "recipient-id", recipient, value => { recipient = value; ValidateRequest(); }, integer: false, allowed: !IsPending, maximumLength: 96);
            requestReason = U.Row(actions, font, "", 74, 20);
            requestButton = U.Button(actions, font, "request", "Предложить добавить в контакты", () => { var id = recipient.Trim(); if (id.Length > 0) Send(ContactIntentKind.RequestContact, id, model.RequestContact); }); ValidateRequest();
            U.Button(nav, font, "refresh", "Обновить сведения", () => RefreshRequested?.Invoke(), !IsPending);
            frame.Footer.text = U.Status(model.State) + "   " + model.Message + (IsPending ? "   Ожидаем ответ мира…" : "");
            PresentationNavigation.Restore(frame.Root, saved);
        }
        void ValidateRequest()
        { bool valid = !string.IsNullOrWhiteSpace(recipient) && Allowed(model.RequestContact); if (requestButton != null) requestButton.interactable = valid; if (requestReason != null) requestReason.text = string.IsNullOrWhiteSpace(recipient) ? "Введите публичный ID адресата." : !Allowed(model.RequestContact) ? Reason(model.RequestContact) : "Запрос не добавляет контакт без согласия адресата."; }
        ContactSnapshot Find() { foreach (var row in (incoming ? model.Requests : model.Contacts) ?? Array.Empty<ContactSnapshot>()) if (row != null && row.PublicId == selected) return row; return null; }
        bool Allowed(UiPermissionSnapshot policy) => !IsPending && U.Writable(model.State) && policy != null && policy.Allowed;
        string Reason(UiPermissionSnapshot policy) => IsPending ? "Дождитесь ответа мира." : !U.Writable(model.State) ? U.Status(model.State) : string.IsNullOrEmpty(policy?.Reason) ? "Действие недоступно в текущем состоянии." : policy.Reason;
        void Send(ContactIntentKind kind, string id, UiPermissionSnapshot policy) { if (!Allowed(policy)) return; pendingId = checked(++nextId); var intent = new ContactIntent(pendingId, kind, model.Revision, id); Render(); Requested?.Invoke(intent); }
        void RequireReady() { if (frame == null) throw new InvalidOperationException("Initialize contacts first."); }
    }
}
