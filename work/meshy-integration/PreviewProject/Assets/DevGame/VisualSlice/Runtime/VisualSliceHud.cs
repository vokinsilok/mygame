using System.Collections.Generic;
using DevGame.Prototype.Composition;
using DevGame.Prototype.Core;
using UnityEngine;
#if !UNITY_SERVER
using UnityEngine.EventSystems;
using UnityEngine.UI;
#endif

namespace DevGame.VisualSlice
{
    // Раньше Avatar.Update: Tab закрывает ввод до чтения движения в том же кадре.
    [DefaultExecutionOrder(-1000)]
    public sealed class VisualSliceHud : MonoBehaviour
    {
        public PrototypeBootstrap bootstrap;
        public Font font;
#if !UNITY_SERVER
        private GameObject canvasRoot, inventoryPanel, offlinePanel;
        private Text health, danger, connection, prompt, notice, detail, inventoryCount, offlineStatus;
        private RectTransform rows;
        private Camera menuCamera;
        private Button drop;
        private readonly List<GameObject> itemRows = new List<GameObject>();
        private PrototypeAvatar avatar;
        private bool opened;
        private string selected = "";
        private string inventorySignature = "";
        private string pendingId;
        private long pendingVersion;
        private bool pendingDrop;
        private double deadline;
        private double refreshAt;
        private string statusBefore;
        private const float RowHeight = 56;
        public bool InventoryOpen => opened;
        public bool ActionPending => pendingId != null;
        private static readonly Color Paper = new Color(.82f, .81f, .74f);
        private static readonly Color PanelColor = new Color(.055f, .064f, .059f, .94f);
        private static readonly Color Accent = new Color(.64f, .61f, .43f);

        private void Start()
        {
            // Bootstrap ещё не инициализирован: проверяем режим процесса до создания UI.
            if (!PresentationPolicy.CanCreateInterface) { enabled = false; return; }
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            CreateUi();
            var cameraObject = new GameObject("Камера подключения");
            cameraObject.transform.SetParent(transform, false);
            cameraObject.transform.position = new Vector3(780, 14, -1380);
            cameraObject.transform.rotation = Quaternion.Euler(-8, -25, 0);
            menuCamera = cameraObject.AddComponent<Camera>();
            menuCamera.clearFlags = CameraClearFlags.Skybox;
        }

        private void Update()
        {
            if (canvasRoot == null || bootstrap == null) return;
            PrototypeAvatar next = bootstrap.LocalAvatar;
            if (!ReferenceEquals(next, avatar))
            {
                if (avatar != null) avatar.SetPresentationBlocked(false);
                avatar = next;
                opened = false;
                inventoryPanel.SetActive(false);
                inventorySignature = "";
                selected = "";
                if (ActionPending) Finish("Связь прервана. Исход действия неизвестен; проверьте инвентарь после входа.");
            }
            offlinePanel.SetActive(avatar == null);
            menuCamera.enabled = avatar == null;
            string state = bootstrap.DiagnosticStatus;
            offlineStatus.text = state.StartsWith("Подключение") ? "Подключение к серверу…" : state.StartsWith("Отключено") || state.Contains("FAILED") || state.Contains("REQUIRED") ? "Вход не выполнен. Проверьте запуск локального сервера и повторите." : "Выбран тестовый персонаж из параметров запуска.";
            connection.text = avatar != null ? (avatar.Ready.Value ? "●  В СЕТИ" : "ВОССТАНОВЛЕНИЕ") : "НЕТ ПОДКЛЮЧЕНИЯ";
            if (avatar == null) { prompt.text = ""; health.text = ""; danger.text = ""; return; }
            if (!RefreshAvatarPresentation()) return;
            if (Application.isFocused && Input.GetKeyDown(KeyCode.Tab)) SetOpen(!opened);
            // Escape при открытом инвентаре его закрывает; Avatar не должен повторно переключить курсор.
            if (opened && Application.isFocused && Input.GetKeyDown(KeyCode.Escape)) SetOpen(false, false);
            if (!opened && !avatar.PresentationBlocked && Application.isFocused && Cursor.lockState == CursorLockMode.Locked && Input.GetKeyDown(KeyCode.E))
            {
                if (TryNearest(out GroundItemEntry ground)) Submit(ground.Item, false);
            }
            if (Time.unscaledTimeAsDouble < refreshAt) return;
            refreshAt = Time.unscaledTimeAsDouble + .1;
            prompt.text = !opened && TryNearest(out GroundItemEntry near) ? "[ E ]  Подобрать • " + ItemName(near.Item.Type.ToString()) : "";
            ObserveAction();
            RefreshInventory();
        }

        private bool RefreshAvatarPresentation()
        {
            if (!avatar.Ready.Value)
            {
                health.text = ""; danger.text = ""; prompt.text = ""; detail.text = ""; inventoryCount.text = "";
                drop.interactable = false;
                if (opened) SetOpen(false);
                foreach (GameObject row in itemRows) Destroy(row);
                itemRows.Clear(); inventorySignature = "";
                if (ActionPending && Time.unscaledTimeAsDouble >= deadline) Finish("Подтверждение не получено. Проверьте предмет после восстановления.");
                return false;
            }
            health.text = $"ЗДОРОВЬЕ  {avatar.Health.Value:0} / 100";
            danger.text = avatar.InDanger.Value ? "!  ОПАСНАЯ ЗОНА" : "";
            return true;
        }

        private void LateUpdate()
        {
            // После обработки Escape Avatar оставляет курсор заблокированным только при закрытом UI.
            if (avatar != null && avatar.PresentationBlocked != opened) avatar.SetPresentationBlocked(opened);
        }

        public void SetOpen(bool value, bool releaseImmediately = true)
        {
            if (value && (avatar == null || !avatar.Ready.Value)) return;
            opened = value;
            inventoryPanel.SetActive(value);
            if (avatar != null && (value || releaseImmediately)) avatar.SetPresentationBlocked(value);
            inventorySignature = "";
        }

        private bool TryNearest(out GroundItemEntry nearest)
        {
            nearest = default;
            PrototypeWorldState world = bootstrap.WorldState;
            if (world == null) world = FindFirstObjectByType<PrototypeWorldState>();
            if (world == null || avatar == null || !avatar.Ready.Value || avatar.Health.Value <= 0) return false;
            float distance = PrototypeAvatar.InteractionDistance;
            bool found = false;
            foreach (GroundItemEntry candidate in world.GroundItems)
            {
                float current = Vector3.Distance(avatar.transform.position, candidate.Position);
                if (current > distance) continue;
                // Подсказка не обещает доступность за стеной: окончательная проверка всё равно на сервере.
                if (Physics.Linecast(avatar.transform.position + Vector3.up * 1.4f, candidate.Position, ~0, QueryTriggerInteraction.Ignore)) continue;
                nearest = candidate; distance = current; found = true;
            }
            return found;
        }

        private void Submit(InventoryEntry item, bool dropping)
        {
            if (ActionPending || avatar == null || !avatar.Ready.Value || avatar.Health.Value <= 0) return;
            pendingId = item.Id.ToString(); pendingVersion = item.Version; pendingDrop = dropping;
            deadline = Time.unscaledTimeAsDouble + 12;
            statusBefore = avatar.Status.Value.ToString();
            notice.text = "Ожидание подтверждения сервера…";
            avatar.RequestItem(pendingId, pendingVersion, dropping);
        }

        private void ObserveAction()
        {
            if (!ActionPending) return;
            bool inInventory = false;
            long inventoryVersion = 0;
            foreach (InventoryEntry item in avatar.Inventory)
                if (item.Id.ToString() == pendingId) { inInventory = true; inventoryVersion = item.Version; break; }
            var world = FindFirstObjectByType<PrototypeWorldState>();
            long? groundVersion = null;
            if (world != null && world.TryFind(pendingId, out GroundItemEntry ground)) groundVersion = ground.Item.Version;
            ItemActionOutcome outcome = ItemActionObservation.Evaluate(true, pendingDrop, pendingVersion,
                inInventory ? (long?)inventoryVersion : null, groundVersion, Time.unscaledTimeAsDouble, deadline);
            if (outcome == ItemActionOutcome.Confirmed)
                Finish(pendingDrop ? "Предмет оставлен на земле." : "Предмет в инвентаре.");
            else if (outcome == ItemActionOutcome.Unknown)
                Finish("Подтверждение не получено. Проверьте состояние предмета перед повтором.");
            else
            {
                string state = avatar.Status.Value.ToString();
                if (state != statusBefore && state != "Готово") notice.text = "Ответ сервера: " + state;
            }
        }

        private void Finish(string message) { pendingId = null; notice.text = message; inventorySignature = ""; }

        private void RefreshInventory()
        {
            string signature = selected + "|" + ActionPending + "|" + avatar.Ready.Value + "|" + (avatar.Health.Value > 0);
            foreach (InventoryEntry item in avatar.Inventory) signature += "|" + item.Id + ":" + item.Version;
            if (signature == inventorySignature) return;
            inventorySignature = signature;
            foreach (GameObject row in itemRows) Destroy(row);
            itemRows.Clear();
            inventoryCount.text = "ИНВЕНТАРЬ   /   " + avatar.Inventory.Count + " ПРЕДМЕТОВ";
            InventoryEntry picked = default;
            int index = 0;
            foreach (InventoryEntry item in avatar.Inventory)
            {
                InventoryEntry captured = item;
                bool active = item.Id.ToString() == selected;
                Button button = ButtonAt(rows, ItemName(item.Type.ToString()) + "     /     " + item.Id.ToString().Substring(28),
                    new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -(index + 1) * RowHeight), new Vector2(0, -index * RowHeight - 4),
                    () => { selected = captured.Id.ToString(); inventorySignature = ""; });
                button.GetComponent<Image>().color = active ? new Color(.27f, .28f, .22f, 1) : new Color(.11f, .12f, .10f, .95f);
                itemRows.Add(button.gameObject);
                if (active) picked = item;
                index++;
            }
            rows.sizeDelta = new Vector2(0, Mathf.Max(1, index) * RowHeight);
            bool hasSelection = picked.Version > 0;
            detail.text = hasSelection ? ItemName(picked.Type.ToString()) + "\n\nUID\n" + picked.Id + "\n\nВЕРСИЯ  " + picked.Version : "Выберите предмет\n\nЗдесь показаны только предметы, подтверждённые сервером.";
            drop.interactable = hasSelection && !ActionPending && avatar.Ready.Value && avatar.Health.Value > 0;
        }

        private void DropSelected()
        {
            if (avatar == null) return;
            foreach (InventoryEntry item in avatar.Inventory) if (item.Id.ToString() == selected) { Submit(item, true); break; }
        }

        private void CreateUi()
        {
            canvasRoot = new GameObject("VisualSlice HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasRoot.transform.SetParent(transform, false);
            canvasRoot.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = canvasRoot.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600, 900);
            scaler.matchWidthOrHeight = .5f;
            if (FindFirstObjectByType<EventSystem>() == null) new GameObject("VisualSlice EventSystem", typeof(EventSystem), typeof(StandaloneInputModule)).transform.SetParent(transform);
            var root = canvasRoot.transform;
            connection = Label(root, "", 13, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-252, -48), new Vector2(-32, -24));
            health = Label(root, "", 19, Vector2.zero, Vector2.zero, new Vector2(36, 44), new Vector2(360, 78));
            danger = Label(root, "", 16, Vector2.zero, Vector2.zero, new Vector2(36, 80), new Vector2(420, 110));
            danger.color = new Color(.88f, .46f, .33f);
            Label(root, "TAB  ИНВЕНТАРЬ", 13, Vector2.zero, Vector2.zero, new Vector2(36, 22), new Vector2(330, 44));
            prompt = Label(root, "", 18, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(-300, 145), new Vector2(300, 180));
            prompt.alignment = TextAnchor.MiddleCenter;
            notice = Label(root, "", 15, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(-450, 94), new Vector2(450, 136));
            notice.alignment = TextAnchor.MiddleCenter;
            inventoryPanel = Panel(root, "Инвентарь", new Vector2(.1f, .16f), new Vector2(.9f, .87f));
            inventoryCount = Label(inventoryPanel.transform, "ИНВЕНТАРЬ", 24, new Vector2(0, 1), Vector2.one, new Vector2(30, -76), new Vector2(-30, -20));
            Label(inventoryPanel.transform, "ЛИЧНЫЕ ВЕЩИ", 13, new Vector2(0, 1), new Vector2(.59f, 1), new Vector2(30, -105), new Vector2(-20, -82));
            var viewport = Panel(inventoryPanel.transform, "Список", new Vector2(0, 0), new Vector2(.59f, 1));
            RectTransform vr = viewport.GetComponent<RectTransform>(); vr.offsetMin = new Vector2(30, 86); vr.offsetMax = new Vector2(-20, -112);
            viewport.AddComponent<RectMask2D>();
            var scroll = viewport.AddComponent<ScrollRect>(); scroll.horizontal = false; scroll.viewport = vr;
            rows = Rect("Предметы", viewport.transform, new Vector2(0, 1), Vector2.one, Vector2.zero, Vector2.zero);
            rows.pivot = new Vector2(.5f, 1); scroll.content = rows;
            detail = Label(inventoryPanel.transform, "", 18, new Vector2(.62f, 0), Vector2.one, new Vector2(0, 140), new Vector2(-30, -112));
            detail.alignment = TextAnchor.UpperLeft;
            drop = ButtonAt(inventoryPanel.transform, "ОСТАВИТЬ НА ЗЕМЛЕ", new Vector2(.62f, 0), new Vector2(1, 0), new Vector2(0, 86), new Vector2(-30, 130), DropSelected);
            ButtonAt(inventoryPanel.transform, "TAB  /  ЗАКРЫТЬ", Vector2.zero, new Vector2(.45f, 0), new Vector2(30, 25), new Vector2(-20, 67), () => SetOpen(false));
            ButtonAt(inventoryPanel.transform, "ОТКЛЮЧИТЬСЯ", new Vector2(.62f, 0), new Vector2(1, 0), new Vector2(0, 25), new Vector2(-30, 67), () => bootstrap.Disconnect());
            inventoryPanel.SetActive(false);
            offlinePanel = Panel(root, "Подключение", new Vector2(.30f, .34f), new Vector2(.70f, .66f));
            Label(offlinePanel.transform, "ПОСЕЛЕНИЕ\nВизуальный образец / локальный сервер", 22, Vector2.zero, Vector2.one, new Vector2(24, 140), new Vector2(-24, -15));
            offlineStatus = Label(offlinePanel.transform, "", 16, Vector2.zero, Vector2.one, new Vector2(24, 80), new Vector2(-24, -140));
            ButtonAt(offlinePanel.transform, "ПОДКЛЮЧИТЬСЯ", Vector2.zero, new Vector2(1, 0), new Vector2(24, 24), new Vector2(-24, 72), () => bootstrap.StartClient());
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 min, Vector2 max, Vector2 low, Vector2 high)
        {
            var result = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            result.SetParent(parent, false); result.anchorMin = min; result.anchorMax = max; result.offsetMin = low; result.offsetMax = high;
            return result;
        }
        private static GameObject Panel(Transform parent, string name, Vector2 min, Vector2 max)
        {
            RectTransform rect = Rect(name, parent, min, max, Vector2.zero, Vector2.zero);
            rect.gameObject.AddComponent<Image>().color = PanelColor;
            return rect.gameObject;
        }
        private Text Label(Transform parent, string text, int size, Vector2 min, Vector2 max, Vector2 low, Vector2 high)
        {
            var label = Rect("Текст", parent, min, max, low, high).gameObject.AddComponent<Text>();
            label.font = font; label.text = text; label.fontSize = size; label.color = Paper;
            label.alignment = TextAnchor.MiddleLeft; label.raycastTarget = false;
            return label;
        }
        private Button ButtonAt(Transform parent, string text, Vector2 min, Vector2 max, Vector2 low, Vector2 high, UnityEngine.Events.UnityAction action)
        {
            var rect = Rect(text, parent, min, max, low, high);
            rect.gameObject.AddComponent<Image>().color = new Color(.19f, .20f, .16f, 1);
            var button = rect.gameObject.AddComponent<Button>();
            button.onClick.AddListener(action);
            var colors = button.colors; colors.highlightedColor = new Color(1.25f, 1.25f, 1.1f); button.colors = colors;
            var label = Label(rect, text, 16, Vector2.zero, Vector2.one, new Vector2(14, 0), new Vector2(-14, 0)); label.color = Accent;
            return button;
        }
        public static string ItemName(string type) => type == "scrap" ? "Металлолом" : type == "medkit" ? "Аптечка" : type == "ration" ? "Паёк" : type;

#endif
    }
}
