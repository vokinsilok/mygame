using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DevGame.Presentation;
using DevGame.S1;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DevGame.S3.Presentation
{
    // Единственный переводчик owner-only проекций в approved UI. Команды остаются S1/S2/S3.
    [DefaultExecutionOrder(-200)]
    public sealed class S3GameplayPresentationAdapter : MonoBehaviour, IS3GameplayPresentation
    {
        const float RetrySeconds = 5;
        S1Game game;
        S3Hud transport;
        GameplayPresentation gameplay;
        CommercePresentation commerce;
        TerritoryPresentation territoryView;
        S4TerritoryPresentationBridge territoryBridge;
        S4VehicleClientBridge vehicleBridge;
        S4ZoneMenuBridge zoneMenu;
        S4WorldResourceClientBridge resourceMenu;
        S4PopulationClientBridge populationBridge;
        TMP_FontAsset font;
        DevGame.S2.Content.S2CharacterPreview characterPreview;
        readonly S3OwnerMapTexture ownerMap = new S3OwnerMapTexture();
        GameObject canvasRoot, ownedEventSystem, navigation;
        S1Player actor;
        string actorId = "", message = "", inventoryStamp = "", catalogStamp = "";
        JObject inventoryPolicy;
        float nextHud, nextInventory;
        int viewEpoch;
        bool initialized, quoteVisible, inventoryVisible;

        sealed class ItemRequest
        {
            public Guid Operation, Item;
            public S2Action Action;
            public ulong Target = ulong.MaxValue;
            public string Actor;
            public float Sent;
        }
        sealed class CommerceRequest
        {
            public Guid Operation;
            public string Action, Actor;
            public JObject Args;
            public QuoteContext Context;
            public int Epoch;
            public float Sent;
        }
        sealed class QuoteContext
        {
            public TradeDirection Direction;
            public string Trader, TraderName;
            public JObject Args;
        }
        ItemRequest itemPending;
        CommerceRequest commercePending;
        QuoteContext displayedContext;
        JObject displayedQuote;
        string displayedToken = "", displayedRevision = "", quoteGroup = "";
        string lastHudMessage = "", lastHudActorMessage = "", lastHudLocalMessage = "";
        float hudMessageUntil;

        string VisibleHudMessage()
        {
            string actorMessage = actor.Message.Value.ToString();
            bool actorChanged = actorMessage != lastHudActorMessage;
            bool localChanged = message != lastHudLocalMessage;
            lastHudActorMessage = actorMessage;
            lastHudLocalMessage = message;
            // Новое сообщение мира не скрывается сохранённым ответом прежнего меню.
            string current = actorChanged && actorMessage.Length > 0 ? actorMessage :
                localChanged && message.Length > 0 ? message : null;
            if (current != null)
            {
                lastHudMessage = current;
                hudMessageUntil = Time.unscaledTime + 8;
            }
            return Time.unscaledTime < hudMessageUntil ? lastHudMessage : "";
        }

#if (DEVELOPMENT_BUILD || UNITY_EDITOR) && !UNITY_SERVER
        public bool TryDiagnosticVehicleInput(float throttle,float steer,float brake,float collective,float pitch,float roll,float seconds)
            => vehicleBridge!=null&&vehicleBridge.TryDiagnosticInput(throttle,steer,brake,collective,pitch,roll,seconds);
        public void StopDiagnosticVehicleInput()=>vehicleBridge?.StopDiagnosticInput();
        public JObject ReadDiagnosticVehicleInput()=>vehicleBridge!=null?vehicleBridge.ReadDiagnosticInput():new JObject{["available"]=false};
#endif
        public bool IsActive => initialized && isActiveAndEnabled && game != null && game.LocalPlayer != null;
        public bool TryWorldInteraction() => IsActive &&
            ((populationBridge?.TryInteract() ?? false) || (vehicleBridge?.TryInteract() ?? false));
        bool HasModal => initialized && (gameplay.HasModal || commerce.IsOpen || (territoryBridge?.IsOpen ?? false) || (vehicleBridge?.IsOpen ?? false) || (zoneMenu?.IsOpen ?? false) || (resourceMenu?.IsOpen ?? false));
        bool Capturing => S2SettingsPanel.IsCapturing || (game?.CommunicationOverlay?.IsCapturing ?? false);
        public bool IsTextEditing
        {
            get
            {
                if (S2HudNavigation.EditingText) return true;
                var selected = EventSystem.current?.currentSelectedGameObject;
                if (selected == null || !selected.activeInHierarchy) return false;
                var tmp = selected.GetComponentInParent<TMP_InputField>();
                if (tmp != null && tmp.isFocused) return true;
                var legacy = selected.GetComponentInParent<InputField>();
                return legacy != null && legacy.isFocused;
            }
        }
        public bool BlocksInput => IsActive && (HasModal || (game.GetComponent<S2Hud>()?.Open ?? false)
            || game.LocalPlayer.ArrivalSelectionAllowed.Value || game.LocalPlayer.S3ControlBlocked.Value
            || game.S3Blocking || Capturing || IsTextEditing);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Attach()
        {
#if !UNITY_SERVER
            foreach (var current in FindObjectsByType<S1Game>(FindObjectsSortMode.None))
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null && !current.IsDedicated && current.GetComponent<S3GameplayPresentationAdapter>() == null)
                    current.gameObject.AddComponent<S3GameplayPresentationAdapter>();
#endif
        }

        void Start()
        {
            game = GetComponent<S1Game>();
            if (game == null || game.IsDedicated || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) { enabled = false; return; }
            try
            {
                font = PresentationFont.CreateBundled();
                EnsureEventSystem();
                canvasRoot = new GameObject("S3GameplayUI", typeof(RectTransform));
                canvasRoot.transform.SetParent(transform, false);
                gameplay = canvasRoot.AddComponent<GameplayPresentation>();
                gameplay.Initialize(font);
                commerce = canvasRoot.AddComponent<CommercePresentation>();
                commerce.Initialize((RectTransform)canvasRoot.transform, font);
                territoryView = canvasRoot.AddComponent<TerritoryPresentation>();
                territoryView.Initialize((RectTransform)canvasRoot.transform, font);
                territoryBridge = canvasRoot.AddComponent<S4TerritoryPresentationBridge>();
                territoryBridge.Initialize(game, territoryView);
                vehicleBridge = gameObject.AddComponent<S4VehicleClientBridge>();
                vehicleBridge.Initialize(game, (RectTransform)canvasRoot.transform, font);
                vehicleBridge.ModalChanged += ModalChanged;
                populationBridge = gameObject.AddComponent<S4PopulationClientBridge>();
                populationBridge.Initialize(game, (RectTransform)canvasRoot.transform, font);
                territoryView.CloseRequested += CloseAll;
                territoryView.ModalChanged += ModalChanged;
                zoneMenu = canvasRoot.AddComponent<S4ZoneMenuBridge>();
                zoneMenu.Initialize(game, (RectTransform)canvasRoot.transform, font, CloseAll);
                resourceMenu=canvasRoot.AddComponent<S4WorldResourceClientBridge>();resourceMenu.Initialize(game,(RectTransform)canvasRoot.transform,font,CloseAll);
                gameplay.ItemRequested += ItemRequested;
                gameplay.TradeConfirmed += ConfirmTrade;
                gameplay.RefreshRequested += RefreshRequested;
                commerce.RefreshRequested += RefreshRequested;
                commerce.QuoteRequested += QuoteRequested;
                gameplay.CloseRequested += CloseAll;
                commerce.CloseRequested += CloseAll;
                gameplay.ModalChanged += ModalChanged;
                commerce.ModalChanged += ModalChanged;
                BuildNavigation();
                initialized = true;
                game.Presentation = this;
                BindTransport();
                canvasRoot.SetActive(false);
            }
            catch (Exception error)
            {
                // При ошибке импорта шрифта/пакета сохраняется работоспособное прежнее меню.
                Debug.LogException(error, this);
                if (canvasRoot != null) Destroy(canvasRoot);
                initialized = false;
                enabled = false;
            }
        }

        void EnsureEventSystem()
        {
            var systems = FindObjectsByType<EventSystem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            EventSystem selected = EventSystem.current;
            if (selected == null && systems.Length > 0) selected = systems[0];
            if (selected == null)
            {
                ownedEventSystem = new GameObject("S3EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
                ownedEventSystem.transform.SetParent(transform, false);
                selected = ownedEventSystem.GetComponent<EventSystem>();
            }
            // Система сцены имеет приоритет; второй активный обработчик не должен дублировать клики.
            foreach (var other in systems) if (other != selected) other.enabled = false;
            var modules = selected.GetComponents<BaseInputModule>();
            BaseInputModule module = modules.FirstOrDefault(m => m.enabled);
            if (module == null) module = selected.gameObject.AddComponent<StandaloneInputModule>();
            foreach (var other in modules) if (other != module) other.enabled = false;
        }

        void BindTransport()
        {
            var next = game.GetComponent<S3Hud>();
            if (next == transport) return;
            if (transport != null) transport.ResponseReceived -= ResponseReceived;
            transport = next;
            if (transport != null) transport.ResponseReceived += ResponseReceived;
        }

        void Update()
        {
            if (!initialized) return;
            BindTransport();
            var nextActor = game.LocalPlayer;
            if (nextActor != actor)
            {
                CloseAll();
                ownerMap.Dispose();
                actor = nextActor;
                message = lastHudMessage = lastHudActorMessage = lastHudLocalMessage = "";
                hudMessageUntil = 0;
                inventoryStamp = catalogStamp = "";
            }
            canvasRoot.SetActive(actor != null);
            if (actor == null) return;
            string publicId = actor.PublicId.Value.ToString();
            if (publicId.Length == 0) return;
            if (actorId != publicId)
            {
                // Нельзя переслать ожидавшее намерение от имени другого персонажа.
                actorId = publicId;
                itemPending = null;
                commercePending = null;
                inventoryPolicy = null;
                gameplay.CompleteItemRequest();
                gameplay.CompleteTradeRequest();
                commerce.CompleteQuoteRequest();
                message = lastHudMessage = lastHudActorMessage = lastHudLocalMessage = "";
                hudMessageUntil = 0;
            }
            if (HasModal && (actor.ArrivalSelectionAllowed.Value || actor.S3ControlBlocked.Value || game.S3Blocking))
                CloseAll();
            if (Application.isFocused && !Capturing)
            {
                if (Input.GetKeyDown(KeyCode.Escape) && HasModal)
                { if (!(territoryBridge?.IsOpen == true && territoryBridge.Back())) CloseAll(); }
                else if (!IsTextEditing && Input.GetKeyDown(KeyCode.F8)) OpenLegacy();
                else if (!IsTextEditing && Input.GetKeyDown(S2Controls.Current.Inventory))
                { if (HasModal) CloseAll(); else ShowInventory(); }
            }
            PollItemReceipt();
            RetryPending();
            if (Time.unscaledTime >= nextHud)
            {
                nextHud = Time.unscaledTime + .1f;
                ApplyHud();
            }
            if (Time.unscaledTime >= nextInventory)
            {
                nextInventory = Time.unscaledTime + .25f;
                ApplyInventory();
                if (commerce.IsOpen) ApplyCatalog();
                ValidateDisplayedQuote();
            }
            navigation.SetActive(HasModal && !game.S3Blocking && !actor.ArrivalSelectionAllowed.Value);
            ApplyInputBlock();
        }

        void LateUpdate() { if (IsActive) ApplyInputBlock(); }
        void ApplyInputBlock()
        {
            var player = game?.LocalPlayer;
            if (player?.Avatar == null) return;
            bool blocked = BlocksInput;
            player.Avatar.SetPresentationBlocked(blocked);
            var microphone = game.Communication?.Microphone;
            if (microphone != null) microphone.GameplayInputAllowed = !blocked && Application.isFocused && Cursor.lockState == CursorLockMode.Locked;
        }
        void ModalChanged(bool open)
        {
            game?.SuppressActionsUntilReleased();
            ApplyInputBlock();
        }

        public void ShowInventory()
        {
            if (!IsActive || Capturing || game.LocalPlayer.ArrivalSelectionAllowed.Value || game.LocalPlayer.S3ControlBlocked.Value || game.S3Blocking) return;
            CloseViews();
            game.GetComponent<S2Hud>()?.Close();
            inventoryVisible = true;
            ApplyInventory(true);
            gameplay.ShowInventory(true);
            transport?.Request("view", new JObject());
        }
        public void ShowTradeCatalog()
        {
            if (!IsActive || Capturing || game.LocalPlayer.ArrivalSelectionAllowed.Value || game.LocalPlayer.S3ControlBlocked.Value || game.S3Blocking) return;
            CloseViews();
            game.GetComponent<S2Hud>()?.Close();
            commerce.ShowCatalog(BuildCatalog());
            transport?.Request("view", new JObject());
        }
        public void ShowTerritories()
        {
            if (!IsActive || Capturing || game.LocalPlayer.ArrivalSelectionAllowed.Value || game.LocalPlayer.S3ControlBlocked.Value || game.S3Blocking) return;
            CloseViews();
            game.GetComponent<S2Hud>()?.Close();
            territoryBridge?.Show();
        }
        public void ShowVehicleMarket()
        {
            if(!IsActive||Capturing||!game.S4WorldProfile||game.LocalPlayer.ArrivalSelectionAllowed.Value||game.LocalPlayer.S3ControlBlocked.Value||game.S3Blocking)return;
            CloseViews();game.GetComponent<S2Hud>()?.Close();vehicleBridge?.ShowMarket();
            game.SuppressActionsUntilReleased();ApplyInputBlock();
        }
        public void ShowWorldResources()
        {
            if(!IsActive||Capturing||!game.S4WorldProfile||game.LocalPlayer.ArrivalSelectionAllowed.Value||game.LocalPlayer.S3ControlBlocked.Value||game.S3Blocking)return;
            CloseViews();game.GetComponent<S2Hud>()?.Close();resourceMenu?.Show();game.SuppressActionsUntilReleased();ApplyInputBlock();
        }
        public void ShowZoneEquipment()
        {
            if (!IsActive || Capturing || !game.S4WorldProfile || game.LocalPlayer.ArrivalSelectionAllowed.Value || game.LocalPlayer.S3ControlBlocked.Value || game.S3Blocking) return;
            CloseViews(); game.GetComponent<S2Hud>()?.Close(); zoneMenu?.Show();
            game.SuppressActionsUntilReleased(); ApplyInputBlock();
        }
        public void CloseAll()
        {
            if (!initialized) return;
            CloseViews();
            EventSystem.current?.SetSelectedGameObject(null);
            game.SuppressActionsUntilReleased();
            ApplyInputBlock();
        }
        void CloseViews()
        {
            inventoryVisible = false;
            if (characterPreview != null) characterPreview.HidePreview();
            ++viewEpoch;
            displayedContext = null;
            displayedQuote = null;
            displayedToken = displayedRevision = "";
            quoteGroup = "";
            quoteVisible = false;
            gameplay.CloseAll();
            commerce.Close();
            territoryBridge?.Close();
            vehicleBridge?.Close();
            zoneMenu?.Close();resourceMenu?.Close();
            populationBridge?.Interrupt();
        }
        void OpenLegacy()
        {
            CloseAll();
            game.GetComponent<S2Hud>()?.OpenTab(7);
            game.SuppressActionsUntilReleased();
            ApplyInputBlock();
        }

        void ApplyHud()
        {
            gameplay.SetHudVisible(!HasModal && !(game.GetComponent<S2Hud>()?.Open ?? false));
            var hand = actor.ItemViews.FirstOrDefault(i => i.Id.ToString() == actor.Hands.Value.ToString());
            bool rifle = S3WeaponCatalog.IsFirearm((S1ItemTemplate)hand.Template);
            bool m700 = (S1ItemTemplate)hand.Template == S1ItemTemplate.M700;
            var camera = actor.GetComponentInChildren<Camera>();
            float heading = camera == null ? actor.transform.eulerAngles.y : camera.transform.eulerAngles.y;
            ownerMap.Update(transport?.ReadSection("map") as JObject, actor.transform.position, heading);
            double remaining = game.Network == null ? 0 : actor.ActionEnds.Value - game.Network.ServerTime.Time;
            gameplay.ApplyHud(new HudSnapshot
            {
                Callsign = actor.Callsign.Value.ToString(),
                Location = "Уровень " + actor.Level.Value + " · " + actor.Money.Value.ToString("N0", CultureInfo.GetCultureInfo("ru-RU")) + " ₽",
                Hunger = Mathf.Clamp01(actor.Hunger.Value / 100f),
                Thirst = Mathf.Clamp01(actor.Thirst.Value / 100f),
                Stamina = actor.StaminaMaximum.Value > 0 ? Mathf.Clamp01(actor.Stamina.Value / actor.StaminaMaximum.Value) : 0,
                Blood = actor.Blood.Value.ToString("F0") + " мл",
                Hands = hand.Template == 0 ? "Руки свободны" : S2Hud.Name((S1ItemTemplate)hand.Template),
                HeadingDegrees = heading,
                InteractionBinding = S2Controls.Current.Interact.ToString(),
                FireMode = (m700||rifle)&&actor.WeaponBolt.Value==(byte)S3BoltState.Jammed ? "Задержка · "+S2Controls.Current.OperateBolt : m700 ? (actor.WeaponBolt.Value == (byte)S3BoltState.Open ? "Затвор открыт" : "Затвор закрыт") : rifle ? (actor.WeaponBolt.Value == (byte)S3BoltState.Open ? "Затвор открыт" : (S1ItemTemplate)hand.Template==S1ItemTemplate.S9?"Автоматический":"Одиночный") : "",
                WeaponCondition = rifle ? "H " + hand.Condition.ToString("F0") + " / " + hand.Maximum.ToString("F0") + (rifle ? " · " + (actor.WeaponChamber.Value == (byte)S3ChamberState.Live ? "Патронник: 1" : actor.WeaponChamber.Value == (byte)S3ChamberState.Spent ? "Гильза" : "Патронник: 0") : "") : "",
                AmmoInMagazine = rifle ? actor.LoadedAmmo.Value : -1,
                AmmoReserve = rifle ? Math.Max(0, actor.Ammo.Value - actor.LoadedAmmo.Value - (actor.WeaponChamber.Value == (byte)S3ChamberState.Live ? 1 : 0)) : -1,
                RadioFrequency = actor.RadioActive.Value ? (actor.RadioFrequencyKhz.Value / 1000f).ToString("F3", CultureInfo.InvariantCulture) + " МГц" : "",
                RadioStatus = actor.RadioActive.Value ? "Рация включена" : "Рация выключена",
                ChatLines = game.Communication?.History.TakeLast(3).Select(line => string.IsNullOrEmpty(line.Callsign) ? line.Text : line.Callsign + ": " + line.Text).ToArray() ?? Array.Empty<string>(),
                MiniMapTexture = ownerMap.Texture,
                MiniMapLabel = ownerMap.Label,
                MiniMapMessage = "Получаем разрешённые отметки",
                Action = remaining > 0 ? "Действие · осталось " + remaining.ToString("F1") + " с" : "",
                InventoryBinding = S2Controls.Current.Inventory.ToString(),
                VoiceBinding = game.Communication?.Microphone == null ? "—" : game.Communication.Microphone.PushToTalk.ToString(),
                Interaction = S2WorldLayout.TraderDistance(actor.transform.position) < 3 ? "Торговец заставы · Торговля" : "",
                Message = itemPending != null || commercePending != null ? "Ожидаем ответ мира. Повтор сохраняет это действие." :
                    VisibleHudMessage()
            });
        }

        List<S2ItemView> OwnedItems() => actor == null ? new List<S2ItemView>() : actor.ItemViews.ToList();
        static bool TopLevel(S2ItemView item) => !Guid.TryParse(item.Parent.ToString(), out var parent) || parent == Guid.Empty;
        void ApplyInventory(bool force = false)
        {
            var owned = OwnedItems();
            var snapshot = new InventorySnapshot
            {
                State = itemPending != null ? ViewState.Pending : !PolicyFresh(owned) ? ViewState.Stale : owned.Count == 0 ? ViewState.Empty : ViewState.Ready,
                Revision = InventoryRevision(),
                Message = itemPending != null ? "Ожидаем подтверждение действия от мира…" : !PolicyFresh(owned) ? "Получаем массу и доступные действия от мира…" : message,
                WeightGrams = actor.Weight.Value,
                CapacityGrams = actor.CarryLimit.Value,
                Items = owned.Where(i => TopLevel(i) && PolicyItem(i.Id.ToString()) != null).Select(item => new ItemSnapshot
                {
                    Id = item.Id.ToString(), Name = S2Hud.Name((S1ItemTemplate)item.Template), Quantity = item.Quantity,
                    Icon = S3ItemIcons.For((S1ItemTemplate)item.Template),
                    Category = Category((S1ItemTemplate)item.Template),
                    WeightGrams = Long(PolicyItem(item.Id.ToString()), "weightGrams"),
                    Condition = "H " + item.Condition.ToString("F0") + " / M " + item.Maximum.ToString("F0"),
                    Location = SlotName((S1ItemSlot)item.Slot), Description = ItemDescription(item, owned),
                    Actions = Actions(item, owned)
                }).ToArray(),
                Equipment = Equipment(owned)
            };
            int equipmentFlags = actor.EquipmentFlags.Value;
            string stamp = SnapshotStamp(snapshot) + "|equipment:" + equipmentFlags;
            if (!force && stamp == inventoryStamp) return;
            inventoryStamp = stamp;
            if (inventoryVisible)
            {
                var presentation = game.GetComponent<S2PresentationController>();
                var template = presentation?.CharacterTemplate;
                if (template != null && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    if (characterPreview == null) characterPreview = gameObject.AddComponent<DevGame.S2.Content.S2CharacterPreview>();
                    characterPreview.Configure(template);
                    characterPreview.ConfigureEquipment(presentation.ArmorVest, presentation.Helmet, equipmentFlags);
                    characterPreview.FrameWholeBody = game.GetComponent<S3ApprovedRenderProfile>() != null;
                    characterPreview.ShowPreview(actor.Appearance.Value, actor.SkinTone.Value, actor.Hair.Value);
                    snapshot.CharacterPreview = characterPreview.Texture;
                }
            }
            gameplay.ApplyInventory(snapshot);
        }

        ActionSnapshot[] Actions(S2ItemView item, List<S2ItemView> owned)
        {
            string denied = StateDenied();
            if (itemPending != null || commercePending != null) denied = "Дождитесь ответа мира";
            bool fresh = PolicyFresh(owned);
            var policy = PolicyItem(item.Id.ToString());
            return Enum.GetValues(typeof(ItemAction)).Cast<ItemAction>().Select(action =>
            {
                var permission = Rows(policy, "actions").FirstOrDefault(p => Text(p, "kind") == action.ToString());
                string reason = denied;
                if (reason.Length == 0 && !fresh) reason = "Получаем доступные действия. Обновите сведения.";
                if (reason.Length == 0 && Flag(policy, "reserved")) reason = "Предмет зарезервирован текущим действием";
                if (reason.Length == 0 && (permission == null || !Flag(permission, "can")))
                    reason = Text(permission, "reason").Length > 0 ? Text(permission, "reason") : "Действие сейчас недоступно";
                return new ActionSnapshot { Action = action, Allowed = reason.Length == 0, Reason = reason };
            }).ToArray();
        }
        string StateDenied()
        {
            if (territoryBridge?.HasPendingMutation == true) return "Дождитесь подтверждения действия с территорией";
            if (actor.Life.Value != (int)S2LifeState.Conscious) return "Персонаж не в сознании";
            if (actor.Sleeping.Value) return "Сначала проснитесь";
            if (actor.ArrivalSelectionAllowed.Value) return "Сначала выберите вход в мир";
            if (actor.S3ControlBlocked.Value || game.S3Blocking) return "Дождитесь сохранения обязательного предупреждения";
            if (game.Network != null && actor.ActionEnds.Value > game.Network.ServerTime.Time) return "Завершите текущее действие: предметы могут быть зарезервированы";
            return "";
        }

        void ItemRequested(ItemIntent intent)
        {
            if (itemPending != null || commercePending != null || actor == null) return;
            var owned = OwnedItems();
            var candidate = owned.FirstOrDefault(i => i.Id.ToString() == intent.ItemId && TopLevel(i));
            var allowed = candidate.Template == 0 ? null : Actions(candidate, owned).FirstOrDefault(a => a.Action == intent.Action);
            if (intent.Revision != InventoryRevision() || allowed == null || !allowed.Allowed || !Guid.TryParse(intent.ItemId, out var item))
            { message = allowed?.Reason ?? "Предмет изменился. Обновите инвентарь."; gameplay.CompleteItemRequest(); ApplyInventory(true); return; }
            var request = new ItemRequest { Operation = Guid.NewGuid(), Actor = actorId, Item = item, Action = S2Action.Hands };
            switch (intent.Action)
            {
                case ItemAction.StowHands: request.Item = Guid.Empty; break;
                case ItemAction.Equip: request.Action = S2Action.Equip; request.Target = 1; break;
                case ItemAction.Unequip: request.Action = S2Action.Equip; request.Target = 0; break;
                case ItemAction.Use: request.Action = S2Action.Use; break;
            }
            itemPending = request;
            message = "";
            SendItem();
            ApplyInventory(true);
        }
        void SendItem()
        {
            if (itemPending == null || itemPending.Actor != actorId || actor == null || !actor.IsSpawned) return;
            itemPending.Sent = Time.unscaledTime;
            actor.Request(itemPending.Action, itemPending.Item, itemPending.Target, S2BodyPart.Chest, itemPending.Operation);
        }
        void PollItemReceipt()
        {
            if (itemPending == null || itemPending.Actor != actorId) return;
            if (!Guid.TryParse(actor.LastActionOperation.Value.ToString(), out var operation) || operation != itemPending.Operation) return;
            if (actor.LastActionResult.Value != 1 && actor.LastActionResult.Value != 2) return;
            message = actor.Message.Value.ToString();
            itemPending = null;
            ApplyInventory(true);
            gameplay.CompleteItemRequest();
        }

        TradeCatalogSnapshot BuildCatalog()
        {
            var model = transport?.ReadSection("traders") as JArray;
            var allOwned = OwnedItems();
            var owned = allOwned.Where(TopLevel).ToDictionary(i => i.Id.ToString(), StringComparer.Ordinal);
            bool fresh = PolicyFresh(allOwned);
            bool waiting = commercePending != null || itemPending != null;
            var traders = new List<TraderSnapshot>();
            foreach (var trader in model ?? new JArray())
            {
                bool near = Flag(trader, "near");
                var rows = Rows(trader, "rows").ToList();
                var sale = new List<SaleItemSnapshot>();
                foreach (var offer in Rows(trader, "ownedSaleItems"))
                {
                    if (!owned.TryGetValue(Text(offer, "id"), out var item)) continue;
                    string reason = StateDenied();
                    if (!near) reason = "Подойдите к торговцу";
                    else if (!fresh) reason = "Получаем доступные действия. Обновите сведения.";
                    else if (waiting) reason = "Дождитесь ответа мира";
                    else if (!Flag(offer, "canQuote")) reason = Text(offer, "reason").Length > 0 ? Text(offer, "reason") : "Торговец не принимает этот экземпляр";
                    sale.Add(new SaleItemSnapshot { ItemId = item.Id.ToString(), Name = Text(offer, "name"), CanQuote = reason.Length == 0,
                        Icon = S3ItemIcons.For((S1ItemTemplate)item.Template), Category = Category((S1ItemTemplate)item.Template), WeightGrams = PolicyItem(item.Id.ToString()) == null ? -1 : Long(PolicyItem(item.Id.ToString()), "weightGrams"),
                        Description = "Весь экземпляр и вложенные части. Итог и возвращаемые части — после расчёта мира.", DeniedReason = reason });
                }
                traders.Add(new TraderSnapshot
                {
                    Id = Text(trader, "id"), Name = Text(trader, "name"), Near = near,
                    AccessReason = near ? "" : "Подойдите к торговцу в сознании",
                    Catalog = rows.Select(row => new CatalogEntrySnapshot
                    {
                        Id = Text(row, "id"), Name = Text(row, "name"), Stock = Number(row, "stock"),
                        Icon = S3ItemIcons.For((S1ItemTemplate)Number(row, "template")), Category = Category((S1ItemTemplate)Number(row, "template")),
                        CanQuote = !waiting && near && Flag(row, "sell") && Number(row, "stock") > 0 && StateDenied().Length == 0,
                        DeniedReason = waiting ? "Дождитесь ответа мира" : !near ? "Подойдите к торговцу" : !Flag(row, "sell") ? "Продажа этой позиции закрыта" : Number(row, "stock") <= 0 ? "Нет в наличии" : StateDenied(),
                        Description = "Цена, состав и источник оплаты — в котировке мира."
                    }).ToArray(),
                    SaleItems = sale.ToArray()
                });
            }
            var pages = transport?.ReadSection("pages");
            bool hasMore = Flag(pages, "hasMore") || Flag(pages?["traders"], "hasMore") || (model?.Any(t => Flag(t, "rowsHasMore")) ?? false);
            return new TradeCatalogSnapshot { State = model == null ? ViewState.Loading : traders.Count == 0 ? ViewState.Empty : ViewState.Ready,
                Traders = traders.ToArray(), Revision = "catalog:" + actorId, HasMore = hasMore,
                Message = commercePending == null ? message : "Ожидаем расчёт мира…" };
        }
        void ApplyCatalog()
        {
            var snapshot = BuildCatalog();
            string stamp = SnapshotStamp(snapshot);
            if (stamp == catalogStamp) return;
            catalogStamp = stamp;
            commerce.ApplyCatalog(snapshot);
        }

        void QuoteRequested(QuoteIntent intent)
        {
            if (commercePending != null || itemPending != null) return;
            var trader = BuildCatalog().Traders.FirstOrDefault(t => t.Id == intent.TraderId);
            bool valid = trader != null && trader.Near && intent.Revision == "catalog:" + actorId && StateDenied().Length == 0;
            if (intent.Direction == TradeDirection.Buy) valid &= intent.Quantity > 0 && (trader?.Catalog.Any(r => r.Id == intent.CatalogId && r.CanQuote && intent.Quantity <= r.Stock) ?? false);
            else valid &= trader?.SaleItems.Any(i => i.ItemId == intent.ItemId && i.CanQuote) ?? false;
            if (!valid) { message = "Условия изменились. Обновите каталог и выберите вещь заново."; commerce.CompleteQuoteRequest(); ApplyCatalog(); return; }
            var args = new JObject { ["trader"] = intent.TraderId };
            if (intent.Direction == TradeDirection.Buy) { args["catalog"] = intent.CatalogId; args["quantity"] = intent.Quantity; }
            else args["item"] = intent.ItemId;
            displayedContext = null;
            var context = new QuoteContext { Direction = intent.Direction, Trader = intent.TraderId, TraderName = trader.Name, Args = (JObject)args.DeepClone() };
            commercePending = new CommerceRequest { Operation = Guid.NewGuid(), Actor = actorId,
                Action = intent.Direction == TradeDirection.Buy ? "shop-quote" : "shop-sale-quote", Args = args, Context = context, Epoch = viewEpoch };
            message = "";
            SendCommerce();
        }
        void SendCommerce()
        {
            if (commercePending == null || commercePending.Actor != actorId || transport == null) return;
            commercePending.Sent = Time.unscaledTime;
            transport.Request(commercePending.Action, (JObject)commercePending.Args.DeepClone(), commercePending.Operation);
        }
        void RetryPending()
        {
            if (itemPending != null && Time.unscaledTime - itemPending.Sent >= RetrySeconds) SendItem();
            if (commercePending != null && Time.unscaledTime - commercePending.Sent >= RetrySeconds) SendCommerce();
        }

        void ResponseReceived(JObject response)
        {
            if (response["inventory"] is JObject policy)
            {
                inventoryPolicy = (JObject)policy.DeepClone();
                inventoryStamp = "";
            }
            catalogStamp = "";
            ValidateDisplayedQuote();
            if (commercePending == null || commercePending.Actor != actorId || !Guid.TryParse(Text(response, "operation"), out var operation) || operation != commercePending.Operation) return;
            var completed = commercePending;
            commercePending = null;
            message = transport.LastMessage;
            bool isQuote = completed.Action == "shop-quote" || completed.Action == "shop-sale-quote";
            if (isQuote) commerce.CompleteQuoteRequest();
            else gameplay.CompleteTradeRequest();
            var quote = Field(response["detail"], "trade") as JObject;
            bool failed = Text(response, "error").Length > 0;
            if (isQuote && !failed && quote != null && completed.Epoch == viewEpoch && commerce.IsOpen && completed.Context != null)
            {
                displayedContext = completed.Context;
                displayedQuote = (JObject)quote.DeepClone();
                displayedToken = Text(quote, "Token");
                displayedRevision = operation.ToString("D");
                quoteGroup = Text(transport.ReadSection("group"), "id");
                quoteVisible = true;
                commerce.Close();
                gameplay.ShowTrade(BuildTrade(quote, completed.Context));
            }
            else if (!isQuote)
            {
                displayedContext = null;
                displayedQuote = null;
                displayedToken = displayedRevision = "";
                quoteVisible = false;
            }
            if (actor != null) ApplyInventory(true);
            if (commerce.IsOpen) ApplyCatalog();
            // Ответ обновляет модели, но после закрытия не возвращает владельца в окно котировки.
        }

        TradeSnapshot BuildTrade(JObject quote, QuoteContext context)
        {
            var originalLines = Rows(quote, "Lines").ToArray();
            S1ItemTemplate previewType = 0;
            bool onePreview = originalLines.Length == 1 && Enum.TryParse(Text(originalLines[0], "Template"), out previewType) && Enum.IsDefined(typeof(S1ItemTemplate), previewType);
            var lines = Rows(quote, "Lines").Select(line => new TradeLineSnapshot
            {
                Name = LineName(line), Quantity = Number(line, "Quantity"), Amount = Long(line, "Total"),
                Disposition = context.Direction == TradeDirection.Buy ? "К получению" : Flag(line, "Sold") ? "Продаётся" :
                    "Возвращается" + (Text(line, "Reason").Length > 0 ? ": " + Text(line, "Reason") : "")
            }).ToArray();
            return new TradeSnapshot
            {
                State = ViewState.Ready, TraderId = context.Trader, TraderName = context.TraderName,
                ItemName = lines.Length == 1 ? lines[0].Name : "Состав сделки · " + lines.Length + " позиций",
                PreviewIcon = onePreview ? S3ItemIcons.For(previewType) : null,
                Description = "Точный состав и итог подтверждены текущей котировкой мира.",
                Token = displayedToken, Revision = displayedRevision, Total = Long(quote, "Total"), Lines = lines,
                CanConfirm = displayedToken.Length > 0 && lines.Length > 0 && StateDenied().Length == 0,
                PaymentSource = context.Direction == TradeDirection.Sell ? "Зачисление на личный счёт" : Flag(quote, "UsesTreasury") ? "Казна группы · вся сумма" : "Личные средства · вся сумма",
                Direction = context.Direction == TradeDirection.Buy ? "Покупка" : "Продажа",
                Message = "Подтвердите точный состав, общую сумму и источник оплаты."
            };
        }
        string LineName(JToken line)
        {
            if (Enum.TryParse(Text(line, "Template"), out S1ItemTemplate template) && Enum.IsDefined(typeof(S1ItemTemplate), template)) return S2Hud.Name(template);
            string id = Text(line, "CatalogId");
            foreach (var trader in transport?.ReadSection("traders") as JArray ?? new JArray())
            {
                var row = Rows(trader, "rows").FirstOrDefault(r => Text(r, "id") == id);
                if (row != null) return Text(row, "name");
            }
            return "Предмет";
        }
        void ConfirmTrade(TradeIntent intent)
        {
            if (commercePending != null || itemPending != null || displayedContext == null) return;
            if (!quoteVisible || intent.TraderId != displayedContext.Trader || intent.Token != displayedToken || intent.Revision != displayedRevision || StateDenied().Length > 0)
            { message = "Котировка больше недоступна. Получите новый расчёт."; gameplay.CompleteTradeRequest(); return; }
            var context = displayedContext;
            var args = (JObject)context.Args.DeepClone();
            args["token"] = displayedToken;
            commercePending = new CommerceRequest { Operation = Guid.NewGuid(), Actor = actorId, Args = args, Context = context,
                Action = context.Direction == TradeDirection.Buy ? "shop-buy" : "shop-sell", Epoch = viewEpoch };
            // Токен переносится в неизменяемое намерение ровно один раз; новый клик не создаёт новую покупку.
            displayedToken = "";
            SendCommerce();
        }
        void ValidateDisplayedQuote()
        {
            if (!quoteVisible || displayedContext == null || commercePending != null || displayedToken.Length == 0) return;
            var trader = (transport?.ReadSection("traders") as JArray)?.FirstOrDefault(t => Text(t, "id") == displayedContext.Trader);
            var group = transport?.ReadSection("group");
            bool treasuryRevoked = Flag(displayedQuote, "UsesTreasury") && (quoteGroup.Length == 0 || Text(group, "id") != quoteGroup || !Flag(group, "tradeFunding"));
            if (trader != null && Flag(trader, "near") && StateDenied().Length == 0 && !treasuryRevoked) return;
            displayedToken = "";
            gameplay.CompleteTradeRequest();
            message = "Доступ к котировке изменился. Вернитесь в каталог и получите новый расчёт.";
            if (displayedQuote != null)
            {
                var stale = BuildTrade(displayedQuote, displayedContext);
                stale.State = ViewState.Stale;
                stale.CanConfirm = false;
                stale.Message = message;
                gameplay.ShowTrade(stale);
            }
        }
        void RefreshRequested()
        {
            ApplyInventory(true);
            if (commercePending != null || itemPending != null) { RetryPending(); return; }
            if (quoteVisible && displayedContext != null)
            {
                var context = displayedContext;
                var args = (JObject)context.Args.DeepClone();
                ShowTradeCatalog();
                commercePending = new CommerceRequest { Operation = Guid.NewGuid(), Actor = actorId, Args = args, Context = context,
                    Action = context.Direction == TradeDirection.Buy ? "shop-quote" : "shop-sale-quote", Epoch = viewEpoch };
                SendCommerce();
            }
            else transport?.Request("view", new JObject());
        }

        sealed class VisualObjectStamp : Newtonsoft.Json.JsonConverter
        {
            public override bool CanConvert(Type type) => typeof(UnityEngine.Object).IsAssignableFrom(type);
            public override void WriteJson(Newtonsoft.Json.JsonWriter writer, object value, Newtonsoft.Json.JsonSerializer serializer)
            { writer.WriteValue(value is UnityEngine.Object visual && visual != null ? visual.GetInstanceID() : 0); }
            public override object ReadJson(Newtonsoft.Json.JsonReader reader, Type type, object existing, Newtonsoft.Json.JsonSerializer serializer) => throw new NotSupportedException();
        }
        static readonly Newtonsoft.Json.JsonSerializerSettings StampSettings = new Newtonsoft.Json.JsonSerializerSettings { Converters = { new VisualObjectStamp() } };
        static string SnapshotStamp(object snapshot) => Newtonsoft.Json.JsonConvert.SerializeObject(snapshot, StampSettings);
        string InventoryRevision() => "owner:" + actorId + ":" + Long(inventoryPolicy, "version");
        JToken PolicyItem(string id) => Rows(inventoryPolicy, "items").FirstOrDefault(i => Text(i, "id") == id);
        bool PolicyFresh(List<S2ItemView> owned)
        {
            if (inventoryPolicy == null) return false;
            var policies = Rows(inventoryPolicy, "items").ToList();
            if (policies.Count != owned.Count) return false;
            // Каналы custom message и NetworkList могут обогнать друг друга: сравниваем данные сервера,
            // а не локальный снимок в момент получения ответа.
            foreach (var item in owned)
            {
                var policy = policies.FirstOrDefault(i => Text(i, "id") == item.Id.ToString());
                if (policy == null || Text(policy, "parent") != item.Parent.ToString() || Number(policy, "template") != item.Template
                    || Number(policy, "slot") != item.Slot || Number(policy, "quantity") != item.Quantity
                    || (float?)policy["condition"] != item.Condition || (float?)policy["maximum"] != item.Maximum
                    || (float?)policy["charge"] != item.Charge
                    || Number(policy, "boltState") != (byte)item.BoltState || Number(policy, "chamberState") != (byte)item.ChamberState) return false;
            }
            return true;
        }
        string ItemDescription(S2ItemView item, List<S2ItemView> owned)
        {
            var type = (S1ItemTemplate)item.Template;
            string text = "";
            var policy = PolicyItem(item.Id.ToString());
            if (policy == null) text = "Получаем сведения о массе и доступных действиях.\n";
            if (Flag(policy, "reserved")) text += "Зарезервирован текущим действием.\n";
            if (Flag(policy, "contaminated")) text += "Загрязнён.\n";
            if(S3WeaponCatalog.IsFirearm(type)&&item.BoltState==(byte)S3BoltState.Jammed)text+="Задержка оружия. Устранить: "+S2Controls.Current.OperateBolt+"; действие требует 2,5 с неподвижности.\n";
            if (type == S1ItemTemplate.Rifle) text += "Съёмный магазин: 30 патронов 5,45. Патронник: " + (item.ChamberState == (byte)S3ChamberState.Live ? "1 патрон" : "пуст") + ". Затвор: " + S2Controls.Current.OperateBolt + "; смена магазина: " + S2Controls.Current.Reload + ".";
            if (type == S1ItemTemplate.M700) text += "Несъёмный магазин: 5 патронов .308. Отдельный патронник: " + (item.ChamberState == (byte)S3ChamberState.Live ? "1 патрон" : item.ChamberState == (byte)S3ChamberState.Spent ? "стреляная гильза" : "пуст") + ".\nЗатвор: " + (item.BoltState == (byte)S3BoltState.Open ? "открыт" : "закрыт") + ". Управление: " + S2Controls.Current.OperateBolt + ", снарядить один патрон: " + S2Controls.Current.Reload + ".";
            if (type == S1ItemTemplate.Water) text += "Вода: " + item.Charge.ToString("F0") + " мл.";
            else if (type == S1ItemTemplate.Battery || type == S1ItemTemplate.Artifact) text += (type == S1ItemTemplate.Artifact ? "Осталось активности: " : "Заряд: ") + item.Charge.ToString("F0") + " с.";
            foreach (var child in owned.Where(i => i.Parent.ToString() == item.Id.ToString()))
                text += "\nВложено: " + S2Hud.Name((S1ItemTemplate)child.Template) + " ×" + child.Quantity + " · H " + child.Condition.ToString("F0") + "/M " + child.Maximum.ToString("F0");
            if (type == S1ItemTemplate.Bandage || type == S1ItemTemplate.Medkit || type >= S1ItemTemplate.Saline && type <= S1ItemTemplate.Antibiotic)
                text += "\nПрименение здесь — к груди. Выбор части тела и помощь другому доступны в прежнем меню: F8 → F1.";
            return text.Trim();
        }
        static EquipmentSnapshot[] Equipment(List<S2ItemView> owned)
        {
            var slots = new List<EquipmentSnapshot>();
            foreach (S1ItemSlot slot in Enum.GetValues(typeof(S1ItemSlot)))
            {
                if (slot == S1ItemSlot.Storage || slot == S1ItemSlot.Attachment) continue;
                var item = owned.FirstOrDefault(i => TopLevel(i) && i.Slot == (byte)slot);
                slots.Add(new EquipmentSnapshot { Slot = SlotName(slot), ItemId = item.Template == 0 ? "" : item.Id.ToString(), ItemName = item.Template == 0 ? "Не занято" : S2Hud.Name((S1ItemTemplate)item.Template) });
            }
            foreach (var item in owned.Where(i => i.Slot == (byte)S1ItemSlot.Attachment))
            {
                var parent = owned.FirstOrDefault(i => i.Id.Equals(item.Parent));
                slots.Add(new EquipmentSnapshot { Slot = "Крепление · " + (parent.Template == 0 ? "предмет" : S2Hud.Name((S1ItemTemplate)parent.Template)),
                    ItemId = parent.Template == 0 ? "" : parent.Id.ToString(), ItemName = S2Hud.Name((S1ItemTemplate)item.Template) });
            }
            return slots.ToArray();
        }
        static string SlotName(S1ItemSlot slot)
        {
            switch (slot)
            {
                case S1ItemSlot.Storage: return "В инвентаре"; case S1ItemSlot.Weapon: return "Оружие";
                case S1ItemSlot.Torso: return "Куртка"; case S1ItemSlot.Pants: return "Брюки"; case S1ItemSlot.Boots: return "Обувь";
                case S1ItemSlot.Backpack: return "Рюкзак"; case S1ItemSlot.Sheath: return "Ножны"; case S1ItemSlot.CaseMount: return "Крепление контейнера";
                case S1ItemSlot.Hands: return "В руках"; case S1ItemSlot.Armor: return "Бронежилет"; case S1ItemSlot.Headgear: return "Головной убор";
                default: return "Вложенное крепление";
            }
        }
        static ItemCategory Category(S1ItemTemplate type)
        {
            if (S3WeaponCatalog.IsFirearm(type) || S3WeaponCatalog.IsAmmo(type) || type == S1ItemTemplate.Knife || type == S1ItemTemplate.Magazine || type == S1ItemTemplate.M700FixedMagazine || type == S1ItemTemplate.P9Magazine) return ItemCategory.Weapons;
            if (type == S1ItemTemplate.Torso || type == S1ItemTemplate.Pants || type == S1ItemTemplate.Boots || type == S1ItemTemplate.Backpack || type == S1ItemTemplate.ArmorVest || type == S1ItemTemplate.Helmet || type == S1ItemTemplate.Detector || type == S1ItemTemplate.ArtifactCase || type == S1ItemTemplate.Radio) return ItemCategory.Equipment;
            if (type == S1ItemTemplate.Cloth || type == S1ItemTemplate.Metal || type == S1ItemTemplate.Battery) return ItemCategory.Materials;
            if (type == S1ItemTemplate.Food || type == S1ItemTemplate.Water || type == S1ItemTemplate.Bandage || type == S1ItemTemplate.Medkit || type == S1ItemTemplate.RepairKit || type >= S1ItemTemplate.Saline && type <= S1ItemTemplate.Antibiotic) return ItemCategory.Supplies;
            return ItemCategory.Other;
        }

        void BuildNavigation()
        {
            navigation = new GameObject("GameplayNavigation", typeof(RectTransform));
            var rect = (RectTransform)navigation.transform;
            rect.SetParent(canvasRoot.transform, false); rect.anchorMin = new Vector2(.52f, .945f); rect.anchorMax = new Vector2(.965f, .995f); rect.offsetMin = rect.offsetMax = Vector2.zero;
            NavigationButton(rect, "Снаряжение", 0, ShowInventory);
            NavigationButton(rect, "Торговля", 1, ShowTradeCatalog);
            NavigationButton(rect, "Территории", 2, ShowTerritories);
            if (game.S4WorldProfile) NavigationButton(rect, "Зона", 3, ShowZoneEquipment);
            if(game.S4WorldProfile)NavigationButton(rect,"Транспорт",4,ShowVehicleMarket);
            if(game.S4WorldProfile)NavigationButton(rect,"Источники",5,ShowWorldResources);
            NavigationButton(rect,game.S4WorldProfile?"Действия · F8":"Другие действия · F8",game.S4WorldProfile?6:3,OpenLegacy);
        }
        void NavigationButton(RectTransform parent, string label, int column, Action clicked)
        {
            var go = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button));
            var rect = (RectTransform)go.transform; rect.SetParent(parent, false);
            float columns = game.S4WorldProfile ? 7f : 4f;
            rect.anchorMin = new Vector2(column / columns, 0); rect.anchorMax = new Vector2((column + 1) / columns, 1);
            rect.offsetMin = new Vector2(3, 3); rect.offsetMax = new Vector2(-3, -3);
            go.GetComponent<Image>().color = PresentationTheme.Raised;
            go.AddComponent<ApprovedFocusRing>();
            go.GetComponent<Button>().onClick.AddListener(() => clicked());
            var text = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            var tr = (RectTransform)text.transform; tr.SetParent(rect, false); tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = tr.offsetMax = Vector2.zero;
            var tmp = text.GetComponent<TextMeshProUGUI>(); tmp.richText = false; tmp.font = font; tmp.text = label; tmp.fontSize = 18; tmp.alignment = TextAlignmentOptions.Center; tmp.raycastTarget = false;
        }
        static JToken Field(JToken token, string key) => (token as JObject)?[key];
        static string Text(JToken token, string key) => Field(token, key)?.Type == JTokenType.Null ? "" : (string)Field(token, key) ?? "";
        static bool Flag(JToken token, string key) => (bool?)Field(token, key) ?? false;
        static int Number(JToken token, string key) => (int?)Field(token, key) ?? 0;
        static long Long(JToken token, string key) => (long?)Field(token, key) ?? 0;
        static IEnumerable<JToken> Rows(JToken token, string key) => Field(token, key) as JArray ?? Enumerable.Empty<JToken>();

        void OnDestroy()
        {
            initialized = false;
            if (game != null && ReferenceEquals(game.Presentation, this)) game.Presentation = null;
            if (transport != null) transport.ResponseReceived -= ResponseReceived;
            if (vehicleBridge != null) { vehicleBridge.ModalChanged -= ModalChanged; vehicleBridge.enabled = false; Destroy(vehicleBridge); }
            if (populationBridge != null) { populationBridge.enabled = false; Destroy(populationBridge); }
            if (canvasRoot != null) Destroy(canvasRoot);
            if (ownedEventSystem != null) Destroy(ownedEventSystem);
            if (font != null) PresentationFont.DestroyRuntime(font);
            if (characterPreview != null) Destroy(characterPreview);
            ownerMap.Dispose();
        }
        void OnDisable()
        {
            if (!initialized) return;
            CloseAll();
            if (canvasRoot != null) canvasRoot.SetActive(false);
        }
    }
}
