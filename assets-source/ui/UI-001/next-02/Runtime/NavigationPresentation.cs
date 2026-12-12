using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using T = DevGame.Presentation.PresentationTheme;
using U = DevGame.Presentation.DraftUi;

namespace DevGame.Presentation
{
    public sealed class NavigationPresentation : MonoBehaviour
    {
        public event Action<NavigationIntent> Requested;
        public event Action<CompassTargetSelection> CompassTargetSelected;
        public event Action CloseRequested, RefreshRequested;
        public event Action<bool> ModalChanged, MiniMapPreferenceRequested;
        public bool IsOpen => frame != null && frame.Root.gameObject.activeSelf;
        public bool IsPending => pendingId != 0;
        U.Frame frame; TMP_FontAsset font; MapGraphic map;
        NavigationSnapshot model = new NavigationSnapshot();
        string markId = "", caption = "", x = "0", z = "0";
        bool group, destination, draftFromGroup, positionsExpired, miniMap;
        long pendingId, nextId;
        MapMarkerSnapshot selectedTarget;
        TextMeshProUGUI validation; Button save;

        public void Initialize(RectTransform canvas, TMP_FontAsset cyrillicFont)
        { if (frame != null) throw new InvalidOperationException("Map already initialized."); font = cyrillicFont; frame = U.Window(canvas, font, "Navigation", "КАРТА  /  ОРИЕНТИРОВАНИЕ", () => CloseRequested?.Invoke()); Render(); }
        public void Show(NavigationSnapshot snapshot)
        { Apply(snapshot); frame.Root.gameObject.SetActive(true); ModalChanged?.Invoke(true); PresentationNavigation.SelectFirst(frame.Root); }
        public void Apply(NavigationSnapshot snapshot)
        {
            RequireReady(); if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            if (draftFromGroup && (!snapshot.GroupAccess || snapshot.GroupScope != model.GroupScope)) ClearDraft();
            string previousTarget = selectedTarget?.Id; var previousKind = selectedTarget?.Kind;
            model = snapshot.State == ViewState.Denied ? new NavigationSnapshot { State = ViewState.Denied, Message = snapshot.Message, Revision = snapshot.Revision } : snapshot;
            selectedTarget = null;
            foreach (var row in model.Markers ?? Array.Empty<MapMarkerSnapshot>())
                if (row != null && row.Id == previousTarget && row.Kind == previousKind) { selectedTarget = row; break; }
            miniMap = model.MiniMapVisible; positionsExpired = !FreshPositions(); Render();
        }
        public bool Resolve(long localRequestId, NavigationSnapshot snapshot)
        { RequireReady(); if (snapshot == null) throw new ArgumentNullException(nameof(snapshot)); if (pendingId == 0 || pendingId != localRequestId) return false; pendingId = 0; Apply(snapshot); return true; }
        public void Close() { RequireReady(); frame.Root.gameObject.SetActive(false); ModalChanged?.Invoke(false); }
        void OnDisable() { if (frame != null) Close(); }
        void Update()
        {
            if (frame == null || positionsExpired || FreshPositions()) return;
            positionsExpired = true;
            if (draftFromGroup) ClearDraft();
            Render(); // Убираем просроченные позиции и подписи даже без нового snapshot.
        }
        void Render()
        {
            var previous = PresentationNavigation.Capture(frame.Root);
            var nav = U.List(frame.Left); var editor = U.List(frame.Right); U.List(frame.Center);
            // Карта использует собственный viewport вместо списка; подписи находятся в доступном списке слева.
            for (int i = frame.Center.childCount - 1; i >= 0; i--) { var old = frame.Center.GetChild(i); old.gameObject.SetActive(false); Destroy(old.gameObject); }
            var viewport = T.Rect("MapViewport", frame.Center, Vector2.zero, Vector2.one, new Vector2(12, 12), new Vector2(12, 12));
            T.Panel(viewport, new Color(.075f, .095f, .09f)); viewport.gameObject.AddComponent<RectMask2D>();
            var graphic = T.Rect("KnownMap", viewport, Vector2.zero, Vector2.one);
            if (BoundsValid()) { var fit = graphic.gameObject.AddComponent<AspectRatioFitter>(); fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent; fit.aspectRatio = (model.MaxX - model.MinX) / (model.MaxZ - model.MinZ); }
            map = graphic.gameObject.AddComponent<MapGraphic>(); map.Apply(model);
            map.Picked += point => { if (IsPending) return; x = Coordinate(point.x); z = Coordinate(point.y); Render(); };
            U.Row(nav, font, "ИЗВЕСТНАЯ КАРТА", 48, 25, true);
            U.Row(nav, font, "Север сверху. Нажатие выбирает координату, не сохраняет заметку.", 85, 19);
            U.Button(nav, font, "minimap", miniMap ? "Скрыть миникарту и азимут" : "Показывать миникарту и азимут", () => { miniMap = !miniMap; MiniMapPreferenceRequested?.Invoke(miniMap); Render(); });
            if (!BoundsValid()) U.Row(nav, font, "Карта пока недоступна. Обновите сведения.", 75, 20, true);
            if (!FreshPositions()) U.Row(nav, font, "Текущие позиции недоступны или устарели. Старые координаты участников скрыты.", 105, 20, true);
            U.Row(nav, font, model.PositionStatus, 55, 19);
            foreach (var marker in model.Markers ?? Array.Empty<MapMarkerSnapshot>())
            {
                if (!map.Visible(marker)) continue; var current = marker;
                U.Button(nav, font, "marker:" + marker.Kind + ":" + marker.Id, marker.Caption + (marker.Destination ? " · назначение" : "") + "\n" + MarkerKind(marker.Kind), () => Select(current), true, 82);
            }
            if (model.HasMore) U.Row(nav, font, "Показана часть доступных отметок.", 78, 19, true);
            if (selectedTarget != null && map.Visible(selectedTarget))
                U.Button(editor, font, "compass-select", "Взять выбранную отметку на компас", () => { if (selectedTarget != null && map.Visible(selectedTarget)) CompassTargetSelected?.Invoke(new CompassTargetSelection(selectedTarget, model.GroupScope)); });
            U.Row(editor, font, "ЗАМЕТКА", 48, 25, true);
            U.Input(editor, font, "note-text", caption, value => { caption = value; Validate(); }, integer: false, allowed: !IsPending, maximumLength: 160);
            U.Row(editor, font, "Координата X", 32, 19); U.Input(editor, font, "note-x", x, value => { x = value; Validate(); }, integer: false, allowed: !IsPending, maximumLength: 16);
            U.Row(editor, font, "Координата Z", 32, 19); U.Input(editor, font, "note-z", z, value => { z = value; Validate(); }, integer: false, allowed: !IsPending, maximumLength: 16);
            U.Button(editor, font, "own-position", "Использовать моё место", () => { if (!FreshPositions() || !model.HasOwnPosition) return; x = Coordinate(model.OwnX); z = Coordinate(model.OwnZ); Render(); }, !IsPending && FreshPositions() && model.HasOwnPosition);
            U.Button(editor, font, "note-group", group ? "Тип: групповая метка" : "Тип: личная заметка", () => { group = !group; markId = ""; Render(); }, !IsPending && model.GroupAccess);
            U.Button(editor, font, "note-destination", destination ? "Цель компаса: да" : "Цель компаса: нет", () => { destination = !destination; Render(); }, !IsPending);
            validation = U.Row(editor, font, "", 88, 20);
            save = U.Button(editor, font, "note-save", IsPending ? "Ожидаем ответ…" : "Сохранить заметку", Save); Validate();
            var existing = FindMark();
            if (existing != null)
            {
                U.Button(editor, font, "note-delete", "Удалить выбранную отметку", () => { var row = FindMark(); if (row == null || !Allowed(row.Delete)) return; Emit(new NavigationIntent(NewId(), group ? NavigationIntentKind.DeleteGroupMark : NavigationIntentKind.DeletePersonalNote, model.Revision, row.Id, "", row.X, row.Z, false, model.GroupScope)); }, Allowed(existing.Delete));
                if (!Allowed(existing.Delete)) U.Row(editor, font, Reason(existing.Delete), 68, 19);
            }
            U.Button(editor, font, "note-new", "Новая личная заметка", () => { ClearDraft(); Render(); }, !IsPending);
            U.Button(editor, font, "refresh", "Обновить сведения", () => RefreshRequested?.Invoke(), !IsPending);
            frame.Footer.text = U.Status(model.State) + "   " + model.Message + (IsPending ? "   Ожидаем ответ мира…" : "");
            PresentationNavigation.Restore(frame.Root, previous);
        }
        void Select(MapMarkerSnapshot row)
        {
            if (IsPending) return;
            selectedTarget = row; group = row.Kind == MapMarkerKind.GroupMark; draftFromGroup = group || row.Kind == MapMarkerKind.GroupMember;
            markId = row.Kind == MapMarkerKind.PersonalNote || group ? row.Id : "";
            caption = row.Caption; x = Coordinate(row.X); z = Coordinate(row.Z); destination = row.Destination; Render();
        }
        void Save()
        {
            if (!CanSave(out var px, out var pz, out _)) return;
            Emit(new NavigationIntent(NewId(), group ? NavigationIntentKind.SaveGroupMark : NavigationIntentKind.SavePersonalNote, model.Revision, markId, caption.Trim(), px, pz, destination, model.GroupScope));
        }
        bool CanSave(out float px, out float pz, out string reason)
        {
            px = pz = 0;
            if (!Allowed(group ? model.SaveGroup : model.SavePersonal) || group && !model.GroupAccess) { reason = Reason(group ? model.SaveGroup : model.SavePersonal); return false; }
            if (string.IsNullOrWhiteSpace(caption)) { reason = "Введите текст заметки."; return false; }
            if (!BoundsValid() || !Parse(x, out px) || !Parse(z, out pz) || px < model.MinX || px > model.MaxX || pz < model.MinZ || pz > model.MaxZ) { reason = "Укажите конечные координаты внутри границ карты."; return false; }
            var existing = FindMark(); if (!string.IsNullOrEmpty(markId) && (existing == null || !Allowed(existing.Save))) { reason = existing == null ? "Выбранная заметка больше недоступна. Создайте новую." : Reason(existing.Save); return false; }
            reason = "Назначение задаёт направление и расстояние, без автоматического маршрута."; return true;
        }
        void Validate() { bool allowed = CanSave(out _, out _, out string reason); if (save != null) save.interactable = allowed; if (validation != null) validation.text = reason; }
        MapMarkerSnapshot FindMark() { foreach (var row in model.Markers ?? Array.Empty<MapMarkerSnapshot>()) if (row != null && row.Id == markId && row.Kind == (group ? MapMarkerKind.GroupMark : MapMarkerKind.PersonalNote) && (!group || model.GroupAccess)) return row; return null; }
        bool FreshPositions() => U.Writable(model.State) && model.PositionsFresh && MapGraphic.Finite(model.PositionsValidUntilUnscaledTime) && Time.unscaledTime <= model.PositionsValidUntilUnscaledTime;
        bool BoundsValid() => MapGraphic.Finite(model.MinX) && MapGraphic.Finite(model.MaxX) && MapGraphic.Finite(model.MinZ) && MapGraphic.Finite(model.MaxZ) && model.MaxX > model.MinX && model.MaxZ > model.MinZ;
        bool Allowed(UiPermissionSnapshot policy) => !IsPending && U.Writable(model.State) && policy != null && policy.Allowed;
        string Reason(UiPermissionSnapshot policy) => IsPending ? "Дождитесь ответа мира." : !U.Writable(model.State) ? U.Status(model.State) : string.IsNullOrEmpty(policy?.Reason) ? "Действие недоступно по текущим правам." : policy.Reason;
        static bool Parse(string value, out float number) => float.TryParse((value ?? "").Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out number) && MapGraphic.Finite(number);
        static string Coordinate(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);
        static string MarkerKind(MapMarkerKind kind) => new[] { "Открытое место", "Личная заметка", "Метка группы", "Участник группы" }[(int)kind];
        void ClearDraft() { selectedTarget = null; markId = caption = ""; group = destination = draftFromGroup = false; x = z = "0"; }
        long NewId() => checked(++nextId);
        void Emit(NavigationIntent intent) { pendingId = intent.LocalRequestId; Render(); Requested?.Invoke(intent); }
        void RequireReady() { if (frame == null) throw new InvalidOperationException("Initialize navigation first."); }
    }
}
