using DevGame.S1;

// Только initial state нового synthetic QA namespace, до первого допуска клиента.
// Времена передаются production pure rules как объявленная предыстория, не меняют часы host/server.
static class CalendarFixture
{
    static void Need(bool value, string code) { if (!value) throw new QaFailure("CALENDAR_" + code); }
    public static void SetSyntheticOpeningBalance(ExpeditionState state, int ordinal)
    {
        // Все деньги, XP, starter UID и история являются synthetic, ни одно действие не earned.
        state.Money = ordinal switch { 4 => 12200, 5 => 0, 6 => 5700, _ => state.Money };
        foreach (var item in state.Items) item.Origin = "qa-synthetic-calendar";
    }
    public static object Prepare(Guid server, long realNow, object[] docs, List<ExpeditionState> states)
    {
        Need(ExpeditionState.Format == 6 && states.Count == 50, "FORMAT_OR_COUNT");
        long deadline = checked(realNow + 180);
        var auction = (S3AuctionState)docs[1];
        var society = (S3SocietyState)docs[2];
        var storage = (S3StorageState)docs[3];
        var progress = (S3ProgressState)docs[4];
        var chars = states.ToDictionary(c => c.CharacterId);
        Guid Actor(int ordinal) => states[ordinal].CharacterId;
        Guid Op(string label) => S1InventoryCatalog.DeterministicId(server, "qa-calendar:" + label);
        Guid Root(int ordinal, S1ItemTemplate template) => states[ordinal].Items.Single(i =>
            i.Template == template && i.ParentId == Guid.Empty).Id;

        // Сначала более старый лот. И основной срок, и все комиссии — неизменённые production defaults.
        long duration = auction.Settings.DurationsSeconds.Min();
        Need(duration == 86400 && auction.Settings.StorageSeconds == 604800, "DEFAULT_PERIODS");
        long warningSettlement = checked(deadline - auction.Settings.StorageSeconds);
        long warningCreated = checked(warningSettlement - duration);
        Guid warningItem = Root(1, S1ItemTemplate.Food);
        var warningList = S3Auction.List(auction, chars, Actor(1), warningItem, S3AuctionKind.Bidding,
            100, 0, duration, warningCreated, Op("warning-list"));
        S3Auction.Bid(auction, chars, Actor(7), warningList.LotId, warningList.Version,
            200, warningCreated + 10, Op("warning-bid"));
        S3Auction.SettleDue(auction, chars, new HashSet<Guid>(), warningSettlement, Op("warning-settle"));
        var warningLot = auction.Lots.Single(l => l.Id == warningList.LotId);
        Need(warningLot.Status == S3AuctionStatus.Pending && warningLot.RecipientId == Actor(7)
            && S3Auction.MainDeadline(auction, warningLot) == deadline && !warningLot.NeedsLoginWarning
            && warningLot.OfflineWarningDeliveredUnixSeconds == 0, "WARNING_HISTORY");

        long activeCreated = checked(deadline - duration);
        Guid bidItem = Root(1, S1ItemTemplate.Cloth), unsoldItem = Root(1, S1ItemTemplate.Metal);
        var active = S3Auction.List(auction, chars, Actor(1), bidItem, S3AuctionKind.Bidding,
            100, 0, duration, activeCreated, Op("active-list"));
        S3Auction.Bid(auction, chars, Actor(2), active.LotId, active.Version,
            100, activeCreated + 10, Op("bid-two"));
        var activeLot = auction.Lots.Single(l => l.Id == active.LotId);
        S3Auction.Bid(auction, chars, Actor(3), active.LotId, activeLot.Version,
            150, activeCreated + 20, Op("bid-three"));
        var unsold = S3Auction.List(auction, chars, Actor(1), unsoldItem, S3AuctionKind.Bidding,
            100, 0, duration, activeCreated + 150, Op("unsold-list"));
        // Второй обычный лот заканчивается D+150: после live grace30 останется окно остановки dedicated.
        Need(activeLot.EndsUnixSeconds == deadline && activeLot.Escrows.Count == 2
            && activeLot.Escrows[Actor(2)] == 100 && activeLot.Escrows[Actor(3)] == 150
            && activeLot.Status == S3AuctionStatus.Active && S3Auction.DueLotIds(auction, realNow).Count == 0,
            "ACTIVE_HISTORY");

        var social = new S3SocietySettings { ServerId = server };
        foreach (var pair in chars)
        {
            var eligibility = S3ProgressRules.Eligibility(progress, pair.Value);
            social.Eligibility.Add(pair.Key, new S3SocietyEligibility { ServerId = server,
                Level = eligibility.Level, RegistrarReputation = eligibility.RegistrarReputation,
                PlayedSeconds = eligibility.PlayedSeconds, IntroductoryChainCompleted = eligibility.IntroChainComplete,
                CompletedQuests = eligibility.CompletedQuestIds });
        }
        social.Validate();
        var settings = S3StorageRules.CreateDefaultSettings(server, social);
        foreach (var entrance in settings.Entrances) entrance.Interior.Y = .09f; // Как StorageSettings dedicated.
        settings.Validate();
        Need(settings.RentPeriodSeconds == 604800 && settings.EvictionWarningSeconds == 30, "ROOM_DEFAULTS");
        long roomCreated = checked(deadline - 2 * settings.RentPeriodSeconds);
        S3SocietyResult Society(int ordinal, string label, long now, S3SocietyCommand command)
            => S3SocietyRules.Apply(society, storage, chars, Actor(ordinal), Op(label), now, command, social);
        S3StorageResult Storage(int ordinal, string label, long now, S3StorageCommand command)
            => S3StorageRules.Apply(society, storage, chars, Actor(ordinal), Op(label), now, command, settings);
        void Position(int ordinal, S3StoragePoint point)
        { states[ordinal].X = point.X; states[ordinal].Y = point.Y; states[ordinal].Z = point.Z; }

        var createdGroup = Society(4, "faction-create", roomCreated, new S3SocietyCommand {
            Action = S3SocietyAction.Create, Kind = S3SocietyKind.Faction, Name = "Календарный QA", Tag = "КQA" });
        Guid group = createdGroup.GroupId;
        Society(4, "faction-invite", roomCreated + 1, new S3SocietyCommand {
            Action = S3SocietyAction.Invite, GroupId = group, TargetId = Actor(5) });
        Society(5, "faction-accept", roomCreated + 2, new S3SocietyCommand {
            Action = S3SocietyAction.AcceptInvitation, GroupId = group });
        Society(4, "faction-deposit", roomCreated + 3, new S3SocietyCommand {
            Action = S3SocietyAction.Deposit, GroupId = group, Amount = 2000 });
        var factionRoom = storage.Bunkers.Single(b => b.OwnerId == group);
        Storage(4, "faction-renew", roomCreated + 4, new S3StorageCommand {
            Action = S3StorageAction.RenewRent, BunkerId = factionRoom.Id });

        Position(6, settings.Entrances.Single(e => e.Id == "shared").Outside);
        var personalBuy = Storage(6, "personal-buy", roomCreated, new S3StorageCommand {
            Action = S3StorageAction.BuyPersonalBunker, PointId = "shared" });
        var personalRoom = storage.Bunkers.Single(b => b.Id == personalBuy.EntityId);
        Storage(6, "personal-renew", roomCreated + 4, new S3StorageCommand {
            Action = S3StorageAction.RenewRent, BunkerId = personalRoom.Id });

        long equipmentCreated = checked(deadline - settings.EquipmentOffers.Single(o => o.Kind == S3StorageEquipmentKind.Cupboard).LeasePeriodSeconds);
        var cupboards = new List<object>();
        foreach (var row in new[] { (Ordinal: 4, Room: factionRoom), (Ordinal: 6, Room: personalRoom) })
        {
            int ordinal = row.Ordinal; var room = row.Room;
            Position(ordinal, settings.Entrances.Single(e => e.Id == room.EntranceId).Outside);
            Storage(ordinal, $"enter-{ordinal}", equipmentCreated, new S3StorageCommand {
                Action = S3StorageAction.EnterBunker, BunkerId = room.Id, PointId = room.EntranceId });
            var bought = Storage(ordinal, $"cupboard-buy-{ordinal}", equipmentCreated, new S3StorageCommand {
                Action = S3StorageAction.BuyEquipment, EquipmentKind = S3StorageEquipmentKind.Cupboard, Permanent = false });
            Storage(ordinal, $"cupboard-place-{ordinal}", equipmentCreated, new S3StorageCommand {
                Action = S3StorageAction.PlaceEquipment, EquipmentId = bought.EntityId, BunkerId = room.Id, Slot = 0 });
            var cupboard = storage.Equipment.Single(e => e.Id == bought.EntityId);
            Position(ordinal, cupboard.Position);
            Guid uid = Root(ordinal, S1ItemTemplate.Cloth);
            Storage(ordinal, $"cupboard-deposit-{ordinal}", equipmentCreated + 1, new S3StorageCommand {
                Action = S3StorageAction.DepositCupboard, EquipmentId = cupboard.Id, ItemId = uid });
            Need(room.PaidUntilUnixSeconds == deadline && cupboard.PaidUntilUnixSeconds == deadline
                && room.Debt == 0 && !room.DebtRecorded && states[ordinal].Money == 0, "RENT_HISTORY");
            cupboards.Add(new { owner_ordinal = ordinal, room = room.Id, cupboard = cupboard.Id, item = uid,
                item_quantity = 6, slot = cupboard.Slot, position = cupboard.Position, paid_until = cupboard.PaidUntilUnixSeconds });
        }
        Position(5, settings.Entrances.Single(e => e.Id == "faction").Outside);
        Storage(5, "faction-member-enter", equipmentCreated + 2, new S3StorageCommand {
            Action = S3StorageAction.EnterBunker, BunkerId = factionRoom.Id, PointId = "faction" });
        Position(5, new S3StoragePoint { X = factionRoom.InteriorOrigin.X + 1.25f,
            Y = factionRoom.InteriorOrigin.Y + .09f, Z = factionRoom.InteriorOrigin.Z });
        Need(society.Groups.Single().TreasuryBalance == 0 && states[5].Money == 0
            && storage.Visits.Count == 3 && storage.Visits.All(v => v.InvalidSinceUnixSeconds == 0), "INSUFFICIENT_FUNDS_OR_VISITS");

        auction.Validate(); S3SocietyRules.Validate(society); S3StorageRules.Validate(storage);
        foreach (var character in states) character.Validate();
        // Единственность UID проверяется также между доменами, а не только внутри каждого документа.
        var allUids = states.SelectMany(c => c.Items.Select(i => i.Id))
            .Concat(storage.Containers.SelectMany(c => c.Items.Select(i => i.Id)))
            .Concat(auction.Lots.SelectMany(l => l.Item.Items.Select(i => i.Id)))).ToArray();
        Need(allUids.Distinct().Count() == allUids.Length, "GLOBAL_UID_OWNERSHIP");
        Need(DateTimeOffset.UtcNow.ToUnixTimeSeconds() < deadline - 120, "PREPARE_TOO_SLOW");
        return new { profile = "calendar-offline-v1", synthetic_prehistory = true, gameplay_progress_claimed = false,
            clock_override = false, captured_real_unix_seconds = realNow, deadline_unix_seconds = deadline, outage_lot_deadline_unix_seconds = checked(deadline + 150),
            historical_room_created = roomCreated, historical_equipment_created = equipmentCreated,
            active_lot = active.LotId, active_item = bidItem, unsold_lot = unsold.LotId, unsold_item = unsoldItem,
            warning_lot = warningLot.Id, warning_item = warningItem, warning_recipient_ordinal = 7,
            seller_ordinal = 1, losing_bidder_ordinal = 2, winner_ordinal = 3,
            faction = group, faction_room = factionRoom.Id, personal_room = personalRoom.Id, cupboards,
            historical_listings = auction.Lots.Select(l => new { lot = l.Id, item = l.Item.RootId,
                created = l.CreatedUnixSeconds, end = l.EndsUnixSeconds, duration = l.EndsUnixSeconds - l.CreatedUnixSeconds,
                listing_fee = l.ListingFee, sale_fee = l.SaleFee, settled = l.SettledUnixSeconds }).ToArray(),
            initial_wallets = states.Select((c, i) => new { ordinal = i, money = c.Money }).ToArray(),
            expected_expiry_deltas = new[] { new { ordinal = 1, money = 150 - S3Money.Fee(150, activeLot.SavedSaleFeePercent) }, new { ordinal = 2, money = 100 }, new { ordinal = 3, money = 0 } },
            expected_rent_debts = new { faction = 2000, personal = 500 }, warning_extra_seconds = auction.Settings.ExtraStorageSeconds,
            storage_visits = storage.Visits, synthetic_history_sources = new[] { "S3Auction.List/Bid/SettleDue", "S3SocietyRules.Apply", "S3StorageRules.Apply" } };
    }
}
