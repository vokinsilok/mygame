--- Mac65
+++ S4-rebased65
@@ -22,4 +22,9 @@
         GameplayPresentation gameplay;
         CommercePresentation commerce;
+        TerritoryPresentation territoryView;
+        S4TerritoryPresentationBridge territoryBridge;
+        S4VehicleClientBridge vehicleBridge;
+        S4ZoneMenuBridge zoneMenu;
+        S4PopulationClientBridge populationBridge;
         TMP_FontAsset font;
         DevGame.S2.Content.S2CharacterPreview characterPreview;
@@ -83,5 +88,5 @@
 
         public bool IsActive => initialized && isActiveAndEnabled && game != null && game.LocalPlayer != null;
-        bool HasModal => initialized && (gameplay.HasModal || commerce.IsOpen);
+        bool HasModal => initialized && (gameplay.HasModal || commerce.IsOpen || (territoryBridge?.IsOpen ?? false) || (vehicleBridge?.IsOpen ?? false) || (zoneMenu?.IsOpen ?? false));
         bool Capturing => S2SettingsPanel.IsCapturing || (game?.CommunicationOverlay?.IsCapturing ?? false);
         public bool IsTextEditing
@@ -126,4 +131,17 @@
                 commerce = canvasRoot.AddComponent<CommercePresentation>();
                 commerce.Initialize((RectTransform)canvasRoot.transform, font);
+                territoryView = canvasRoot.AddComponent<TerritoryPresentation>();
+                territoryView.Initialize((RectTransform)canvasRoot.transform, font);
+                territoryBridge = canvasRoot.AddComponent<S4TerritoryPresentationBridge>();
+                territoryBridge.Initialize(game, territoryView);
+                vehicleBridge = gameObject.AddComponent<S4VehicleClientBridge>();
+                vehicleBridge.Initialize(game, (RectTransform)canvasRoot.transform, font);
+                vehicleBridge.ModalChanged += ModalChanged;
+                populationBridge = gameObject.AddComponent<S4PopulationClientBridge>();
+                populationBridge.Initialize(game, (RectTransform)canvasRoot.transform, font);
+                territoryView.CloseRequested += CloseAll;
+                territoryView.ModalChanged += ModalChanged;
+                zoneMenu = canvasRoot.AddComponent<S4ZoneMenuBridge>();
+                zoneMenu.Initialize(game, (RectTransform)canvasRoot.transform, font, CloseAll);
                 gameplay.ItemRequested += ItemRequested;
                 gameplay.TradeConfirmed += ConfirmTrade;
@@ -214,5 +232,6 @@
             if (Application.isFocused && !Capturing)
             {
-                if (Input.GetKeyDown(KeyCode.Escape) && HasModal) CloseAll();
+                if (Input.GetKeyDown(KeyCode.Escape) && HasModal)
+                { if (!(territoryBridge?.IsOpen == true && territoryBridge.Back())) CloseAll(); }
                 else if (!IsTextEditing && Input.GetKeyDown(KeyCode.F8)) OpenLegacy();
                 else if (!IsTextEditing && Input.GetKeyDown(S2Controls.Current.Inventory))
@@ -270,4 +289,17 @@
             commerce.ShowCatalog(BuildCatalog());
             transport?.Request("view", new JObject());
+        }
+        public void ShowTerritories()
+        {
+            if (!IsActive || Capturing || game.LocalPlayer.ArrivalSelectionAllowed.Value || game.LocalPlayer.S3ControlBlocked.Value || game.S3Blocking) return;
+            CloseViews();
+            game.GetComponent<S2Hud>()?.Close();
+            territoryBridge?.Show();
+        }
+        public void ShowZoneEquipment()
+        {
+            if (!IsActive || Capturing || !game.S4WorldProfile || game.LocalPlayer.ArrivalSelectionAllowed.Value || game.LocalPlayer.S3ControlBlocked.Value || game.S3Blocking) return;
+            CloseViews(); game.GetComponent<S2Hud>()?.Close(); zoneMenu?.Show();
+            game.SuppressActionsUntilReleased(); ApplyInputBlock();
         }
         public void CloseAll()
@@ -291,4 +323,8 @@
             gameplay.CloseAll();
             commerce.Close();
+            territoryBridge?.Close();
+            vehicleBridge?.Close();
+            zoneMenu?.Close();
+            populationBridge?.Interrupt();
         }
         void OpenLegacy()
@@ -404,4 +440,5 @@
         string StateDenied()
         {
+            if (territoryBridge?.HasPendingMutation == true) return "Дождитесь подтверждения действия с территорией";
             if (actor.Life.Value != (int)S2LifeState.Conscious) return "Персонаж не в сознании";
             if (actor.Sleeping.Value) return "Сначала проснитесь";
@@ -750,5 +787,7 @@
             NavigationButton(rect, "Снаряжение", 0, ShowInventory);
             NavigationButton(rect, "Торговля", 1, ShowTradeCatalog);
-            NavigationButton(rect, "Другие действия · F8", 2, OpenLegacy);
+            NavigationButton(rect, "Территории", 2, ShowTerritories);
+            if (game.S4WorldProfile) NavigationButton(rect, "Зона", 3, ShowZoneEquipment);
+            NavigationButton(rect, "Другие действия · F8", game.S4WorldProfile ? 4 : 3, OpenLegacy);
         }
         void NavigationButton(RectTransform parent, string label, int column, Action clicked)
@@ -756,11 +795,13 @@
             var go = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button));
             var rect = (RectTransform)go.transform; rect.SetParent(parent, false);
-            rect.anchorMin = new Vector2(column / 3f, 0); rect.anchorMax = new Vector2((column + 1) / 3f, 1);
+            float columns = game.S4WorldProfile ? 5f : 4f;
+            rect.anchorMin = new Vector2(column / columns, 0); rect.anchorMax = new Vector2((column + 1) / columns, 1);
             rect.offsetMin = new Vector2(3, 3); rect.offsetMax = new Vector2(-3, -3);
-            go.GetComponent<Image>().color = new Color(.10f, .13f, .14f, .98f);
+            go.GetComponent<Image>().color = PresentationTheme.Raised;
+            go.AddComponent<ApprovedFocusRing>();
             go.GetComponent<Button>().onClick.AddListener(() => clicked());
             var text = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
             var tr = (RectTransform)text.transform; tr.SetParent(rect, false); tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = tr.offsetMax = Vector2.zero;
-            var tmp = text.GetComponent<TextMeshProUGUI>(); tmp.font = font; tmp.text = label; tmp.fontSize = 18; tmp.alignment = TextAlignmentOptions.Center; tmp.raycastTarget = false;
+            var tmp = text.GetComponent<TextMeshProUGUI>(); tmp.richText = false; tmp.font = font; tmp.text = label; tmp.fontSize = 18; tmp.alignment = TextAlignmentOptions.Center; tmp.raycastTarget = false;
         }
         static JToken Field(JToken token, string key) => (token as JObject)?[key];
@@ -776,4 +817,6 @@
             if (game != null && ReferenceEquals(game.Presentation, this)) game.Presentation = null;
             if (transport != null) transport.ResponseReceived -= ResponseReceived;
+            if (vehicleBridge != null) { vehicleBridge.ModalChanged -= ModalChanged; vehicleBridge.enabled = false; Destroy(vehicleBridge); }
+            if (populationBridge != null) { populationBridge.enabled = false; Destroy(populationBridge); }
             if (canvasRoot != null) Destroy(canvasRoot);
             if (ownedEventSystem != null) Destroy(ownedEventSystem);
