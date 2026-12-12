using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using U = DevGame.Presentation.DraftUi;

namespace DevGame.Presentation
{
    public enum FacilitySubjectKind { Bunker, Equipment, Travel, Registrar }
    [Serializable] public sealed class FacilityActionSnapshot
    {
        // Ключ адаптера связывает точные action/args текущего контекста. Не серверная команда и не доверенное право.
        public string ContextKey = "", Title = "", Description = "";
        public bool RequiresQuote = true, AuthoritativeFree;
        public UiPermissionSnapshot Permission = new UiPermissionSnapshot();
    }
    [Serializable] public sealed class FacilitySubjectSnapshot
    {
        public string Id = "", Title = "", Status = "", Description = "";
        public FacilitySubjectKind Kind;
        public FacilityActionSnapshot[] Actions = Array.Empty<FacilityActionSnapshot>();
    }
    [Serializable] public sealed class FacilitiesSnapshot
    {
        public ViewState State = ViewState.Loading;
        public string Revision = "", Message = "";
        public bool HasMore;
        public FacilitySubjectSnapshot[] Subjects = Array.Empty<FacilitySubjectSnapshot>();
    }
    [Serializable] public sealed class FacilityOfferSnapshot
    {
        public string ContextKey = "", Title = "", Token = "";
        public string[] Terms = Array.Empty<string>();
        public long Personal, Treasury, Total;
        public bool UsesTreasury;
        public UiPermissionSnapshot Confirm = new UiPermissionSnapshot();
    }
    public enum FacilityIntentKind { Quote, Confirm, ExecuteFree }
    public readonly struct FacilityIntent
    {
        public readonly long LocalRequestId;
        public readonly FacilityIntentKind Kind;
        public readonly string Revision, ContextKey, Token;
        public FacilityIntent(long id, FacilityIntentKind kind, string revision, string context, string token = "")
        { LocalRequestId = id; Kind = kind; Revision = revision; ContextKey = context; Token = token; }
    }
    public sealed class FacilitiesPresentation : MonoBehaviour
    {
        public event Action<FacilityIntent> Requested;
        public event Action CloseRequested, RefreshRequested;
        public event Action<bool> ModalChanged;
        public bool IsOpen => frame != null && frame.Root.gameObject.activeSelf;
        public bool IsPending => pendingId != 0;
        U.Frame frame; TMP_FontAsset font; FacilitiesSnapshot model = new FacilitiesSnapshot();
        string subjectId = "", context = "", requestedContext = "";
        long nextId, pendingId; FacilityIntentKind pendingKind;
        FacilityOfferSnapshot offer; bool freeReview;
        public void Initialize(RectTransform canvas, TMP_FontAsset cyrillicFont)
        { if (frame != null) throw new InvalidOperationException("Facilities already initialized."); font = cyrillicFont; frame = U.Window(canvas, font, "Facilities", "БУНКЕР  /  ОСНАЩЕНИЕ И УСЛУГИ", () => CloseRequested?.Invoke()); Render(); }
        public void Show(FacilitiesSnapshot snapshot)
        { Apply(snapshot); frame.Root.gameObject.SetActive(true); ModalChanged?.Invoke(true); PresentationNavigation.SelectFirst(frame.Root); }
        public void Apply(FacilitiesSnapshot snapshot)
        { RequireReady(); if (snapshot == null) throw new ArgumentNullException(nameof(snapshot)); model = snapshot.State == ViewState.Denied ? new FacilitiesSnapshot { State = ViewState.Denied, Message = snapshot.Message, Revision = snapshot.Revision } : snapshot; offer = null; freeReview = false; Render(); }
        public bool Resolve(long id, FacilitiesSnapshot snapshot, FacilityOfferSnapshot result = null)
        {
            RequireReady(); if (snapshot == null) throw new ArgumentNullException(nameof(snapshot)); if (pendingId == 0 || pendingId != id) return false;
            var kind = pendingKind; var source = requestedContext; pendingId = 0; Apply(snapshot);
            if (kind == FacilityIntentKind.Quote && ValidOffer(result) && result.ContextKey == source && context == source && FindAction()?.ContextKey == source && Allowed(FindAction()?.Permission) && U.Writable(model.State))
            { offer = result; Render(); }
            return true;
        }
        public void Close() { RequireReady(); frame.Root.gameObject.SetActive(false); ModalChanged?.Invoke(false); }
        void OnDisable() { if (frame != null) Close(); }
        void Render()
        {
            var previous = PresentationNavigation.Capture(frame.Root);
            var nav = U.List(frame.Left); var content = U.List(frame.Center); var actions = U.List(frame.Right);
            U.Row(nav, font, "ВАШИ ПОМЕЩЕНИЯ И УСЛУГИ", 72, 25, true);
            foreach (var subject in model.Subjects ?? Array.Empty<FacilitySubjectSnapshot>())
            {
                if (subject == null) continue; var captured = subject;
                U.Button(nav, font, "subject:" + subject.Id, (subjectId == subject.Id ? "• " : "") + subject.Title + "\n" + subject.Status, () => { if (IsPending) return; subjectId = captured.Id; context = ""; offer = null; freeReview = false; Render(); }, !IsPending, 92);
            }
            if (model.HasMore) U.Row(nav, font, "Показана часть доступных объектов.", 76, 19, true);
            var current = FindSubject();
            if (current == null) U.Row(content, font, "Выберите помещение, оснащение или услугу проводника. Сохранённая собственность сама по себе не даёт доступа к содержимому.", 140, 23);
            else
            {
                U.Row(content, font, current.Title, 74, 28, true); U.Row(content, font, current.Status, 74, 22); U.Row(content, font, current.Description, 120, 21);
                foreach (var item in current.Actions ?? Array.Empty<FacilityActionSnapshot>())
                {
                    if (item == null) continue; var selected = item;
                    U.Button(content, font, "service:" + item.ContextKey, (context == item.ContextKey ? "• " : "") + item.Title, () => { if (IsPending) return; context = selected.ContextKey; offer = null; freeReview = false; Render(); }, !IsPending);
                }
            }
            var chosen = FindAction();
            if (chosen != null)
            {
                U.Row(actions, font, chosen.Title, 72, 27, true); U.Row(actions, font, chosen.Description, 110);
                if (!Allowed(chosen.Permission)) U.Row(actions, font, Reason(chosen.Permission), 86, 20);
                if (chosen.RequiresQuote)
                {
                    U.Button(actions, font, "service-quote", "Получить условия и полную стоимость", () => Send(FacilityIntentKind.Quote), Allowed(chosen.Permission));
                    if (offer != null)
                    {
                        U.Row(actions, font, offer.Title, 68, 26, true);
                        foreach (var term in offer.Terms ?? Array.Empty<string>()) U.Row(actions, font, "• " + term, 58, 21);
                        U.Row(actions, font, "Из личных средств: " + U.Money(offer.Personal) + "\nИз казны: " + U.Money(offer.Treasury) + "\nВсего: " + U.Money(offer.Total), 125, 25, true);
                        U.Button(actions, font, "service-confirm", "Подтверждаю услугу и оплату", () => Send(FacilityIntentKind.Confirm), Allowed(offer.Confirm));
                        if (!Allowed(offer.Confirm)) U.Row(actions, font, Reason(offer.Confirm), 82, 19);
                    }
                }
                else
                {
                    U.Row(actions, font, chosen.AuthoritativeFree ? "Без оплаты. Проверьте действие и текущие условия доступа." : "Условия оплаты ещё не подтверждены. Выполнение недоступно.", 96, 21);
                    U.Button(actions, font, "free-review", "Проверить действие", () => { if (!chosen.AuthoritativeFree || !Allowed(chosen.Permission)) return; freeReview = true; Render(); }, chosen.AuthoritativeFree && Allowed(chosen.Permission));
                    if (freeReview) U.Button(actions, font, "free-confirm", "Подтверждаю: " + chosen.Title, () => Send(FacilityIntentKind.ExecuteFree), chosen.AuthoritativeFree && Allowed(chosen.Permission));
                }
            }
            U.Button(nav, font, "refresh", "Обновить сведения", () => RefreshRequested?.Invoke(), !IsPending);
            frame.Footer.text = U.Status(model.State) + "   " + model.Message + (IsPending ? "   Ожидаем ответ мира…" : "");
            PresentationNavigation.Restore(frame.Root, previous);
        }
        void Send(FacilityIntentKind kind)
        {
            var action = FindAction(); if (action == null || !Allowed(action.Permission)) return;
            if (kind == FacilityIntentKind.Confirm && (!ValidOffer(offer) || offer.ContextKey != context || !Allowed(offer.Confirm))) return;
            if (kind == FacilityIntentKind.ExecuteFree && (action.RequiresQuote || !action.AuthoritativeFree || !freeReview)) return;
            if (kind == FacilityIntentKind.Quote && !action.RequiresQuote) return;
            string token = kind == FacilityIntentKind.Confirm ? offer.Token : "";
            pendingId = checked(++nextId); pendingKind = kind; requestedContext = context;
            var intent = new FacilityIntent(pendingId, kind, model.Revision, context, token); offer = null; freeReview = false; Render(); Requested?.Invoke(intent);
        }
        FacilitySubjectSnapshot FindSubject() { foreach (var value in model.Subjects ?? Array.Empty<FacilitySubjectSnapshot>()) if (value != null && value.Id == subjectId) return value; return null; }
        FacilityActionSnapshot FindAction() { foreach (var value in FindSubject()?.Actions ?? Array.Empty<FacilityActionSnapshot>()) if (value != null && value.ContextKey == context) return value; return null; }
        static bool ValidOffer(FacilityOfferSnapshot value) => value != null && !string.IsNullOrWhiteSpace(value.ContextKey) && !string.IsNullOrWhiteSpace(value.Title) && !string.IsNullOrWhiteSpace(value.Token) && value.Terms != null && value.Personal >= 0 && value.Treasury >= 0 && value.Total >= value.Personal && value.Total - value.Personal == value.Treasury && value.UsesTreasury == (value.Treasury > 0);
        bool Allowed(UiPermissionSnapshot policy) => !IsPending && U.Writable(model.State) && policy != null && policy.Allowed;
        string Reason(UiPermissionSnapshot policy) => IsPending ? "Дождитесь ответа мира." : !U.Writable(model.State) ? U.Status(model.State) : string.IsNullOrEmpty(policy?.Reason) ? "Нет подтверждённого доступа или актуальных условий." : policy.Reason;
        void RequireReady() { if (frame == null) throw new InvalidOperationException("Initialize facilities first."); }
    }
}
