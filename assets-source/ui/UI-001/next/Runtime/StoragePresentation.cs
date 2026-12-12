using System;
using TMPro;
using UnityEngine;
using U = DevGame.Presentation.DraftUi;

namespace DevGame.Presentation
{
    public sealed class StoragePresentation : MonoBehaviour
    {
        public event Action<StorageIntent> Requested;
        public event Action CloseRequested, RefreshRequested;
        public event Action<bool> ModalChanged;
        public bool IsOpen => frame != null && frame.Root.gameObject.activeSelf;
        public bool IsPending => pendingId != 0;
        U.Frame frame;
        TMP_FontAsset font;
        StorageSnapshot model = new StorageSnapshot();
        string containerId = "", ownItemId = "", storedItemId = "", reviewText = "";
        bool firstPersonal;
        StorageIntent? proposal;
        long nextId, pendingId;

        public void Initialize(RectTransform canvas, TMP_FontAsset cyrillicFont)
        {
            if (frame != null) throw new InvalidOperationException("Storage already initialized.");
            font = cyrillicFont; frame = U.Window(canvas, font, "Storage", "ХРАНЕНИЕ  /  ПЕРЕДАЧА ИМУЩЕСТВА", () => CloseRequested?.Invoke()); Render();
        }
        public void Show(StorageSnapshot snapshot)
        { Apply(snapshot); frame.Root.gameObject.SetActive(true); ModalChanged?.Invoke(true); PresentationNavigation.SelectFirst(frame.Root); }
        public void Apply(StorageSnapshot snapshot)
        {
            RequireReady(); if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            model = snapshot.State == ViewState.Denied ? new StorageSnapshot { State = ViewState.Denied, Message = snapshot.Message, Revision = snapshot.Revision } : snapshot;
            proposal = null; reviewText = "";
            if (Container() == null) { containerId = ""; storedItemId = ""; }
            // CanRead=false уничтожает прежнее содержимое представления даже при прежнем ID контейнера.
            if (Container()?.CanRead != true) storedItemId = "";
            if (!Allowed(model.FirstPersonalDeposit)) firstPersonal = false;
            Render();
        }
        public bool Resolve(long localRequestId, StorageSnapshot snapshot)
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
            var nav = U.List(frame.Left); var own = U.List(frame.Center); var stored = U.List(frame.Right);
            U.Row(nav, font, "ХРАНИЛИЩА", 48, 25, true);
            foreach (var container in model.Containers ?? Array.Empty<StorageContainerSnapshot>())
            {
                if (container == null) continue; var captured = container;
                string subtitle = container.CanRead ? U.Weight(container.WeightGrams) + " / " + U.Weight(container.CapacityGrams) : "Доступ ограничен";
                U.Button(nav, font, "container:" + container.Id, (!firstPersonal && containerId == container.Id ? "• " : "") + container.Title + "\n" + subtitle, () => { containerId = captured.Id; firstPersonal = false; storedItemId = ""; proposal = null; Render(); }, true, 90);
            }
            U.Button(nav, font, "first-personal", (firstPersonal ? "• " : "") + "Первое внесение\nЛичное хранилище", () => { firstPersonal = true; containerId = storedItemId = ""; proposal = null; Render(); }, true, 84);
            if (model.HasMore) U.Row(nav, font, "Показана часть доступных хранилищ.", 82, 19, true);
            U.Row(nav, font, "Склад группировки требует отдельного права и физической точки. Шкаф бункера доступен текущим участникам по своим условиям. Удалённой передачи нет.", 165, 19);
            U.Row(own, font, "ВАШ ИНВЕНТАРЬ", 48, 25, true);
            foreach (var item in model.OwnItems ?? Array.Empty<ItemSnapshot>())
            {
                if (item == null) continue; var captured = item;
                U.Button(own, font, "own-item:" + item.Id, (ownItemId == item.Id ? "• " : "") + item.Name + " ×" + item.Quantity + "\n" + U.Weight(item.WeightGrams) + " · " + item.Location, () => { ownItemId = captured.Id; proposal = null; Render(); }, !IsPending, 82);
            }
            if ((model.OwnItems?.Length ?? 0) == 0) U.Row(own, font, "Список собственных вещей пуст или ещё не загружен.", 92);
            if (firstPersonal) RenderFirst(own, stored);
            else RenderContainer(own, stored);
            if (proposal.HasValue)
            {
                U.Row(stored, font, "ПРОВЕРЬТЕ ПЕРЕДАЧУ", 48, 25, true);
                U.Row(stored, font, reviewText, 140, 22);
                U.Button(stored, font, "transfer-confirm", "Подтверждаю передачу целиком", Commit, !IsPending && U.Writable(model.State));
                U.Button(stored, font, "transfer-cancel", "Отменить выбор", () => { proposal = null; Render(); });
            }
            U.Button(nav, font, "refresh", "Обновить сведения", () => RefreshRequested?.Invoke(), !IsPending);
            frame.Footer.text = U.Status(model.State) + "   " + model.Message + (IsPending ? "   Ожидаем ответ мира…" : "");
            PresentationNavigation.Restore(frame.Root, saved);
        }
        void RenderFirst(Transform own, Transform details)
        {
            U.Row(details, font, "ЛИЧНОЕ ХРАНЕНИЕ", 48, 25, true);
            U.Row(details, font, "Первое внесение у физической точки создаст одно личное хранилище. Другие точки этого сервера открывают то же содержимое.", 120);
            U.Row(details, font, model.FirstPersonalPointName, 60, 21);
            bool allowed = Allowed(model.FirstPersonalDeposit) && OwnItem() != null && !string.IsNullOrEmpty(model.FirstPersonalPointId);
            U.Button(own, font, "first-deposit", "Проверить первое внесение", () =>
            {
                var item = OwnItem(); if (item == null || !Allowed(model.FirstPersonalDeposit) || string.IsNullOrEmpty(model.FirstPersonalPointId)) return;
                proposal = new StorageIntent(0, StorageIntentKind.FirstPersonalDeposit, StorageContainerKind.Personal, model.Revision, "", item.Id, model.FirstPersonalPointId);
                reviewText = "Ваш инвентарь → личное хранилище\n" + item.Name + " ×" + item.Quantity + "\nТочка: " + model.FirstPersonalPointName; Render();
            }, allowed);
            if (!allowed) U.Row(details, font, OwnItem() == null ? "Выберите собственный предмет." : Reason(model.FirstPersonalDeposit), 88, 20);
        }
        void RenderContainer(Transform own, Transform contents)
        {
            var container = Container();
            if (container == null) { U.Row(contents, font, "Выберите доступное хранилище слева. Содержимое появляется только при текущем физическом доступе.", 125, 23); return; }
            U.Row(contents, font, container.Title, 74, 27, true);
            if (!container.CanRead)
            { U.Row(contents, font, string.IsNullOrEmpty(container.AccessReason) ? "Содержимое недоступно. Вернитесь к разрешённой точке и обновите сведения." : container.AccessReason, 120); return; }
            U.Row(contents, font, U.Weight(container.WeightGrams) + " / " + U.Weight(container.CapacityGrams), 46, 23);
            U.Row(contents, font, "Место доступа: " + container.AccessPointName, 65, 19);
            if (container.WeightGrams > container.CapacityGrams) U.Row(contents, font, "Перевес: вещи сохранены. Изъятие остаётся доступным по текущим правам; новое внесение проверяет сервер.", 105, 20, true);
            var ownItem = OwnItem();
            U.Button(own, font, "deposit-review", "Проверить внесение целиком", () => Stage(false), ownItem != null && Allowed(container.Deposit));
            if (!Allowed(container.Deposit)) U.Row(own, font, Reason(container.Deposit), 86, 19);
            foreach (var item in container.Items ?? Array.Empty<StoredItemSnapshot>())
            {
                if (item == null) continue; var captured = item;
                U.Button(contents, font, "stored-item:" + item.Id, (storedItemId == item.Id ? "• " : "") + item.Name + " ×" + item.Quantity, () => { storedItemId = captured.Id; proposal = null; Render(); }, !IsPending, 66);
            }
            if ((container.Items?.Length ?? 0) == 0) U.Row(contents, font, "Хранилище пусто.", 65);
            if (container.HasMore) U.Row(contents, font, "Показана часть содержимого. Это не полный список вещей.", 85, 19, true);
            var selected = StoredItem();
            U.Button(contents, font, "withdraw-review", "Проверить изъятие целиком", () => Stage(true), selected != null && Allowed(selected.Withdraw));
            if (selected != null && !Allowed(selected.Withdraw)) U.Row(contents, font, Reason(selected.Withdraw), 86, 19);
        }
        void Stage(bool withdraw)
        {
            var container = Container(); if (container == null || !container.CanRead || IsPending || !U.Writable(model.State)) return;
            string id, name; int count;
            if (withdraw)
            { var item = StoredItem(); if (item == null || !Allowed(item.Withdraw)) return; id = item.Id; name = item.Name; count = item.Quantity; }
            else
            { var item = OwnItem(); if (item == null || !Allowed(container.Deposit)) return; id = item.Id; name = item.Name; count = item.Quantity; }
            proposal = new StorageIntent(0, withdraw ? StorageIntentKind.Withdraw : StorageIntentKind.Deposit, container.Kind, model.Revision, container.Id, id, container.AccessPointId, container.BunkerId, container.EquipmentId);
            reviewText = (withdraw ? container.Title + " → ваш инвентарь" : "Ваш инвентарь → " + container.Title) + "\n" + name + " ×" + count + "\nПередаётся весь экземпляр / стопка. Новые вес и доступ проверяет сервер."; Render();
        }
        void Commit()
        {
            if (!proposal.HasValue || IsPending || !U.Writable(model.State)) return;
            var p = proposal.Value; pendingId = checked(++nextId);
            var intent = new StorageIntent(pendingId, p.Kind, p.ContainerKind, p.Revision, p.ContainerId, p.ItemId, p.PointId, p.BunkerId, p.EquipmentId);
            proposal = null; reviewText = ""; Render(); Requested?.Invoke(intent);
        }
        ItemSnapshot OwnItem() { foreach (var item in model.OwnItems ?? Array.Empty<ItemSnapshot>()) if (item != null && item.Id == ownItemId) return item; return null; }
        StoredItemSnapshot StoredItem()
        { var container = Container(); if (container?.CanRead == true) foreach (var item in container.Items ?? Array.Empty<StoredItemSnapshot>()) if (item != null && item.Id == storedItemId) return item; return null; }
        StorageContainerSnapshot Container() { foreach (var container in model.Containers ?? Array.Empty<StorageContainerSnapshot>()) if (container != null && container.Id == containerId) return container; return null; }
        bool Allowed(UiPermissionSnapshot permission) => !IsPending && U.Writable(model.State) && permission != null && permission.Allowed;
        string Reason(UiPermissionSnapshot permission) => IsPending ? "Дождитесь ответа мира." : !U.Writable(model.State) ? U.Status(model.State) : string.IsNullOrEmpty(permission?.Reason) ? "Доступ или вместимость не позволяют выполнить действие." : permission.Reason;
        void RequireReady() { if (frame == null) throw new InvalidOperationException("Call StoragePresentation.Initialize first."); }
    }
}
