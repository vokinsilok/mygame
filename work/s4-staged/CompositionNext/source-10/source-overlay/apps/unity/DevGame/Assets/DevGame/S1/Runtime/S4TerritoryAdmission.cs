using System;
using System.Collections.Generic;
using System.Linq;

namespace DevGame.S1
{
    public sealed class S4TerritoryAdmission
    {
        public bool Allowed;
        public string Reason = "";
        public long Price, UnitWeightGrams = -1;
        public int MaximumQuantity, FreeOwnership;
    }

    public static partial class S4TerritoryRules
    {
        // Read model над теми же приватными predicates. Не заменяет Apply на свежем клоне под world lane.
        public static S4TerritoryAdmission MenuAdmission(S4TerritoryState state, S3SocietyState society,
            S3ProgressState progress, S3StorageState storage, ExpeditionState character, S4TerritoryCommand command,
            S4TerritoryContext context, S4TerritorySettings settings, int additionalCarriedGrams)
        {
            var result = new S4TerritoryAdmission();
            try
            {
                settings.Validate();
                if (state == null || society == null || character == null || command == null || context == null ||
                    state.ServerId != context.ServerId || society.ServerId != state.ServerId ||
                    state.RunId != context.RunId || additionalCarriedGrams < 0) Fail("MENU_SCOPE", "Мировые сведения ещё не готовы");
                if (character.Health <= 0 || character.Vitals.Life != S2LifeState.Conscious || character.Vitals.Sleeping)
                    Fail("MENU_LIFE", "Действие доступно бодрствующему персонажу в сознании");
                var work = new Work { State = state, Society = society, Progress = progress, Storage = storage,
                    Characters = new Dictionary<Guid, ExpeditionState> { [character.CharacterId] = character },
                    Actor = character.CharacterId, Context = context, Settings = settings };
                switch (command.Action)
                {
                    case S4TerritoryAction.Declare:
                        var territory = Territory(work, command.TerritoryId); var group = Group(work, command.GroupId);
                        RequirePermission(group, work.Actor, S3SocietyPermission.Attacks);
                        result.Price = settings.DeclarationFee;
                        result.FreeOwnership = Math.Max(0, OwnershipLimit(work, group) - Owned(work, group.Id) - Attacks(work, group.Id));
                        if (territory.OwnerGroupId == group.Id) Fail("OWN_TERRITORY", "Это владение вашей группы");
                        if (state.Battles.Any(b => Active(b) && b.TerritoryId == command.TerritoryId && b.AttackerGroupId == group.Id))
                            Fail("DUPLICATE_ATTACK", "Ваша атака на эту территорию уже объявлена");
                        if (result.FreeOwnership == 0) Fail("OWNERSHIP_LIMIT", "Все места владений заняты территориями и объявленными атаками");
                        if (group.TreasuryBalance < settings.DeclarationFee) Fail("TREASURY", "В казне недостаточно денег для объявления");
                        break;
                    case S4TerritoryAction.Cancel:
                        var canceled = Battle(work, command.BattleId);
                        RequirePermission(Group(work, canceled.AttackerGroupId), work.Actor, S3SocietyPermission.Attacks);
                        if (canceled.Status != S4TerritoryBattleStatus.Waiting) Fail("CANCEL_STARTED", "Начавшийся бой отменить нельзя");
                        break;
                    case S4TerritoryAction.InviteAlly:
                        var invitation = WaitingBattle(work, command.BattleId);
                        Guid main = command.Side == S4TerritorySide.Attacker ? invitation.AttackerGroupId :
                            command.Side == S4TerritorySide.Defender ? invitation.DefenderGroupId : Guid.Empty;
                        RequirePermission(Group(work, main), work.Actor, S3SocietyPermission.Alliances); Group(work, command.TargetGroupId);
                        if (command.TargetGroupId == invitation.AttackerGroupId || command.TargetGroupId == invitation.DefenderGroupId)
                            Fail("MAIN_SIDE", "Основная сторона уже участвует в бою");
                        var existing = invitation.Alliances.SingleOrDefault(a => a.GroupId == command.TargetGroupId);
                        if (existing != null && existing.ConfirmedUnixMilliseconds > 0 && existing.Side != command.Side)
                            Fail("ALLIANCE_LOCKED", "Эта группа уже закрепила другую сторону");
                        if (existing != null && existing.Confirmed) Fail("ALLIANCE_ACTIVE", "Участие союзника уже подтверждено");
                        break;
                    case S4TerritoryAction.ConfirmAlly:
                    case S4TerritoryAction.WithdrawAlly:
                        var allied = WaitingBattle(work, command.BattleId); var allyGroup = Group(work, command.GroupId);
                        RequirePermission(allyGroup, work.Actor, S3SocietyPermission.Alliances);
                        var alliance = allied.Alliances.SingleOrDefault(a => a.GroupId == allyGroup.Id);
                        if (alliance == null || alliance.Withdrawn) Fail("ALLIANCE_INVITATION", "Действующего приглашения нет");
                        if (command.Action == S4TerritoryAction.ConfirmAlly && alliance.Confirmed)
                            Fail("ALLIANCE_ACTIVE", "Участие уже подтверждено");
                        break;
                    case S4TerritoryAction.Abandon:
                        var abandoned = Territory(work, command.TerritoryId);
                        RequirePermission(Group(work, abandoned.OwnerGroupId), work.Actor, S3SocietyPermission.Attacks);
                        if (state.Battles.Any(b => b.TerritoryId == command.TerritoryId && Active(b)))
                            Fail("ABANDON_BUSY", "Отказ недоступен с объявления атаки до завершения боя");
                        break;
                    case S4TerritoryAction.ClaimItems:
                        if (progress == null || storage == null || progress.ServerId != state.ServerId || storage.ServerId != state.ServerId)
                            Fail("CLAIM_CONTEXT", "Сведения о наградах ещё не готовы");
                        var right = state.RewardRights.SingleOrDefault(r => r.Id == command.RewardRightId && r.CharacterId == work.Actor);
                        if (right == null || right.DeliveredUnixMilliseconds == 0) Fail("REWARD_RIGHT", "Автоматическое начисление ещё не подтверждено");
                        long seconds = context.NowUnixMilliseconds / 1000;
                        if (character.CombatUntilUnixSeconds > seconds || S3StorageRules.InCombat(storage, work.Actor, seconds, context.CombatPeriodSeconds))
                            Fail("CLAIM_COMBAT", "Дождитесь окончания боевого состояния");
                        var choice = command.Choices.SingleOrDefault();
                        var item = choice == null ? null : right.Reward.Items.SingleOrDefault(i => i.Id == choice.ItemRewardId);
                        if (item == null) Fail("CLAIM_ITEM", "Предмет награды недоступен");
                        int remaining = Math.Max(0, item.Quantity - right.ItemsClaimed[item.Id]);
                        result.UnitWeightGrams = S1InventoryCatalog.UnitGrams(item.Template);
                        long free = (long)S3ProgressRules.CarryLimitGrams(progress, character) - character.WeightGrams - additionalCarriedGrams;
                        result.MaximumQuantity = Math.Min(remaining, Math.Max(0, 64 - character.Items.Count));
                        if (free < 0) result.MaximumQuantity = 0;
                        else if (result.UnitWeightGrams > 0) result.MaximumQuantity = (int)Math.Min(result.MaximumQuantity, free / result.UnitWeightGrams);
                        if (result.MaximumQuantity == 0) Fail("CLAIM_CAPACITY", remaining == 0 ? "Эта часть награды уже получена" : "Освободите место и допустимый переносимый вес");
                        break;
                    default: Fail("MENU_ACTION", "Это действие не доступно через меню"); break;
                }
                result.Allowed = true;
            }
            catch (InvalidOperationException error)
            {
                result.Allowed = false;
                string text = error.Message ?? "Действие недоступно"; int separator = text.IndexOf(": ", StringComparison.Ordinal);
                result.Reason = separator >= 0 ? text.Substring(separator + 2) : text;
            }
            return result;
        }
    }
}
