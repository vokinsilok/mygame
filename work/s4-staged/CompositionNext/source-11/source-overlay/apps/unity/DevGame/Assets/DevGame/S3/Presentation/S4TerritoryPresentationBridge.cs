using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DevGame.Presentation;
using DevGame.S1;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DevGame.S3.Presentation
{
    // Использует единственный S3Hud. Не создаёт сообщения, RPC, хранилище или кошелёк.
    public sealed class S4TerritoryPresentationBridge : MonoBehaviour
    {
        const float RetrySeconds = 5, MaximumViewAgeSeconds = 15;
        S1Game game;
        S3Hud transport;
        TerritoryPresentation view;
        S1Player owner;
        string scope = "", server = "", publicId = "", clientContext = "", wireAdmission = "", notice = "";
        TerritoryMenuSnapshot model = new TerritoryMenuSnapshot();
        readonly Dictionary<string, Admission> admissions = new Dictionary<string, Admission>(StringComparer.Ordinal);
        Request pending;
        int scheduleOffset, historyOffset, rewardsOffset, displayedSchedule, displayedHistory, displayedRewards, allianceOffset;
        string selectedBattle = "", allianceQuery = "";
        bool refreshWanted, initialized, admissionFresh, contextReady, needsOutcomeCheck;
        float receivedAt, admissionExpiresAt, nextRefresh;
        sealed class Request
        {
            public Guid Operation;
            public string Action, ArgsJson, Scope;
            public float LastSent;
            public bool Mutation, ManualRetry;
            public int Schedule, History, Rewards, AllianceOffset;
            public string Battle, AllianceQuery;
        }
        sealed class Admission
        {
            public string Action, ArgsJson;
            public TerritoryActionSnapshot Model;
        }
        public bool IsOpen => view != null && view.IsOpen;
        public bool HasPendingMutation => pending != null && pending.Mutation;

        public void Initialize(S1Game source, TerritoryPresentation presentation)
        {
            if (initialized) throw new InvalidOperationException("Territory bridge already initialized.");
            game = source != null ? source : throw new ArgumentNullException(nameof(source));
            view = presentation != null ? presentation : throw new ArgumentNullException(nameof(presentation));
            view.ActionConfirmed += Confirm; view.PageRequested += Page;
            view.BattleSelected += SelectBattle; view.AlliancePageRequested += AlliancePage;
            view.RefreshRequested += Refresh; view.RetryRequested += Retry;
            initialized = true; ObserveScope();
        }
        // Host вызывает Show после закрытия других модальных окон; собственный input/cursor здесь отсутствует.
        public void Show()
        {
            if (!initialized) return;
            ObserveScope();
            if (scope.Length == 0) { notice = "Сначала войдите в игровой мир."; return; }
            view.Show(Current()); Refresh();
        }
        public void Close() { if (view != null) view.Close(); }
        public bool Back() => view != null && view.Back();
        void Update()
        {
            if (!initialized) return;
            ObserveScope();
            if (scope.Length == 0) return;
            if (admissionFresh && Time.unscaledTime > admissionExpiresAt)
            {
                admissionFresh = false; foreach (var admission in admissions.Values) admission.Model.Allowed = false;
                foreach (var admission in admissions.Values) admission.Model.Reason = "Условия изменились или устарели. Обновите сведения.";
                Publish();
            }
            if (pending != null && !pending.ManualRetry && Time.unscaledTime - pending.LastSent >= RetrySeconds) SendPending();
            if (pending == null && refreshWanted) RequestView();
            if (IsOpen && !view.HasConfirmation && pending == null && Time.unscaledTime >= nextRefresh) Refresh();
            if (IsOpen && model.State == ViewState.Ready && Time.unscaledTime - receivedAt > MaximumViewAgeSeconds)
            { model.State = ViewState.Stale; Publish(); }
        }
        void ObserveScope()
        {
            var nextTransport = game == null ? null : game.GetComponent<S3Hud>();
            if (nextTransport != transport)
            {
                if (transport != null) transport.ResponseReceived -= Response;
                transport = nextTransport;
                if (transport != null) transport.ResponseReceived += Response;
            }
            var nextOwner = game?.LocalPlayer;
            string nextScope = transport == null ? "" : transport.OwnerProfileScope(nextOwner);
            if (nextScope == scope && ReferenceEquals(nextOwner, owner)) return;
            bool uncertain = pending != null && pending.Mutation;
            // Никогда не переносим намерение в другой admission/server/private owner.
            // Старый operation не становится подтверждённым и не переиспользуется для новой формы.
            pending = null; admissions.Clear(); admissionFresh = false; contextReady = false; wireAdmission = "";
            needsOutcomeCheck |= uncertain;
            notice = needsOutcomeCheck ? "Связь изменилась до подтверждения. Предыдущее действие могло сохраниться; проверьте обновлённое состояние." : "";
            scope = nextScope; owner = nextOwner;
            publicId = nextOwner?.PublicId.Value.ToString() ?? "";
            server = nextScope.Length > 0 ? nextScope.Split(':')[0] : "";
            clientContext = nextScope.Length > 0 ? nextScope.Split(':')[1] : "";
            scheduleOffset = historyOffset = rewardsOffset = displayedSchedule = displayedHistory = displayedRewards = allianceOffset = 0;
            selectedBattle = allianceQuery = "";
            model = new TerritoryMenuSnapshot { State = nextScope.Length == 0 ? ViewState.Denied : ViewState.Loading, Message = nextScope.Length == 0 ? "Связь с вашим персонажем отсутствует." : "Получаем сведения о территориях…" };
            refreshWanted = scope.Length > 0; nextRefresh = 0;
            // Весь приватный view очищается немедленно, даже если меню закрыто.
            view?.ResetOwner(Current());
        }
        TerritoryMenuSnapshot Current()
        {
            model.Pending = pending != null;
            model.RetryAvailable = pending != null;
            model.PendingCaption = pending == null ? "" : pending.Mutation ?
                (pending.ManualRetry ? "Результат действия ещё не подтверждён. Повтор сохранит тот же выбор." : "Ожидаем сохранение действия миром…") : "Получаем выбранную страницу…";
            if (notice.Length > 0) model.Message = notice;
            return model;
        }
        void Publish() { if (view != null) view.Apply(Current()); }
        void Refresh()
        {
            ObserveScope(); if (scope.Length == 0) return;
            refreshWanted = true;
            if (pending == null) { if (!needsOutcomeCheck) notice = ""; RequestView(); }
            else Publish();
        }
        void Page(TerritoryPageIntent intent)
        {
            if (intent == null || intent.Offset < 0 || intent.Offset > int.MaxValue - 25) return;
            if (intent.Section == TerritorySection.Schedule) scheduleOffset = intent.Offset;
            else if (intent.Section == TerritorySection.History) historyOffset = intent.Offset;
            else if (intent.Section == TerritorySection.Rewards) rewardsOffset = intent.Offset;
            else return;
            // Desired page отдельно от immutable отправленного запроса. Ответ старой страницы не теряет intent.
            refreshWanted = true; if (pending == null) RequestView(); else Publish();
        }
        void SelectBattle(string battle)
        {
            if (battle.Length > 0 && !Id(battle)) return;
            if (selectedBattle == battle) return;
            selectedBattle = battle; allianceOffset = 0; allianceQuery = "";
            model.Alliance = new TerritoryAllianceSnapshot();
            refreshWanted = true; if (pending == null) RequestView(); else Publish();
        }
        void AlliancePage(TerritoryAlliancePageIntent intent)
        {
            if (intent == null || !Id(intent.BattleId) || intent.BattleId != selectedBattle || intent.Offset < 0 || intent.Offset > int.MaxValue - 16 || (intent.Query ?? "").Length > 48) return;
            allianceOffset = intent.Offset; allianceQuery = intent.Query ?? "";
            refreshWanted = true; if (pending == null) RequestView(); else Publish();
        }
        void RequestView()
        {
            if (scope.Length == 0 || pending != null) return;
            var args = contextReady ? new JObject { ["historyOffset"] = historyOffset, ["scheduleOffset"] = scheduleOffset, ["rewardsOffset"] = rewardsOffset, ["selectedBattle"] = selectedBattle, ["allianceOffset"] = allianceOffset, ["allianceQuery"] = allianceQuery } : new JObject();
            // Штатный view регистрирует новый clientContext; S3Hud добавляет его сам.
            pending = new Request { Operation = Guid.NewGuid(), Action = contextReady ? "territory-view" : "view", ArgsJson = args.ToString(Formatting.None), Scope = scope, Schedule = scheduleOffset, History = historyOffset, Rewards = rewardsOffset, Battle = selectedBattle, AllianceOffset = allianceOffset, AllianceQuery = allianceQuery };
            refreshWanted = false; nextRefresh = Time.unscaledTime + 5; SendPending(); Publish();
        }
        void Confirm(TerritoryIntent intent)
        {
            ObserveScope();
            if (intent == null || scope.Length == 0 || pending != null || !admissionFresh || Time.unscaledTime > admissionExpiresAt || !admissions.TryGetValue(intent.ActionKey ?? "", out var admission) || !admission.Model.Allowed || admission.Model.Revision != intent.Revision)
            { notice = "Условия изменились. Обновите сведения и подтвердите действие заново."; Publish(); return; }
            var args = JObject.Parse(admission.ArgsJson);
            if (admission.Model.Input == TerritoryInput.MoscowStart)
            {
                if (!admission.Model.PriceBound || !admission.Model.HasPrice || intent.StartUnixMilliseconds < admission.Model.MinimumStartUnixMilliseconds || intent.StartUnixMilliseconds > admission.Model.MaximumStartUnixMilliseconds) return;
                args["startUnixMs"] = intent.StartUnixMilliseconds;
            }
            if (admission.Model.Input == TerritoryInput.ItemQuantity)
            {
                if (intent.Quantity < 1 || intent.Quantity > admission.Model.MaximumQuantity || admission.Model.UnitWeightGrams < 0) return;
                args["quantity"] = intent.Quantity;
            }
            pending = new Request { Operation = Guid.NewGuid(), Action = admission.Action, ArgsJson = args.ToString(Formatting.None), Scope = scope, Mutation = true };
            notice = ""; needsOutcomeCheck = false; refreshWanted = false;
            // Ни UUID, ни payload после этой точки не пересоздаются при timeout/BUSY/retry.
            SendPending(); Publish();
        }
        void SendPending()
        {
            var request = pending;
            if (request == null || request.Scope != scope || transport == null || scope.Length == 0) return;
            request.LastSent = Time.unscaledTime;
            transport.Request(request.Action, JObject.Parse(request.ArgsJson), request.Operation);
        }
        void Retry()
        {
            ObserveScope(); if (pending == null) { Refresh(); return; }
            pending.ManualRetry = false; SendPending(); Publish();
        }
        void Response(JObject response)
        {
            ObserveScope(); var request = pending;
            if (response == null || request == null || scope.Length == 0 || request.Scope != scope || Text(response, "server") != server || !Guid.TryParse(Text(response, "operation"), out var operation) || operation != request.Operation) return;
            var receipt = response["territoryCommand"] as JObject;
            bool validReceipt = receipt != null && receipt["retryable"]?.Type == JTokenType.Boolean && Long(receipt, "schema", -1) == 1 && Text(receipt, "operation") == request.Operation.ToString("D") && ScopeMatches(receipt["ownerScope"], false);
            string disposition = validReceipt ? Text(receipt, "state") : "";
            string error = Text(response, "error");
            if (request.Mutation)
            {
                // Только matching durable success или явный серверный rejected завершают мутацию.
                // Ошибка построения проекции после CommitS3Work не доказывает rollback.
                bool committed = disposition == "committed" && !Flag(receipt, "retryable");
                bool rejected = disposition == "rejected" && !Flag(receipt, "retryable");
                if (!committed && !rejected)
                {
                    request.ManualRetry = !(disposition == "retry" && Flag(receipt, "retryable")) && error != "Мир занят. Повторите действие" && error != "Операция не подтверждена. Повторите с тем же идентификатором";
                    notice = HumanMessage(error, "Мир ещё не подтвердил действие. Можно повторить ожидание."); Publish(); return;
                }
                pending = null;
                notice = committed ? HumanMessage(Text(receipt, "reason"), "Действие сохранено миром.") : HumanMessage(Text(receipt, "reason"), "Действие отклонено миром. Обновите сведения.");
                // Mutation projection имеет session offsets; не присваиваем ей offsets новой выбранной страницы.
                admissionFresh = false; admissions.Clear(); refreshWanted = true; RequestView(); Publish(); return;
            }
            if (error.Length > 0)
            {
                pending = null; model.State = model.Territories.Length == 0 && model.Schedule.Length == 0 && model.Rewards.Length == 0 ? ViewState.Denied : ViewState.Stale;
                notice = HumanMessage(error, "Не удалось получить сведения о территориях."); nextRefresh = Time.unscaledTime + 5; Publish(); return;
            }
            if (!(response["self"] is JObject own) || Text(own, "publicId") != publicId)
            { request.ManualRetry = true; notice = "Ответ не содержит сведений для вашего персонажа. Повторите обновление."; Publish(); return; }
            // Обычный owned view регистрирует clientContext, но не обязан нести каталог территорий.
            // У него уже проверены exact operation/server/current scope и self текущего владельца.
            if (request.Action == "view")
            { pending = null; contextReady = true; refreshWanted = true; RequestView(); return; }
            if (!(response["territory"] is JObject territory))
            { request.ManualRetry = true; notice = "Ответ не содержит сведений о территориях. Повторите обновление."; Publish(); return; }
            pending = null;
            if (request.Schedule != scheduleOffset || request.History != historyOffset || request.Rewards != rewardsOffset || request.Battle != selectedBattle || request.AllianceOffset != allianceOffset || request.AllianceQuery != allianceQuery)
            { refreshWanted = true; RequestView(); return; }
            try
            {
                displayedSchedule = request.Schedule; displayedHistory = request.History; displayedRewards = request.Rewards;
                model = Parse(territory); receivedAt = Time.unscaledTime;
                nextRefresh = receivedAt + 5; refreshWanted = false; Publish();
            }
            catch (Exception errorException) when (errorException is FormatException || errorException is OverflowException || errorException is InvalidCastException || errorException is InvalidOperationException || errorException is ArgumentException || errorException is JsonException)
            { admissions.Clear(); admissionFresh = false; model = new TerritoryMenuSnapshot { State = ViewState.Denied }; notice = "Сведения о территориях не удалось прочитать. Повторите обновление."; Publish(); }
        }
        TerritoryMenuSnapshot Parse(JObject source)
        {
            var ui = source["ui"] as JObject;
            bool admitted = ui != null && Long(ui, "schema", -1) == 1 && ScopeMatches(ui["ownerScope"], true);
            long generated = admitted ? Long(ui, "generatedUnixMs") : 0, expires = admitted ? Long(ui, "validUntilUnixMs") : 0;
            admitted = admitted && generated > 0 && expires > generated && expires - generated <= 15000;
            if (!admitted) ui = null;
            var names = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var row in Rows(ui, "groups")) if (Id(Text(row, "id")) && Text(row, "name").Length > 0) names[Text(row, "id")] = Text(row, "name");
            string Group(string id) => EmptyId(id) ? "Без владельца" : names.TryGetValue(id, out var name) ? name : "Название группы недоступно";
            var sites = Rows(source, "territories").Select(row =>
            {
                var definition = row["Definition"] as JObject; var benefits = definition?["Benefits"] as JObject;
                double x = Double(definition, "X"), z = Double(definition, "Z"), radius = Double(definition, "Radius"), width = Double(definition, "HalfWidth"), depth = Double(definition, "HalfDepth");
                int shape = EnumNumber(definition, "Shape"); bool box = shape == 1;
                bool geometry = (shape == 0 || shape == 1) && definition?["X"] != null && definition?["Z"] != null && Finite(x) && Finite(z) && (box ? Finite(width) && width > 0 && Finite(depth) && depth > 0 : Finite(radius) && radius > 0);
                return new TerritorySiteSnapshot
                {
                    Id = Text(definition, "Id"), Name = Text(definition, "Name"), Owner = Group(Text(row, "OwnerGroupId")),
                    X = x, Z = z, Radius = radius, HalfWidth = width, HalfDepth = depth, IsBox = box, HasGeometry = geometry,
                    RestUntilUnixMilliseconds = Long(row, "RestUntilUnixMilliseconds"),
                    Windows = string.Join("\n", Rows(definition, "Windows").Select(w => Minute(Long(w, "StartMinute")) + "–" + Minute(Long(w, "EndMinute")) + " МСК")),
                    Benefits = (shape == 1 ? "Форма: прямоугольник" : shape == 0 ? "Форма: круг" : "Форма недоступна") + "\n" + Benefits(benefits)
                };
            }).Where(s => Id(s.Id)).ToArray();
            string Site(string id) => sites.FirstOrDefault(t => t.Id == id)?.Name ?? "";
            var progress = Rows(source, "progress").ToDictionary(row => Text(row, "battle"), row => row, StringComparer.Ordinal);
            TerritoryBattleSnapshot Battle(JToken row)
            {
                string id = Text(row, "Id"); progress.TryGetValue(id, out var p);
                return new TerritoryBattleSnapshot
                {
                    Id = id, TerritoryId = Text(row, "TerritoryId"), Territory = Site(Text(row, "TerritoryId")),
                    Attacker = Group(Text(row, "AttackerGroupId")), Defender = Group(Text(row, "DefenderGroupId")),
                    Status = Status(EnumNumber(row, "Status")), Outcome = Outcome(EnumNumber(row, "Outcome")), QueueReason = Text(row, "QueueReason"),
                    ScheduledUnixMilliseconds = Long(row, "ScheduledUnixMilliseconds"), NotBeforeUnixMilliseconds = Long(row, "NotBeforeUnixMilliseconds"), CompletedUnixMilliseconds = Long(row, "CompletedUnixMilliseconds"),
                    HasProgress = p != null && p["progress"] != null && p["maximum"] != null && Double(p, "maximum") > 0 && Finite(Double(p, "progress")) && Finite(Double(p, "maximum")),
                    Progress = (float)Double(p, "progress"), Maximum = (float)Double(p, "maximum"),
                    AttackerAllies = string.Join(", ", Values(row, "AttackerAllies").Select(Group)), DefenderAllies = string.Join(", ", Values(row, "DefenderAllies").Select(Group))
                };
            }
            var schedule = Rows(source, "schedule").Select(Battle).Where(b => Id(b.Id)).ToArray();
            var history = Rows(source, "history").Select(Battle).Where(b => Id(b.Id)).ToArray();
            var rewards = Rows(source, "rewards").Select(row =>
            {
                string rewardId = Text(row, "Id"); var payload = row["Reward"] as JObject;
                var label = Rows(ui, "rewardLabels").FirstOrDefault(l => Text(l, "reward") == rewardId);
                var reward = new TerritoryRewardSnapshot { Id = rewardId, Territory = Text(label, "territoryName"), ExtraAwards = Text(label, "extraAwards"), Side = EnumNumber(row, "FinalSide") == 1 ? "Сторона нападения" : EnumNumber(row, "FinalSide") == 2 ? "Сторона защиты" : "Сторона не указана", Points = Decimal(row, "Points"), Money = Long(payload, "Money"), GeneralXp = Long(payload, "GeneralXp"), GrantedUnixMilliseconds = Long(row, "GrantedUnixMilliseconds"), DeliveredUnixMilliseconds = Long(row, "DeliveredUnixMilliseconds") };
                reward.Items = Rows(payload, "Items").Select(item =>
                {
                    string itemId = Text(item, "Id");
                    var meta = Rows(ui, "rewardItems").FirstOrDefault(i => Text(i, "reward") == rewardId && Text(i, "item") == itemId);
                    if (!(row["ItemsClaimed"] is JObject claims) || claims[itemId]?.Type != JTokenType.Integer || item["Quantity"]?.Type != JTokenType.Integer) throw new FormatException("Incomplete personal reward quantity.");
                    int total = Int(item, "Quantity"), claimed = Int(claims[itemId]);
                    if (total < 0 || claimed < 0 || claimed > total) throw new FormatException("Invalid personal reward quantity.");
                    return new TerritoryRewardItemSnapshot { Id = itemId, Name = Text(meta, "name"), UnitWeightGrams = Long(meta, "unitWeightGrams", -1), Remaining = Math.Max(0, total - claimed) };
                }).ToArray(); return reward;
            }).Where(r => Id(r.Id)).ToArray();
            admissions.Clear();
            admissionFresh = admitted;
            admissionExpiresAt = Time.unscaledTime + (admitted ? Math.Min(MaximumViewAgeSeconds, (expires - generated) / 1000f) : 0);
            var alliance = new TerritoryAllianceSnapshot();
            if (admitted && Text(ui, "selectedBattle") == selectedBattle && Int(ui, "allianceOffset", -1) == allianceOffset && Text(ui, "allianceQuery") == allianceQuery)
                alliance = new TerritoryAllianceSnapshot { BattleId = selectedBattle, Query = allianceQuery, Page = PageData(allianceOffset, Rows(ui, "allianceOptions").Take(16).Count(), Int(ui, "allianceTotal", -1)) };
            if (admitted) ReadAdmissions(ui, sites, schedule, history, rewards, alliance);
            return new TerritoryMenuSnapshot
            {
                State = ViewState.Ready, Alliance = alliance, Revision = Text(ui, "revision"), Message = notice.Length > 0 ? notice : admitted ? "" : "Получены общие сведения. Действия пока недоступны.", Territories = sites, Schedule = schedule, History = history, Rewards = rewards,
                PreparationRemainingMilliseconds = Math.Max(0, Long(source, "preparationRemainingMs")),
                SchedulePage = PageData(displayedSchedule, schedule.Length, Int(source, "scheduleTotal", -1)), HistoryPage = PageData(displayedHistory, history.Length, Int(source, "historyTotal", -1)), RewardsPage = PageData(displayedRewards, rewards.Length, Int(source, "rewardsTotal", -1))
            };
        }
        void ReadAdmissions(JObject ui, TerritorySiteSnapshot[] sites, TerritoryBattleSnapshot[] schedule, TerritoryBattleSnapshot[] history, TerritoryRewardSnapshot[] rewards, TerritoryAllianceSnapshot alliance)
        {
            var actionRows = Rows(ui, "actions").Select(r => new { Row = r, Alliance = false })
                .Concat(Rows(ui, "allianceOptions").Take(16).Select(r => new { Row = r, Alliance = true }));
            foreach (var entry in actionRows)
            {
                var row = entry.Row;
                string key = Text(row, "key"), action = Text(row, "action"); var args = row["args"] as JObject;
                if (key.Length == 0 || key.Length > 200 || admissions.ContainsKey(key) || args == null || !ValidArgs(action, args)) continue;
                if ((action == "territory-ally-invite") != entry.Alliance || (entry.Alliance && (alliance.BattleId.Length == 0 || Text(args, "battle") != alliance.BattleId))) continue;
                TerritoryInput input = action == "territory-declare" ? TerritoryInput.MoscowStart : action == "territory-claim-items" ? TerritoryInput.ItemQuantity : TerritoryInput.None;
                string expectedInput = input == TerritoryInput.MoscowStart ? "moscowStart" : input == TerritoryInput.ItemQuantity ? "itemQuantity" : "none";
                if (Text(row, "input") != expectedInput) continue;
                var snapshot = new TerritoryActionSnapshot
                {
                    Key = key, Caption = Text(row, "caption"), Target = Text(row, "target"), Allowed = Flag(row, "allowed"), Reason = Text(row, "reason"), Effect = Text(row, "effect"), Warning = Text(row, "warning"), Input = input,
                    HasPrice = row["price"]?.Type == JTokenType.Integer && Long(row, "price") >= 0, Price = Long(row, "price"), PaymentSource = Text(row, "paymentSource"), PriceBound = Flag(row, "priceBound"),
                    MinimumStartUnixMilliseconds = Long(row, "minimumStartUnixMs"), MaximumStartUnixMilliseconds = Long(row, "maximumStartUnixMs"), MaximumQuantity = Int(row, "maximumQuantity"), UnitWeightGrams = Long(row, "unitWeightGrams", -1),
                    Revision = AdmissionRevision(row)
                };
                bool complete = snapshot.Caption.Length > 0 && snapshot.Target.Length > 0 && snapshot.Effect.Length > 0 && snapshot.Warning.Length > 0;
                if (input == TerritoryInput.MoscowStart) complete &= snapshot.HasPrice && snapshot.PriceBound && snapshot.PaymentSource.Length > 0 && snapshot.MinimumStartUnixMilliseconds > 0 && snapshot.MaximumStartUnixMilliseconds >= snapshot.MinimumStartUnixMilliseconds;
                if (input == TerritoryInput.ItemQuantity) complete &= snapshot.MaximumQuantity >= 0 && snapshot.UnitWeightGrams >= 0 && (!snapshot.Allowed || snapshot.MaximumQuantity > 0);
                if (!complete) { snapshot.Allowed = false; snapshot.Reason = "Полные условия действия ещё не получены от мира."; }
                bool assigned = false;
                if (entry.Alliance) { alliance.Options = alliance.Options.Concat(new[] { snapshot }).ToArray(); assigned = true; }
                else if (action == "territory-declare" || action == "territory-renounce")
                {
                    var site = sites.FirstOrDefault(s => s.Id == Text(args, "territory"));
                    if (site != null) { site.Actions = site.Actions.Concat(new[] { snapshot }).ToArray(); assigned = true; }
                }
                else if (action == "territory-claim-items")
                {
                    var reward = rewards.FirstOrDefault(r => r.Id == Text(args, "reward")); var item = reward?.Items.FirstOrDefault(i => i.Id == Text(args, "item"));
                    if (item != null) { snapshot.MaximumQuantity = Math.Min(snapshot.MaximumQuantity, item.Remaining); item.Claim = snapshot; assigned = true; }
                }
                else
                {
                    var battle = schedule.Concat(history).FirstOrDefault(b => b.Id == Text(args, "battle"));
                    if (battle != null) { battle.Actions = battle.Actions.Concat(new[] { snapshot }).ToArray(); assigned = true; }
                }
                if (assigned) admissions.Add(key, new Admission { Action = action, ArgsJson = args.ToString(Formatting.None), Model = snapshot });
            }
        }
        static bool ValidArgs(string action, JObject args)
        {
            string[] keys;
            switch (action)
            {
                case "territory-declare": keys = new[] { "territory", "group", "confirmation" }; break;
                case "territory-cancel": keys = new[] { "battle", "confirmation" }; break;
                case "territory-ally-invite": keys = new[] { "battle", "side", "group", "confirmation" }; break;
                case "territory-ally-confirm": case "territory-ally-withdraw": keys = new[] { "battle", "group", "confirmation" }; break;
                case "territory-renounce": keys = new[] { "territory", "confirmation" }; break;
                case "territory-claim-items": keys = new[] { "reward", "item", "confirmation" }; break;
                default: return false;
            }
            if (args.Count != keys.Length || args.Properties().Any(p => !keys.Contains(p.Name) || p.Value.Type != JTokenType.String)) return false;
            foreach (var key in keys)
            {
                string value = Text(args, key);
                if (key == "confirmation") { if (value.Length == 0 || value.Length > 2048) return false; }
                else if (key == "side") { if (value != "Attacker" && value != "Defender") return false; }
                else if (key == "item") { if (value.Length == 0 || value.Length > 200) return false; }
                else if (!Id(value)) return false;
            }
            return true;
        }
        bool ScopeMatches(JToken token, bool adopt)
        {
            if (!(token is JObject value) || Text(value, "serverId") != server || Text(value, "publicId") != publicId || Text(value, "clientContext") != clientContext) return false;
            string admission = Text(value, "admissionScope");
            if (admission.Length == 0 || admission.Length > 200 || (wireAdmission.Length > 0 && admission != wireAdmission)) return false;
            if (wireAdmission.Length == 0) { if (!adopt) return false; wireAdmission = admission; }
            return true;
        }
        static TerritoryPageSnapshot PageData(int offset, int count, int total) => new TerritoryPageSnapshot { Offset = offset, Count = count, Total = total, HasMore = total >= 0 ? offset < total - count : count == 25 };
        static string HumanMessage(string source, string fallback)
        {
            if (string.IsNullOrWhiteSpace(source) || source.Length > 400 || source.All(c => char.IsUpper(c) || char.IsDigit(c) || c == '_')) return fallback;
            return source;
        }
        static string Benefits(JObject value)
        {
            if (value == null) return "Сведения о выгодах территории не получены.";
            return "За захват: " + Long(value, "CaptureMoney").ToString("N0", CultureInfo.GetCultureInfo("ru-RU")) + " ₽ · " + Long(value, "CaptureGroupXp") + " опыта группы\nДоход: " + Long(value, "MoneyPerHour").ToString("N0", CultureInfo.GetCultureInfo("ru-RU")) + " ₽/ч · " + Long(value, "GroupXpPerHour") + " опыта группы/ч\nТочка появления: " + (Flag(value, "SpawnEnabled") ? "предусмотрена" : "нет") + "\nТорговец: " + (Flag(value, "NpcEnabled") ? "предусмотрен" : "нет") + "\nСнабжение: " + (Flag(value, "SupplyEnabled") ? "+" + Long(value, "SupplyBonusPercent") + "%" : "нет");
        }
        static string Minute(long minute) => minute >= 0 && minute <= 1440 ? (minute / 60).ToString("00") + ":" + (minute % 60).ToString("00") : "Время недоступно";
        static string Status(int value) => value == 0 ? "Ожидает начала" : value == 1 ? "Идёт бой" : value == 2 ? "Бой приостановлен" : value == 3 ? "Завершён" : value == 4 ? "Отменён" : "Состояние недоступно";
        static string Outcome(int value) => value == 1 ? "Территория захвачена" : value == 2 ? "Территория защищена" : value == 3 ? "Территория осталась свободной" : value == 4 ? "Нападение отменено" : value == 5 ? "Изменён владелец" : value == 6 ? "Сокращён лимит владений" : "Результат не указан";
        static string AdmissionRevision(JToken source)
        {
            // Обновлённый token при прежних видимых условиях не стирает введённую дату/количество.
            // Смена цены, последствия, набора fixed args/лимитов закрывает подтверждение.
            var copy = (JObject)source.DeepClone(); (copy["args"] as JObject)?.Remove("confirmation");
            return Digest(copy.ToString(Formatting.None));
        }
        static string Digest(string value) { using (var hash = SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", ""); }
        static bool Id(string value) => Guid.TryParse(value, out var id) && id != Guid.Empty;
        static bool EmptyId(string value) => Guid.TryParse(value, out var id) && id == Guid.Empty;
        static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value) && Math.Abs(value) < 1e12;
        static IEnumerable<JToken> Rows(JToken token, string key) => (token as JObject)?[key] as JArray ?? Enumerable.Empty<JToken>();
        static IEnumerable<string> Values(JToken token, string key) => Rows(token, key).Where(v => v.Type == JTokenType.String).Select(v => (string)v);
        static string Text(JToken token, string key) => (token as JObject)?[key]?.Type == JTokenType.String ? (string)token[key] : "";
        static bool Flag(JToken token, string key) => (token as JObject)?[key]?.Type == JTokenType.Boolean && (bool)token[key];
        static long Long(JToken token, string key, long fallback = 0) => (token as JObject)?[key]?.Type == JTokenType.Integer ? (long)token[key] : fallback;
        static int Int(JToken token, string key, int fallback = 0) { long value = Long(token, key, fallback); return value < int.MinValue || value > int.MaxValue ? fallback : (int)value; }
        static int Int(JToken token) => token?.Type == JTokenType.Integer ? checked((int)token) : 0;
        static int EnumNumber(JToken token, string key) => Int(token, key, -1);
        static decimal Decimal(JToken token, string key) => (token as JObject)?[key] is JValue value && (value.Type == JTokenType.Integer || value.Type == JTokenType.Float) ? (decimal)value : 0;
        static double Double(JToken token, string key) => (token as JObject)?[key] is JValue value && (value.Type == JTokenType.Integer || value.Type == JTokenType.Float) ? (double)value : 0;
        void OnDestroy()
        {
            if (transport != null) transport.ResponseReceived -= Response;
            if (view != null) { view.ActionConfirmed -= Confirm; view.PageRequested -= Page; view.BattleSelected -= SelectBattle; view.AlliancePageRequested -= AlliancePage; view.RefreshRequested -= Refresh; view.RetryRequested -= Retry; }
            admissions.Clear(); pending = null; scope = server = publicId = clientContext = wireAdmission = ""; initialized = false;
        }
        void OnDisable()
        {
            if (!initialized) return;
            // Никаких скрытых повторов, пока host отключён. После enable scope проверяется до отправки.
            Close();
        }
    }
}
