using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace DevGame.S1
{
    public static partial class S4TerritoryRules
    {
        static long RoundedIncome(decimal numerator)
        {
            // Деление и округление только на выплате. Остаток вычисляется ДО деления,
            // поэтому даже большой целый числитель не округляется промежуточно.
            decimal remainder=numerator%IncomeHourMilliseconds;
            return checked((long)((numerator-remainder)/IncomeHourMilliseconds)+(remainder*2>=IncomeHourMilliseconds?1:0));
        }
        static void SettleIncome(Work w,long through)
        {
            foreach(var t in w.State.Territories.OrderBy(x=>Key(x.Definition.Id),StringComparer.Ordinal))
            {
                if(through<t.IncomeThroughUnixMilliseconds)Fail("INCOME_CLOCK","Календарное время дохода отступило");
                while(t.IncomeThroughUnixMilliseconds<through)
                {
                    long end=Math.Min(through,t.NextPayoutUnixMilliseconds),elapsed=end-t.IncomeThroughUnixMilliseconds;
                    if(t.OwnerGroupId!=Guid.Empty&&elapsed>0)
                    {
                        var account=t.Income.SingleOrDefault(x=>x.GroupId==t.OwnerGroupId);
                        if(account==null){account=new S4TerritoryIncomeAccount{GroupId=t.OwnerGroupId};t.Income.Add(account);}
                        account.MoneyMilliseconds=checked(account.MoneyMilliseconds+(decimal)t.Definition.Benefits.MoneyPerHour*elapsed);
                        account.XpMilliseconds=checked(account.XpMilliseconds+(decimal)t.Definition.Benefits.GroupXpPerHour*elapsed);
                    }
                    t.IncomeThroughUnixMilliseconds=end;
                    if(end==t.NextPayoutUnixMilliseconds)
                    {
                        PayIncome(w,t,end);t.NextPayoutUnixMilliseconds=checked(end+t.Definition.Benefits.PayoutPeriodMilliseconds);
                    }
                }
            }
        }
        static void PayIncome(Work w,S4Territory t,long now)
        {
            foreach(var account in t.Income.OrderBy(x=>Key(x.GroupId),StringComparer.Ordinal))
            {
                long money=RoundedIncome(account.MoneyMilliseconds)-account.PaidMoney,xp=RoundedIncome(account.XpMilliseconds)-account.PaidBaseXp;
                var group=w.Society.Groups.SingleOrDefault(x=>x.Id==account.GroupId&&!x.Dissolved);
                Guid payment=S1InventoryCatalog.DeterministicId(t.Definition.Id,"s4-income:"+Key(account.GroupId)+":"+now.ToString(System.Globalization.CultureInfo.InvariantCulture));
                long accepted=0;
                if(group!=null)
                {
                    if(money>0)accepted=S3SocietyRules.CreditIncome(w.Society,group.Id,money,t.Definition.Id,payment,Seconds(now),"territory-ownership",w.Context.Society);
                    if(xp>0)S3SocietyRules.AwardGroupExperience(w.Society,group.Id,xp,payment,Seconds(now),w.Context.Society);
                }
                else account.ForfeitedBaseXp=checked(account.ForfeitedBaseXp+xp);
                // Gross считается выплаченным и при полной казне/распущенной бывшей группе: долга дохода нет.
                account.DroppedMoney=checked(account.DroppedMoney+money-accepted);
                account.PaidMoney=checked(account.PaidMoney+money);account.PaidBaseXp=checked(account.PaidBaseXp+xp);
            }
        }

        static S4TerritoryContribution Contribution(S4TerritoryBattle battle,Guid actor,S4TerritorySide side,long now)
        {
            var contribution=battle.Contributions.SingleOrDefault(x=>x.CharacterId==actor);
            if(contribution==null){contribution=new S4TerritoryContribution{CharacterId=actor};battle.Contributions.Add(contribution);}
            contribution.LastSide=side;contribution.LastUnixMilliseconds=now;return contribution;
        }
        static S4TerritorySideContribution Score(S4TerritoryContribution c,S4TerritorySide side)
        {if(side==S4TerritorySide.None)Fail("SIDE","У вклада нет стороны");return side==S4TerritorySide.Attacker?c.Attacker:c.Defender;}

        static void RecordContribution(Work w,S4TerritoryCommand command,long now)
        {
            if(command.EventId==Guid.Empty||command.EventActorId==Guid.Empty||command.EventTargetId==Guid.Empty||command.EventActorId==command.EventTargetId||
                !Enum.IsDefined(typeof(S4TerritoryContributionKind),command.ContributionKind)||command.MilliHp<0||
                command.ContributionKind!=S4TerritoryContributionKind.Damage&&command.Killed||
                command.ContributionKind==S4TerritoryContributionKind.Rescue&&(command.MilliHp!=0||command.Killed)||
                command.ContributionKind!=S4TerritoryContributionKind.Rescue&&command.MilliHp==0&&!command.Killed)
                Fail("CONTRIBUTION_EVENT","Недопустимое авторитетное событие результата");
            string fingerprint=Fingerprint(w.Actor,command,w.Context,w.Settings);
            var previous=w.State.ContributionEvents.SingleOrDefault(x=>x.EventId==command.EventId);
            if(previous!=null)
            {
                if(previous.Fingerprint!=fingerprint)Fail("EVENT_REUSE","Событие уже использовано с другим результатом");
                w.Result.Message="Вклад этого события уже учтён";return;
            }
            var b=Battle(w,command.BattleId);
            if(b.Status!=S4TerritoryBattleStatus.Running)Fail("NO_RUNNING_BATTLE","Вклад принимается только в идущий бой");
            var source=w.Context.CurrentActors.SingleOrDefault(x=>x.CharacterId==command.EventActorId);
            var target=w.Context.CurrentActors.SingleOrDefault(x=>x.CharacterId==command.EventTargetId);
            // Событие привязано к этому бою фактическим присутствием источника. Дальний бой/лечение по карте не фармит территории.
            if(source==null||!Eligible(w,b,source)||target==null||!target.Connected)Fail("EVENT_PARTICIPANTS","Источник не участвует в зоне либо цель не подключена");
            var side=Side(w.Society,b,source.CharacterId);var targetSide=Side(w.Society,b,target.CharacterId);
            bool damage=command.ContributionKind==S4TerritoryContributionKind.Damage;
            if(targetSide==S4TerritorySide.None||(damage?targetSide==side:targetSide!=side))Fail("EVENT_SIDE","У события нет нужного противника или союзника");
            var score=Score(Contribution(b,source.CharacterId,side,now),side);var rules=b.Rewards;
            switch(command.ContributionKind)
            {
                case S4TerritoryContributionKind.Damage:
                    score.DamageMilliHp=checked(score.DamageMilliHp+command.MilliHp);
                    score.Points=checked(score.Points+rules.DamagePointsPerHp*command.MilliHp/1000m);
                    if(command.Killed){score.Kills=checked(score.Kills+1);score.Points=checked(score.Points+rules.KillPoints);}break;
                case S4TerritoryContributionKind.Heal:
                    score.HealMilliHp=checked(score.HealMilliHp+command.MilliHp);score.Points=checked(score.Points+rules.HealPointsPerHp*command.MilliHp/1000m);break;
                case S4TerritoryContributionKind.Rescue:
                    score.Rescues=checked(score.Rescues+1);score.Points=checked(score.Points+rules.RescuePoints);break;
            }
            w.State.ContributionEvents.Add(new S4TerritoryEventReceipt{EventId=command.EventId,Fingerprint=fingerprint});w.Result.EntityId=b.Id;
        }

        sealed class FinalContribution
        {
            public Guid CharacterId;
            public S4TerritorySide Side;
            public decimal Points;
        }
        static void CreatePersonalRights(Work w,S4TerritoryBattle b,long now)
        {
            var rows=b.Contributions.Select(c=>
            {
                var side=Side(w.Society,b,c.CharacterId);if(side==S4TerritorySide.None)side=c.LastSide;
                return new FinalContribution{CharacterId=c.CharacterId,Side=side,Points=Score(c,side).Points};
            }).Where(x=>x.Points>=b.Rewards.MinimumPoints).OrderByDescending(x=>x.Points).ThenBy(x=>Key(x.CharacterId),StringComparer.Ordinal).ToArray();
            if(rows.Length==0)return;
            decimal threshold=rows[Math.Min(b.Rewards.TopCount,rows.Length)-1].Points;
            var winning=b.Outcome==S4TerritoryOutcome.Captured?S4TerritorySide.Attacker:
                b.Outcome==S4TerritoryOutcome.Defended?S4TerritorySide.Defender:S4TerritorySide.None;
            foreach(var row in rows.Where(x=>x.Points>=threshold))
            {
                Guid id=S1InventoryCatalog.DeterministicId(b.Id,"s4-personal-right:"+Key(row.CharacterId));
                if(w.State.RewardRights.Any(x=>x.Id==id))Fail("REWARD_DUPLICATE","Итоговая награда уже существует");
                var membership=S3SocietyRules.Membership(w.Society,row.CharacterId);
                int bonus=membership==null?0:checked((int)S3SocietyRules.RewardBonusPercent(membership,w.Context.Society));
                bool won=row.Side==winning;var r=b.Rewards;decimal multiplier=won?r.WinnerMultiplier:1;
                var reward=new S3QuestReward{SupportsGroupBonus=false,
                    Money=Boost(checked((int)decimal.Round(Math.Min(r.MoneyCap,decimal.Round(r.MoneyBase+r.MoneyPerPoint*row.Points,0,MidpointRounding.AwayFromZero))*multiplier,0,MidpointRounding.AwayFromZero)),bonus),
                    GeneralXp=Boost(checked((int)decimal.Round(Math.Min(r.XpCap,decimal.Round(r.XpBase+r.XpPerPoint*row.Points,0,MidpointRounding.AwayFromZero))*multiplier,0,MidpointRounding.AwayFromZero)),bonus)};
                int rep=Boost(won?r.WinnerReputation:r.OtherReputation,bonus);
                if(rep>0)reward.Reputation.Add(new S3ReputationAward{NpcId=r.ReputationNpcId,Amount=rep});
                reward.Access=(won?r.WinnerAccess:r.OtherAccess).Select(x=>x.Copy()).ToList();
                int items=row.Points>=r.SecondItemPoints?r.SecondItemCount:r.FirstItemCount;
                if(items>0)reward.Items.Add(new S3RewardItem{Id="territory-item",Template=r.ItemTemplate,Quantity=items});
                var right=new S4TerritoryRewardRight{Id=id,BattleId=b.Id,CharacterId=row.CharacterId,FinalSide=row.Side,Points=row.Points,
                    WinningSide=won,GroupBonusPercent=bonus,GrantedUnixMilliseconds=now,Reward=reward,
                    DeliveryOperationId=S1InventoryCatalog.DeterministicId(id,"s4-personal-award")};
                foreach(var item in reward.Items)right.ItemsClaimed.Add(item.Id,0);
                w.State.RewardRights.Add(right);b.RewardRightIds.Add(right.Id);
            }
            // Доставка денег/XP/репутации/прав автоматически запускается после outcome commit.
            // Даже >128 равных на пятом месте уже получили неизменяемое право в ЭТОМ документе.
        }
        static int Boost(int value,int percent)=>checked((int)((long)value*(100+percent)/100));

        public static IReadOnlyList<Guid> PendingAwardBatch(S4TerritoryState state,int maximumRights=MaximumDeliveryCharacters)
        {
            if(maximumRights<1||maximumRights>MaximumDeliveryCharacters)Fail("AWARD_BATCH","Пакет выдачи должен содержать от 1 до 128 прав");
            return state.RewardRights.Where(x=>x.DeliveredUnixMilliseconds==0).OrderBy(x=>x.GrantedUnixMilliseconds).ThenBy(x=>Key(x.Id),StringComparer.Ordinal)
                .Take(maximumRights).Select(x=>x.Id).ToArray();
        }
        public static IReadOnlyList<Guid> RequiredAwardCharacters(S4TerritoryState state,IEnumerable<Guid> awardIds)
        {
            var ids=awardIds.ToArray();if(ids.Length<1||ids.Length>MaximumDeliveryCharacters||ids.Distinct().Count()!=ids.Length)Fail("AWARD_BATCH","Недопустимый пакет выдачи");
            var rights=ids.Select(id=>state.RewardRights.SingleOrDefault(x=>x.Id==id)??throw new InvalidOperationException("S4_TERRITORY_RIGHT: право отсутствует"));
            return rights.Where(x=>x.DeliveredUnixMilliseconds==0).Select(x=>x.CharacterId).Distinct().OrderBy(Key,StringComparer.Ordinal).ToArray();
        }
        public static Guid DeliveryBatchOperationId(Guid serverId,IEnumerable<Guid> awardIds)
        {
            var ids=awardIds.OrderBy(Key,StringComparer.Ordinal).ToArray();
            if(serverId==Guid.Empty||ids.Length<1||ids.Length>MaximumDeliveryCharacters||ids.Any(x=>x==Guid.Empty)||ids.Distinct().Count()!=ids.Length)Fail("AWARD_BATCH","Недопустимые идентификаторы выдачи");
            return S1InventoryCatalog.DeterministicId(serverId,"s4-award-batch:"+string.Join(",",ids.Select(Key)));
        }
        static void DeliverAwards(Work w,S4TerritoryCommand c,long now)
        {
            RequiredAwardCharacters(w.State,c.AwardIds);
            if(w.Operation!=DeliveryBatchOperationId(w.State.ServerId,c.AwardIds))Fail("AWARD_OPERATION","Доставка требует устойчивый идентификатор пакета");
            if(w.Progress==null||w.Progress.ServerId!=w.State.ServerId||w.Characters==null)Fail("AWARD_CONTEXT","Нужны клоны прогрессии и загруженных online/offline персонажей");
            int delivered=0;
            foreach(var id in c.AwardIds.OrderBy(Key,StringComparer.Ordinal))
            {
                var right=w.State.RewardRights.Single(x=>x.Id==id);if(right.DeliveredUnixMilliseconds!=0)continue;
                if(w.Progress.ProcessedOperations.Contains(right.DeliveryOperationId))Fail("AWARD_RECEIPT","Квитанция получателя есть без погашения права; требуется разбор атомарности");
                var character=Character(w,right.CharacterId);var progress=CharacterProgress(w.Progress,right.CharacterId);var reward=right.Reward;
                character.Money=checked(character.Money+reward.Money);character.AwardGeneralXp(reward.GeneralXp);
                foreach(var skill in reward.Skills)character.AddSkillXp(skill.Skill,skill.Xp);
                foreach(var reputation in reward.Reputation)
                {
                    var entry=progress.Reputation.SingleOrDefault(x=>(x.NpcId??"")==(reputation.NpcId??"")&&x.GroupId==reputation.GroupId);
                    if(entry==null){entry=new S3Reputation{NpcId=reputation.NpcId,GroupId=reputation.GroupId};progress.Reputation.Add(entry);}
                    entry.Value=(int)Math.Max(-1000,Math.Min(1000,(long)entry.Value+reputation.Amount));
                }
                foreach(var grant in reward.Access)
                    progress.Access.Add(new S3EarnedAccess{SourceRunId=right.Id,Key=grant.Key,Condition=grant.Condition,
                        GrantedUnix=Seconds(right.GrantedUnixMilliseconds),ExpiresUnix=grant.DurationSeconds==0?0:checked(Seconds(right.GrantedUnixMilliseconds)+grant.DurationSeconds)});
                w.Progress.ProcessedOperations.Add(right.DeliveryOperationId);right.DeliveredUnixMilliseconds=now;delivered++;character.Validate();
            }
            S3ProgressRules.ValidateForPersistence(w.Progress);w.Result.Message="Автоматически доставлено личных наград: "+delivered;
        }

        static void ClaimItems(Work w,S4TerritoryCommand command,long now)
        {
            if(w.Progress==null||w.Progress.ServerId!=w.State.ServerId||w.Storage==null||w.Storage.ServerId!=w.State.ServerId)
                Fail("CLAIM_CONTEXT","Нужны актуальные серверные прогрессия и боевой период хранилищ");
            var right=w.State.RewardRights.SingleOrDefault(x=>x.Id==command.RewardRightId&&x.CharacterId==w.Actor);
            if(right==null||right.DeliveredUnixMilliseconds==0)Fail("REWARD_RIGHT","Нет доставленного личного права; автоматическая выдача ещё не подтверждена");
            var character=Character(w,w.Actor);
            if(character.Vitals.Life!=S2LifeState.Conscious||character.Health<=0||character.CombatUntilUnixSeconds>Seconds(now)||
                S3StorageRules.InCombat(w.Storage,w.Actor,Seconds(now),w.Context.CombatPeriodSeconds))Fail("CLAIM_COMBAT","Награда доступна в сознании вне общего боевого периода");
            if(command.Choices.Count==0||command.Choices.Any(x=>x==null||string.IsNullOrWhiteSpace(x.ItemRewardId)||x.Quantity<=0)||
                command.Choices.Select(x=>x.ItemRewardId).Distinct(StringComparer.Ordinal).Count()!=command.Choices.Count)Fail("CLAIM_CHOICE","Выберите предметы и количество");
            RequireClaimCapacity(w,character);
            foreach(var choice in command.Choices)
            {
                var itemReward=right.Reward.Items.SingleOrDefault(x=>x.Id==choice.ItemRewardId);
                if(itemReward==null)Fail("CLAIM_ITEM","Предмет права отсутствует");
                int claimed=right.ItemsClaimed[itemReward.Id];if(choice.Quantity>itemReward.Quantity-claimed)Fail("CLAIM_COUNT","Выбрано больше оставшегося количества");
                // Один UID на единицу права: UID не зависит от размера/разбиения запросов получения.
                for(int i=0;i<choice.Quantity;i++)
                {
                    var item=new S1InventoryItem{Id=S1InventoryCatalog.DeterministicId(right.Id,"s4-item:"+itemReward.Id+":"+(claimed+i)),
                        Template=itemReward.Template,Quantity=1,Slot=S1ItemSlot.Storage,Origin="territory",WaterMl=itemReward.Template==S1ItemTemplate.Water?1000:0,
                        ChargeSeconds=itemReward.Template==S1ItemTemplate.Battery?S1InventoryCatalog.BatteryCapacitySeconds:itemReward.Template==S1ItemTemplate.Artifact?S1InventoryCatalog.ArtifactCapacitySeconds:0};
                    character.ReplaceInventory(character.Items.Concat(new[]{item}));RequireClaimCapacity(w,character);
                }
                right.ItemsClaimed[itemReward.Id]=checked(claimed+choice.Quantity);
            }
            character.Validate();w.Result.EntityId=right.Id;w.Result.Message="Выбранная часть предметной награды выдана";
        }
        static void RequireClaimCapacity(Work w,ExpeditionState character)
        {if(character.WeightGrams>S3ProgressRules.CarryLimitGrams(w.Progress,character)||character.Items.Count>ExpeditionState.MaximumInventoryNodes)Fail("CLAIM_CAPACITY","Недостаточно допустимого веса или места для выбранной части");}
        static ExpeditionState Character(Work w,Guid id)
        {
            if(w.Characters==null||!w.Characters.TryGetValue(id,out var character)||character==null||character.CharacterId!=id)
                throw new InvalidOperationException("S4_TERRITORY_CHARACTER_REQUIRED: загрузите персонажа для того же атомарного commit "+id.ToString("D"));
            return character;
        }
        static S3CharacterProgress CharacterProgress(S3ProgressState state,Guid id)
        {if(!state.Characters.TryGetValue(id,out var progress)){progress=new S3CharacterProgress{CharacterId=id};state.Characters.Add(id,progress);}return progress;}

        static void ValidateRewardRight(S4TerritoryState state,S4TerritoryRewardRight right)
        {
            var b=state.Battles.SingleOrDefault(x=>x.Id==right.BattleId);var r=right.Reward;
            if(b==null||b.Status!=S4TerritoryBattleStatus.Finished||!b.RewardRightIds.Contains(right.Id)||right.CharacterId==Guid.Empty||
                right.FinalSide!=S4TerritorySide.Attacker&&right.FinalSide!=S4TerritorySide.Defender||right.Points<0||right.GroupBonusPercent<0||right.GroupBonusPercent>45||
                right.GrantedUnixMilliseconds!=b.CompletedUnixMilliseconds||right.DeliveredUnixMilliseconds<0||right.DeliveredUnixMilliseconds>0&&right.DeliveredUnixMilliseconds<right.GrantedUnixMilliseconds||
                right.DeliveryOperationId!=S1InventoryCatalog.DeterministicId(right.Id,"s4-personal-award")||r==null||r.Money<0||r.GeneralXp<0||r.Items==null||r.Skills==null||
                r.Reputation==null||r.Access==null||right.ItemsClaimed==null||r.SupportsGroupBonus||r.Items.Any(x=>x==null||string.IsNullOrWhiteSpace(x.Id)||x.Quantity<=0||
                    !Enum.IsDefined(typeof(S1ItemTemplate),x.Template))||r.Items.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()!=r.Items.Count||
                right.ItemsClaimed.Count!=r.Items.Count||r.Items.Any(x=>!right.ItemsClaimed.ContainsKey(x.Id)||right.ItemsClaimed[x.Id]<0||right.ItemsClaimed[x.Id]>x.Quantity)||
                r.Skills.Any(x=>x==null||x.Xp<0||!Enum.IsDefined(typeof(S3Skill),x.Skill))||
                r.Reputation.Any(x=>x==null||x.Amount<0||(string.IsNullOrWhiteSpace(x.NpcId)==(x.GroupId==Guid.Empty)))||
                r.Access.Any(x=>x==null||string.IsNullOrWhiteSpace(x.Key)||x.DurationSeconds<0))Fail("REWARD_STATE","Повреждённое неизменяемое право награды");
        }

        public static IReadOnlyList<S4TerritoryPublicBattle> PublicBattles(S4TerritoryState state,bool finished,int offset=0,int count=100)
        {
            if(offset<0||count<1||count>200)Fail("PAGE","Недопустимая страница расписания/истории");
            return state.Battles.Where(x=>finished?!Active(x):Active(x)).OrderByDescending(x=>x.DeclaredUnixMilliseconds).ThenBy(x=>Key(x.Id),StringComparer.Ordinal)
                .Skip(offset).Take(count).Select(x=>new S4TerritoryPublicBattle{Id=x.Id,TerritoryId=x.TerritoryId,AttackerGroupId=x.AttackerGroupId,
                    DefenderGroupId=x.DefenderGroupId,OwnerAfter=x.OwnerAfter,Status=x.Status,Outcome=x.Outcome,DeclaredUnixMilliseconds=x.DeclaredUnixMilliseconds,
                    ScheduledUnixMilliseconds=x.ScheduledUnixMilliseconds,NotBeforeUnixMilliseconds=x.NotBeforeUnixMilliseconds,StartedUnixMilliseconds=x.StartedUnixMilliseconds,
                    CompletedUnixMilliseconds=x.CompletedUnixMilliseconds,QueueReason=x.QueueReason,
                    AttackerAllies=x.Alliances.Where(a=>a.Confirmed&&a.Side==S4TerritorySide.Attacker).Select(a=>a.GroupId).OrderBy(Key,StringComparer.Ordinal).ToList(),
                    DefenderAllies=x.Alliances.Where(a=>a.Confirmed&&a.Side==S4TerritorySide.Defender).Select(a=>a.GroupId).OrderBy(Key,StringComparer.Ordinal).ToList()}).ToArray();
        }
        public static IReadOnlyList<S4TerritoryPublicTerritory> PublicTerritories(S4TerritoryState state)
            =>state.Territories.OrderBy(x=>Key(x.Definition.Id),StringComparer.Ordinal).Select(x=>new S4TerritoryPublicTerritory{Definition=x.Definition.Copy(),
                OwnerGroupId=x.OwnerGroupId,RestUntilUnixMilliseconds=x.RestUntilUnixMilliseconds}).ToArray();
        public static decimal? VisibleProgress(S4TerritoryState state,S3SocietyState society,Guid actor,Guid battleId,S4TerritoryContext context)
        {
            if(state.ServerId!=society.ServerId||state.ServerId!=context.ServerId)Fail("PROJECTION_WORLD","Чужой мир");
            var b=state.Battles.SingleOrDefault(x=>x.Id==battleId&&StartedActive(x));if(b==null||Side(society,b,actor)==S4TerritorySide.None)return null;
            var observed=context.CurrentActors.SingleOrDefault(x=>x.CharacterId==actor);var t=state.Territories.Single(x=>x.Definition.Id==b.TerritoryId);
            return observed!=null&&observed.Connected&&Contains(t.Definition,observed.X,observed.Y,observed.Z)?b.Progress:(decimal?)null;
        }
        public static IReadOnlyList<S4TerritoryRewardRight> PersonalRewardRights(S4TerritoryState state,Guid actor)
            =>state.RewardRights.Where(x=>x.CharacterId==actor).Select(x=>JsonConvert.DeserializeObject<S4TerritoryRewardRight>(JsonConvert.SerializeObject(x))).ToArray();

        // Использовать заново в commit торговли/spawn, а не доверять ранее открытой панели.
        public static S4TerritoryServiceAccess ServiceAccess(S4TerritoryState state,S3SocietyState society,Guid territoryId,Guid actor,
            IDictionary<Guid,string> mainNpcByGroup,bool personalNpcAdmission,bool personalSpawnAdmission,bool nlrAllowsSpawn)
        {
            if(state.ServerId!=society.ServerId||mainNpcByGroup==null)Fail("SERVICE_CONTEXT","Недопустимый мир/назначения NPC");
            var t=state.Territories.SingleOrDefault(x=>x.Definition.Id==territoryId);if(t==null)Fail("TERRITORY","Территория отсутствует");
            var answer=new S4TerritoryServiceAccess{TerritoryId=territoryId,OwnerGroupId=t.OwnerGroupId};
            var group=S3SocietyRules.Membership(society,actor);
            if(group==null||group.Id!=t.OwnerGroupId){answer.Reason="Услуга доступна только текущим участникам владельца";return answer;}
            if(state.Battles.Any(x=>x.TerritoryId==territoryId&&StartedActive(x))){answer.Reason="Территориальные услуги закрыты на время начатого боя";return answer;}
            answer.SpawnAvailable=t.Definition.Benefits.SpawnEnabled&&personalSpawnAdmission&&nlrAllowsSpawn;
            if(!mainNpcByGroup.TryGetValue(group.Id,out var npc)||string.IsNullOrWhiteSpace(npc))
            {answer.Reason="Основной NPC группы не назначен; торговля и снабжение недоступны";return answer;}
            answer.MainNpcId=npc;answer.NpcAvailable=t.Definition.Benefits.NpcEnabled&&personalNpcAdmission;
            answer.SupplyAvailable=t.Definition.Benefits.SupplyEnabled&&personalNpcAdmission;
            answer.SupplyBonusPercent=TotalSupplyBonus(state,group.Id,mainNpcByGroup);return answer;
        }
        public static int TotalSupplyBonus(S4TerritoryState state,Guid groupId,IDictionary<Guid,string> mainNpcByGroup)
        {
            if(groupId==Guid.Empty||!mainNpcByGroup.TryGetValue(groupId,out var npc)||string.IsNullOrWhiteSpace(npc))return 0;
            return state.Territories.Where(x=>x.OwnerGroupId==groupId&&x.Definition.Benefits.SupplyEnabled).Aggregate(0,(sum,x)=>checked(sum+x.Definition.Benefits.SupplyBonusPercent));
        }
        public static int SupplyRestockDelta(int current,int target,int baseStep,int bonusPercent)
        {
            if(current<0||target<0||baseStep<0||bonusPercent<0)Fail("RESTOCK","Отрицательные параметры снабжения");
            if(current>=target)return -Math.Min(current-target,baseStep);
            long boosted=checked((long)baseStep*(100L+bonusPercent)/100L);return checked((int)Math.Min(target-current,boosted));
        }
    }
}
