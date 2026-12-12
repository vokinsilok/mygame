using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        const int S4MenuMaximumBytes=230000, S4MenuMaximumActions=512;
        const long S4MenuLifetimeMilliseconds=15000;
        const string S4MenuChanged="Условия изменились. Обновите сведения и подтвердите заново";

        sealed class S4MenuDescription
        {
            public JObject Row,FixedArgs;
            public S4TerritoryCommand Command;
            public S4TerritoryAdmission Admission;
            public string Fingerprint;
        }

        // Тот же профиль, что ApplyS4TerritoryIntent; patch переводит его вызов на этот accessor.
        // Источник глобального S4 profile пока штатный S4TerritorySettings, без параллельной конфигурации.
        S4TerritorySettings S4MenuSettings(S3Realm realm)=>new S4TerritorySettings();

        S3Work S4MenuReadWork(Session actor)
        {
            var character=actor.State.Copy();
            return new S3Work{Actor=actor.Character,Now=DateTimeOffset.UtcNow.ToUnixTimeSeconds(),Realm=s3Realm,
                Characters=new Dictionary<Guid,ExpeditionState>{{actor.Character,character}},
                Sessions=new List<Session>{actor}};
        }

        JObject S4MenuSelf(Session actor,S3Realm realm)
        {
            var self=actor.State;
            long reserved=realm.Auction.Lots.Where(l=>l.Status==S3AuctionStatus.Active&&!l.EscrowsReleased&&l.Escrows.ContainsKey(actor.Character)).Sum(l=>(long)l.Escrows[actor.Character]);
            var result=new JObject{["publicId"]=S3ProjectionText(self.PublicCharacterId,96),["callsign"]=S3ProjectionText(self.Identity.Callsign,48),
                ["money"]=self.Money,["level"]=S3ProgressRules.GeneralLevel(self.Skills.GeneralXp),["reserved"]=reserved,
                ["pendingAuctionCredit"]=realm.Auction.PendingCredits.TryGetValue(actor.Character,out var credit)?credit:0};
            string context=S3ClientProjectionContext(actor);
            if(context.Length>0)result["profile"]=new JObject{["clientContext"]=context,["callsign"]=self.Identity.Callsign,
                ["biography"]=self.Identity.Biography,["appearance"]=(int)self.Identity.Appearance,["skin"]=(int)self.Identity.SkinTone,["hair"]=(int)self.Identity.Hair};
            return result;
        }

        JObject ProjectS4MenuPage(Session actor,Guid operation)
        {
            try
            {
                SweepS4MenuConfirmations();
                if(!s3Ready||!CurrentS3Admission(actor)||S3ClientProjectionContext(actor).Length==0||S4MenuAdmissionScope(actor).Length==0)
                    return S3ProjectionError(operation,"Сначала обновите сведения текущего персонажа");
                var work=S4MenuReadWork(actor);work.S4Context=S4Context(work,S4Uptime);
                var state=work.Realm.Territories;
                var territory=ProjectS4Territories(actor);
                territory["scheduleTotal"]=state.Battles.Count(S4MenuActiveBattle);
                long generated=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),expires=checked(generated+S4MenuLifetimeMilliseconds);
                long monotonicExpires=checked(S4Uptime+S4MenuLifetimeMilliseconds);
                var ui=new JObject{["schema"]=1,["revision"]=Guid.NewGuid().ToString("N"),["ownerScope"]=S4MenuOwnerScope(actor),
                    ["generatedUnixMs"]=generated,["validUntilUnixMs"]=expires,["selectedBattle"]=actor.S4SelectedBattle,
                    ["allianceOffset"]=actor.S4AllianceOffset,["allianceQuery"]=actor.S4AllianceQuery};
                var actions=new JArray();var options=new JArray();var names=new HashSet<Guid>();
                var member=S3SocietyRules.Membership(work.Realm.Society,actor.Character);
                foreach(var site in state.Territories.OrderBy(t=>t.Definition.Id))
                {
                    names.Add(site.OwnerGroupId);
                    if(member==null)continue;
                    if(site.OwnerGroupId==member.Id)
                        actions.Add(IssueS4MenuAction(actor,DescribeS4MenuAction(work,"territory-renounce",new JObject{["territory"]=site.Definition.Id.ToString("D")}),expires,monotonicExpires));
                    else actions.Add(IssueS4MenuAction(actor,DescribeS4MenuAction(work,"territory-declare",new JObject{
                        ["territory"]=site.Definition.Id.ToString("D"),["group"]=member.Id.ToString("D")}),expires,monotonicExpires));
                }
                var visible=new HashSet<Guid>(((JArray)territory["schedule"]).Concat((JArray)territory["history"]).Select(r=>(Guid)r["Id"]));
                // PublicBattles скрывает pending invitations; допускает их только собственная группа из полного state.
                foreach(var battle in state.Battles.Where(b=>visible.Contains(b.Id)))
                {
                    names.Add(battle.AttackerGroupId);names.Add(battle.DefenderGroupId);names.Add(battle.OwnerAfter);
                    foreach(var ally in battle.Alliances.Where(a=>a.Confirmed))names.Add(ally.GroupId);
                    if(member==null)continue;
                    if(battle.AttackerGroupId==member.Id&&S4MenuActiveBattle(battle))
                        actions.Add(IssueS4MenuAction(actor,DescribeS4MenuAction(work,"territory-cancel",new JObject{["battle"]=battle.Id.ToString("D")}),expires,monotonicExpires));
                    var invitation=battle.Alliances.SingleOrDefault(a=>a.GroupId==member.Id&&!a.Withdrawn);
                    if(invitation!=null&&S4MenuActiveBattle(battle))
                    {
                        if(!invitation.Confirmed)actions.Add(IssueS4MenuAction(actor,DescribeS4MenuAction(work,"territory-ally-confirm",new JObject{
                            ["battle"]=battle.Id.ToString("D"),["group"]=member.Id.ToString("D")}),expires,monotonicExpires));
                        actions.Add(IssueS4MenuAction(actor,DescribeS4MenuAction(work,"territory-ally-withdraw",new JObject{
                            ["battle"]=battle.Id.ToString("D"),["group"]=member.Id.ToString("D")}),expires,monotonicExpires));
                    }
                }
                int allianceTotal=0;
                if(Guid.TryParseExact(actor.S4SelectedBattle,"D",out var selected)&&member!=null)
                {
                    var battle=state.Battles.SingleOrDefault(b=>b.Id==selected&&b.Status==S4TerritoryBattleStatus.Waiting);
                    var side=battle==null?S4TerritorySide.None:battle.AttackerGroupId==member.Id?S4TerritorySide.Attacker:
                        battle.DefenderGroupId==member.Id?S4TerritorySide.Defender:S4TerritorySide.None;
                    if(side!=S4TerritorySide.None&&S3SocietyRules.HasPermission(member,actor.Character,S3SocietyPermission.Alliances))
                    {
                        // Единственная разрешённая main side выбранного боя. Нет groups × visible battles.
                        var candidates=work.Realm.Society.Groups.Where(g=>!g.Dissolved&&g.Id!=battle.AttackerGroupId&&g.Id!=battle.DefenderGroupId&&
                            g.Name.IndexOf(actor.S4AllianceQuery,StringComparison.OrdinalIgnoreCase)>=0)
                            .OrderBy(g=>g.Name,StringComparer.OrdinalIgnoreCase).ThenBy(g=>g.Id).ToArray();
                        allianceTotal=candidates.Length;
                        foreach(var group in candidates.Skip(actor.S4AllianceOffset).Take(16))
                        {
                            names.Add(group.Id);
                            options.Add(IssueS4MenuAction(actor,DescribeS4MenuAction(work,"territory-ally-invite",new JObject{
                                ["battle"]=battle.Id.ToString("D"),["side"]=side.ToString(),["group"]=group.Id.ToString("D")}),expires,monotonicExpires));
                        }
                        names.Add(battle.AttackerGroupId);names.Add(battle.DefenderGroupId);
                    }
                }
                var labels=new JArray();var items=new JArray();
                foreach(var row in (JArray)territory["rewards"])
                {
                    var right=state.RewardRights.Single(r=>r.Id==(Guid)row["Id"]&&r.CharacterId==actor.Character);
                    var battle=state.Battles.Single(b=>b.Id==right.BattleId);
                    string title=state.Territories.Single(t=>t.Definition.Id==battle.TerritoryId).Definition.Name;
                    labels.Add(new JObject{["reward"]=right.Id.ToString("D"),["territoryName"]=title,["extraAwards"]=S4MenuExtraAwards(work.Realm,right)});
                    foreach(var item in right.Reward.Items)
                    {
                        items.Add(new JObject{["reward"]=right.Id.ToString("D"),["item"]=item.Id,["name"]=S2Hud.Name(item.Template),["unitWeightGrams"]=S1InventoryCatalog.UnitGrams(item.Template)});
                        actions.Add(IssueS4MenuAction(actor,DescribeS4MenuAction(work,"territory-claim-items",new JObject{
                            ["reward"]=right.Id.ToString("D"),["item"]=item.Id}),expires,monotonicExpires));
                    }
                }
                if(actions.Count>S4MenuMaximumActions)throw new InvalidOperationException("S4_MENU_ACTION_LIMIT");
                ui["groups"]=new JArray(work.Realm.Society.Groups.Where(g=>names.Contains(g.Id)).OrderBy(g=>g.Id).Select(g=>new JObject{["id"]=g.Id.ToString("D"),["name"]=g.Name}));
                ui["rewardLabels"]=labels;ui["rewardItems"]=items;ui["actions"]=actions;ui["allianceTotal"]=allianceTotal;ui["allianceOptions"]=options;
                territory["ui"]=ui;
                // Не использовать S3ProjectionEnvelope: его пустые warnings/arrays стирают штатный S3Hud cache.
                var reply=new JObject{["server"]=serverId,["operation"]=operation.ToString("D"),["self"]=S4MenuSelf(actor,work.Realm),
                    ["territory"]=territory,["message"]="Сведения о территориях обновлены",["error"]="",["replayed"]=false};
                if(Encoding.UTF8.GetByteCount(reply.ToString(Formatting.None))>S4MenuMaximumBytes)
                    return S3ProjectionError(operation,"Страница территорий слишком объёмна. Обновите сведения позже");
                return reply;
            }
            catch(Exception){return S3ProjectionError(operation,"Сведения о территориях временно недоступны. Повторите обновление");}
        }

        static bool S4MenuActiveBattle(S4TerritoryBattle battle)=>battle.Status==S4TerritoryBattleStatus.Waiting||battle.Status==S4TerritoryBattleStatus.Running||battle.Status==S4TerritoryBattleStatus.Suspended;

        static void BindS4MenuView(Session actor,JObject args)
        {
            var keys=new HashSet<string>{"historyOffset","scheduleOffset","rewardsOffset","selectedBattle","allianceOffset","allianceQuery"};
            if(args.Properties().Any(p=>!keys.Contains(p.Name)))throw new InvalidOperationException("Недопустимые поля страницы территорий");
            int Offset(string key){if(args[key]==null)return 0;long value=RequiredS4Long(args,key);if(value<0||value>int.MaxValue)throw new InvalidOperationException("Недопустимая страница");return (int)value;}
            string Text(string key){if(args[key]==null)return "";if(args[key].Type!=JTokenType.String)throw new InvalidOperationException("Требуется текст страницы");return (string)args[key];}
            string selected=Text("selectedBattle"),query=Text("allianceQuery");
            if(selected.Length>0&&(!Guid.TryParseExact(selected,"D",out var id)||id==Guid.Empty)||query.Length>48||query.Any(char.IsControl))
                throw new InvalidOperationException("Недопустимый бой или поиск союзников");
            int history=Offset("historyOffset"),schedule=Offset("scheduleOffset"),rewards=Offset("rewardsOffset"),alliance=Offset("allianceOffset");
            actor.S4HistoryOffset=history;actor.S4ScheduleOffset=schedule;actor.S4RewardsOffset=rewards;
            actor.S4SelectedBattle=selected;actor.S4AllianceOffset=alliance;actor.S4AllianceQuery=query;
        }

        S4MenuDescription DescribeS4MenuAction(S3Work work,string action,JObject fixedArgs)
        {
            var command=new S4TerritoryCommand();var state=work.Realm.Territories;var society=work.Realm.Society;
            var character=work.Characters[work.Actor];var settings=S4MenuSettings(work.Realm);
            S3SocietyGroup Group(Guid id)=>society.Groups.SingleOrDefault(g=>g.Id==id&&!g.Dissolved);
            string GroupName(Guid id)=>Group(id)?.Name??"Группа недоступна";
            S4Territory territory=null;S4TerritoryBattle battle=null;S4TerritoryRewardRight right=null;S3RewardItem item=null;
            if(fixedArgs["territory"]!=null){command.TerritoryId=S3Id(fixedArgs,"territory");territory=state.Territories.SingleOrDefault(t=>t.Definition.Id==command.TerritoryId);}
            if(fixedArgs["battle"]!=null){command.BattleId=S3Id(fixedArgs,"battle");battle=state.Battles.SingleOrDefault(b=>b.Id==command.BattleId);territory=battle==null?null:state.Territories.SingleOrDefault(t=>t.Definition.Id==battle.TerritoryId);}
            if(fixedArgs["group"]!=null)command.GroupId=S3Id(fixedArgs,"group");
            string caption="",target=territory?.Definition.Name??"Территория недоступна",effect="",warning="",input="none",payment="";
            long minimum=0,maximum=0,price=0;
            switch(action)
            {
                case "territory-declare":
                    command.Action=S4TerritoryAction.Declare;caption="Объявить нападение";input="moscowStart";
                    target+=" · "+GroupName(command.GroupId);price=settings.DeclarationFee;payment="Казна «"+GroupName(command.GroupId)+"» · вся сумма";
                    minimum=checked(work.S4Context.NowUnixMilliseconds+settings.MinimumLeadMilliseconds);maximum=checked(work.S4Context.NowUnixMilliseconds+settings.PlanningHorizonMilliseconds);
                    effect="Объявить атаку и занять один резерв владения группы до исхода или отмены; время проверяется по окнам территории и очереди.";
                    warning="С казны группы списывается "+price+" ₽. При отмене до старта взнос возвращается; при заполненной казне остаётся ожидающим возвратом. Личные вещи и деньги не списываются.";break;
                case "territory-cancel":
                    command.Action=S4TerritoryAction.Cancel;caption="Отменить нападение";target+=" · "+GroupName(battle?.AttackerGroupId??Guid.Empty);
                    long refund=battle==null||battle.FeeRefunded?0:battle.FeePaid;
                    effect="Отменить ожидающую атаку и освободить резерв владения, обязательства сторон и союзников.";
                    warning="В казну «"+GroupName(battle?.AttackerGroupId??Guid.Empty)+"» возвращается "+refund+" ₽; превышение лимита сохраняется ожидающим возвратом. Личные вещи и деньги не теряются.";break;
                case "territory-ally-invite":
                    command.Action=S4TerritoryAction.InviteAlly;command.Side=S3Enum<S4TerritorySide>(fixedArgs,"side");command.TargetGroupId=command.GroupId;command.GroupId=Guid.Empty;
                    caption="Пригласить союзника";target+=" · "+GroupName(command.TargetGroupId);
                    effect="Пригласить «"+GroupName(command.TargetGroupId)+"» на сторону "+S4MenuSide(command.Side)+". Участие требует подтверждения этой группы; после старта состав закреплён.";
                    warning="Приглашение само не подтверждает участие. Имущество и деньги не теряются.";break;
                case "territory-ally-confirm":
                case "territory-ally-withdraw":
                    bool confirm=action=="territory-ally-confirm";command.Action=confirm?S4TerritoryAction.ConfirmAlly:S4TerritoryAction.WithdrawAlly;
                    var alliance=battle?.Alliances.SingleOrDefault(a=>a.GroupId==command.GroupId);
                    caption=confirm?"Подтвердить союз":"Отказаться от союза";target+=" · "+GroupName(command.GroupId);
                    effect=confirm?"Закрепить участие «"+GroupName(command.GroupId)+"» на стороне "+S4MenuSide(alliance?.Side??S4TerritorySide.None)+". Однажды подтверждённую сторону сменить нельзя; отказаться можно до старта.":
                        "Снять союзное участие «"+GroupName(command.GroupId)+"» до старта. Право сменить однажды подтверждённую сторону не возвращается.";
                    warning="Имущество и деньги не теряются. Участие и доступ к шкале боя "+(confirm?"появляются по правилам зоны и состояния персонажа.":"прекращаются для этой группы.");break;
                case "territory-renounce":
                    command.Action=S4TerritoryAction.Abandon;caption="Отказаться от владения";target+=" · "+GroupName(territory?.OwnerGroupId??Guid.Empty);
                    effect="Освободить владение группы; территория станет ничейной, место владения освободится.";
                    var benefits=territory?.Definition.Benefits;
                    warning="Прекращаются доход "+(benefits?.MoneyPerHour??0)+" ₽/ч и "+(benefits?.GroupXpPerHour??0)+" опыта группы/ч, "+
                        "доступ к появлению "+S4MenuYes(benefits?.SpawnEnabled==true)+", NPC "+S4MenuYes(benefits?.NpcEnabled==true)+", снабжению "+S4MenuYes(benefits?.SupplyEnabled==true)+"."+
                        " Накопленный доход рассчитывается до отказа. Личные вещи и деньги не теряются.";break;
                case "territory-claim-items":
                    command.Action=S4TerritoryAction.ClaimItems;command.RewardRightId=S3Id(fixedArgs,"reward");
                    command.Choices.Add(new S3RewardChoice{ItemRewardId=(string)fixedArgs["item"],Quantity=1});
                    right=state.RewardRights.SingleOrDefault(r=>r.Id==command.RewardRightId&&r.CharacterId==work.Actor);
                    item=right?.Reward.Items.SingleOrDefault(i=>i.Id==(string)fixedArgs["item"]);
                    caption="Получить часть награды";input="itemQuantity";target=item==null?"Предмет награды недоступен":S2Hud.Name(item.Template);
                    int remaining=item==null?0:Math.Max(0,item.Quantity-right.ItemsClaimed[item.Id]);
                    long free=(long)S3ProgressRules.CarryLimitGrams(work.Realm.Progress,character)-character.WeightGrams-S4VehicleRules.AdditionalCarriedGrams(work.Realm.Vehicles,work.Actor);
                    effect="Перенести выбранное количество в личный инвентарь; остаток права сохраняется без срока. Деньги и развитие начисляются автоматически.";
                    warning="Остаток: "+remaining+"; масса единицы: "+(item==null?0:S1InventoryCatalog.UnitGrams(item.Template))+" г; свободная масса: "+Math.Max(0,free)+
                        " г; свободных мест: "+Math.Max(0,64-character.Items.Count)+". В бою, во сне и без сознания получение запрещено. Деньги и имущество не теряются.";break;
                default:throw new InvalidOperationException("S4_MENU_UNKNOWN_ACTION");
            }
            var admission=S4TerritoryRules.MenuAdmission(state,society,work.Realm.Progress,work.Realm.Storage,character,command,work.S4Context,settings,
                S4VehicleRules.AdditionalCarriedGrams(work.Realm.Vehicles,work.Actor));
            string denied=S4MenuPreflightReason(work);
            if(denied.Length>0){admission.Allowed=false;admission.Reason=denied;}
            // Ранний боевой/жизненный отказ не должен скрывать фактическую массу выбранного предмета.
            if(item!=null)admission.UnitWeightGrams=S1InventoryCatalog.UnitGrams(item.Template);
            if(action=="territory-declare")effect+=" Свободных резервов сейчас: "+admission.FreeOwnership+".";
            var row=new JObject{["key"]="",["action"]=action,["caption"]=caption,["target"]=target,["allowed"]=admission.Allowed,
                ["reason"]=admission.Reason,["effect"]=effect,["warning"]=warning,["args"]=fixedArgs.DeepClone(),["input"]=input,
                ["price"]=price,["paymentSource"]=payment,["priceBound"]=action=="territory-declare",["minimumStartUnixMs"]=minimum,
                ["maximumStartUnixMs"]=maximum,["maximumQuantity"]=admission.MaximumQuantity,["unitWeightGrams"]=admission.UnitWeightGrams};
            var identity=(JObject)row.DeepClone();identity.Remove("key");identity.Remove("minimumStartUnixMs");identity.Remove("maximumStartUnixMs");
            var membership=S3SocietyRules.Membership(society,work.Actor);
            var ownMember=membership?.Members.SingleOrDefault(m=>m.CharacterId==work.Actor);
            var guard=new JObject{["view"]=identity,["settings"]=JObject.FromObject(settings),
                ["authority"]=membership==null?(JToken)JValue.CreateNull():JObject.FromObject(new{membership.Id,membership.LeaderId,ownMember.MembershipId,ownMember.RankId,
                    Permissions=membership.Ranks.SingleOrDefault(r=>r.Id==ownMember.RankId)?.Permissions}),
                ["territory"]=territory==null?(JToken)JValue.CreateNull():JObject.FromObject(new{territory.Definition,territory.OwnerGroupId,territory.RestUntilUnixMilliseconds}),
                ["battle"]=battle==null?(JToken)JValue.CreateNull():JObject.FromObject(new{battle.Id,battle.Status,battle.AttackerGroupId,battle.DefenderGroupId,battle.FeePaid,battle.FeeRefunded,battle.ScheduledUnixMilliseconds,battle.Alliances}),
                ["reward"]=right==null?(JToken)JValue.CreateNull():JObject.FromObject(right),
                ["mainTrader"]=membership?.MainTraderId.ToString("D")??""};
            if(action=="territory-declare")guard["queue"]=JArray.FromObject(state.Battles.Where(b=>S4MenuActiveBattle(b)&&
                (b.TerritoryId==command.TerritoryId||b.AttackerGroupId==command.GroupId||b.DefenderGroupId==command.GroupId)).OrderBy(b=>b.Id)
                .Select(b=>new{b.Id,b.TerritoryId,b.Status,b.AttackerGroupId,b.DefenderGroupId,b.ScheduledUnixMilliseconds,b.NotBeforeUnixMilliseconds}));
            return new S4MenuDescription{Row=row,FixedArgs=(JObject)fixedArgs.DeepClone(),Command=command,Admission=admission,Fingerprint=S3Hash(guard.ToString(Formatting.None))};
        }

        string S4MenuPreflightReason(S3Work work)
        {
            var actor=work.Characters[work.Actor];
            if(actor.Health<=0||actor.Vitals.Life!=S2LifeState.Conscious||actor.Vitals.Sleeping)return "Действие доступно бодрствующему персонажу в сознании";
            if(actor.Craft!=null||work.Sessions.Any(s=>s.Character==work.Actor&&(s.SurvivalJob!=null||s.Pending!=null)))return "Сначала завершите текущее действие";
            if(S3Auction.RequiresStorageWarningBeforeControl(work.Realm.Auction,work.Actor,work.Now))return "Сначала дождитесь доставки предупреждения аукциона";
            return "";
        }
        static string S4MenuYes(bool value)=>value?"есть":"нет";
        static string S4MenuSide(S4TerritorySide side)=>side==S4TerritorySide.Attacker?"нападения":side==S4TerritorySide.Defender?"защиты":"недоступна";
        static string S4MenuExtraAwards(S3Realm realm,S4TerritoryRewardRight right)
        {
            var parts=new List<string>();var reward=right.Reward;
            foreach(var award in reward.Skills)parts.Add("Опыт навыка «"+S4MenuSkillName(award.Skill)+"»: "+award.Xp);
            foreach(var award in reward.Reputation)
            {
                string name=award.GroupId!=Guid.Empty?"Групповая репутация":
                    award.NpcId==S3ProgressRules.RegistrarNpcId?"Регистратор заставы":award.NpcId==S3ProgressRules.TraderNpcId?"Торговец заставы":award.NpcId;
                parts.Add("Репутация «"+(name??"Группа недоступна")+"»: "+award.Amount);
            }
            foreach(var grant in reward.Access)
            {
                // DeliverAwards считает срок от исхода (Granted), с точностью до секунд, а не от доставки.
                string expiry=grant.DurationSeconds==0?"без срока":"до "+DateTimeOffset.FromUnixTimeSeconds(checked(right.GrantedUnixMilliseconds/1000+grant.DurationSeconds))
                    .ToOffset(TimeSpan.FromHours(3)).ToString("dd.MM.yyyy HH:mm:ss",CultureInfo.GetCultureInfo("ru-RU"))+" МСК (срок идёт с исхода боя)";
                parts.Add("Доступ «"+grant.Key+"» "+expiry+(string.IsNullOrEmpty(grant.Condition)?"":"; условие: "+grant.Condition));
            }
            return string.Join("; ",parts);
        }
        static string S4MenuSkillName(S3Skill skill)
        {
            switch(skill)
            {
                case S3Skill.Strength:return "Сила";case S3Skill.Endurance:return "Выносливость";case S3Skill.Weapons:return "Оружие";
                case S3Skill.Medicine:return "Медицина";case S3Skill.Repair:return "Ремонт";case S3Skill.Crafting:return "Изготовление";
                case S3Skill.Gathering:return "Собирательство";case S3Skill.Trading:return "Торговля";case S3Skill.ArtifactSearch:return "Поиск артефактов";
                default:return "Общее развитие";
            }
        }
    }
}
