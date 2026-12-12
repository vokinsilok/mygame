using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

namespace DevGame.S1
{
    // Только мутации переданных клонов. Никакого I/O, часов ОС или самостоятельного commit.
    // Исключение требует отбросить весь клон Territories + Society + Progress + Characters.
    public static partial class S4TerritoryRules
    {
        public const long PreparationMilliseconds=1500000, IncomeHourMilliseconds=3600000;
        public const int MaximumDeliveryCharacters=128;
        const long DayMilliseconds=86400000, MoscowOffsetMilliseconds=10800000;

        sealed class Work
        {
            public S4TerritoryState State;
            public S3SocietyState Society;
            public S3ProgressState Progress;
            public S3StorageState Storage;
            public IDictionary<Guid,ExpeditionState> Characters;
            public Guid Actor,Operation;
            public S4TerritoryContext Context;
            public S4TerritorySettings Settings;
            public List<S4TerritoryActor> NoticeActors;
            public S4TerritoryResult Result=new S4TerritoryResult();
        }

        public static S4TerritoryState CreateState(Guid serverId)
        {if(serverId==Guid.Empty)Fail("SERVER","Мир не задан");return new S4TerritoryState{ServerId=serverId};}

        public static S4TerritoryResult Apply(S4TerritoryState state,S3SocietyState society,S3ProgressState progress,
            S3StorageState storage,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid operation,
            S4TerritoryCommand command,S4TerritoryContext context,S4TerritorySettings settings)
        {
            CheckContext(state,society,actor,operation,command,context,settings);
            string fingerprint=Fingerprint(actor,command,context,settings);
            var old=state.Receipts.SingleOrDefault(x=>x.OperationId==operation);
            if(old!=null)
            {
                if(old.ActorId!=actor||old.Fingerprint!=fingerprint)Fail("OPERATION_REUSE","Идентификатор занят другим намерением");
                return new S4TerritoryResult{EntityId=old.EntityId,Message=old.Message,Replayed=true};
            }
            S3SocietyRules.Validate(society);Validate(state,society);
            var w=new Work{State=state,Society=society,Progress=progress,Storage=storage,Characters=characters,
                Actor=actor,Operation=operation,Context=context,Settings=settings};
            if(command.Action!=S4TerritoryAction.BeginRun)
            {
                if(state.RunId!=context.RunId||state.BootUnixMilliseconds!=context.BootUnixMilliseconds||context.UptimeMilliseconds<state.LastAdvanceUptimeMilliseconds)
                    Fail("RUN","Запуск не привязан либо время отступило");
                if(command.Action!=S4TerritoryAction.Advance&&command.Action!=S4TerritoryAction.DeliverAwards&&command.Action!=S4TerritoryAction.ClaimItems&&
                    context.UptimeMilliseconds!=state.LastAdvanceUptimeMilliseconds)
                    Fail("BOUNDARY","Сначала продвиньте авторитетную симуляцию до границы команды в том же предложении");
            }
            long now=context.NowUnixMilliseconds;
            switch(command.Action)
            {
                case S4TerritoryAction.BeginRun: RequireSystem(w);BeginRun(w);break;
                case S4TerritoryAction.Advance: RequireSystem(w);Advance(w);break;
                case S4TerritoryAction.DefineTerritory: RequireAdmin(w);SettleIncome(w,now);Define(w,command.Definition,now);break;
                case S4TerritoryAction.ChangeOwner: RequireAdmin(w);SettleIncome(w,now);ChangeOwner(w,command.TerritoryId,command.TargetGroupId,false,now);break;
                case S4TerritoryAction.SetGroupLimit:
                    RequireAdmin(w);if(command.Limit<0)Fail("LIMIT","Отрицательный лимит");Group(w,command.GroupId);
                    var limit=state.GroupLimits.SingleOrDefault(x=>x.GroupId==command.GroupId);
                    if(limit==null){limit=new S4TerritoryGroupLimit{GroupId=command.GroupId};state.GroupLimits.Add(limit);}limit.Limit=command.Limit;
                    ReconcileLimits(w,now);w.Result.EntityId=command.GroupId;break;
                case S4TerritoryAction.ResetGroupLimit:
                    RequireAdmin(w);Group(w,command.GroupId);state.GroupLimits.RemoveAll(x=>x.GroupId==command.GroupId);
                    ReconcileLimits(w,now);w.Result.EntityId=command.GroupId;break;
                case S4TerritoryAction.Reconfigure:
                    RequireSystem(w);SettleIncome(w,now);RefreshGlobalDefaults(w,now);ReconcileLimits(w,now);
                    Schedule(w,now,context.UptimeMilliseconds);w.Result.Message="Профиль территорий применён";break;
                case S4TerritoryAction.Declare: ReconcileLimits(w,now);Declare(w,command,now);break;
                case S4TerritoryAction.Cancel:
                    var cancel=Battle(w,command.BattleId);RequirePermission(Group(w,cancel.AttackerGroupId),actor,S3SocietyPermission.Attacks);
                    if(cancel.Status!=S4TerritoryBattleStatus.Waiting)Fail("CANCEL_STARTED","Добровольная отмена доступна только до старта");
                    End(w,cancel,S4TerritoryOutcome.AttackerCanceled,true,now);break;
                case S4TerritoryAction.InviteAlly: InviteAlly(w,command,now);break;
                case S4TerritoryAction.ConfirmAlly: ConfirmAlly(w,command,now);break;
                case S4TerritoryAction.WithdrawAlly: WithdrawAlly(w,command,now);break;
                case S4TerritoryAction.Abandon:
                    var abandoned=Territory(w,command.TerritoryId);RequirePermission(Group(w,abandoned.OwnerGroupId),actor,S3SocietyPermission.Attacks);
                    SettleIncome(w,now);ChangeOwner(w,command.TerritoryId,Guid.Empty,true,now);break;
                case S4TerritoryAction.RecordContribution: RequireSystem(w);RecordContribution(w,command,now);break;
                case S4TerritoryAction.DeliverAwards: RequireSystem(w);DeliverAwards(w,command,now);break;
                case S4TerritoryAction.ClaimItems: ClaimItems(w,command,now);break;
                default: Fail("ACTION","Неизвестная команда");break;
            }
            if(string.IsNullOrEmpty(w.Result.Message))w.Result.Message="Изменение территории сохранено";
            state.Receipts.Add(new S4TerritoryReceipt{OperationId=operation,ActorId=actor,EntityId=w.Result.EntityId,CreatedUnixMilliseconds=now,Fingerprint=fingerprint,Message=w.Result.Message});
            Validate(state,society);S3SocietyRules.Validate(society);return w.Result;
        }

        static void BeginRun(Work w)
        {
            var s=w.State;var c=w.Context;
            if(s.RunId==c.RunId)
            {
                if(s.BootUnixMilliseconds!=c.BootUnixMilliseconds)Fail("BOOT_REUSE","Один RunId получил другую дату запуска");
                w.Result.Message="Запуск уже привязан; подготовка не продлена";return;
            }
            s.RunId=c.RunId;s.BootUnixMilliseconds=c.BootUnixMilliseconds;s.LastAdvanceUptimeMilliseconds=c.UptimeMilliseconds;
            foreach(var battle in s.Battles.Where(x=>x.Status==S4TerritoryBattleStatus.Running))battle.Status=S4TerritoryBattleStatus.Suspended;
            SettleIncome(w,c.NowUnixMilliseconds);RefreshGlobalDefaults(w,c.NowUnixMilliseconds);ReconcileLimits(w,c.NowUnixMilliseconds);
            w.Result.Message="Подготовка до 25-й реальной минуты запуска; остаток боёв сохранён";
        }

        static void Define(Work w,S4TerritoryDefinition definition,long now)
        {
            if(definition==null)Fail("DEFINITION","Разметка территории отсутствует");
            var copy=S4LiveConfiguration.ResolveDefinition(definition,w.Settings);ValidateDefinition(copy);
            var t=w.State.Territories.SingleOrDefault(x=>x.Definition.Id==definition.Id);
            if(t==null)
            {
                t=new S4Territory{Definition=copy,CreatedUnixMilliseconds=now,IncomeThroughUnixMilliseconds=now,
                    NextPayoutUnixMilliseconds=checked(now+copy.Benefits.PayoutPeriodMilliseconds)};w.State.Territories.Add(t);
            }
            else
            {
                bool geometryChanged=t.Definition.Shape!=copy.Shape||t.Definition.X!=copy.X||t.Definition.Y!=copy.Y||t.Definition.Z!=copy.Z||
                    t.Definition.Radius!=copy.Radius||t.Definition.HalfWidth!=copy.HalfWidth||t.Definition.HalfDepth!=copy.HalfDepth||
                    t.Definition.LowerOffset!=copy.LowerOffset||t.Definition.UpperOffset!=copy.UpperOffset;
                if(geometryChanged&&w.State.Battles.Any(x=>x.TerritoryId==copy.Id&&StartedActive(x)))Fail("GEOMETRY_BUSY","Границы начатого боя менять нельзя");
                if(t.Definition.Benefits.PayoutPeriodMilliseconds!=copy.Benefits.PayoutPeriodMilliseconds)
                    t.NextPayoutUnixMilliseconds=checked(now+copy.Benefits.PayoutPeriodMilliseconds);
                // SettleIncome уже закрыл старую ставку ровно в now. Накопленные числители сохраняются.
                t.Definition=copy;
            }
            w.Result.EntityId=definition.Id;
        }

        static void Declare(Work w,S4TerritoryCommand c,long now)
        {
            var t=Territory(w,c.TerritoryId);var group=Group(w,c.GroupId);RequirePermission(group,w.Actor,S3SocietyPermission.Attacks);
            if(t.OwnerGroupId==group.Id)Fail("OWN_TERRITORY","Нельзя атаковать своё владение");
            if(c.ScheduledUnixMilliseconds<checked(now+w.Settings.MinimumLeadMilliseconds)||c.ScheduledUnixMilliseconds>checked(now+w.Settings.PlanningHorizonMilliseconds)||
                !IsAllowedStart(t.Definition,c.ScheduledUnixMilliseconds))Fail("START_TIME","Старт вне разрешённого окна, опережения или горизонта");
            if(w.State.Battles.Any(x=>Active(x)&&x.TerritoryId==c.TerritoryId&&x.AttackerGroupId==group.Id))Fail("DUPLICATE_ATTACK","Собственная атака на эту территорию уже не завершена");
            if(w.State.Battles.Any(x=>Active(x)&&x.TerritoryId==c.TerritoryId&&x.ScheduledUnixMilliseconds==c.ScheduledUnixMilliseconds))Fail("START_OCCUPIED","Выбранный старт уже занят");
            if(Owned(w,group.Id)+Attacks(w,group.Id)>=OwnershipLimit(w,group))Fail("OWNERSHIP_LIMIT","Нет свободного резерва владения");
            Guid id=S1InventoryCatalog.DeterministicId(w.Operation,"s4-territory-battle");
            if(w.State.Battles.Any(x=>x.Id==id))Fail("BATTLE_ID","Идентификатор боя уже использован");
            if(w.Settings.DeclarationFee>0)SpendAttackFee(w,group,w.Settings.DeclarationFee,now);
            var b=new S4TerritoryBattle{Id=id,TerritoryId=c.TerritoryId,AttackerGroupId=group.Id,DefenderGroupId=t.OwnerGroupId,DeclaredBy=w.Actor,
                DeclaredUnixMilliseconds=now,ScheduledUnixMilliseconds=c.ScheduledUnixMilliseconds,NotBeforeUnixMilliseconds=c.ScheduledUnixMilliseconds,
                RemainingMilliseconds=w.Settings.BattleMilliseconds,FeePaid=w.Settings.DeclarationFee,MaximumProgress=w.Settings.MaximumProgress,
                ProgressPerDifferencePerSecond=w.Settings.ProgressPerDifferencePerSecond,MaximumCountDifference=w.Settings.MaximumCountDifference,Rewards=w.Settings.Rewards.Copy()};
            w.State.Battles.Add(b);Add(group.AttackIds,id);Add(group.ReservedOperationIds,id);
            if(b.DefenderGroupId!=Guid.Empty)Add(Group(w,b.DefenderGroupId).DefenseIds,id);
            w.Result.EntityId=id;Notice(w,b,"declared","Объявлена атака",now);
        }

        static void InviteAlly(Work w,S4TerritoryCommand c,long now)
        {
            var b=WaitingBattle(w,c.BattleId);Guid main=c.Side==S4TerritorySide.Attacker?b.AttackerGroupId:c.Side==S4TerritorySide.Defender?b.DefenderGroupId:Guid.Empty;
            RequirePermission(Group(w,main),w.Actor,S3SocietyPermission.Alliances);Group(w,c.TargetGroupId);
            if(c.TargetGroupId==b.AttackerGroupId||c.TargetGroupId==b.DefenderGroupId)Fail("MAIN_SIDE","Основная группа уже закреплена за стороной");
            var ally=b.Alliances.SingleOrDefault(x=>x.GroupId==c.TargetGroupId);
            if(ally!=null&&ally.ConfirmedUnixMilliseconds>0&&ally.Side!=c.Side)Fail("ALLIANCE_LOCKED","Однажды подтверждённую сторону сменить нельзя");
            if(ally!=null&&ally.Confirmed)Fail("ALLIANCE_ACTIVE","Союз уже подтверждён");
            if(ally==null){ally=new S4TerritoryAlliance{GroupId=c.TargetGroupId};b.Alliances.Add(ally);}
            ally.Side=c.Side;ally.InviterId=w.Actor;ally.InvitedUnixMilliseconds=now;ally.Withdrawn=false;ally.Confirmed=false;
            w.Result.EntityId=b.Id;Notice(w,b,"ally-invited","Приглашён союзник",now,c.TargetGroupId);
        }
        static void ConfirmAlly(Work w,S4TerritoryCommand c,long now)
        {
            var b=WaitingBattle(w,c.BattleId);var group=Group(w,c.GroupId);RequirePermission(group,w.Actor,S3SocietyPermission.Alliances);
            var ally=b.Alliances.SingleOrDefault(x=>x.GroupId==group.Id);
            if(ally==null||ally.Withdrawn)Fail("ALLIANCE_INVITATION","Нет действующего приглашения");
            if(ally.ConfirmedUnixMilliseconds==0)ally.ConfirmedUnixMilliseconds=now;
            ally.Confirmed=true;
            Add(group.AllianceBattleIds,b.Id);w.Result.EntityId=b.Id;Notice(w,b,"ally-confirmed","Союзник подтвердил участие",now);
        }
        static void WithdrawAlly(Work w,S4TerritoryCommand c,long now)
        {
            var b=WaitingBattle(w,c.BattleId);var group=Group(w,c.GroupId);RequirePermission(group,w.Actor,S3SocietyPermission.Alliances);
            var ally=b.Alliances.SingleOrDefault(x=>x.GroupId==group.Id);
            if(ally==null||ally.Withdrawn)Fail("ALLIANCE","Союзного участия нет");
            Notice(w,b,"ally-withdrawn","Союзник отказался до старта",now,group.Id);
            ally.Withdrawn=true;ally.Confirmed=false;group.AllianceBattleIds.Remove(b.Id);w.Result.EntityId=b.Id;
        }

        static void ChangeOwner(Work w,Guid territoryId,Guid newOwner,bool voluntary,long now)
        {
            var t=Territory(w,territoryId);var attacks=w.State.Battles.Where(x=>x.TerritoryId==territoryId&&Active(x)).ToArray();
            if(voluntary&&attacks.Length!=0)Fail("ABANDON_BUSY","Добровольный отказ запрещён при незавершённой атаке");
            if(attacks.Any(StartedActive))Fail("OWNER_BUSY","Во время начатого боя владелец меняется только результатом боя");
            if(t.OwnerGroupId==newOwner){w.Result.EntityId=territoryId;return;}
            foreach(var b in Order(attacks))End(w,b,S4TerritoryOutcome.OwnerChanged,true,now);
            if(newOwner!=Guid.Empty)
            {
                var group=Group(w,newOwner);if(Owned(w,newOwner)+Attacks(w,newOwner)>=OwnershipLimit(w,group))Fail("OWNERSHIP_LIMIT","Новое владение превысит лимит с резервами");
            }
            AssignOwner(w,t,newOwner);w.Result.EntityId=territoryId;
        }

        static void Advance(Work w)
        {
            long expected=w.State.LastAdvanceUptimeMilliseconds;
            foreach(var frame in w.Context.Observations)
            {
                if(frame==null||frame.FromUptimeMilliseconds!=expected||frame.ToUptimeMilliseconds<=frame.FromUptimeMilliseconds||frame.ToUptimeMilliseconds>w.Context.UptimeMilliseconds)
                    Fail("OBSERVATION_GAP","Наблюдения должны непрерывно покрывать интервал; ненаблюдаемый участок передайте с пустым Actors");
                ValidateActors(frame.Actors);ProcessFrame(w,frame);expected=frame.ToUptimeMilliseconds;
            }
            if(expected!=w.Context.UptimeMilliseconds)Fail("OBSERVATION_GAP","Конец наблюдений не совпадает с границей симуляции");
            long now=w.Context.NowUnixMilliseconds;
            SettleIncome(w,now);ReconcileLimits(w,now);Schedule(w,now,w.Context.UptimeMilliseconds);
            w.State.LastAdvanceUptimeMilliseconds=w.Context.UptimeMilliseconds;w.Result.Message="Состояние захватов обновлено";
        }

        static void ProcessFrame(Work w,S4TerritoryObservation frame)
        {
            w.NoticeActors=frame.Actors;
            long cursor=frame.FromUptimeMilliseconds;
            while(true)
            {
                long now=checked(w.Context.BootUnixMilliseconds+cursor);
                SettleIncome(w,now);ReconcileLimits(w,now);Schedule(w,now,cursor);
                if(cursor==frame.ToUptimeMilliseconds)break;
                long stop=frame.ToUptimeMilliseconds;
                if(cursor<PreparationMilliseconds)stop=Math.Min(stop,PreparationMilliseconds);
                foreach(var b in w.State.Battles.Where(x=>x.Status==S4TerritoryBattleStatus.Waiting))
                {
                    var t=Territory(w,b.TerritoryId);
                    long candidate=NextAllowedStart(t.Definition,Math.Max(Math.Max(b.ScheduledUnixMilliseconds,t.RestUntilUnixMilliseconds),
                        Math.Max(now,checked(w.Context.BootUnixMilliseconds+PreparationMilliseconds))));
                    long uptime=checked(candidate-w.Context.BootUnixMilliseconds);if(uptime>cursor)stop=Math.Min(stop,uptime);
                }
                var running=Order(w.State.Battles.Where(x=>x.Status==S4TerritoryBattleStatus.Running)).ToArray();
                foreach(var b in running)
                {
                    stop=Math.Min(stop,checked(cursor+b.RemainingMilliseconds));
                    int difference=CountDifference(w,b,frame.Actors);
                    if(difference>0)
                    {
                        decimal speed=Speed(b,difference);
                        long capture=checked((long)decimal.Ceiling((b.MaximumProgress-b.Progress)*1000m/speed));
                        stop=Math.Min(stop,checked(cursor+Math.Max(1,capture)));
                    }
                }
                if(stop<=cursor)Fail("CLOCK_PROGRESS","Симуляция не смогла продвинуть время");
                long elapsed=stop-cursor,ended=checked(w.Context.BootUnixMilliseconds+stop);
                foreach(var b in running)StepBattle(w,b,frame.Actors,elapsed,ended);
                cursor=stop;
                foreach(var b in running.Where(x=>x.Progress>=x.MaximumProgress||x.RemainingMilliseconds==0))
                {
                    // Один сериализованный клон: уменьшение лимита всегда проверено до нового владения.
                    if(!Active(b))continue;
                    End(w,b,b.Progress>=b.MaximumProgress?S4TerritoryOutcome.Captured:
                        b.DefenderGroupId==Guid.Empty?S4TerritoryOutcome.Unclaimed:S4TerritoryOutcome.Defended,false,ended);
                }
            }
            w.NoticeActors=null;
        }

        static void Schedule(Work w,long now,long uptime)
        {
            if(uptime>=PreparationMilliseconds)
                foreach(var b in Order(w.State.Battles.Where(x=>x.Status==S4TerritoryBattleStatus.Suspended)))
                {b.Status=S4TerritoryBattleStatus.Running;Notice(w,b,"resumed","Бой возобновлён с сохранённым остатком",now);}
            var blockedTerritories=new HashSet<Guid>();var blockedGroups=new HashSet<Guid>();
            foreach(var b in Order(w.State.Battles.Where(x=>x.Status==S4TerritoryBattleStatus.Waiting)))
            {
                if(b.ScheduledUnixMilliseconds>now)continue;
                var t=Territory(w,b.TerritoryId);var mains=MainGroups(b).ToArray();string reason="";
                long notBefore=NextAllowedStart(t.Definition,Math.Max(Math.Max(now,b.ScheduledUnixMilliseconds),Math.Max(t.RestUntilUnixMilliseconds,
                    checked(w.Context.BootUnixMilliseconds+PreparationMilliseconds))));
                if(blockedTerritories.Contains(b.TerritoryId)||mains.Any(blockedGroups.Contains))reason="Очередь по времени объявления";
                else if(uptime<PreparationMilliseconds)reason="Подготовка после запуска";
                else if(t.RestUntilUnixMilliseconds>now)reason="Перерыв территории после боя";
                else if(!IsAllowedStart(t.Definition,now))reason="Ожидание разрешённого окна МСК";
                else if(w.State.Battles.Any(x=>x.Id!=b.Id&&x.TerritoryId==b.TerritoryId&&StartedActive(x)))reason="Территория занята начатым боем";
                else if(mains.Any(id=>w.State.Battles.Count(x=>StartedActive(x)&&MainGroups(x).Contains(id))>=w.Settings.MaximumParallelMainBattles))reason="Лимит параллельных боёв основной стороны";
                if(reason.Length!=0)
                {
                    if(b.QueueReason!=reason||b.NotBeforeUnixMilliseconds!=notBefore)
                    {
                        // Для занятого ресурса now не является обещанным временем; не дублировать событие на каждом tick.
                        bool changed=b.QueueReason!=reason||notBefore>now&&b.NotBeforeUnixMilliseconds!=notBefore;
                        b.QueueReason=reason;b.NotBeforeUnixMilliseconds=notBefore;if(changed)Notice(w,b,"queued",reason,now);
                    }
                    blockedTerritories.Add(b.TerritoryId);foreach(var id in mains)blockedGroups.Add(id);
                }
                else
                {
                    b.Status=S4TerritoryBattleStatus.Running;b.WasStarted=true;b.StartedUnixMilliseconds=now;b.QueueReason="";b.NotBeforeUnixMilliseconds=now;
                    Notice(w,b,"started","Бой начался",now);
                }
            }
            foreach(var b in w.State.Battles.Where(x=>x.Status==S4TerritoryBattleStatus.Waiting))
            {
                long scheduled=Math.Max(b.ScheduledUnixMilliseconds,b.NotBeforeUnixMilliseconds);
                if(scheduled>now&&scheduled-now<=300000&&b.LastReminderForUnixMilliseconds!=scheduled)
                {b.LastReminderForUnixMilliseconds=scheduled;Notice(w,b,"reminder","Бой ожидается в ближайшие пять минут",now);}
            }
        }

        static void StepBattle(Work w,S4TerritoryBattle b,List<S4TerritoryActor> actors,long elapsed,long now)
        {
            int difference=CountDifference(w,b,actors);decimal before=b.Progress;
            decimal speed=difference==0?0:Speed(b,Math.Abs(difference));
            b.Progress=Math.Max(0,Math.Min(b.MaximumProgress,b.Progress+(difference>0?1:difference<0?-1:0)*speed*elapsed/1000m));
            b.RemainingMilliseconds-=elapsed;
            var useful=b.Progress>before?S4TerritorySide.Attacker:b.Progress<before?S4TerritorySide.Defender:S4TerritorySide.None;
            decimal usefulMs=useful==S4TerritorySide.None?0:Math.Min(elapsed,Math.Abs(b.Progress-before)*1000m/speed);
            foreach(var actor in actors.Where(x=>Eligible(w,b,x)))
            {
                var side=Side(w.Society,b,actor.CharacterId);var c=Contribution(b,actor.CharacterId,side,now);var score=Score(c,side);
                score.ZoneMilliseconds=checked(score.ZoneMilliseconds+elapsed);score.Points=checked(score.Points+b.Rewards.ZonePointsPerSecond*elapsed/1000m);
                if(side==useful)
                {score.UsefulMilliseconds=checked(score.UsefulMilliseconds+usefulMs);score.Points=checked(score.Points+b.Rewards.UsefulPointsPerSecond*usefulMs/1000m);}
            }
        }
        static int CountDifference(Work w,S4TerritoryBattle b,List<S4TerritoryActor> actors)
        {
            int difference=0;foreach(var actor in actors.Where(x=>Eligible(w,b,x)))difference+=Side(w.Society,b,actor.CharacterId)==S4TerritorySide.Attacker?1:-1;
            return difference;
        }
        static decimal Speed(S4TerritoryBattle b,int difference)=>checked(b.ProgressPerDifferencePerSecond*Math.Min(difference,b.MaximumCountDifference));

        static void RefreshGlobalDefaults(Work w,long now)
        {
            // До вызова весь старый доход рассчитан в now по прежним ставкам.
            // Define также сохраняет числители, проверяет запрет геометрии начатого боя
            // и переносит следующий payout только при изменении периода.
            foreach(var territory in w.State.Territories.OrderBy(x=>Key(x.Definition.Id),StringComparer.Ordinal).ToArray())
                if(territory.Definition.UseGlobalBenefits||territory.Definition.UseGlobalWindows||territory.Definition.UseGlobalGeometry)
                    Define(w,territory.Definition,now);
        }

        static void ReconcileLimits(Work w,long now)
        {
            foreach(var group in w.Society.Groups.Where(x=>!x.Dissolved).OrderBy(x=>Key(x.Id),StringComparer.Ordinal))
            {
                int excess=Owned(w,group.Id)+Attacks(w,group.Id)-OwnershipLimit(w,group);
                if(excess<=0)continue;
                var waiting=w.State.Battles.Where(x=>x.AttackerGroupId==group.Id&&x.Status==S4TerritoryBattleStatus.Waiting)
                    .OrderByDescending(x=>x.DeclaredUnixMilliseconds).ThenByDescending(x=>Key(x.Id),StringComparer.Ordinal).ToArray();
                foreach(var b in waiting){if(excess--<=0)break;End(w,b,S4TerritoryOutcome.LimitReduced,true,now);}
                if(excess<=0)continue;
                var started=w.State.Battles.Where(x=>x.AttackerGroupId==group.Id&&StartedActive(x))
                    .OrderByDescending(x=>x.StartedUnixMilliseconds).ThenByDescending(x=>Key(x.Id),StringComparer.Ordinal).ToArray();
                foreach(var b in started){if(excess--<=0)break;End(w,b,S4TerritoryOutcome.LimitReduced,true,now);}
            }
        }

        static void End(Work w,S4TerritoryBattle b,S4TerritoryOutcome outcome,bool refund,long now)
        {
            if(!Active(b))Fail("BATTLE_ENDED","Бой уже завершён");
            var t=Territory(w,b.TerritoryId);SettleIncome(w,now);
            bool capture=outcome==S4TerritoryOutcome.Captured;
            if(capture)
            {
                var attacker=Group(w,b.AttackerGroupId);
                if(t.OwnerGroupId!=b.DefenderGroupId)Fail("OWNER_RACE","Владелец изменён вне сериализованного результата");
                if(Owned(w,attacker.Id)+Attacks(w,attacker.Id)>OwnershipLimit(w,attacker))Fail("OWNERSHIP_LIMIT","Захват превысил актуальный лимит");
                AssignOwner(w,t,attacker.Id);
            }
            b.Outcome=outcome;b.CompletedUnixMilliseconds=now;b.OwnerAfter=t.OwnerGroupId;
            b.Status=refund?S4TerritoryBattleStatus.Canceled:S4TerritoryBattleStatus.Finished;b.QueueReason="";
            if(b.WasStarted)t.RestUntilUnixMilliseconds=Math.Max(t.RestUntilUnixMilliseconds,checked(now+w.Settings.RestMilliseconds));
            ReleaseObligations(w,b);
            if(refund&&b.FeePaid>0)
            {
                S3SocietyRules.CreditRefund(w.Society,b.AttackerGroupId,b.FeePaid,w.Actor,Derived(w,b,"refund"),Seconds(now),"territory-"+outcome,w.Context.Society);
                b.FeeRefunded=true;
            }
            if(capture)
            {
                var benefits=t.Definition.Benefits;
                if(benefits.CaptureMoney>0)S3SocietyRules.CreditIncome(w.Society,b.AttackerGroupId,benefits.CaptureMoney,b.Id,Derived(w,b,"capture-money"),Seconds(now),"territory-capture",w.Context.Society);
                if(benefits.CaptureGroupXp>0)S3SocietyRules.AwardGroupExperience(w.Society,b.AttackerGroupId,benefits.CaptureGroupXp,Derived(w,b,"capture-xp"),Seconds(now),w.Context.Society);
                foreach(var other in Order(w.State.Battles.Where(x=>x.Id!=b.Id&&x.TerritoryId==b.TerritoryId&&Active(x))).ToArray())
                    End(w,other,S4TerritoryOutcome.OwnerChanged,true,now);
            }
            if(!refund)CreatePersonalRights(w,b,now);
            w.Result.EntityId=b.Id;Notice(w,b,refund?"canceled":"result",refund?"Атака отменена с полным возвратом платы":"Бой завершён: "+outcome,now);
        }

        static void AssignOwner(Work w,S4Territory t,Guid owner)
        {
            if(t.OwnerGroupId!=Guid.Empty)Group(w,t.OwnerGroupId).TerritoryIds.Remove(t.Definition.Id);
            t.OwnerGroupId=owner;if(owner!=Guid.Empty)Add(Group(w,owner).TerritoryIds,t.Definition.Id);
        }
        static void ReleaseObligations(Work w,S4TerritoryBattle b)
        {
            var attacker=Group(w,b.AttackerGroupId);attacker.AttackIds.Remove(b.Id);attacker.ReservedOperationIds.Remove(b.Id);
            if(b.DefenderGroupId!=Guid.Empty)Group(w,b.DefenderGroupId).DefenseIds.Remove(b.Id);
            foreach(var ally in b.Alliances.Where(x=>x.Confirmed))Group(w,ally.GroupId).AllianceBattleIds.Remove(b.Id);
        }
        static void SpendAttackFee(Work w,S3SocietyGroup group,long amount,long now)
        {
            // S3 public SpendTreasury требует TreasuryServices. Атака имеет своё право Attacks;
            // тот же spend/drain/audit применяется здесь с настоящим инициатором, без impersonation лидера.
            if(group.TreasuryBalance<amount)Fail("TREASURY_FUNDS","Недостаточно денег в казне атакующего");
            group.TreasuryBalance-=amount;TreasuryAudit(w,group,Guid.Empty,w.Operation,Seconds(now),-amount,"territory-declaration");
            long accepted=Math.Min(group.PendingRefunds,Math.Max(0,S3SocietyRules.TreasuryLimit(group,w.Context.Society)-group.TreasuryBalance));
            if(accepted>0)
            {group.PendingRefunds-=accepted;group.TreasuryBalance=checked(group.TreasuryBalance+accepted);TreasuryAudit(w,group,group.Id,w.Operation,Seconds(now),accepted,"pending-refund-released");}
        }
        static void TreasuryAudit(Work w,S3SocietyGroup g,Guid recipient,Guid operation,long now,long delta,string reason)
        {w.Society.Audit.Add(new S3SocietyAudit{OperationId=operation,GroupId=g.Id,ActorId=w.Actor,RecipientId=recipient,UnixSeconds=now,Delta=delta,BalanceAfter=g.TreasuryBalance,PendingAfter=g.PendingRefunds,Reason=reason});}

        static void Notice(Work w,S4TerritoryBattle b,string kind,string message,long now,Guid extraGroup=default(Guid))
        {
            var groups=new HashSet<Guid>(MainGroups(b).Concat(b.Alliances.Where(x=>x.Confirmed).Select(x=>x.GroupId)));
            if(extraGroup!=Guid.Empty)groups.Add(extraGroup);
            var recipients=(w.NoticeActors??w.Context.CurrentActors).Where(x=>x.Connected).Where(x=>{var g=S3SocietyRules.Membership(w.Society,x.CharacterId);return g!=null&&groups.Contains(g.Id);})
                .Select(x=>x.CharacterId).Distinct().OrderBy(Key,StringComparer.Ordinal).ToList();
            w.Result.Notices.Add(new S4TerritoryNotice{Id=S1InventoryCatalog.DeterministicId(w.Operation,"s4-notice:"+w.Result.Notices.Count),
                BattleId=b.Id,TerritoryId=b.TerritoryId,Kind=kind,Message=message,UnixMilliseconds=now,OnlineRecipients=recipients});
        }

        public static bool Contains(S4TerritoryDefinition t,double x,double y,double z)
        {
            if(t==null||!Finite(x)||!Finite(y)||!Finite(z)||y<t.Y+t.LowerOffset||y>t.Y+t.UpperOffset)return false;
            double dx=x-t.X,dz=z-t.Z;
            return t.Shape==S4TerritoryShape.Cylinder?dx*dx+dz*dz<=t.Radius*t.Radius:Math.Abs(dx)<=t.HalfWidth&&Math.Abs(dz)<=t.HalfDepth;
        }
        static bool Eligible(Work w,S4TerritoryBattle b,S4TerritoryActor actor)
            =>actor.Connected&&actor.Alive&&actor.Conscious&&!actor.InVehicle&&Contains(Territory(w,b.TerritoryId).Definition,actor.X,actor.Y,actor.Z)&&Side(w.Society,b,actor.CharacterId)!=S4TerritorySide.None;
        static S4TerritorySide Side(S3SocietyState society,S4TerritoryBattle b,Guid actor)
        {
            var group=S3SocietyRules.Membership(society,actor);if(group==null)return S4TerritorySide.None;
            if(group.Id==b.AttackerGroupId)return S4TerritorySide.Attacker;if(group.Id==b.DefenderGroupId)return S4TerritorySide.Defender;
            var ally=b.Alliances.SingleOrDefault(x=>x.GroupId==group.Id&&x.Confirmed);
            return ally==null?S4TerritorySide.None:ally.Side;
        }
        public static bool IsAllowedStart(S4TerritoryDefinition definition,long unixMilliseconds)
        {long dayTime=checked(unixMilliseconds+MoscowOffsetMilliseconds)%DayMilliseconds;return definition.Windows.Any(x=>dayTime>=x.StartMinute*60000L&&dayTime<x.EndMinute*60000L);}
        public static long NextAllowedStart(S4TerritoryDefinition definition,long unixMilliseconds)
        {
            if(IsAllowedStart(definition,unixMilliseconds))return unixMilliseconds;
            long moscow=checked(unixMilliseconds+MoscowOffsetMilliseconds),day=moscow/DayMilliseconds,time=moscow%DayMilliseconds;
            var next=definition.Windows.OrderBy(x=>x.StartMinute).FirstOrDefault(x=>x.StartMinute*60000L>time);
            return checked((day+(next==null?1:0))*DayMilliseconds+(next==null?definition.Windows.Min(x=>x.StartMinute):next.StartMinute)*60000L-MoscowOffsetMilliseconds);
        }

        static void CheckContext(S4TerritoryState s,S3SocietyState society,Guid actor,Guid operation,S4TerritoryCommand c,S4TerritoryContext ctx,S4TerritorySettings settings)
        {
            if(settings==null||ctx==null)throw new ArgumentNullException("settings/context");settings.Validate();
            if(s==null||society==null||s.ServerId==Guid.Empty||s.ServerId!=society.ServerId||s.ServerId!=ctx.ServerId||actor==Guid.Empty||operation==Guid.Empty||
                c==null||!Enum.IsDefined(typeof(S4TerritoryAction),c.Action)||ctx.RunId==Guid.Empty||ctx.SystemActorId==Guid.Empty||ctx.Society==null||
                ctx.Society.ServerId!=s.ServerId||ctx.BootUnixMilliseconds<1000||ctx.UptimeMilliseconds<0||ctx.NowUnixMilliseconds>253402293719000L||
                ctx.CombatPeriodSeconds<=0||ctx.Administrators==null||ctx.Observations==null||c.AwardIds==null||c.Choices==null)
                Fail("CONTEXT","Недопустимый серверный контекст");
            ctx.Society.Validate();ValidateActors(ctx.CurrentActors);
        }
        static string Fingerprint(Guid actor,S4TerritoryCommand c,S4TerritoryContext ctx,S4TerritorySettings settings)
        {
            string payload=c.Action==S4TerritoryAction.DeliverAwards?
                JsonConvert.SerializeObject(new{Action=c.Action,AwardIds=c.AwardIds.OrderBy(Key,StringComparer.Ordinal).ToArray()},Formatting.None):JsonConvert.SerializeObject(c,Formatting.None);
            string body="S4_TERRITORY_INTENT_1\n"+Key(actor)+"\n"+payload;
            if(c.Action==S4TerritoryAction.BeginRun||c.Action==S4TerritoryAction.Advance||c.Action==S4TerritoryAction.Reconfigure)
            {
                body+="\n"+Key(ctx.RunId)+":"+ctx.BootUnixMilliseconds.ToString(System.Globalization.CultureInfo.InvariantCulture)+":"+ctx.UptimeMilliseconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
                body+="\n"+JsonConvert.SerializeObject(settings,Formatting.None);
                body+="\n"+JsonConvert.SerializeObject(ctx.Observations.Select(f=>f==null?null:new S4TerritoryObservation{FromUptimeMilliseconds=f.FromUptimeMilliseconds,
                    ToUptimeMilliseconds=f.ToUptimeMilliseconds,Actors=f.Actors==null?null:f.Actors.OrderBy(x=>x==null?"":Key(x.CharacterId),StringComparer.Ordinal).ToList()}),Formatting.None);
            }
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(body))).Replace("-","").ToLowerInvariant();
        }
        static void ValidateActors(List<S4TerritoryActor> actors)
        {
            if(actors==null||actors.Any(x=>x==null||x.CharacterId==Guid.Empty||!Finite(x.X)||!Finite(x.Y)||!Finite(x.Z))||actors.Select(x=>x.CharacterId).Distinct().Count()!=actors.Count)
                Fail("ACTORS","Повреждённые авторитетные наблюдения персонажей");
        }
        static void ValidateDefinition(S4TerritoryDefinition t)
        {
            if(t==null||t.Id==Guid.Empty||string.IsNullOrWhiteSpace(t.Name)||!Enum.IsDefined(typeof(S4TerritoryShape),t.Shape)||
                !Finite(t.X)||!Finite(t.Y)||!Finite(t.Z)||!Finite(t.Radius)||!Finite(t.HalfWidth)||!Finite(t.HalfDepth)||!Finite(t.LowerOffset)||!Finite(t.UpperOffset)||
                t.Radius<=0||t.HalfWidth<=0||t.HalfDepth<=0||t.LowerOffset>=t.UpperOffset||t.Windows==null||t.Windows.Count==0||
                t.Windows.Any(x=>x==null||x.StartMinute<0||x.EndMinute>1440||x.StartMinute>=x.EndMinute)||t.Benefits==null)
                Fail("DEFINITION","Недопустимая разметка территории");
            var windows=t.Windows.OrderBy(x=>x.StartMinute).ToArray();for(int i=1;i<windows.Length;i++)if(windows[i].StartMinute<windows[i-1].EndMinute)Fail("WINDOWS","Окна пересекаются");
            var b=t.Benefits;if(b.CaptureMoney<0||b.CaptureGroupXp<0||b.MoneyPerHour<0||b.GroupXpPerHour<0||b.PayoutPeriodMilliseconds<60000||
                b.PayoutPeriodMilliseconds>2592000000L||b.SupplyBonusPercent<0)Fail("BENEFITS","Недопустимые выгоды территории");
        }

        public static void Validate(S4TerritoryState s,S3SocietyState society)
        {
            if(s==null||s.Format!=1||s.ServerId==Guid.Empty||society==null||s.ServerId!=society.ServerId||s.Territories==null||s.Battles==null||
                s.GroupLimits==null||s.RewardRights==null||s.Receipts==null||s.ContributionEvents==null||s.BootUnixMilliseconds<0||s.LastAdvanceUptimeMilliseconds<0||
                s.RunId==Guid.Empty&&(s.BootUnixMilliseconds!=0||s.LastAdvanceUptimeMilliseconds!=0))Fail("STATE","Повреждённое состояние территорий");
            if(s.Territories.Any(x=>x==null||x.Definition==null)||s.Territories.Select(x=>x.Definition.Id).Distinct().Count()!=s.Territories.Count||
                s.Battles.Any(x=>x==null||x.Id==Guid.Empty)||s.Battles.Select(x=>x.Id).Distinct().Count()!=s.Battles.Count||
                s.RewardRights.Any(x=>x==null||x.Id==Guid.Empty)||s.RewardRights.Select(x=>x.Id).Distinct().Count()!=s.RewardRights.Count||
                s.GroupLimits.Any(x=>x==null||x.GroupId==Guid.Empty||x.Limit<0)||s.GroupLimits.Select(x=>x.GroupId).Distinct().Count()!=s.GroupLimits.Count)
                Fail("IDS","Повтор или повреждение идентификатора");
            foreach(var t in s.Territories)
            {
                ValidateDefinition(t.Definition);
                if(t.CreatedUnixMilliseconds<1000||t.IncomeThroughUnixMilliseconds<t.CreatedUnixMilliseconds||t.NextPayoutUnixMilliseconds<=t.IncomeThroughUnixMilliseconds||
                    t.RestUntilUnixMilliseconds<0||t.Income==null||t.Income.Any(x=>x==null||x.GroupId==Guid.Empty||x.MoneyMilliseconds<0||x.XpMilliseconds<0||
                    decimal.Truncate(x.MoneyMilliseconds)!=x.MoneyMilliseconds||decimal.Truncate(x.XpMilliseconds)!=x.XpMilliseconds||x.PaidMoney<0||x.PaidBaseXp<0||x.DroppedMoney<0||x.ForfeitedBaseXp<0||
                    x.PaidMoney>RoundedIncome(x.MoneyMilliseconds)||x.PaidBaseXp>RoundedIncome(x.XpMilliseconds))||t.Income.Select(x=>x.GroupId).Distinct().Count()!=t.Income.Count)
                    Fail("INCOME_STATE","Повреждённые точные доли дохода");
                if(t.OwnerGroupId!=Guid.Empty&&!society.Groups.Any(x=>x.Id==t.OwnerGroupId&&!x.Dissolved&&x.TerritoryIds.Contains(t.Definition.Id)))Fail("OWNER_INDEX","Владение не совпадает с обществом");
                if(s.Battles.Count(x=>x.TerritoryId==t.Definition.Id&&StartedActive(x))>1)Fail("TERRITORY_CONFLICT","Два начатых боя одной территории");
            }
            foreach(var b in s.Battles)
            {
                if(!s.Territories.Any(x=>x.Definition.Id==b.TerritoryId)||b.AttackerGroupId==Guid.Empty||b.AttackerGroupId==b.DefenderGroupId||b.DeclaredBy==Guid.Empty||
                    !Enum.IsDefined(typeof(S4TerritoryBattleStatus),b.Status)||!Enum.IsDefined(typeof(S4TerritoryOutcome),b.Outcome)||b.DeclaredUnixMilliseconds<1000||
                    b.ScheduledUnixMilliseconds<b.DeclaredUnixMilliseconds||b.StartedUnixMilliseconds<0||b.CompletedUnixMilliseconds<0||b.RemainingMilliseconds<0||
                    b.FeePaid<0||b.MaximumProgress<=0||b.Progress<0||b.Progress>b.MaximumProgress||b.ProgressPerDifferencePerSecond<=0||b.MaximumCountDifference<1||
                    b.Rewards==null||b.Alliances==null||b.Contributions==null||b.RewardRightIds==null||Active(b)&&(b.Outcome!=S4TerritoryOutcome.None||b.CompletedUnixMilliseconds!=0)||
                    !Active(b)&&(b.Outcome==S4TerritoryOutcome.None||b.CompletedUnixMilliseconds<b.DeclaredUnixMilliseconds)||
                    StartedActive(b)&&(!b.WasStarted||b.StartedUnixMilliseconds==0||b.RemainingMilliseconds==0)||b.Status==S4TerritoryBattleStatus.Waiting&&b.WasStarted)
                    Fail("BATTLE_STATE","Повреждённый бой");
                new S4TerritorySettings{Rewards=b.Rewards}.Validate();
                if(b.Alliances.Any(x=>x==null||x.GroupId==Guid.Empty||x.GroupId==b.AttackerGroupId||x.GroupId==b.DefenderGroupId||
                    x.Side!=S4TerritorySide.Attacker&&x.Side!=S4TerritorySide.Defender||x.InvitedUnixMilliseconds<1000||x.ConfirmedUnixMilliseconds<0||
                    x.Confirmed&&(x.Withdrawn||x.ConfirmedUnixMilliseconds==0))||
                    b.Alliances.Select(x=>x.GroupId).Distinct().Count()!=b.Alliances.Count||b.Contributions.Any(x=>x==null||x.CharacterId==Guid.Empty||
                    x.LastSide!=S4TerritorySide.Attacker&&x.LastSide!=S4TerritorySide.Defender||x.LastUnixMilliseconds<1000||
                    !ValidScore(x.Attacker)||!ValidScore(x.Defender))||b.Contributions.Select(x=>x.CharacterId).Distinct().Count()!=b.Contributions.Count||
                    b.RewardRightIds.Distinct().Count()!=b.RewardRightIds.Count||b.RewardRightIds.Any(id=>!s.RewardRights.Any(x=>x.Id==id&&x.BattleId==b.Id)))Fail("PARTICIPANTS_STATE","Повреждённое союзное участие или вклад");
                if(Active(b))
                {
                    var attacker=society.Groups.SingleOrDefault(x=>x.Id==b.AttackerGroupId&&!x.Dissolved);
                    if(attacker==null||!attacker.AttackIds.Contains(b.Id)||!attacker.ReservedOperationIds.Contains(b.Id)||
                        b.DefenderGroupId!=Guid.Empty&&!society.Groups.Any(x=>x.Id==b.DefenderGroupId&&!x.Dissolved&&x.DefenseIds.Contains(b.Id))||
                        b.Alliances.Any(a=>a.Confirmed&&!society.Groups.Any(x=>x.Id==a.GroupId&&!x.Dissolved&&x.AllianceBattleIds.Contains(b.Id))))
                        Fail("OBLIGATION_INDEX","Резервы общества не совпадают с незавершённым боем");
                }
                else if(society.Groups.Any(x=>x.AttackIds.Contains(b.Id)||x.DefenseIds.Contains(b.Id)||x.AllianceBattleIds.Contains(b.Id)||x.ReservedOperationIds.Contains(b.Id)))
                    Fail("RELEASE_INDEX","Резерв завершённого боя не освобождён");
            }
            foreach(var g in society.Groups)
            {
                if(g.TerritoryIds.Distinct().Count()!=g.TerritoryIds.Count||g.AttackIds.Distinct().Count()!=g.AttackIds.Count||
                    g.DefenseIds.Distinct().Count()!=g.DefenseIds.Count||g.AllianceBattleIds.Distinct().Count()!=g.AllianceBattleIds.Count||
                    g.TerritoryIds.Any(id=>!s.Territories.Any(t=>t.Definition.Id==id&&t.OwnerGroupId==g.Id))||
                    g.AttackIds.Any(id=>!s.Battles.Any(b=>b.Id==id&&Active(b)&&b.AttackerGroupId==g.Id))||
                    g.DefenseIds.Any(id=>!s.Battles.Any(b=>b.Id==id&&Active(b)&&b.DefenderGroupId==g.Id))||
                    g.AllianceBattleIds.Any(id=>!s.Battles.Any(b=>b.Id==id&&Active(b)&&b.Alliances.Any(a=>a.GroupId==g.Id&&a.Confirmed))))
                    Fail("SOCIETY_INDEX","У общества осталась посторонняя или повторная ссылка территории/боя");
            }
            foreach(var right in s.RewardRights)ValidateRewardRight(s,right);
            if(s.Receipts.Any(x=>x==null||x.OperationId==Guid.Empty||x.ActorId==Guid.Empty||x.CreatedUnixMilliseconds<1000||string.IsNullOrWhiteSpace(x.Fingerprint))||s.Receipts.Select(x=>x.OperationId).Distinct().Count()!=s.Receipts.Count||
                s.ContributionEvents.Any(x=>x==null||x.EventId==Guid.Empty||string.IsNullOrWhiteSpace(x.Fingerprint))||s.ContributionEvents.Select(x=>x.EventId).Distinct().Count()!=s.ContributionEvents.Count)
                Fail("RECEIPTS","Повреждённые квитанции операций/событий");
        }
        static bool ValidScore(S4TerritorySideContribution s)=>s!=null&&s.Points>=0&&s.ZoneMilliseconds>=0&&s.UsefulMilliseconds>=0&&s.UsefulMilliseconds<=s.ZoneMilliseconds&&s.DamageMilliHp>=0&&s.HealMilliHp>=0&&s.Kills>=0&&s.Rescues>=0;
        static bool Active(S4TerritoryBattle b)=>b.Status==S4TerritoryBattleStatus.Waiting||StartedActive(b);
        static bool StartedActive(S4TerritoryBattle b)=>b.Status==S4TerritoryBattleStatus.Running||b.Status==S4TerritoryBattleStatus.Suspended;
        static IEnumerable<Guid> MainGroups(S4TerritoryBattle b)=>new[]{b.AttackerGroupId,b.DefenderGroupId}.Where(x=>x!=Guid.Empty);
        static IOrderedEnumerable<S4TerritoryBattle> Order(IEnumerable<S4TerritoryBattle> battles)=>battles.OrderBy(x=>x.DeclaredUnixMilliseconds).ThenBy(x=>Key(x.Id),StringComparer.Ordinal);
        static int Owned(Work w,Guid group)=>w.State.Territories.Count(x=>x.OwnerGroupId==group);
        static int Attacks(Work w,Guid group)=>w.State.Battles.Count(x=>Active(x)&&x.AttackerGroupId==group);
        static int OwnershipLimit(Work w,S3SocietyGroup group)
        {var custom=w.State.GroupLimits.SingleOrDefault(x=>x.GroupId==group.Id);return custom==null?(group.Kind==S3SocietyKind.Faction?w.Settings.FactionLimit:w.Settings.SquadLimit):custom.Limit;}
        static S3SocietyGroup Group(Work w,Guid id)
        {var group=w.Society.Groups.SingleOrDefault(x=>x.Id==id&&!x.Dissolved);if(group==null)Fail("GROUP","Действующая группа отсутствует");return group;}
        static S4Territory Territory(Work w,Guid id)
        {var t=w.State.Territories.SingleOrDefault(x=>x.Definition.Id==id);if(t==null)Fail("TERRITORY","Территория отсутствует");return t;}
        static S4TerritoryBattle Battle(Work w,Guid id)
        {var b=w.State.Battles.SingleOrDefault(x=>x.Id==id);if(b==null)Fail("BATTLE","Бой отсутствует");return b;}
        static S4TerritoryBattle WaitingBattle(Work w,Guid id)
        {var b=Battle(w,id);if(b.Status!=S4TerritoryBattleStatus.Waiting)Fail("STARTED","Состав союзных групп закреплён после старта");return b;}
        static void RequirePermission(S3SocietyGroup group,Guid actor,S3SocietyPermission permission)
        {if(!S3SocietyRules.HasPermission(group,actor,permission))Fail("PERMISSION","Нет текущего права группы");}
        static void RequireSystem(Work w){if(w.Actor!=w.Context.SystemActorId)Fail("SYSTEM_ONLY","Только доверенная серверная обработка");}
        static void RequireAdmin(Work w){if(!w.Context.Administrators.Contains(w.Actor))Fail("ADMIN_ONLY","Требуется серверное административное право");}
        static void Add(List<Guid> ids,Guid id){if(!ids.Contains(id))ids.Add(id);}
        static Guid Derived(Work w,S4TerritoryBattle b,string purpose)=>S1InventoryCatalog.DeterministicId(b.Id,"s4-"+purpose);
        static long Seconds(long ms)=>ms/1000;
        static string Key(Guid id)=>id.ToString("N");
        static bool Finite(double value)=>!double.IsNaN(value)&&!double.IsInfinity(value);
        static void Fail(string code,string message){throw new InvalidOperationException("S4_TERRITORY_"+code+": "+message);}
    }
}
