using System;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using T = DevGame.Presentation.PresentationTheme;
using U = DevGame.Presentation.ApprovedUi;

namespace DevGame.Presentation
{
    // Canvas/TMP. Ввод, курсор, доставка команд и authoritative eligibility остаются в app.
    public sealed class TerritoryPresentation : MonoBehaviour
    {
        public event Action<TerritoryIntent> ActionConfirmed;
        public event Action<TerritoryPageIntent> PageRequested;
        public event Action<string> BattleSelected;
        public event Action<TerritoryAlliancePageIntent> AlliancePageRequested;
        public event Action RefreshRequested, RetryRequested, CloseRequested;
        public event Action<bool> ModalChanged;
        public bool IsOpen => root != null && root.gameObject.activeSelf;
        public bool HasConfirmation => confirmationKey.Length > 0;
        TMP_FontAsset font;
        RectTransform root, navigation, center, details, confirmation;
        TextMeshProUGUI status;
        TerritoryMenuSnapshot model = new TerritoryMenuSnapshot();
        TerritorySection section;
        string selected = "", query = "", start = "", quantity = "1", allianceQuery = "";
        string confirmationKey = "", confirmationRevision = "";
        long confirmationStart;
        int confirmationQuantity;
        bool focusDetail;

        public void Initialize(RectTransform canvasRoot, TMP_FontAsset cyrillicFont)
        {
            if (root != null) throw new InvalidOperationException("Territory menu already initialized.");
            if (canvasRoot == null || canvasRoot.GetComponentInParent<Canvas>() == null) throw new ArgumentException("A gameplay Canvas is required.", nameof(canvasRoot));
            font = cyrillicFont != null ? cyrillicFont : throw new ArgumentNullException(nameof(cyrillicFont));
            root = U.Frame(canvasRoot, font, "ТЕРРИТОРИИ", () => CloseRequested?.Invoke(), out var body, out status, "МИР / ГРУППЫ");
            U.ThreeColumns(body, out navigation, out center, out details);
            root.gameObject.SetActive(false);
        }
        public void Show(TerritoryMenuSnapshot snapshot)
        {
            Apply(snapshot); root.gameObject.SetActive(true); Canvas.ForceUpdateCanvases(); Render();
            ModalChanged?.Invoke(true); PresentationNavigation.SelectFirst(root);
        }
        public void Apply(TerritoryMenuSnapshot snapshot)
        {
            if (root == null) throw new InvalidOperationException("Territory menu is not initialized.");
            model = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
            if (confirmationKey.Length > 0)
            {
                var action = FindAction(confirmationKey);
                if (action == null || action.Revision != confirmationRevision || model.State == ViewState.Denied || model.State == ViewState.Loading) ClearConfirmation();
            }
            if (IsOpen) Render();
        }
        public void ResetOwner(TerritoryMenuSnapshot snapshot)
        {
            selected = query = start = allianceQuery = ""; quantity = "1"; section = TerritorySection.Territories;
            ClearConfirmation(); Apply(snapshot); Close();
        }
        public void Close()
        {
            if (root == null) return;
            ClearConfirmation(); root.gameObject.SetActive(false); ModalChanged?.Invoke(false);
        }
        // Escape сначала возвращает из подтверждения; app решает, когда закрыть весь экран.
        public bool Back()
        {
            if (confirmationKey.Length == 0) return false;
            ClearConfirmation(); Render(); PresentationNavigation.SelectFirst(details); return true;
        }
        void OnDisable() { Close(); }
        bool CanAct() => !model.Pending && model.State == ViewState.Ready;
        static string Known(string value, string missing) => string.IsNullOrWhiteSpace(value) ? missing : value;
        static string TimeMsk(long unix)
        {
            if (unix <= 0) return "Время не указано";
            try { return DateTimeOffset.FromUnixTimeMilliseconds(unix).ToOffset(TimeSpan.FromHours(3)).ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture) + " МСК"; }
            catch (ArgumentOutOfRangeException) { return "Время недоступно"; }
        }
        static string Remaining(long milliseconds)
        {
            var span = TimeSpan.FromMilliseconds(Math.Max(0, milliseconds));
            return span.TotalHours >= 1 ? ((int)span.TotalHours) + " ч " + span.Minutes + " мин" : Math.Max(1, (int)Math.Ceiling(span.TotalMinutes)) + " мин";
        }
        void Render()
        {
            var saved = PresentationNavigation.Capture(root);
            U.Clear(navigation); U.Clear(center); U.Clear(details);
            var nav = U.ScrollPanel(navigation, font, "ОБЗОР МИРА");
            var captions = new[] { "Территории", "Расписание и очередь", "История боёв", "Мои награды" };
            for (int i = 0; i < captions.Length; i++)
            {
                var value = (TerritorySection)i;
                var button = Button(nav, "section:" + i, captions[i], () => Switch(value), true, 62);
                button.targetGraphic.color = section == value ? U.Selected : T.Raised;
            }
            Row(nav, "Все даты и время — по Москве (UTC+3).", 17, T.Muted, 72);
            if (model.PreparationRemainingMilliseconds > 0) Row(nav, "После запуска мира подготовка: ещё " + Remaining(model.PreparationRemainingMilliseconds) + ".", 17, T.Amber, 88);
            Button(nav, "refresh", "Обновить сведения", () => RefreshRequested?.Invoke(), true);
            if (model.RetryAvailable) Button(nav, "retry", "Повторить ожидание", () => RetryRequested?.Invoke(), true);
            string state = model.State == ViewState.Loading ? "Получаем сведения…" : model.State == ViewState.Denied ? "Сведения недоступны" : model.State == ViewState.Stale ? "Нужно обновить сведения" : "Мир / Территории";
            status.text = model.Pending ? Known(model.PendingCaption, "Ожидаем подтверждение мира…") : state + (string.IsNullOrWhiteSpace(model.Message) ? "" : " · " + model.Message);
            if (model.State == ViewState.Loading || model.State == ViewState.Denied)
            {
                var unavailable = U.ScrollPanel(center, font, captions[(int)section].ToUpperInvariant());
                Row(unavailable, state, 27, T.Ink, 72); Row(unavailable, model.Message, 20, T.Muted, 140);
                Row(U.ScrollPanel(details, font, "СВЕДЕНИЯ"), "Информация появится после ответа мира.", 20, T.Muted, 100);
            }
            else
            {
                if (section == TerritorySection.Territories) RenderTerritories();
                else if (section == TerritorySection.Rewards) RenderRewards();
                else RenderBattles(section == TerritorySection.History);
                if (confirmationKey.Length > 0) RenderConfirmation();
            }
            PresentationNavigation.Restore(root, saved);
            if (focusDetail) { PresentationNavigation.Top(details); PresentationNavigation.SelectFirst(details); focusDetail = false; }
        }
        void Switch(TerritorySection value)
        {
            if (section == value) return;
            section = value; selected = query = start = allianceQuery = ""; quantity = "1"; ClearConfirmation(); Render(); BattleSelected?.Invoke("");
        }
        void Select(string id) { selected = id; start = ""; quantity = "1"; ClearConfirmation(); focusDetail = true; Render(); }
        void SelectBattle(string id)
        {
            if (selected == id) return;
            allianceQuery = ""; Select(id); BattleSelected?.Invoke(id);
        }
        void RenderTerritories()
        {
            U.Heading(center, font, "ТЕРРИТОРИИ МИРА");
            var map = T.Rect("PublicTerritoryMap", center, new Vector2(0, 1), Vector2.one, new Vector2(16, -310), new Vector2(16, 68));
            // Только публичные границы территорий: ни игроков, ни групповых/скрытых отметок.
            RenderMap(map);
            var searchRect = T.Rect("Search", center, new Vector2(0, 1), Vector2.one, new Vector2(16, -372), new Vector2(16, 326));
            Input(searchRect, "territory-search", query, "Название территории…", false, text => { query = text; RenderTerritoryRows(); });
            var listArea = U.Inset(center, "TerritoryRows", 0, 388, 0, 0); T.Scroll(listArea, out territoryRows);
            RenderTerritoryRows();
            var site = (model.Territories ?? Array.Empty<TerritorySiteSnapshot>()).FirstOrDefault(t => t.Id == selected);
            var body = U.ScrollPanel(details, font, "ВЛАДЕНИЕ / УСЛУГИ");
            if (site == null) { Row(body, "Выберите территорию на схеме или в списке.", 23, T.Muted, 130); return; }
            Row(body, Known(site.Name, "Название территории недоступно"), 29, T.Ink, 88);
            Row(body, "Владелец\n" + Known(site.Owner, "Название группы недоступно"), 20, T.Muted, 80);
            Row(body, "Время нападений\n" + Known(site.Windows, "Не указано"), 20, T.Ink, 100);
            if (site.RestUntilUnixMilliseconds > 0) Row(body, "Защита после боя — до " + TimeMsk(site.RestUntilUnixMilliseconds), 19, T.Amber, 88);
            Row(body, Known(site.Benefits, "Сведения об услугах не получены."), 19, T.Ink, 170);
            RenderActions(body, site.Actions);
        }
        RectTransform territoryRows;
        void RenderTerritoryRows()
        {
            if (territoryRows == null) return;
            U.Clear(territoryRows); int count = 0;
            foreach (var site in model.Territories ?? Array.Empty<TerritorySiteSnapshot>())
            {
                if (site == null || (!string.IsNullOrEmpty(query) && (site.Name ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)) continue;
                var capture = site; ++count;
                var button = Button(territoryRows, "site:" + site.Id, Known(site.Name, "Название территории недоступно") + "\n" + Known(site.Owner, "Название группы недоступно"), () => Select(capture.Id), true, 84);
                button.targetGraphic.color = selected == site.Id ? U.Selected : T.Raised;
            }
            if (count == 0) Row(territoryRows, string.IsNullOrEmpty(query) ? "Территории ещё не опубликованы в этом мире." : "Территории с таким названием не найдены.", 20, T.Muted, 100);
        }
        void RenderMap(RectTransform parent)
        {
            U.Surface(parent, T.Back);
            var heading = T.Text(U.Inset(parent, "Caption", 10, 7, 10, 0), font, "СХЕМА ВЛАДЕНИЙ · СЕВЕР ↑", 13); heading.color = T.Muted; heading.GetComponent<RectTransform>().anchorMin = new Vector2(0, 1); heading.GetComponent<RectTransform>().offsetMin = new Vector2(10, -30);
            var area = U.Inset(parent, "Bounds", 28, 44, 28, 18);
            var sites = (model.Territories ?? Array.Empty<TerritorySiteSnapshot>()).Where(s => s != null && s.HasGeometry).ToArray();
            if (sites.Length == 0) { var empty = T.Text(area, font, "Границы территорий пока недоступны", 18); empty.alignment = TextAlignmentOptions.Center; empty.color = T.Muted; return; }
            double minX = sites.Min(s => s.X - (s.IsBox ? s.HalfWidth : s.Radius)), maxX = sites.Max(s => s.X + (s.IsBox ? s.HalfWidth : s.Radius));
            double minZ = sites.Min(s => s.Z - (s.IsBox ? s.HalfDepth : s.Radius)), maxZ = sites.Max(s => s.Z + (s.IsBox ? s.HalfDepth : s.Radius));
            // Один масштаб по обеим осям, без искажения реальной формы публичных границ.
            double span = Math.Max(1, Math.Max(maxX - minX, maxZ - minZ));
            double midX = (minX + maxX) / 2, midZ = (minZ + maxZ) / 2;
            var square = T.Rect("Square", area, new Vector2(.5f, .5f), new Vector2(.5f, .5f));
            float size = Math.Max(1, Math.Min(center.rect.width - 88, 190)); square.sizeDelta = new Vector2(size, size);
            square.pivot = new Vector2(.5f, .5f);
            foreach (var site in sites)
            {
                var capture = site;
                float x = (float)((site.X - midX) / span + .5), z = (float)((site.Z - midZ) / span + .5);
                float width = Math.Max(.01f, (float)(2 * (site.IsBox ? site.HalfWidth : site.Radius) / span));
                float height = Math.Max(.01f, (float)(2 * (site.IsBox ? site.HalfDepth : site.Radius) / span));
                var rect = T.Rect("boundary:" + site.Id, square, new Vector2(x - width / 2, z - height / 2), new Vector2(x + width / 2, z + height / 2));
                var image = rect.gameObject.AddComponent<TerritoryFootprintGraphic>(); image.Box = site.IsBox; image.color = selected == site.Id ? U.Selected : T.Raised; image.Border = selected == site.Id ? U.Green : U.Line; image.raycastTarget = true;
                var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = image; rect.gameObject.AddComponent<ApprovedFocusRing>(); button.onClick.AddListener(() => Select(capture.Id));
                var label = T.Text(U.Inset(rect, "Name", 2, 2, 2, 2), font, Known(site.Name, "Название недоступно"), 12); label.alignment = TextAlignmentOptions.Center;
            }
            var legend = T.Text(U.Inset(parent, "Legend", 10, 0, 10, 4), font, "Публичные границы · выберите владение на схеме", 12); legend.color = T.Muted; legend.GetComponent<RectTransform>().anchorMax = new Vector2(1, 0); legend.GetComponent<RectTransform>().offsetMax = new Vector2(-10, 22);
        }
        void RenderBattles(bool history)
        {
            var rows = history ? model.History : model.Schedule;
            var body = U.ScrollPanel(center, font, history ? "ИСТОРИЯ БОЁВ" : "РАСПИСАНИЕ / ОЧЕРЕДЬ");
            var page = history ? model.HistoryPage : model.SchedulePage;
            RenderPaging(body, page, history ? TerritorySection.History : TerritorySection.Schedule);
            foreach (var battle in rows ?? Array.Empty<TerritoryBattleSnapshot>())
            {
                if (battle == null) continue; var capture = battle;
                var button = Button(body, "battle:" + battle.Id, Known(battle.Territory, "Название территории недоступно") + "\n" + TimeMsk(battle.ScheduledUnixMilliseconds) + " · " + battle.Status, () => SelectBattle(capture.Id), true, 98);
                button.targetGraphic.color = selected == battle.Id ? U.Selected : T.Raised;
            }
            if (rows == null || rows.Length == 0) Row(body, history ? "На этой странице пока нет завершённых боёв." : "На этой странице пока нет назначенных боёв.", 21, T.Muted, 110);
            var detail = U.ScrollPanel(details, font, history ? "РЕЗУЛЬТАТ БОЯ" : "ПОДГОТОВКА К БОЮ");
            var chosen = (rows ?? Array.Empty<TerritoryBattleSnapshot>()).FirstOrDefault(b => b.Id == selected);
            if (chosen == null) { Row(detail, "Выберите бой в списке.", 23, T.Muted, 100); return; }
            Row(detail, Known(chosen.Territory, "Название территории недоступно"), 29, T.Ink, 88);
            Row(detail, chosen.Status + "\n" + TimeMsk(chosen.ScheduledUnixMilliseconds), 21, T.Amber, 90);
            Row(detail, "Нападающие\n" + Known(chosen.Attacker, "Название группы недоступно") + (chosen.AttackerAllies.Length > 0 ? "\nСоюзники: " + chosen.AttackerAllies : ""), 19, T.Ink, 116);
            Row(detail, "Защитники\n" + Known(chosen.Defender, "Название группы недоступно") + (chosen.DefenderAllies.Length > 0 ? "\nСоюзники: " + chosen.DefenderAllies : ""), 19, T.Ink, 116);
            if (chosen.QueueReason.Length > 0) Row(detail, "Причина ожидания\n" + chosen.QueueReason, 19, T.Amber, 100);
            if (chosen.NotBeforeUnixMilliseconds > chosen.ScheduledUnixMilliseconds) Row(detail, "Ближайший возможный старт\n" + TimeMsk(chosen.NotBeforeUnixMilliseconds), 19, T.Muted, 90);
            if (history) Row(detail, Known(chosen.Outcome, "Результат не получен") + "\n" + TimeMsk(chosen.CompletedUnixMilliseconds), 22, T.Ink, 110);
            if (chosen.HasProgress && chosen.Maximum > 0)
            {
                Row(detail, "ХОД ЗАХВАТА", 16, T.Muted, 30);
                var track = T.Rect("Progress", detail, Vector2.zero, Vector2.one); T.Height(track, 20); U.Surface(track, T.Back);
                float ratio = Mathf.Clamp01(chosen.Progress / chosen.Maximum);
                T.Panel(T.Rect("Fill", track, Vector2.zero, new Vector2(ratio, 1)), U.Green).raycastTarget = false;
                Row(detail, chosen.Progress.ToString("0.#", CultureInfo.GetCultureInfo("ru-RU")) + " / " + chosen.Maximum.ToString("0.#", CultureInfo.GetCultureInfo("ru-RU")), 18, T.Ink, 36);
            }
            RenderActions(detail, chosen.Actions);
            if (!history) RenderAlliances(detail, chosen.Id);
        }
        void RenderAlliances(Transform parent, string battleId)
        {
            Row(parent, "ПРИГЛАСИТЬ СОЮЗНИКА", 18, T.Muted, 45);
            var searchRect = T.Rect("AllianceSearch", parent, Vector2.zero, Vector2.one); T.Height(searchRect, 50);
            Input(searchRect, "alliance-query", allianceQuery, "Название группы…", false, text => allianceQuery = text);
            Button(parent, "alliance-search", "Найти", () => AlliancePageRequested?.Invoke(new TerritoryAlliancePageIntent { BattleId = battleId, Offset = 0, Query = allianceQuery }), !model.Pending);
            var alliance = model.Alliance;
            if (alliance == null || alliance.BattleId != battleId) { Row(parent, "Выберите бой и дождитесь разрешённых вариантов союзников.", 18, T.Muted, 88); return; }
            Row(parent, alliance.Page.Total >= 0 ? "Найдено: " + alliance.Page.Total : "Количество вариантов ещё не получено", 16, T.Muted, 34);
            if (alliance.Options.Length == 0) Row(parent, "Для этого боя подходящие варианты союзников не найдены.", 18, T.Muted, 82);
            else RenderActions(parent, alliance.Options);
            Button(parent, "alliance-prev", "Предыдущие группы", () => AlliancePageRequested?.Invoke(new TerritoryAlliancePageIntent { BattleId = battleId, Offset = Math.Max(0, alliance.Page.Offset - 16), Query = alliance.Query }), alliance.Page.Offset > 0 && !model.Pending);
            Button(parent, "alliance-next", "Следующие группы", () => AlliancePageRequested?.Invoke(new TerritoryAlliancePageIntent { BattleId = battleId, Offset = alliance.Page.Offset + 16, Query = alliance.Query }), alliance.Page.HasMore && alliance.Page.Offset <= int.MaxValue - 16 && !model.Pending);
        }
        void RenderRewards()
        {
            var body = U.ScrollPanel(center, font, "ЛИЧНЫЕ НАГРАДЫ"); RenderPaging(body, model.RewardsPage, TerritorySection.Rewards);
            Row(body, "Деньги, опыт и остальные начисления доставляет мир автоматически. Предметы можно забирать частями вне боя.", 19, T.Muted, 110);
            foreach (var reward in model.Rewards ?? Array.Empty<TerritoryRewardSnapshot>())
            {
                if (reward == null) continue; var capture = reward;
                var button = Button(body, "reward:" + reward.Id, Known(reward.Territory, "Награда за территорию") + "\n" + TimeMsk(reward.GrantedUnixMilliseconds), () => Select(capture.Id), true, 88);
                button.targetGraphic.color = selected == reward.Id ? U.Selected : T.Raised;
            }
            if (model.Rewards == null || model.Rewards.Length == 0) Row(body, "На этой странице у вас нет наград за территории.", 22, T.Muted, 100);
            var detail = U.ScrollPanel(details, font, "ВАШ ВКЛАД / ПОЛУЧЕНИЕ");
            var chosen = (model.Rewards ?? Array.Empty<TerritoryRewardSnapshot>()).FirstOrDefault(r => r.Id == selected);
            if (chosen == null) { Row(detail, "Выберите свою награду.", 23, T.Muted, 100); return; }
            Row(detail, Known(chosen.Territory, "Награда за территорию"), 29, T.Ink, 88);
            Row(detail, chosen.Side + "\nВклад: " + chosen.Points.ToString("0.##", CultureInfo.GetCultureInfo("ru-RU")), 21, T.Muted, 80);
            Row(detail, "Автоматическое начисление\n" + U.Money(chosen.Money) + " · " + chosen.GeneralXp + " опыта\n" + (chosen.DeliveredUnixMilliseconds > 0 ? "Доставлено " + TimeMsk(chosen.DeliveredUnixMilliseconds) : "Ожидает сохранения миром"), 20, chosen.DeliveredUnixMilliseconds > 0 ? T.Ink : T.Amber, 128);
            if (chosen.ExtraAwards.Length > 0) Row(detail, chosen.ExtraAwards, 18, T.Muted, 100);
            foreach (var item in chosen.Items ?? Array.Empty<TerritoryRewardItemSnapshot>())
            {
                Row(detail, Known(item.Name, "Название предмета недоступно") + "\nОсталось: " + item.Remaining + " · Масса единицы: " + U.Weight(item.UnitWeightGrams), 21, T.Ink, 92);
                if (item.Remaining == 0) Row(detail, "Предмет получен полностью", 17, T.Muted, 36);
                else RenderActions(detail, item.Claim == null ? Array.Empty<TerritoryActionSnapshot>() : new[] { item.Claim });
            }
        }
        void RenderPaging(Transform parent, TerritoryPageSnapshot page, TerritorySection value)
        {
            if (page == null) return;
            string range = page.Count > 0 ? "Показано " + (page.Offset + 1) + "–" + (page.Offset + page.Count) : "Пустая страница";
            Row(parent, range + (page.Total >= 0 ? " из " + page.Total : ""), 16, T.Muted, 32);
            var row = T.Rect("Pages", parent, Vector2.zero, Vector2.one); T.Height(row, 48);
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>(); layout.spacing = 12; layout.childControlHeight = layout.childControlWidth = true; layout.childForceExpandWidth = true;
            Button(row, "page-back:" + value, "Ранее", () => PageRequested?.Invoke(new TerritoryPageIntent { Section = value, Offset = Math.Max(0, page.Offset - 25) }), page.Offset > 0);
            Button(row, "page-next:" + value, "Далее", () => PageRequested?.Invoke(new TerritoryPageIntent { Section = value, Offset = checked(page.Offset + 25) }), page.HasMore && page.Offset <= int.MaxValue - 25);
        }
        void RenderActions(Transform parent, TerritoryActionSnapshot[] actions)
        {
            if (actions == null || actions.Length == 0)
            { Row(parent, "Доступные действия ещё не получены от мира.", 17, T.Muted, 66); return; }
            foreach (var action in actions)
            {
                if (action == null) continue; var capture = action;
                Button(parent, "action:" + action.Key, Known(action.Caption, "Действие"), () => Begin(capture), CanAct() && action.Allowed, 56);
                if (!action.Allowed || !CanAct()) Row(parent, !CanAct() ? (model.Pending ? "Дождитесь подтверждения предыдущего действия." : "Обновите сведения перед действием.") : Known(action.Reason, "Действие сейчас недоступно."), 17, T.Muted, 64);
            }
        }
        void Begin(TerritoryActionSnapshot action)
        {
            if (!CanAct() || !action.Allowed) return;
            confirmationKey = action.Key; confirmationRevision = action.Revision;
            // Начальное время не подменяет выбранное игроком; пустое поле требует явного ввода.
            confirmationStart = 0; confirmationQuantity = 0; focusDetail = true; Render();
        }
        TerritoryActionSnapshot FindAction(string key)
        {
            foreach (var site in model.Territories ?? Array.Empty<TerritorySiteSnapshot>()) foreach (var a in site.Actions ?? Array.Empty<TerritoryActionSnapshot>()) if (a.Key == key) return a;
            foreach (var battle in (model.Schedule ?? Array.Empty<TerritoryBattleSnapshot>()).Concat(model.History ?? Array.Empty<TerritoryBattleSnapshot>())) foreach (var a in battle.Actions ?? Array.Empty<TerritoryActionSnapshot>()) if (a.Key == key) return a;
            foreach (var reward in model.Rewards ?? Array.Empty<TerritoryRewardSnapshot>()) foreach (var item in reward.Items ?? Array.Empty<TerritoryRewardItemSnapshot>()) if (item.Claim?.Key == key) return item.Claim;
            foreach (var action in model.Alliance?.Options ?? Array.Empty<TerritoryActionSnapshot>()) if (action.Key == key) return action;
            return null;
        }
        void RenderConfirmation()
        {
            var action = FindAction(confirmationKey); if (action == null) { ClearConfirmation(); return; }
            U.Clear(details); confirmation = U.ScrollPanel(details, font, "ПОДТВЕРЖДЕНИЕ ДЕЙСТВИЯ");
            Row(confirmation, action.Caption, 28, T.Ink, 92);
            Row(confirmation, action.Target, 22, T.Muted, 76);
            Row(confirmation, action.Effect, 20, T.Ink, 128);
            if (action.Warning.Length > 0) Row(confirmation, action.Warning, 20, T.Danger, 136);
            if (action.HasPrice) Row(confirmation, "Оплата: " + U.Money(action.Price) + "\n" + action.PaymentSource, 23, T.Amber, 100);
            string validation = "";
            TextMeshProUGUI inputValidation = null, selectedWeight = null;
            Button confirm = null;
            Action validate = () =>
            {
                validation = Validate(action);
                if (inputValidation != null) inputValidation.text = validation;
                if (selectedWeight != null)
                {
                    bool known = confirmationQuantity > 0 && action.UnitWeightGrams >= 0 && action.UnitWeightGrams <= long.MaxValue / confirmationQuantity;
                    selectedWeight.text = "Масса к получению: " + (known ? U.Weight(action.UnitWeightGrams * confirmationQuantity) : "Не определена");
                }
                if (confirm != null) confirm.interactable = validation.Length == 0;
            };
            if (action.Input == TerritoryInput.MoscowStart)
            {
                Row(confirmation, "Дата и время начала · МСК\nФормат: дд.мм.гггг чч:мм", 18, T.Muted, 76);
                Row(confirmation, "Разрешённый период\n" + TimeMsk(action.MinimumStartUnixMilliseconds) + " — " + TimeMsk(action.MaximumStartUnixMilliseconds), 17, T.Muted, 84);
                var rect = T.Rect("MoscowStart", confirmation, Vector2.zero, Vector2.one); T.Height(rect, 52);
                Input(rect, "start-msk", start, "Дата и время по Москве", false, text => { start = text; validate(); });
            }
            if (action.Input == TerritoryInput.ItemQuantity)
            {
                Row(confirmation, "Получить предметов · максимум " + action.MaximumQuantity, 19, T.Muted, 45);
                var rect = T.Rect("Quantity", confirmation, Vector2.zero, Vector2.one); T.Height(rect, 52);
                Input(rect, "claim-quantity", quantity, "Количество", true, text => { quantity = text; validate(); });
                selectedWeight = Row(confirmation, "", 21, T.Amber, 42);
                Row(confirmation, "Масса единицы: " + U.Weight(action.UnitWeightGrams) + ". Свободное место и боевой запрет проверит мир перед выдачей.", 18, T.Muted, 100);
            }
            inputValidation = Row(confirmation, "", 18, T.Danger, 82);
            confirm = Button(confirmation, "confirm-action", action.HasPrice ? "Подтвердить и оплатить" : "Подтвердить действие", () =>
            {
                if (Validate(action).Length > 0) return;
                var intent = new TerritoryIntent { ActionKey = action.Key, Revision = confirmationRevision, StartUnixMilliseconds = confirmationStart, Quantity = confirmationQuantity };
                ClearConfirmation(); ActionConfirmed?.Invoke(intent);
            }, false, 58);
            confirm.targetGraphic.color = T.Amber; confirm.GetComponentInChildren<TextMeshProUGUI>().color = T.Back;
            Button(confirmation, "refresh-confirmation", "Обновить условия", () => RefreshRequested?.Invoke(), !model.Pending, 48);
            Button(confirmation, "cancel-confirmation", "Вернуться без изменений", () => { ClearConfirmation(); Render(); PresentationNavigation.SelectFirst(details); }, true, 52);
            validate();
        }
        string Validate(TerritoryActionSnapshot action)
        {
            if (model.Pending) return "Дождитесь ответа мира.";
            if (!CanAct() || !action.Allowed || action.Revision != confirmationRevision) return Known(action.Reason, "Сведения изменились. Обновите условия перед подтверждением.");
            if (action.Input == TerritoryInput.MoscowStart)
            {
                if (!action.HasPrice || !action.PriceBound || string.IsNullOrWhiteSpace(action.PaymentSource)) return "Условия оплаты ещё не подтверждены миром.";
                if (!DateTime.TryParseExact(start.Trim(), "dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return "Введите дату и время в указанном формате.";
                try { confirmationStart = new DateTimeOffset(DateTime.SpecifyKind(date, DateTimeKind.Unspecified), TimeSpan.FromHours(3)).ToUnixTimeMilliseconds(); }
                catch (ArgumentOutOfRangeException) { return "Введите действительную дату и время."; }
                if (confirmationStart < action.MinimumStartUnixMilliseconds || confirmationStart > action.MaximumStartUnixMilliseconds) return "Выбранное время вне полученного от мира периода.";
            }
            if (action.Input == TerritoryInput.ItemQuantity)
            {
                if (!int.TryParse(quantity, NumberStyles.None, CultureInfo.InvariantCulture, out confirmationQuantity) || confirmationQuantity < 1 || confirmationQuantity > action.MaximumQuantity) return "Введите количество от 1 до " + action.MaximumQuantity + ".";
                if (action.UnitWeightGrams < 0) return "Масса предмета ещё не получена от мира.";
            }
            return "";
        }
        void ClearConfirmation() { confirmationKey = confirmationRevision = ""; confirmationStart = 0; confirmationQuantity = 0; }
        TMP_InputField Input(RectTransform rect, string id, string value, string hint, bool digits, Action<string> changed)
        {
            rect.name = id;
            var input = rect.gameObject.AddComponent<TMP_InputField>(); input.targetGraphic = U.Surface(rect, T.Back); input.targetGraphic.raycastTarget = true;
            var viewport = U.Inset(rect, "TextArea", 12, 8, 12, 8); viewport.gameObject.AddComponent<RectMask2D>();
            input.textComponent = T.Text(viewport, font, "", 20); input.textViewport = viewport; input.characterLimit = digits ? 10 : id == "alliance-query" ? 48 : id == "start-msk" ? 16 : 80;
            input.lineType = TMP_InputField.LineType.SingleLine;
            if (digits) input.contentType = TMP_InputField.ContentType.IntegerNumber;
            var placeholder = T.Text(viewport, font, hint, 20); placeholder.color = T.Muted; input.placeholder = placeholder;
            input.SetTextWithoutNotify(value); input.onValueChanged.AddListener(text => changed(text)); rect.gameObject.AddComponent<ApprovedFocusRing>(); return input;
        }
        Button Button(Transform parent, string id, string caption, Action action, bool enabled, float height = 48)
        {
            var button = T.Button(parent, font, caption, () => action(), enabled); button.name = id; T.Height(button, height); return button;
        }
        TextMeshProUGUI Row(Transform parent, string text, float size, Color color, float height)
            => U.Label(parent, font, text, size, color, height);
    }
}
