using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using U = DevGame.Presentation.DraftUi;

namespace DevGame.Presentation
{
    public sealed class AuctionPresentation : MonoBehaviour
    {
        public event Action<AuctionIntent> Requested;
        // Запрос условий — к адаптеру, не выдуманный wire command. До согласования read model List остаётся запрещён.
        public event Action<long, AuctionListingDraft> ListingReviewRequested;
        public event Action CloseRequested, RefreshRequested;
        public event Action<bool> ModalChanged;
        public bool IsOpen => frame != null && frame.Root.gameObject.activeSelf;
        public bool IsPending => pendingId != 0;
        U.Frame frame; TMP_FontAsset font; AuctionSnapshot model = new AuctionSnapshot();
        string selected = "", itemId = "", bid = "", initial = "", buyout = "0";
        bool listing; AuctionLotKind listingKind; int duration = 86400;
        long nextId, pendingId, reviewId;
        AuctionListingDraft requestedDraft, approvedDraft;
        AuctionListingTermsSnapshot terms;
        AuctionIntent? proposal; string summary = "";
        readonly List<GameObject> termsControls = new List<GameObject>();
        readonly List<GameObject> reviewControls = new List<GameObject>();
        TextMeshProUGUI validation; Button primary;
        public void Initialize(RectTransform canvas, TMP_FontAsset cyrillicFont)
        { if (frame != null) throw new InvalidOperationException("Auction already initialized."); font = cyrillicFont; frame = U.Window(canvas, font, "Auction", "АУКЦИОН  /  РЫНОК СЕРВЕРА", () => CloseRequested?.Invoke()); Render(); }
        public void Show(AuctionSnapshot snapshot)
        { Apply(snapshot); frame.Root.gameObject.SetActive(true); ModalChanged?.Invoke(true); PresentationNavigation.SelectFirst(frame.Root); }
        public void Apply(AuctionSnapshot snapshot)
        { RequireReady(); if (snapshot == null) throw new ArgumentNullException(nameof(snapshot)); model = snapshot.State == ViewState.Denied ? new AuctionSnapshot { State = ViewState.Denied, Message = snapshot.Message, Revision = snapshot.Revision } : snapshot; Invalidate(); reviewId = 0; terms = null; Render(); }
        public bool Resolve(long id, AuctionSnapshot snapshot)
        { RequireReady(); if (snapshot == null) throw new ArgumentNullException(nameof(snapshot)); if (pendingId == 0 || id != pendingId) return false; pendingId = 0; Apply(snapshot); return true; }
        public bool ApplyListingTerms(long id, AuctionListingDraft draft, AuctionListingTermsSnapshot value)
        {
            RequireReady(); if (value == null) throw new ArgumentNullException(nameof(value));
            if (reviewId == 0 || id != reviewId || !draft.Same(requestedDraft) || !TryDraft(out var current, out _) || !draft.Same(current)) return false;
            reviewId = 0; terms = value.Authoritative && value.Fee < 0 ? null : value; approvedDraft = draft; Invalidate(); Render(); return terms != null;
        }
        public void Close() { RequireReady(); frame.Root.gameObject.SetActive(false); ModalChanged?.Invoke(false); }
        void OnDisable() { if (frame != null) Close(); }
        void Render()
        {
            var saved = PresentationNavigation.Capture(frame.Root); reviewControls.Clear(); termsControls.Clear(); validation = null; primary = null;
            var nav = U.List(frame.Left); var content = U.List(frame.Center); var actions = U.List(frame.Right);
            U.Row(nav, font, "ЛОТЫ", 46, 25, true);
            U.Button(nav, font, "market", listing ? "Рынок и получение" : "• Рынок и получение", () => { listing = false; Invalidate(); Render(); });
            U.Button(nav, font, "listing", listing ? "• Выставить вещь" : "Выставить вещь", () => { listing = true; Invalidate(); Render(); });
            U.Row(nav, font, "Удержано на торгах: " + model.ReservedTotal, 80, 20);
            if (model.HasMore) U.Row(nav, font, "Показана часть доступных лотов.", 72, 19, true);
            U.Row(nav, font, "Время идёт по календарю. Перебитая ставка удерживается до завершения лота. Выигранная вещь ожидает выдачи у аукциониста.", 140, 19);
            if (listing) Listing(content, actions); else Market(content, actions);
            if (proposal.HasValue)
            {
                reviewControls.Add(U.Row(actions, font, "ПРОВЕРЬТЕ УСЛОВИЯ", 46, 25, true).gameObject);
                reviewControls.Add(U.Row(actions, font, summary, 140, 22).gameObject);
                reviewControls.Add(U.Button(actions, font, "auction-confirm", "Подтверждаю действие", Commit, !IsPending && U.Writable(model.State)).gameObject);
            }
            U.Button(nav, font, "refresh", "Обновить сведения", () => RefreshRequested?.Invoke(), !IsPending);
            frame.Footer.text = U.Status(model.State) + "   " + model.Message + (IsPending ? "   Ожидаем ответ мира…" : "");
            PresentationNavigation.Restore(frame.Root, saved);
        }
        void Market(Transform content, Transform actions)
        {
            foreach (var lot in model.Lots ?? Array.Empty<AuctionLotSnapshot>())
            {
                if (lot == null) continue; var captured = lot;
                U.Button(content, font, "lot:" + lot.Id, (selected == lot.Id ? "• " : "") + lot.Title + "\n" + LotStatus(lot) + " · " + U.Money(lot.Kind == AuctionLotKind.FixedPrice ? lot.Initial : lot.Bid > 0 ? lot.Bid : lot.Initial), () => { selected = captured.Id; bid = ""; Invalidate(); Render(); }, true, 88);
            }
            var chosen = Lot(); if (chosen == null) { U.Row(actions, font, "Выберите опубликованный лот. Полное состояние чужой вещи здесь не раскрывается.", 120, 23); return; }
            U.Row(actions, font, chosen.Title, 74, 27, true);
            U.Row(actions, font, "Продавец: " + chosen.SellerCallsign + "\n" + LotStatus(chosen) + "\nОкончание торгов: " + chosen.Ends, 110, 21);
            if (chosen.Status == AuctionLotState.PendingCollection)
                U.Row(actions, font, string.IsNullOrEmpty(chosen.StorageDeadline) ? "Срок хранения указан в предупреждении мира." : "Срок хранения: " + chosen.StorageDeadline, 76, 20);
            if (chosen.Status == AuctionLotState.Active)
            {
                if (chosen.Kind == AuctionLotKind.Bidding)
                {
                    U.Row(actions, font, "Текущая ставка: " + U.Money(chosen.Bid) + (string.IsNullOrEmpty(chosen.MinimumBid) ? "" : "\nМинимальная следующая: " + chosen.MinimumBid), 86);
                    if (!string.IsNullOrEmpty(chosen.HeldForThisLot)) U.Row(actions, font, "Ваше удержание в этом лоте: " + chosen.HeldForThisLot, 72);
                    U.Input(actions, font, "bid-amount", bid, value => { bid = value; Invalidate(); ValidateBid(); }, allowed: !IsPending);
                    validation = U.Row(actions, font, "", 78, 20);
                    primary = U.Button(actions, font, "bid-review", "Проверить ставку", () =>
                    {
                        if (!CanBid(out int amount)) return;
                        Stage(new AuctionIntent(0, AuctionIntentKind.Bid, model.Revision, chosen.Id, chosen.Version, amount), chosen.Title + "\nСтавка: " + U.Money(amount) + "\nУдержание и шаг проверяет сервер. При достижении выкупа применяется его цена; лишнее не удерживается.");
                    }); ValidateBid();
                }
                int price = chosen.Kind == AuctionLotKind.FixedPrice ? chosen.Initial : chosen.Buyout;
                U.Button(actions, font, "buy-review", "Проверить покупку · " + U.Money(price), () =>
                { if (!Allowed(chosen.BuyPermission) || chosen.Own || price <= 0) return; Stage(new AuctionIntent(0, AuctionIntentKind.Buy, model.Revision, chosen.Id, chosen.Version), chosen.Title + "\nЦена: " + U.Money(price) + "\nВаше удержание в этом лоте учитывается сервером; повторной полной оплаты нет. Вещь перейдёт в ожидание выдачи."); }, !chosen.Own && price > 0 && Allowed(chosen.BuyPermission));
                Permission(actions, chosen.BuyPermission);
                if (chosen.Own) U.Row(actions, font, "Собственный лот нельзя покупать или выкупать.", 72, 19);
                else if (price <= 0) U.Row(actions, font, "Мгновенный выкуп не предусмотрен.", 66, 19);
                if (chosen.Own)
                {
                    U.Button(actions, font, "cancel-review", "Проверить отмену лота", () =>
                    { if (!Allowed(chosen.CancelPermission)) return; Stage(new AuctionIntent(0, AuctionIntentKind.Cancel, model.Revision, chosen.Id, chosen.Version), "Отменить «" + chosen.Title + "»? Сервер проверит отсутствие ставок/продажи. Плата возвращается только после подтверждённой отмены, предмет ожидает выдачи."); }, Allowed(chosen.CancelPermission)); Permission(actions, chosen.CancelPermission);
                }
            }
            if (chosen.Status == AuctionLotState.PendingCollection && chosen.Recipient)
            {
                U.Button(actions, font, "collect-review", "Проверить получение вещи", () =>
                { if (!Allowed(chosen.CollectPermission)) return; Stage(new AuctionIntent(0, AuctionIntentKind.Collect, model.Revision, chosen.Id, chosen.Version), "Получить «" + chosen.Title + "» в инвентарь? При нехватке вместимости вещь останется в ожидании, срок хранения продолжится."); }, Allowed(chosen.CollectPermission)); Permission(actions, chosen.CollectPermission);
            }
        }
        void Listing(Transform content, Transform actions)
        {
            U.Row(content, font, "ВАШИ ВЕЩИ", 46, 25, true);
            foreach (var item in model.OwnItems ?? Array.Empty<AuctionListingItemSnapshot>())
            {
                if (item == null) continue; var captured = item;
                U.Button(content, font, "listing-item:" + item.Id, (itemId == item.Id ? "• " : "") + item.Name + "\n" + item.Condition, () => { itemId = captured.Id; EditListing(); Render(); }, !IsPending, 82);
            }
            U.Row(actions, font, "УСЛОВИЯ ВЫСТАВЛЕНИЯ", 46, 25, true);
            U.Button(actions, font, "listing-kind", listingKind == AuctionLotKind.FixedPrice ? "Фиксированная цена" : "Торги со ставками", () => { listingKind = listingKind == AuctionLotKind.FixedPrice ? AuctionLotKind.Bidding : AuctionLotKind.FixedPrice; EditListing(); Render(); }, !IsPending);
            U.Row(actions, font, listingKind == AuctionLotKind.FixedPrice ? "Цена, ₽" : "Начальная цена, ₽", 34, 19);
            U.Input(actions, font, "initial", initial, value => { initial = value; EditListing(); ValidateDraft(); }, allowed: !IsPending);
            if (listingKind == AuctionLotKind.Bidding)
            { U.Row(actions, font, "Выкуп, ₽ · 0 без выкупа", 34, 19); U.Input(actions, font, "buyout", buyout, value => { buyout = value; EditListing(); ValidateDraft(); }, allowed: !IsPending); }
            U.Button(actions, font, "duration", "Срок: " + duration / 3600 + " ч", () => { duration = duration == 86400 ? 172800 : duration == 172800 ? 259200 : 86400; EditListing(); Render(); }, !IsPending);
            validation = U.Row(actions, font, "", 90, 20);
            primary = U.Button(actions, font, "listing-review", "Запросить условия и плату", () =>
            {
                if (!TryDraft(out var draft, out _)) return;
                reviewId = checked(++nextId); requestedDraft = draft; terms = null; Render(); ListingReviewRequested?.Invoke(reviewId, draft);
            }); ValidateDraft();
            if (terms != null && !terms.Authoritative) termsControls.Add(U.Row(actions, font, Reason(terms.Confirm), 95, 20).gameObject);
            if (terms != null && terms.Authoritative && TryDraft(out var current, out _) && current.Same(approvedDraft))
            {
                termsControls.Add(U.Row(actions, font, "Плата сейчас: " + U.Money(terms.Fee) + "\nКомиссия продажи: " + terms.SaleCommission + "\n" + terms.Terms, 145, 22, true).gameObject);
                termsControls.Add(U.Button(actions, font, "listing-stage", "Проверить выставление", () =>
                {
                    if (terms == null || !terms.Authoritative || !Allowed(terms.Confirm) || !TryDraft(out var draft, out _) || !draft.Same(approvedDraft)) return;
                    Stage(new AuctionIntent(0, AuctionIntentKind.List, model.Revision, itemId: draft.ItemId, lotKind: draft.Kind, initial: draft.Initial, buyout: draft.Buyout, duration: draft.DurationSeconds), "Вещь немедленно перейдёт в аукционное хранение.\nПлата за выставление: " + U.Money(terms.Fee) + "\nПри окончании без продажи плата не возвращается. " + terms.SaleCommission);
                }, Allowed(terms.Confirm)).gameObject); Permission(actions, terms.Confirm);
            }
        }
        bool TryDraft(out AuctionListingDraft draft, out string reason)
        {
            draft = default;
            AuctionListingItemSnapshot item = null; foreach (var row in model.OwnItems ?? Array.Empty<AuctionListingItemSnapshot>()) if (row != null && row.Id == itemId) item = row;
            if (item == null) { reason = "Выберите собственную вещь."; return false; }
            if (!Allowed(item.List)) { reason = Reason(item.List); return false; }
            int instant = 0;
            if (!U.Positive(initial, out int price) || listingKind == AuctionLotKind.Bidding && (!int.TryParse(buyout, NumberStyles.None, CultureInfo.InvariantCulture, out instant) || instant < 0 || instant > 0 && instant < price))
            { reason = "Нужна положительная цена; выкуп равен нулю или не ниже начальной цены."; return false; }
            draft = new AuctionListingDraft(model.Revision, item.Id, listingKind, price, listingKind == AuctionLotKind.FixedPrice ? price : instant, duration);
            reason = terms == null ? "До выставления получите актуальный расчёт платы." : "Условия должны совпадать с выбранной вещью, ценой и сроком."; return true;
        }
        void ValidateDraft() { bool valid = TryDraft(out _, out string reason); if (primary != null) primary.interactable = valid && reviewId == 0 && ListingReviewRequested != null; if (validation != null) validation.text = ListingReviewRequested == null ? "Расчёт платы сейчас недоступен. Попробуйте позже." : reviewId != 0 ? "Ожидаем актуальные условия…" : reason; }
        bool CanBid(out int amount) { amount = 0; var lot = Lot(); return lot != null && lot.Status == AuctionLotState.Active && lot.Kind == AuctionLotKind.Bidding && !lot.Own && Allowed(lot.BidPermission) && U.Positive(bid, out amount); }
        void ValidateBid() { bool valid = CanBid(out _); var lot = Lot(); if (primary != null) primary.interactable = valid; if (validation != null) validation.text = valid ? "Перед отправкой проверьте сумму ставки." : lot?.Own == true ? "Ставка на собственный лот запрещена." : lot != null && !Allowed(lot.BidPermission) ? Reason(lot.BidPermission) : "Введите целую положительную сумму ставки."; }
        void Stage(AuctionIntent intent, string text) { if (IsPending || !U.Writable(model.State)) return; proposal = intent; summary = text; Render(); }
        void Commit()
        {
            if (!proposal.HasValue || IsPending || !U.Writable(model.State)) return;
            var p = proposal.Value; pendingId = checked(++nextId); var intent = new AuctionIntent(pendingId, p.Kind, p.Revision, p.LotId, p.LotVersion, p.Amount, p.ItemId, p.LotKind, p.Initial, p.Buyout, p.DurationSeconds); proposal = null; terms = null; Render(); Requested?.Invoke(intent);
        }
        void Invalidate() { proposal = null; summary = ""; foreach (var control in reviewControls) if (control != null) control.SetActive(false); reviewControls.Clear(); }
        void EditListing() { reviewId = 0; terms = null; Invalidate(); foreach (var control in termsControls) if (control != null) control.SetActive(false); termsControls.Clear(); }
        AuctionLotSnapshot Lot() { foreach (var lot in model.Lots ?? Array.Empty<AuctionLotSnapshot>()) if (lot != null && lot.Id == selected) return lot; return null; }
        bool Allowed(UiPermissionSnapshot policy) => !IsPending && U.Writable(model.State) && policy != null && policy.Allowed;
        string Reason(UiPermissionSnapshot policy) => IsPending ? "Дождитесь ответа мира." : !U.Writable(model.State) ? U.Status(model.State) : string.IsNullOrEmpty(policy?.Reason) ? "Действие недоступно по текущим условиям." : policy.Reason;
        void Permission(Transform parent, UiPermissionSnapshot policy) { if (!Allowed(policy)) U.Row(parent, font, Reason(policy), 78, 19); }
        static string LotStatus(AuctionLotSnapshot lot) => new[] { "Активен", "Ожидает выдачи", "Выдан", "Удалён" }[(int)lot.Status];
        void RequireReady() { if (frame == null) throw new InvalidOperationException("Initialize auction first."); }
    }
}
