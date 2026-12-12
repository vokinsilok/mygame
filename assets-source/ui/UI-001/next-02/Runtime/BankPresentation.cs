using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using U = DevGame.Presentation.DraftUi;

namespace DevGame.Presentation
{
    [Serializable] public sealed class BankSnapshot
    {
        public ViewState State = ViewState.Loading;
        public string Revision = "", Message = "", OwnBalance = "";
        public UiPermissionSnapshot Quote = new UiPermissionSnapshot();
    }
    [Serializable] public sealed class BankQuoteSnapshot
    {
        public string RecipientPublicId = "", RecipientCallsign = "", Token = "";
        public int Amount;
        public long Fee, Total;
        public UiPermissionSnapshot Confirm = new UiPermissionSnapshot();
    }
    public enum BankIntentKind { Quote, Transfer }
    public readonly struct BankIntent
    {
        public readonly long LocalRequestId;
        public readonly BankIntentKind Kind;
        public readonly string Revision, RecipientPublicId, Token;
        public readonly int Amount;
        public BankIntent(long id, BankIntentKind kind, string revision, string recipient, int amount, string token = "")
        { LocalRequestId = id; Kind = kind; Revision = revision; RecipientPublicId = recipient; Amount = amount; Token = token; }
    }
    public sealed class BankPresentation : MonoBehaviour
    {
        public event Action<BankIntent> Requested;
        public event Action CloseRequested, RefreshRequested;
        public event Action<bool> ModalChanged;
        public bool IsOpen => frame != null && frame.Root.gameObject.activeSelf;
        public bool IsPending => pendingId != 0;
        U.Frame frame; TMP_FontAsset font; BankSnapshot model = new BankSnapshot();
        BankQuoteSnapshot quote;
        string recipient = "", amount = "", quotedRecipient = "";
        BankIntentKind pendingKind;
        long nextId, pendingId;
        TextMeshProUGUI validation; Button calculate;
        readonly List<GameObject> quoteControls = new List<GameObject>();
        public void Initialize(RectTransform canvas, TMP_FontAsset cyrillicFont)
        { if (frame != null) throw new InvalidOperationException("Bank already initialized."); font = cyrillicFont; frame = U.Window(canvas, font, "Bank", "БАНК  /  ПЕРЕВОД ПЕРСОНАЖУ", () => CloseRequested?.Invoke()); Render(); }
        public void Show(BankSnapshot snapshot, string recipientPublicId = "")
        { Apply(snapshot); if (!IsPending && !string.IsNullOrWhiteSpace(recipientPublicId)) { recipient = recipientPublicId; Render(); } frame.Root.gameObject.SetActive(true); ModalChanged?.Invoke(true); PresentationNavigation.SelectFirst(frame.Root); }
        public void Apply(BankSnapshot snapshot) { RequireReady(); model = snapshot ?? throw new ArgumentNullException(nameof(snapshot)); Invalidate(); Render(); }
        public bool Resolve(long id, BankSnapshot snapshot, BankQuoteSnapshot result = null)
        {
            RequireReady(); if (snapshot == null) throw new ArgumentNullException(nameof(snapshot)); if (pendingId == 0 || pendingId != id) return false;
            var kind = pendingKind; string contextRecipient = quotedRecipient; pendingId = 0; Apply(snapshot);
            if (kind == BankIntentKind.Quote && ValidQuote(result) && U.Writable(model.State) && recipient.Trim() == contextRecipient && U.Positive(amount, out int current) && current == result.Amount)
            { quote = result; recipient = result.RecipientPublicId; Render(); }
            return true;
        }
        public void Close() { RequireReady(); frame.Root.gameObject.SetActive(false); ModalChanged?.Invoke(false); }
        void OnDisable() { if (frame != null) Close(); }
        void Render()
        {
            var previous = PresentationNavigation.Capture(frame.Root); quoteControls.Clear();
            var nav = U.List(frame.Left); var form = U.List(frame.Center); var review = U.List(frame.Right);
            U.Row(nav, font, "ЛИЧНЫЙ СЧЁТ", 46, 25, true); U.Row(nav, font, model.OwnBalance, 70, 32, true);
            U.Row(nav, font, "Перевод по неизменному публичному ID персонажа этого сервера. Контакт не обязателен. Получатель получает указанную сумму целиком; комиссию платит отправитель сверх суммы.", 170, 20);
            U.Row(form, font, "ПОЛУЧАТЕЛЬ И СУММА", 46, 25, true);
            U.Row(form, font, "Публичный ID получателя", 35, 19);
            U.Input(form, font, "bank-recipient", recipient, value => { recipient = value; Invalidate(); Validate(); }, integer: false, allowed: !IsPending, maximumLength: 96);
            U.Row(form, font, "Сумма получателю, ₽", 35, 19);
            U.Input(form, font, "bank-amount", amount, value => { amount = value; Invalidate(); Validate(); }, allowed: !IsPending);
            validation = U.Row(form, font, "", 82, 20);
            calculate = U.Button(form, font, "bank-quote", "Показать получателя и комиссию", Calculate); Validate();
            if (quote != null)
            {
                quoteControls.Add(U.Row(review, font, "ПРОВЕРЬТЕ ПЕРЕВОД", 46, 25, true).gameObject);
                quoteControls.Add(U.Row(review, font, quote.RecipientCallsign + "\nID " + quote.RecipientPublicId, 90, 27).gameObject);
                quoteControls.Add(U.Row(review, font, "Получателю: " + U.Money(quote.Amount) + "\nКомиссия: " + U.Money(quote.Fee) + "\nВсего с вашего счёта: " + U.Money(quote.Total), 125, 25, true).gameObject);
                quoteControls.Add(U.Button(review, font, "bank-confirm", "Подтверждаю получателя и расход", Transfer, Allowed(quote.Confirm)).gameObject);
                if (!Allowed(quote.Confirm)) quoteControls.Add(U.Row(review, font, Reason(quote.Confirm), 82, 19).gameObject);
            }
            U.Button(nav, font, "refresh", "Обновить сведения", () => RefreshRequested?.Invoke(), !IsPending);
            frame.Footer.text = U.Status(model.State) + "   " + model.Message + (IsPending ? "   Ожидаем ответ мира…" : "");
            PresentationNavigation.Restore(frame.Root, previous);
        }
        void Calculate()
        {
            if (!Allowed(model.Quote) || string.IsNullOrWhiteSpace(recipient) || !U.Positive(amount, out int count)) return;
            quotedRecipient = recipient.Trim(); pendingId = checked(++nextId); pendingKind = BankIntentKind.Quote;
            var intent = new BankIntent(pendingId, pendingKind, model.Revision, quotedRecipient, count); Invalidate(); Render(); Requested?.Invoke(intent);
        }
        void Transfer()
        {
            if (!ValidQuote(quote) || !Allowed(quote.Confirm) || recipient.Trim() != quote.RecipientPublicId || !U.Positive(amount, out int count) || count != quote.Amount) return;
            var offer = quote; pendingId = checked(++nextId); pendingKind = BankIntentKind.Transfer;
            var intent = new BankIntent(pendingId, pendingKind, model.Revision, offer.RecipientPublicId, offer.Amount, offer.Token); Invalidate(); Render(); Requested?.Invoke(intent);
        }
        void Invalidate() { quote = null; foreach (var control in quoteControls) if (control != null) control.SetActive(false); quoteControls.Clear(); }
        void Validate() { bool valid = Allowed(model.Quote) && !string.IsNullOrWhiteSpace(recipient) && U.Positive(amount, out _); if (calculate != null) calculate.interactable = valid; if (validation != null) validation.text = !Allowed(model.Quote) ? Reason(model.Quote) : valid ? "Сначала получите актуальные данные получателя и комиссии." : "Введите публичный ID и целую положительную сумму."; }
        static bool ValidQuote(BankQuoteSnapshot value) => value != null && !string.IsNullOrWhiteSpace(value.Token) && !string.IsNullOrWhiteSpace(value.RecipientPublicId) && !string.IsNullOrWhiteSpace(value.RecipientCallsign) && value.Amount > 0 && value.Fee >= 0 && value.Total >= value.Amount && value.Total - value.Amount == value.Fee;
        bool Allowed(UiPermissionSnapshot policy) => !IsPending && U.Writable(model.State) && policy != null && policy.Allowed;
        string Reason(UiPermissionSnapshot policy) => IsPending ? "Дождитесь ответа мира." : !U.Writable(model.State) ? U.Status(model.State) : string.IsNullOrEmpty(policy?.Reason) ? "Перевод недоступен в текущем состоянии." : policy.Reason;
        void RequireReady() { if (frame == null) throw new InvalidOperationException("Initialize bank first."); }
    }
}
