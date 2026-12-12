using System;
using System.Collections.Generic;
using System.Linq;

namespace DevGame.S1
{
    public enum S3QuestScope { Personal, Group }
    public enum S3QuestStatus { Active, Completed, Failed }
    public enum S3QuestObjectiveKind { ServerAction, SubmitItem, Presence }
    public enum S3QuestMapMark { None, Point, Area }
    public enum S3ProgressEventKind { Gather, Craft, Repair, Heal, StopBleeding, Rescue, Trade, Combat, Presence, WorldAction }

    [Serializable]
    public sealed class S3ProgressSettings
    {
        public int PersonalQuestLimit = 10, GroupQuestLimit = 3;
        public int MinimumContributionPercent = 10, PresenceSeconds = 60;
        public decimal PresenceRadiusMeters = 250;
        public void Validate()
        {
            if (PersonalQuestLimit < 0 || PersonalQuestLimit > 100 || GroupQuestLimit < 0 || GroupQuestLimit > 100 ||
                MinimumContributionPercent < 1 || MinimumContributionPercent > 100 || PresenceSeconds < 1 ||
                PresenceRadiusMeters <= 0) throw Error("SETTINGS", "Некорректные настройки развития");
        }
        static InvalidOperationException Error(string code, string message) => new InvalidOperationException("S3_PROGRESS_" + code + ": " + message);
    }

    [Serializable]
    public sealed class S3QuestObjective
    {
        public string Id, Description, Action, LocationId, Origin;
        public S3QuestObjectiveKind Kind;
        public S3ProgressEventKind EventKind;
        public S1ItemTemplate ItemTemplate;
        public int Required = 1, Weight = 1;
        public float MinimumCondition;
        public bool PersonalAcquisitionOnly, RequireNearbyParticipants;
        public S3QuestMapMark MapMark;
        public S3QuestObjective Copy() => (S3QuestObjective)MemberwiseClone();
    }

    [Serializable]
    public sealed class S3SkillAward
    {
        public S3Skill Skill;
        public int Xp;
        public S3SkillAward Copy() => (S3SkillAward)MemberwiseClone();
    }

    [Serializable]
    public sealed class S3ReputationAward
    {
        public string NpcId;
        public Guid GroupId;
        public int Amount;
        public S3ReputationAward Copy() => (S3ReputationAward)MemberwiseClone();
    }

    [Serializable]
    public sealed class S3AccessGrant
    {
        public string Key, Condition;
        public long DurationSeconds;
        public S3AccessGrant Copy() => (S3AccessGrant)MemberwiseClone();
    }

    [Serializable]
    public sealed class S3RewardItem
    {
        public string Id;
        public S1ItemTemplate Template;
        public int Quantity;
        public S3RewardItem Copy() => (S3RewardItem)MemberwiseClone();
    }

    [Serializable]
    public sealed class S3QuestReward
    {
        public int Money, GeneralXp;
        public bool SupportsGroupBonus = true;
        public List<S3RewardItem> Items = new List<S3RewardItem>();
        public List<S3SkillAward> Skills = new List<S3SkillAward>();
        public List<S3ReputationAward> Reputation = new List<S3ReputationAward>();
        public List<S3AccessGrant> Access = new List<S3AccessGrant>();
        public S3QuestReward Copy()
        {
            var n = (S3QuestReward)MemberwiseClone();
            n.Items = Items.Select(x => x.Copy()).ToList(); n.Skills = Skills.Select(x => x.Copy()).ToList();
            n.Reputation = Reputation.Select(x => x.Copy()).ToList(); n.Access = Access.Select(x => x.Copy()).ToList(); return n;
        }
    }

    [Serializable]
    public sealed class S3QuestDefinition
    {
        public string Id, Title, Description, GiverNpcId, MandatoryRole;
        public S3QuestScope Scope;
        public bool Repeatable, FailOnDeath;
        public int MinimumLevel = 1, MinimumNpcReputation = -1000;
        public long DurationSeconds;
        public List<string> PreviousQuestIds = new List<string>(), ExcludedCompletedQuestIds = new List<string>();
        public List<S3QuestObjective> Objectives = new List<S3QuestObjective>();
        public S3QuestReward Reward = new S3QuestReward();
        public S3QuestDefinition Copy()
        {
            var n = (S3QuestDefinition)MemberwiseClone(); n.PreviousQuestIds = new List<string>(PreviousQuestIds);
            n.ExcludedCompletedQuestIds = new List<string>(ExcludedCompletedQuestIds);
            n.Objectives = Objectives.Select(x => x.Copy()).ToList(); n.Reward = Reward.Copy(); return n;
        }
    }

    // Контекст формирует dedicated из текущего состава, прав и геометрии; это не команда клиента.
    public sealed class S3QuestMember
    {
        public Guid CharacterId, MembershipId;
        public long JoinedUnix;
        public bool RewardEligible;
        public string MandatoryRole;
    }

    public sealed class S3ProgressAccess
    {
        public Guid ServerId;
        public bool CanInteract, CanAccessPreparedQuest;
        public string ActionLocationId;
        public Dictionary<Guid, List<S3QuestMember>> CurrentMembers = new Dictionary<Guid, List<S3QuestMember>>();
        public HashSet<Guid> CanManageQuestGroups = new HashSet<Guid>();
        public Dictionary<Guid, int> GroupRewardBonusPercent = new Dictionary<Guid, int>();
        public HashSet<Guid> NearbyEligibleCharacters = new HashSet<Guid>();
    }

    [Serializable]
    public sealed class S3QuestContribution
    {
        public Guid CharacterId, MembershipId, RoleEventId;
        public long Weight;
        public int PresenceSeconds;
        public string FulfilledRole;
        public S3QuestContribution Copy() => (S3QuestContribution)MemberwiseClone();
    }

    [Serializable]
    public sealed class S3QuestRun
    {
        public Guid Id, CharacterId, GroupId, AcceptedBy;
        public long AcceptedUnix, DeadlineUnix, CompletedUnix;
        public S3QuestStatus Status;
        // Снимок определения сохраняет условия уже принятого задания при изменении каталога.
        public S3QuestDefinition Definition;
        public Dictionary<string, int> Progress = new Dictionary<string, int>();
        public List<S3QuestContribution> Contributions = new List<S3QuestContribution>();
        public List<Guid> RewardRightIds = new List<Guid>();
        public S3QuestRun Copy()
        {
            var n = (S3QuestRun)MemberwiseClone(); n.Definition = Definition.Copy();
            n.Progress = new Dictionary<string, int>(Progress); n.Contributions = Contributions.Select(x => x.Copy()).ToList();
            n.RewardRightIds = new List<Guid>(RewardRightIds); return n;
        }
    }

    [Serializable]
    public sealed class S3RewardRight
    {
        public Guid Id, RunId, CharacterId;
        public long CreatedUnix;
        // Reward/выбранный бонус — неизменяемое право на момент завершения. Меняется только ItemsClaimed.
        public S3QuestReward Reward;
        public int GroupBonusPercent;
        public Dictionary<string, int> ItemsClaimed = new Dictionary<string, int>();
        public bool ItemsPending => Reward.Items.Any(x => ItemsClaimed[x.Id] < x.Quantity);
        public S3RewardRight Copy()
        {
            var n = (S3RewardRight)MemberwiseClone(); n.Reward = Reward.Copy(); n.ItemsClaimed = new Dictionary<string, int>(ItemsClaimed); return n;
        }
    }

    [Serializable]
    public sealed class S3Reputation
    {
        public string NpcId;
        public Guid GroupId;
        public int Value;
        public long TradeRemainder, DamageMilliHpRemainder;
        public S3Reputation Copy() => (S3Reputation)MemberwiseClone();
    }

    [Serializable]
    public sealed class S3ReputationEvent
    {
        public Guid EventId, Actor, TargetCharacter, GroupId;
        public string NpcId;
        public long Unix, TradeTurnover, DamageMilliHp;
        public int AttackPenalty, ValueDelta;
        public bool Hostile, Killed;
        public S3ReputationEvent Copy() => (S3ReputationEvent)MemberwiseClone();
    }

    [Serializable]
    public sealed class S3EarnedAccess
    {
        public Guid SourceRunId;
        public string Key, Condition;
        public long GrantedUnix, ExpiresUnix;
        public S3EarnedAccess Copy() => (S3EarnedAccess)MemberwiseClone();
    }

    [Serializable]
    public sealed class S3CharacterProgress
    {
        public Guid CharacterId;
        public long PlayedSeconds;
        public List<string> CompletedQuestIds = new List<string>();
        public List<S3Reputation> Reputation = new List<S3Reputation>();
        public List<S3EarnedAccess> Access = new List<S3EarnedAccess>();
        public S3CharacterProgress Copy()
        {
            var n = (S3CharacterProgress)MemberwiseClone();
            n.CompletedQuestIds = new List<string>(CompletedQuestIds); n.Reputation = Reputation.Select(x => x.Copy()).ToList();
            n.Access = Access.Select(x => x.Copy()).ToList(); return n;
        }
    }

    [Serializable]
    public sealed class S3ItemProvenance
    {
        public Guid ItemId, ProducerId, EventId;
        public S1ItemTemplate Template;
        public long ObtainedUnix;
        public int Quantity;
        public List<Guid> EligibleRunIds = new List<Guid>();
        public S3ItemProvenance Copy()
        { var n = (S3ItemProvenance)MemberwiseClone(); n.EligibleRunIds = new List<Guid>(EligibleRunIds); return n; }
    }

    [Serializable]
    public sealed class S3ProgressState
    {
        public Guid ServerId;
        public List<S3QuestDefinition> Definitions = new List<S3QuestDefinition>();
        public List<S3QuestRun> Runs = new List<S3QuestRun>();
        public List<S3RewardRight> RewardRights = new List<S3RewardRight>();
        public Dictionary<Guid, S3CharacterProgress> Characters = new Dictionary<Guid, S3CharacterProgress>();
        public Dictionary<Guid, List<string>> CompletedGroupQuestIds = new Dictionary<Guid, List<string>>();
        public List<S3ItemProvenance> Provenance = new List<S3ItemProvenance>();
        public List<S3ReputationEvent> ReputationEvents = new List<S3ReputationEvent>();
        public HashSet<Guid> ProcessedEvents = new HashSet<Guid>(), ProcessedOperations = new HashSet<Guid>();
        public S3ProgressState Copy()
        {
            var n = (S3ProgressState)MemberwiseClone(); n.Definitions=Definitions.Select(x=>x.Copy()).ToList();n.Runs = Runs.Select(x => x.Copy()).ToList(); n.RewardRights = RewardRights.Select(x => x.Copy()).ToList();
            n.Characters = Characters.ToDictionary(x => x.Key, x => x.Value.Copy()); n.CompletedGroupQuestIds = CompletedGroupQuestIds.ToDictionary(x=>x.Key,x=>new List<string>(x.Value)); n.Provenance = Provenance.Select(x => x.Copy()).ToList();
            n.ReputationEvents = ReputationEvents.Select(x => x.Copy()).ToList();
            n.ProcessedEvents = new HashSet<Guid>(ProcessedEvents); n.ProcessedOperations = new HashSet<Guid>(ProcessedOperations); return n;
        }
    }

    public sealed class S3AuthoritativeEvent
    {
        public Guid Id, Actor, TargetCharacter, ItemId;
        public long Unix;
        public S3ProgressEventKind Kind;
        public string Action, LocationId, NpcId, FulfilledRole;
        public S1ItemTemplate ItemTemplate;
        public int Quantity;
        public long TradeTurnover, DamageMilliHp;
        public long HealedMilliHp; // Фактический delta Parts HP подтверждённого heal/rescue, не Quantity/анимация.
        public int AttackPenalty;
        public bool Successful, Hostile, Killed, AwardSimpleActionXp;
        public S3Skill Skill;
        public int PresenceSeconds;
        public decimal DistanceMeters;
        // Снимок членства/прав цели в момент события; не перечитывается после нападения.
        public List<Guid> ReputationGroupIds = new List<Guid>();
    }

    public sealed class S3RewardChoice
    {
        public string ItemRewardId;
        public int Quantity;
    }

    public sealed class S3GroupXpAward
    {
        public Guid GroupId, SourceId;
        public int Xp;
    }

    public sealed class S3ProgressProposal
    {
        public S3ProgressState State;
        public Dictionary<Guid, ExpeditionState> Characters;
        public List<S3GroupXpAward> GroupXp = new List<S3GroupXpAward>();
        public Guid RunId, RewardRightId;
    }

    public sealed class S3ProgressEligibility
    {
        public int Level, RegistrarReputation;
        public long PlayedSeconds;
        public bool IntroChainComplete;
        public List<string> CompletedQuestIds = new List<string>();
    }

    public static class S3ProgressRules
    {
        public const int MaximumGeneralXp = ExpeditionState.MaximumGeneralExperience, MaximumSkillXp = ExpeditionState.MaximumSkillExperience;
        public const string RegistrarNpcId = "zastava-registrar", TraderNpcId = "zastava-trader";

        public static IReadOnlyList<S3QuestDefinition> PreparedQuests() => new[]
        {
            new S3QuestDefinition { Id="zastava-supply",Title="Запас торговой заставы",GiverNpcId=TraderNpcId,
                Description="Доставьте торговцу две единицы ткани. Подойдут купленные и переданные материалы.",
                Objectives=new List<S3QuestObjective>{Submit("cloth","Ткань для заставы",S1ItemTemplate.Cloth,2,false)},
                Reward=new S3QuestReward{Money=150,GeneralXp=100,Reputation=NpcReward(TraderNpcId),
                    Items=new List<S3RewardItem>{new S3RewardItem{Id="bandage",Template=S1ItemTemplate.Bandage,Quantity=2}}}},
            new S3QuestDefinition { Id="zastava-workshop",Title="Металл с дороги",GiverNpcId=TraderNpcId,
                Description="После получения задания лично добудьте и сдайте три единицы металла.",
                PreviousQuestIds=new List<string>{"zastava-supply"},
                Objectives=new List<S3QuestObjective>{Submit("metal","Личная добыча металла",S1ItemTemplate.Metal,3,true)},
                Reward=new S3QuestReward{Money=250,GeneralXp=200,Skills=new List<S3SkillAward>{new S3SkillAward{Skill=S3Skill.Gathering,Xp=50}},
                    Reputation=NpcReward(RegistrarNpcId),Access=new List<S3AccessGrant>{new S3AccessGrant{Key="zastava-supply-repeat"}}}},
            new S3QuestDefinition { Id="zastava-supply-repeat",Title="Расходники для дежурства",GiverNpcId=TraderNpcId,Repeatable=true,
                Description="Повторяемая доставка: две единицы ткани и одна единица металла.",
                PreviousQuestIds=new List<string>{"zastava-workshop"},
                Objectives=new List<S3QuestObjective>{Submit("cloth","Ткань",S1ItemTemplate.Cloth,2,false),Submit("metal","Металл",S1ItemTemplate.Metal,1,false)},
                Reward=new S3QuestReward{Money=100,GeneralXp=100,Reputation=NpcReward(TraderNpcId),
                    Items=new List<S3RewardItem>{new S3RewardItem{Id="bandage",Template=S1ItemTemplate.Bandage,Quantity=1}}}},
            new S3QuestDefinition { Id="zastava-group-materials",Title="Общий ремонт заставы",GiverNpcId=RegistrarNpcId,Scope=S3QuestScope.Group,Repeatable=true,
                Description="Участники объединения сдают десять единиц металла и пять единиц ткани. Для личной награды нужен вклад от 10%.",
                Objectives=new List<S3QuestObjective>{Submit("metal","Металл",S1ItemTemplate.Metal,10,false),Submit("cloth","Ткань",S1ItemTemplate.Cloth,5,false)},
                Reward=new S3QuestReward{Money=200,GeneralXp=150,Reputation=NpcReward(RegistrarNpcId),
                    Items=new List<S3RewardItem>{new S3RewardItem{Id="cloth",Template=S1ItemTemplate.Cloth,Quantity=3},new S3RewardItem{Id="bandage",Template=S1ItemTemplate.Bandage,Quantity=2}}}}
        };

        static S3QuestObjective Submit(string id,string description,S1ItemTemplate type,int count,bool personal) => new S3QuestObjective
        { Id=id,Description=description,Kind=S3QuestObjectiveKind.SubmitItem,ItemTemplate=type,Required=count,PersonalAcquisitionOnly=personal,LocationId="zastava-services",MapMark=S3QuestMapMark.Point };
        static List<S3ReputationAward> NpcReward(string id) => new List<S3ReputationAward>{new S3ReputationAward{NpcId=id,Amount=10}};

        public static IReadOnlyList<S3QuestDefinition> PreparedDefinitions(S3ProgressState state)
        {
            if(state==null||state.Definitions==null)throw Error("DEFINITION","Некорректный каталог заданий");
            return (state.Definitions.Count==0?PreparedQuests():state.Definitions).Select(d=>d.Copy()).ToArray();
        }

        // Эти ключи — данные подготовленного эффекта завершения, не команда клиента.
        // Condition для spawn задаётся в clauses определения точки/комплекта: отдельное условие
        // access нельзя отбросить при преобразовании в S3SpawnRight.
        public static bool TryReadSpawnGrant(S3AccessGrant grant,out bool group,out S3SpawnKind kind,out string definitionId)
        {
            group=false;kind=S3SpawnKind.Point;definitionId=null;
            if(grant==null||grant.Key==null)throw Error("SPAWN_GRANT","Нет определения права появления");
            string prefix;
            if(grant.Key.StartsWith("spawn-point:",StringComparison.Ordinal))prefix="spawn-point:";
            else if(grant.Key.StartsWith("spawn-kit:",StringComparison.Ordinal)){prefix="spawn-kit:";kind=S3SpawnKind.Kit;}
            else if(grant.Key.StartsWith("group-spawn-point:",StringComparison.Ordinal)){prefix="group-spawn-point:";group=true;}
            else return false;
            definitionId=grant.Key.Substring(prefix.Length);
            if(string.IsNullOrEmpty(definitionId)||definitionId.Length>64||definitionId.Any(c=>!char.IsLetterOrDigit(c)&&c!='-'&&c!='_')||
                !string.IsNullOrEmpty(grant.Condition)||(group?grant.DurationSeconds!=0:grant.DurationSeconds<=0||grant.DurationSeconds>253402293719L))
                throw Error("SPAWN_GRANT","Некорректное подготовленное право появления, условие или срок");
            return true;
        }
        public static void ApplyPreparedDefinition(S3ProgressState state,S3QuestDefinition definition)
        {
            ValidateDefinition(definition);ValidateState(state);
            var catalog=PreparedDefinitions(state).Select(d=>d.Copy()).ToList();
            int index=catalog.FindIndex(d=>d.Id==definition.Id);if(index<0)throw Error("DEFINITION","Редактор изменяет только установленное задание");
            var old=catalog[index];
            if(old.Scope!=definition.Scope||old.Objectives.Count!=definition.Objectives.Count||old.Objectives.Any(o=>!definition.Objectives.Any(n=>n.Id==o.Id&&n.Kind==o.Kind&&n.ItemTemplate==o.ItemTemplate)))throw Error("DEFINITION_STRUCTURE","Изменение структуры задания требует выпуска контента");
            catalog[index]=definition.Copy();state.Definitions=catalog;
            foreach(var run in state.Runs.Where(r=>r.Status==S3QuestStatus.Active&&r.Definition.Id==definition.Id)){
                var updated=definition.Copy();foreach(var goal in updated.Objectives)goal.Required=Math.Max(goal.Required,run.Progress[goal.Id]);run.Definition=updated;
            }
            ValidateState(state);
        }

        public static int GeneralLevel(int xp)
        { if(xp<0)throw Error("XP","Отрицательный опыт");return Math.Min(50,1+(int)Math.Sqrt(xp/1000d)); }

        public static int SkillLevel(S3ProgressState state, ExpeditionState character, S3Skill skill)
        { return S2Skills.Level(SkillXp(state,character,skill)); }

        public static int StrengthCarryBonusGrams(S3ProgressState state,ExpeditionState c) => c.StrengthCarryBonusGrams;
        public static int CarryLimitGrams(S3ProgressState state,ExpeditionState c) => c.CarryLimitGrams;
        public static decimal StaminaMultiplier(S3ProgressState state,ExpeditionState c) => 1m+SkillLevel(state,c,S3Skill.Endurance)*0.0025m;
        public static decimal WeaponSwayMultiplier(S3ProgressState state,ExpeditionState c) => 1m-SkillLevel(state,c,S3Skill.Weapons)*0.0015m;
        public static decimal TradeBonusPercent(S3ProgressState state,ExpeditionState c) => SkillLevel(state,c,S3Skill.Trading)*0.05m;
        public static decimal ActionTimeMultiplier(S3ProgressState state,ExpeditionState c,S3Skill skill)
        {RequireEfficiencySkill(skill);return 1m-SkillLevel(state,c,skill)*0.003m;}
        public static decimal ActionEfficiencyMultiplier(S3ProgressState state,ExpeditionState c,S3Skill skill)
        {RequireEfficiencySkill(skill);return 1m+SkillLevel(state,c,skill)*0.002m;}
        static void RequireEfficiencySkill(S3Skill skill)
        {if(skill!=S3Skill.Medicine&&skill!=S3Skill.Repair&&skill!=S3Skill.Crafting&&skill!=S3Skill.Gathering)throw Error("SKILL_EFFECT","Этот навык не меняет время и эффективность действия");}

        public static int SkillXp(S3ProgressState state, ExpeditionState character, S3Skill skill)
        {
            if(character==null)throw Error("CHARACTER","Персонаж не найден");
            return character.GetSkillXp(skill);
        }

        public static int Reputation(S3ProgressState state,Guid actor,string npcId=null,Guid groupId=default)
        {
            RequireReputationTarget(npcId,groupId);
            if(!state.Characters.TryGetValue(actor,out var progress))return 0;
            return progress.Reputation.FirstOrDefault(x=>x.NpcId==npcId&&x.GroupId==groupId)?.Value??0;
        }

        public static decimal ReputationPriceBonusPercent(S3ProgressState state,Guid actor,string npcId=null,Guid groupId=default)
        {return Reputation(state,actor,npcId,groupId)*0.02m;}

        public static S3ProgressEligibility Eligibility(S3ProgressState state,ExpeditionState character)
        {
            if(state==null||state.ServerId==Guid.Empty||character==null)throw Error("STATE","Нет состояния развития");character.Validate();
            state.Characters.TryGetValue(character.CharacterId,out var p);
            var completed=p==null?new List<string>():new List<string>(p.CompletedQuestIds);
            return new S3ProgressEligibility{Level=GeneralLevel(character.Skills.GeneralXp),RegistrarReputation=Reputation(state,character.CharacterId,RegistrarNpcId),
                PlayedSeconds=p?.PlayedSeconds??0,CompletedQuestIds=completed,IntroChainComplete=completed.Contains("zastava-supply")&&completed.Contains("zastava-workshop")};
        }

        // Condition — ключ подготовленного серверного условия; непройденное условие не открывает доступ.
        public static bool HasAccess(S3ProgressState state,Guid actor,string key,long unix,ISet<string> satisfiedConditionKeys=null)
        {return state.Characters.TryGetValue(actor,out var p)&&p.Access.Any(x=>x.Key==key&&(x.ExpiresUnix==0||x.ExpiresUnix>unix)&&
            (string.IsNullOrEmpty(x.Condition)||satisfiedConditionKeys!=null&&satisfiedConditionKeys.Contains(x.Condition)));}

        public static IReadOnlyList<Guid> RequiredCharacters(S3ProgressState state,Guid runId,Guid actor,S3ProgressAccess access)
        {
            var ids=new HashSet<Guid>{actor};var run=state.Runs.SingleOrDefault(x=>x.Id==runId)??throw Error("RUN","Прохождение не найдено");
            if(run.GroupId==Guid.Empty)ids.Add(run.CharacterId);
            else foreach(var member in Members(access,run.GroupId).Where(x=>x.RewardEligible))ids.Add(member.CharacterId);
            return ids.ToList();
        }

        public static S3ProgressProposal Accept(S3ProgressState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid operation,long now,
            string questId,Guid groupId,S3ProgressAccess access,S3ProgressSettings settings)
        {
            var definition=PreparedDefinitions(state).SingleOrDefault(x=>x.Id==questId)??throw Error("QUEST","Подготовленное задание не найдено");
            return AcceptDefinition(state,characters,actor,operation,now,definition,groupId,access,settings);
        }

        // Допускаются лишь серверные данные подготовленного каталога, без исполняемых скриптов.
        public static S3ProgressProposal AcceptDefinition(S3ProgressState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid operation,long now,
            S3QuestDefinition definition,Guid groupId,S3ProgressAccess access,S3ProgressSettings settings)
        {
            ValidateDefinition(definition);var p=Begin(state,characters,actor,operation,now,access,settings);RequireInteraction(p,actor,access);
            if(!access.CanAccessPreparedQuest)throw Error("QUEST_ACCESS","Нет доступа к источнику задания");
            var owner=Character(p,actor);var progress=Progress(p.State,actor);var d=definition.Copy();
            if(d.Scope==S3QuestScope.Personal&&groupId!=Guid.Empty||d.Scope==S3QuestScope.Group&&groupId==Guid.Empty)throw Error("QUEST_SCOPE","Неверный владелец задания");
            if(d.Scope==S3QuestScope.Group)RequireManager(groupId,actor,access,now);
            if(GeneralLevel(owner.Skills.GeneralXp)<d.MinimumLevel||Reputation(p.State,actor,d.GiverNpcId)<d.MinimumNpcReputation)throw Error("QUEST_REQUIREMENTS","Не выполнены требования задания");
            if(d.PreviousQuestIds.Any(x=>!progress.CompletedQuestIds.Contains(x))||d.ExcludedCompletedQuestIds.Any(progress.CompletedQuestIds.Contains))throw Error("QUEST_BRANCH","Предыдущий этап или ветвление не допускают это задание");
            if(!d.Repeatable&&(d.Scope==S3QuestScope.Personal?progress.CompletedQuestIds.Contains(d.Id):p.State.CompletedGroupQuestIds.TryGetValue(groupId,out var completed)&&completed.Contains(d.Id)))throw Error("QUEST_COMPLETED","Разовое задание уже завершено");
            var owned=p.State.Runs.Where(x=>d.Scope==S3QuestScope.Personal?x.CharacterId==actor&&x.GroupId==Guid.Empty:x.GroupId==groupId).ToList();
            if(owned.Any(x=>x.Definition.Id==d.Id&&(x.Status==S3QuestStatus.Active||Pending(p.State,x)||!d.Repeatable&&x.Status==S3QuestStatus.Completed)))throw Error("QUEST_PENDING","Задание уже активно, выполнено или награда не получена полностью");
            int limit=d.Scope==S3QuestScope.Personal?settings.PersonalQuestLimit:settings.GroupQuestLimit;
            if(owned.Count(x=>x.Status==S3QuestStatus.Active||Pending(p.State,x))>=limit)throw Error("QUEST_LIMIT","Достигнут лимит заданий; прежние задания сохранены");
            var run=new S3QuestRun{Id=S1InventoryCatalog.DeterministicId(operation,"s3-quest"),CharacterId=d.Scope==S3QuestScope.Personal?actor:Guid.Empty,
                GroupId=groupId,AcceptedBy=actor,AcceptedUnix=now,DeadlineUnix=d.DurationSeconds==0?0:checked(now+d.DurationSeconds),Definition=d};
            foreach(var o in d.Objectives)run.Progress.Add(o.Id,0);p.State.Runs.Add(run);p.RunId=run.Id;return Done(p);
        }

        public static S3ProgressProposal Submit(S3ProgressState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid operation,long now,
            Guid runId,string objectiveId,Guid itemId,int quantity,S3ProgressAccess access,S3ProgressSettings settings)
        {
            var p=Begin(state,characters,actor,operation,now,access,settings);RequireInteraction(p,actor,access);var run=Active(p.State,runId,now);RequireParticipant(run,actor,access,now);RequireRunRequirements(p,actor,run);
            var o=run.Definition.Objectives.SingleOrDefault(x=>x.Id==objectiveId)??throw Error("OBJECTIVE","Цель не найдена");
            if(o.Kind!=S3QuestObjectiveKind.SubmitItem||quantity<=0||quantity>o.Required-run.Progress[o.Id])throw Error("SUBMIT_COUNT","Неверное количество для сдачи");
            if(!string.IsNullOrEmpty(o.LocationId)&&o.LocationId!=access.ActionLocationId)throw Error("LOCATION","Сдача возможна только у цели задания");
            RequireNearby(run,o,access);
            var c=Character(p,actor);var item=c.Items.SingleOrDefault(x=>x.Id==itemId)??throw Error("ITEM","Предмет не найден");
            if(item.Template!=o.ItemTemplate||item.Quantity<quantity||item.H<o.MinimumCondition||!string.IsNullOrEmpty(o.Origin)&&item.Origin!=o.Origin||
                item.ParentId!=Guid.Empty||item.Slot!=S1ItemSlot.Storage||c.Items.Any(x=>x.ParentId==item.Id)||c.Craft!=null&&c.Craft.IngredientId==item.Id)throw Error("SUBMIT_ITEM","Предмет не удовлетворяет условиям сдачи");
            if(o.PersonalAcquisitionOnly)
            {
                var proven=p.State.Provenance.Where(x=>x.ItemId==item.Id&&x.Template==item.Template&&x.ObtainedUnix>=run.AcceptedUnix&&x.EligibleRunIds.Contains(run.Id)).ToList();
                if(proven.Sum(x=>(long)x.Quantity)<quantity)throw Error("PROVENANCE","Нет доказанной личной добычи во время прохождения");
                ConsumeProvenance(p.State,item.Id,quantity,run.Id);
            }
            else ConsumeProvenance(p.State,item.Id,quantity,null);
            c.ConsumeS2(item.Id,quantity);run.Progress[o.Id]=checked(run.Progress[o.Id]+quantity);
            Contribution(run,actor,access,now).Weight=checked(Contribution(run,actor,access,now).Weight+(long)quantity*o.Weight);
            p.RunId=run.Id;return Done(p);
        }

        public static S3ProgressProposal ApplyEvent(S3ProgressState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid operation,long now,
            S3AuthoritativeEvent e,S3ProgressAccess access,S3ProgressSettings settings)
        {
            if(e==null||e.Id==Guid.Empty||e.Actor!=actor||e.Unix<=0||e.Unix>now||e.Quantity<0||e.TradeTurnover<0||e.DamageMilliHp<0||e.AttackPenalty<0||e.PresenceSeconds<0||e.DistanceMeters<0||
                !Enum.IsDefined(typeof(S3ProgressEventKind),e.Kind)||!Enum.IsDefined(typeof(S3Skill),e.Skill)||e.ReputationGroupIds==null||e.ReputationGroupIds.Any(x=>x==Guid.Empty)||e.ReputationGroupIds.Distinct().Count()!=e.ReputationGroupIds.Count)
                throw Error("EVENT","Некорректное авторитетное событие");
            var p=Begin(state,characters,actor,operation,now,access,settings);
            if(!p.State.ProcessedEvents.Add(e.Id))throw Error("EVENT_DUPLICATE","Событие уже учтено");
            // Неуспешное действие сохраняет ID, но не приносит XP, репутацию или квестовый прогресс.
            if(!e.Successful)return Done(p);
            bool useful=Useful(e);
            if(useful)
            {
                if(e.AwardSimpleActionXp&&e.Kind!=S3ProgressEventKind.Presence&&e.Kind!=S3ProgressEventKind.WorldAction)AwardXp(p,actor,5,e.Skill,5);
                bool help=e.TargetCharacter!=Guid.Empty&&e.TargetCharacter!=actor;
                int groupXp=e.Kind==S3ProgressEventKind.Rescue&&help?20:e.Kind==S3ProgressEventKind.Gather||e.Kind==S3ProgressEventKind.Craft||e.Kind==S3ProgressEventKind.Repair||help&&(e.Kind==S3ProgressEventKind.Heal||e.Kind==S3ProgressEventKind.StopBleeding)?5:0;
                if(groupXp>0)foreach(var group in ActorGroups(access,actor,e.Unix))p.GroupXp.Add(new S3GroupXpAward{GroupId=group,SourceId=e.Id,Xp=groupXp});
            }
            if(useful)ApplyReputation(p.State,e);
            var eligibleRuns=new List<Guid>();
            foreach(var run in p.State.Runs.Where(x=>x.Status==S3QuestStatus.Active&&x.AcceptedUnix<=e.Unix&&(x.DeadlineUnix==0||e.Unix<=x.DeadlineUnix)))
            {
                if(!Participant(run,actor,access,e.Unix)||!MeetsRunRequirements(p.State,Character(p,actor),run.Definition))continue;
                eligibleRuns.Add(run.Id);
                if(useful&&run.GroupId!=Guid.Empty&&!string.IsNullOrEmpty(run.Definition.MandatoryRole)&&run.Definition.MandatoryRole==e.FulfilledRole&&
                    Member(access,run.GroupId,actor,e.Unix).MandatoryRole==e.FulfilledRole)
                {var role=Contribution(run,actor,access,e.Unix);role.FulfilledRole=e.FulfilledRole;role.RoleEventId=e.Id;}
                foreach(var o in run.Definition.Objectives)
                {
                    if(run.Progress[o.Id]>=o.Required||!string.IsNullOrEmpty(o.LocationId)&&o.LocationId!=e.LocationId||!string.IsNullOrEmpty(o.Action)&&o.Action!=e.Action)continue;
                    if(o.RequireNearbyParticipants&&!Nearby(run,access))continue;
                    int amount=0;
                    if(o.Kind==S3QuestObjectiveKind.ServerAction&&e.Kind==o.EventKind&&useful&&(o.ItemTemplate==0||o.ItemTemplate==e.ItemTemplate))amount=e.Quantity;
                    if(o.Kind==S3QuestObjectiveKind.Presence&&e.Kind==S3ProgressEventKind.Presence&&e.DistanceMeters<=settings.PresenceRadiusMeters&&e.PresenceSeconds>0)amount=e.PresenceSeconds;
                    amount=Math.Min(amount,o.Required-run.Progress[o.Id]);if(amount<=0)continue;
                    run.Progress[o.Id]=checked(run.Progress[o.Id]+amount);var contribution=Contribution(run,actor,access,e.Unix);
                    contribution.Weight=checked(contribution.Weight+(long)amount*o.Weight);
                    if(o.Kind==S3QuestObjectiveKind.Presence)contribution.PresenceSeconds=checked(contribution.PresenceSeconds+amount);
                }
            }
            if((e.Kind==S3ProgressEventKind.Gather||e.Kind==S3ProgressEventKind.Craft)&&useful&&e.ItemId!=Guid.Empty)
            {
                var item=Character(p,actor).Items.SingleOrDefault(x=>x.Id==e.ItemId);
                if(item==null||item.Template!=e.ItemTemplate||e.Quantity<=0||e.Quantity>item.Quantity)throw Error("EVENT_ITEM","Результат добычи не найден в коммитящемся инвентаре");
                if(p.State.Provenance.Where(x=>x.ItemId==item.Id).Sum(x=>(long)x.Quantity)+e.Quantity>item.Quantity)throw Error("PROVENANCE_COUNT","Происхождение превышает количество предмета");
                p.State.Provenance.Add(new S3ItemProvenance{ItemId=item.Id,ProducerId=actor,EventId=e.Id,Template=item.Template,ObtainedUnix=e.Unix,Quantity=e.Quantity,EligibleRunIds=eligibleRuns});
            }
            return Done(p);
        }

        public static S3ProgressProposal Complete(S3ProgressState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid operation,long now,
            Guid runId,S3ProgressAccess access,S3ProgressSettings settings)
        {
            var p=Begin(state,characters,actor,operation,now,access,settings);var run=Active(p.State,runId,now);
            RequireParticipant(run,actor,access,now);RequireRunRequirements(p,actor,run);if(run.GroupId!=Guid.Empty)RequireManager(run.GroupId,actor,access,now);
            if(run.Definition.Objectives.Any(x=>run.Progress[x.Id]<x.Required))throw Error("NOT_COMPLETE","Не все условия задания выполнены");
            var recipients=new List<Guid>();
            if(run.GroupId==Guid.Empty)recipients.Add(run.CharacterId);
            else
            {
                long total=run.Contributions.Sum(x=>x.Weight);
                foreach(var member in Members(access,run.GroupId))
                {
                    if(!member.RewardEligible||member.JoinedUnix>now||!MeetsRunRequirements(p.State,Character(p,member.CharacterId),run.Definition))continue;
                    var c=run.Contributions.SingleOrDefault(x=>x.CharacterId==member.CharacterId&&x.MembershipId==member.MembershipId);
                    if(c==null)continue;
                    bool role=c.RoleEventId!=Guid.Empty&&!string.IsNullOrEmpty(run.Definition.MandatoryRole)&&c.FulfilledRole==run.Definition.MandatoryRole&&member.MandatoryRole==run.Definition.MandatoryRole;
                    if(c.Weight<=0&&!role)continue;
                    bool threshold=total>0&&(decimal)c.Weight*100>=(decimal)total*settings.MinimumContributionPercent;
                    bool presence=!run.Definition.Objectives.Any(x=>x.Kind==S3QuestObjectiveKind.Presence)||c.PresenceSeconds>=settings.PresenceSeconds;
                    if((threshold||role)&&presence)recipients.Add(member.CharacterId);
                }
            }
            if(recipients.Count==0)throw Error("NO_RECIPIENTS","Нет участников с необходимым вкладом и допуском");
            foreach(var recipient in recipients)
            {
                Guid rewardGroup=run.GroupId!=Guid.Empty?run.GroupId:ActorGroups(access,recipient,now).FirstOrDefault();
                int bonus=rewardGroup!=Guid.Empty&&access.GroupRewardBonusPercent.TryGetValue(rewardGroup,out var value)?value:0;
                if(bonus<0||bonus>45)throw Error("GROUP_BONUS","Неверный бонус уровня объединения");
                var c=Character(p,recipient);var progress=Progress(p.State,recipient);var reward=run.Definition.Reward.Copy();
                if(reward.SupportsGroupBonus)
                {reward.Money=Boost(reward.Money,bonus);reward.GeneralXp=Boost(reward.GeneralXp,bonus);foreach(var s in reward.Skills)s.Xp=Boost(s.Xp,bonus);foreach(var r in reward.Reputation)if(r.Amount>0)r.Amount=Boost(r.Amount,bonus);}
                var right=new S3RewardRight{Id=S1InventoryCatalog.DeterministicId(run.Id,"reward:"+recipient.ToString("N")),RunId=run.Id,CharacterId=recipient,CreatedUnix=now,Reward=reward,GroupBonusPercent=bonus};
                foreach(var item in reward.Items)right.ItemsClaimed.Add(item.Id,0);
                c.Money=checked(c.Money+reward.Money);AwardXp(p,recipient,reward.GeneralXp,S3Skill.None,0);
                foreach(var s in reward.Skills)AwardXp(p,recipient,0,s.Skill,s.Xp);
                foreach(var r in reward.Reputation)ChangeReputation(progress,r.NpcId,r.GroupId,r.Amount);
                foreach(var grant in reward.Access)progress.Access.Add(new S3EarnedAccess{SourceRunId=run.Id,Key=grant.Key,Condition=grant.Condition,GrantedUnix=now,ExpiresUnix=grant.DurationSeconds==0?0:checked(now+grant.DurationSeconds)});
                if(!progress.CompletedQuestIds.Contains(run.Definition.Id))progress.CompletedQuestIds.Add(run.Definition.Id);
                p.State.RewardRights.Add(right);run.RewardRightIds.Add(right.Id);
            }
            // Бонус XP самой группы применяется единожды SocietyRules.AwardGroupExperience.
            if(run.GroupId!=Guid.Empty)p.GroupXp.Add(new S3GroupXpAward{GroupId=run.GroupId,SourceId=run.Id,Xp=100});
            else foreach(var group in ActorGroups(access,actor,now))
                if(run.Definition.Reward.GeneralXp/10>0)p.GroupXp.Add(new S3GroupXpAward{GroupId=group,SourceId=run.Id,Xp=run.Definition.Reward.GeneralXp/10});
            run.Status=S3QuestStatus.Completed;run.CompletedUnix=now;RememberGroupCompletion(p.State,run);p.RunId=run.Id;return Done(p);
        }

        public static S3ProgressProposal Claim(S3ProgressState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid operation,long now,
            Guid rewardRightId,IList<S3RewardChoice> choices,S3ProgressAccess access,S3ProgressSettings settings)
        {
            var p=Begin(state,characters,actor,operation,now,access,settings);RequireInteraction(p,actor,access);
            var right=p.State.RewardRights.SingleOrDefault(x=>x.Id==rewardRightId&&x.CharacterId==actor)??throw Error("REWARD_RIGHT","Право на награду не найдено");
            if(choices==null||choices.Count==0||choices.Any(x=>x==null||x.Quantity<=0)||choices.Select(x=>x.ItemRewardId).Distinct().Count()!=choices.Count)throw Error("REWARD_CHOICE","Выберите предметы и количество награды");
            var c=Character(p,actor);RequireRewardCapacity(p.State,c);
            foreach(var choice in choices)
            {
                var reward=right.Reward.Items.SingleOrDefault(x=>x.Id==choice.ItemRewardId)??throw Error("REWARD_ITEM","Предмет награды не найден");
                int already=right.ItemsClaimed[reward.Id];if(choice.Quantity>reward.Quantity-already)throw Error("REWARD_COUNT","Запрошено больше оставшейся награды");
                int left=choice.Quantity,index=already;
                while(left>0)
                {
                    int count=Math.Min(left,S1InventoryCatalog.StackLimit(reward.Template));
                    var item=new S1InventoryItem{Id=S1InventoryCatalog.DeterministicId(right.Id,reward.Id+":"+index),Template=reward.Template,Quantity=count,Slot=S1ItemSlot.Storage,Origin="quest",
                        WaterMl=reward.Template==S1ItemTemplate.Water?checked(count*1000):0,ChargeSeconds=S1InventoryCatalog.InitialChargeSeconds(reward.Template)};
                    c.ReplaceInventory(c.Items.Concat(new[]{item}));left-=count;index+=count;
                }
                right.ItemsClaimed[reward.Id]=checked(already+choice.Quantity);RequireRewardCapacity(p.State,c);
            }
            p.RewardRightId=right.Id;p.RunId=right.RunId;return Done(p);
        }

        public static S3ProgressProposal ReportPlayedSeconds(S3ProgressState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid operation,long now,
            long authoritativeElapsedSeconds,S3ProgressAccess access,S3ProgressSettings settings)
        {
            if(authoritativeElapsedSeconds<=0||authoritativeElapsedSeconds>3600)throw Error("PLAYTIME","Неверный авторитетный интервал игрового времени");
            var p=Begin(state,characters,actor,operation,now,access,settings);var progress=Progress(p.State,actor);
            progress.PlayedSeconds=checked(progress.PlayedSeconds+authoritativeElapsedSeconds);return Done(p);
        }

        public static S3ProgressProposal ReportPlayedSecondsBatch(S3ProgressState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid operation,long now,
            IDictionary<Guid,long> authoritativeElapsedSeconds,S3ProgressAccess access,S3ProgressSettings settings)
        {
            if(authoritativeElapsedSeconds==null||authoritativeElapsedSeconds.Count==0||authoritativeElapsedSeconds.Any(x=>x.Key==Guid.Empty||x.Value<=0||x.Value>3600))throw Error("PLAYTIME","Неверные авторитетные интервалы игрового времени");
            var p=Begin(state,characters,actor,operation,now,access,settings);
            foreach(var pair in authoritativeElapsedSeconds){Character(p,pair.Key);var progress=Progress(p.State,pair.Key);progress.PlayedSeconds=checked(progress.PlayedSeconds+pair.Value);}
            return Done(p);
        }

        // Только для server archive proposal: полные Run/RewardRights должны уже входить в тот же WorldTransaction.
        public static void RemoveArchivedCompletedRuns(S3ProgressState state,IEnumerable<Guid> archivedRunIds)
        {
            ValidateState(state);var ids=new HashSet<Guid>(archivedRunIds??throw Error("ARCHIVE","Нет списка архивированных прохождений"));
            if(ids.Contains(Guid.Empty)||ids.Any(id=>!state.Runs.Any(r=>r.Id==id&&r.Status==S3QuestStatus.Completed&&!Pending(state,r))))throw Error("ARCHIVE","Нельзя убрать активное прохождение или невыданную награду");
            foreach(var run in state.Runs.Where(r=>ids.Contains(r.Id)))RememberGroupCompletion(state,run);
            state.RewardRights.RemoveAll(r=>ids.Contains(r.RunId));state.Runs.RemoveAll(r=>ids.Contains(r.Id));
            foreach(var proof in state.Provenance)proof.EligibleRunIds.RemoveAll(ids.Contains);
            ValidateState(state);
        }
        public static HashSet<Guid> PinnedProcessedEvents(S3ProgressState state)
        {
            var pins=new HashSet<Guid>(state.Provenance.Select(p=>p.EventId));
            foreach(var role in state.Runs.SelectMany(r=>r.Contributions).Where(c=>c.RoleEventId!=Guid.Empty))pins.Add(role.RoleEventId);
            foreach(var e in state.ReputationEvents)pins.Add(e.EventId);return pins;
        }
        public static void ValidateForPersistence(S3ProgressState state)=>ValidateState(state);
        static void RememberGroupCompletion(S3ProgressState state,S3QuestRun run)
        {
            if(run.GroupId==Guid.Empty)return;
            if(!state.CompletedGroupQuestIds.TryGetValue(run.GroupId,out var completed)){completed=new List<string>();state.CompletedGroupQuestIds.Add(run.GroupId,completed);}
            if(!completed.Contains(run.Definition.Id))completed.Add(run.Definition.Id);
        }

        // При split/merge переносится исходный факт получения; новый владелец его автором не становится.
        // Корневой коммит проверяет сам перенос и сохраняет изменённые инвентари вместе с этим состоянием.
        public static S3ProgressProposal RelocateProvenance(S3ProgressState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid operation,long now,
            Guid sourceItem,Guid destinationItem,int quantity,S3ProgressAccess access,S3ProgressSettings settings)
        {
            if(sourceItem==Guid.Empty||destinationItem==Guid.Empty||sourceItem==destinationItem||quantity<=0)throw Error("PROVENANCE_MOVE","Некорректный перенос происхождения");
            var p=Begin(state,characters,actor,operation,now,access,settings);
            int left=quantity;
            foreach(var source in p.State.Provenance.Where(x=>x.ItemId==sourceItem).ToList())
            {
                int count=Math.Min(left,source.Quantity);if(count<=0)break;
                var moved=source.Copy();moved.ItemId=destinationItem;moved.Quantity=count;p.State.Provenance.Add(moved);source.Quantity-=count;left-=count;
            }
            p.State.Provenance.RemoveAll(x=>x.Quantity==0);return Done(p);
        }

        // При расходовании вне квестов root снимает доказательство в той же транзакции.
        // Иначе частично съеденный/израсходованный стек сохранил бы старое доказанное количество.
        public static S3ProgressProposal ConsumeItemProvenance(S3ProgressState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid operation,long now,
            Guid itemId,int quantity,S3ProgressAccess access,S3ProgressSettings settings)
        {
            if(itemId==Guid.Empty||quantity<=0)throw Error("PROVENANCE_CONSUME","Некорректное расходование происхождения");
            var p=Begin(state,characters,actor,operation,now,access,settings);ConsumeProvenance(p.State,itemId,quantity,null);return Done(p);
        }

        public static S3ProgressProposal ExpireOrApplyDeath(S3ProgressState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid operation,long now,
            bool authoritativeDeath,S3ProgressAccess access,S3ProgressSettings settings)
        {
            var p=Begin(state,characters,actor,operation,now,access,settings);
            foreach(var run in p.State.Runs.Where(x=>x.Status==S3QuestStatus.Active))
                if(run.DeadlineUnix>0&&now>run.DeadlineUnix||authoritativeDeath&&run.Definition.FailOnDeath&&Participant(run,actor,access,now))run.Status=S3QuestStatus.Failed;
            return Done(p);
        }

        static S3ProgressProposal Begin(S3ProgressState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid operation,long now,S3ProgressAccess access,S3ProgressSettings settings)
        {
            if(state==null||access==null||settings==null||characters==null||actor==Guid.Empty||operation==Guid.Empty||now<=0)throw Error("INPUT","Нет обязательных параметров развития");
            if(state.ServerId==Guid.Empty||access.ServerId!=state.ServerId)throw Error("SERVER","Чужой сервер развития");
            settings.Validate();ValidateState(state);ValidateAccess(access,now);
            if(state.ProcessedOperations.Contains(operation))throw Error("OPERATION_DUPLICATE","Операция уже выполнена");
            var p=new S3ProgressProposal{State=state.Copy(),Characters=new Dictionary<Guid,ExpeditionState>()};
            foreach(var pair in characters)
            {if(pair.Value==null||pair.Key!=pair.Value.CharacterId)throw Error("CHARACTER","Некорректный набор персонажей");pair.Value.Validate();p.Characters.Add(pair.Key,pair.Value.Copy());}
            Character(p,actor);p.State.ProcessedOperations.Add(operation);return p;
        }

        static S3ProgressProposal Done(S3ProgressProposal p)
        {ValidateState(p.State);foreach(var c in p.Characters.Values)c.Validate();return p;}
        static ExpeditionState Character(S3ProgressProposal p,Guid actor)
        {if(!p.Characters.TryGetValue(actor,out var c))throw Error("CHARACTER_REQUIRED","Для атомарной выдачи нужно загрузить состояние персонажа "+actor.ToString("D"));return c;}
        static S3CharacterProgress Progress(S3ProgressState s,Guid actor)
        {if(!s.Characters.TryGetValue(actor,out var p)){p=new S3CharacterProgress{CharacterId=actor};s.Characters.Add(actor,p);}return p;}
        static void RequireInteraction(S3ProgressProposal p,Guid actor,S3ProgressAccess access)
        {if(!access.CanInteract||Character(p,actor).Vitals.Life!=S2LifeState.Conscious)throw Error("INTERACTION","Персонаж не может взаимодействовать");}
        static void RequireRewardCapacity(S3ProgressState state,ExpeditionState c)
        {if(c.WeightGrams>CarryLimitGrams(state,c)||c.Items.Count>ExpeditionState.MaximumInventoryNodes)throw Error("REWARD_CAPACITY","Недостаточно допустимого веса или места для выбранной части награды");}
        static bool MeetsRunRequirements(S3ProgressState state,ExpeditionState character,S3QuestDefinition definition)
        {return GeneralLevel(character.Skills.GeneralXp)>=definition.MinimumLevel&&Reputation(state,character.CharacterId,definition.GiverNpcId)>=definition.MinimumNpcReputation;}
        static void RequireRunRequirements(S3ProgressProposal p,Guid actor,S3QuestRun run)
        {if(!MeetsRunRequirements(p.State,Character(p,actor),run.Definition))throw Error("QUEST_REQUIREMENTS","Текущие требования уровня или репутации задания не выполнены");}
        static S3QuestRun Active(S3ProgressState s,Guid id,long now)
        {
            var run=s.Runs.SingleOrDefault(x=>x.Id==id)??throw Error("RUN","Прохождение не найдено");
            if(run.Status!=S3QuestStatus.Active)throw Error("RUN_STATE","Прохождение не активно");
            if(run.DeadlineUnix>0&&now>run.DeadlineUnix)throw Error("DEADLINE","Срок задания истёк");return run;
        }
        static bool Pending(S3ProgressState s,S3QuestRun run) => s.RewardRights.Any(x=>x.RunId==run.Id&&x.ItemsPending);
        static List<S3QuestMember> Members(S3ProgressAccess a,Guid group)
        {return a.CurrentMembers.TryGetValue(group,out var members)?members:new List<S3QuestMember>();}
        static S3QuestMember Member(S3ProgressAccess a,Guid group,Guid actor,long unix)
        {return Members(a,group).SingleOrDefault(x=>x.CharacterId==actor&&x.JoinedUnix<=unix&&x.RewardEligible);}
        static IEnumerable<Guid> ActorGroups(S3ProgressAccess a,Guid actor,long unix)
        {return a.CurrentMembers.Keys.Where(x=>Member(a,x,actor,unix)!=null);}
        static bool Participant(S3QuestRun r,Guid actor,S3ProgressAccess a,long unix)
        {return r.GroupId==Guid.Empty?r.CharacterId==actor:Member(a,r.GroupId,actor,unix)!=null;}
        static void RequireParticipant(S3QuestRun r,Guid actor,S3ProgressAccess a,long now)
        {if(!Participant(r,actor,a,now))throw Error("PARTICIPANT","Нет текущего членства и допуска к заданию");}
        static void RequireManager(Guid group,Guid actor,S3ProgressAccess a,long now)
        {if(!a.CanManageQuestGroups.Contains(group)||Member(a,group,actor,now)==null)throw Error("GROUP_PERMISSION","Нет права управлять общими заданиями");}
        static bool Nearby(S3QuestRun run,S3ProgressAccess a)
        {return run.GroupId==Guid.Empty?a.NearbyEligibleCharacters.Contains(run.CharacterId):Members(a,run.GroupId).Where(x=>x.RewardEligible).All(x=>a.NearbyEligibleCharacters.Contains(x.CharacterId));}
        static void RequireNearby(S3QuestRun r,S3QuestObjective o,S3ProgressAccess a)
        {if(o.RequireNearbyParticipants&&!Nearby(r,a))throw Error("NEARBY","Задание требует присутствия участников у цели");}
        static S3QuestContribution Contribution(S3QuestRun r,Guid actor,S3ProgressAccess a,long now)
        {
            Guid membership=r.GroupId==Guid.Empty?Guid.Empty:Member(a,r.GroupId,actor,now)?.MembershipId??throw Error("MEMBERSHIP","Нет текущего членства");
            var c=r.Contributions.SingleOrDefault(x=>x.CharacterId==actor&&x.MembershipId==membership);
            if(c==null){c=new S3QuestContribution{CharacterId=actor,MembershipId=membership};r.Contributions.Add(c);}return c;
        }
        static bool Useful(S3AuthoritativeEvent e)
        {
            if(!e.Successful)return false;
            switch(e.Kind)
            {
                case S3ProgressEventKind.Trade:return e.TradeTurnover>0;
                case S3ProgressEventKind.Combat:return e.DamageMilliHp>0||e.Killed;
                case S3ProgressEventKind.Heal:case S3ProgressEventKind.StopBleeding:case S3ProgressEventKind.Rescue:
                    return e.Quantity>0&&e.TargetCharacter!=Guid.Empty&&(e.Kind!=S3ProgressEventKind.Rescue||e.TargetCharacter!=e.Actor);
                case S3ProgressEventKind.Presence:return e.PresenceSeconds>0;
                default:return e.Quantity>0;
            }
        }
        static void AwardXp(S3ProgressProposal p,Guid actor,int general,S3Skill skill,int skillXp)
        {
            if(general<0||skillXp<0)throw Error("XP","Награда опыта не может быть отрицательной");var c=Character(p,actor);
            if(general>0)c.AwardGeneralXp(general);
            if(skillXp==0||skill==S3Skill.None)return;
            c.AddSkillXp(skill,skillXp);
        }
        static int Boost(int amount,int percent) => checked((int)((long)amount*(100+percent)/100));
        static void RequireReputationTarget(string npc,Guid group)
        {if(string.IsNullOrWhiteSpace(npc)==(group==Guid.Empty)||npc!=null&&(string.IsNullOrWhiteSpace(npc)||npc.Length>128))throw Error("REPUTATION_TARGET","Нужен один источник: NPC либо формирование");}
        static S3Reputation ReputationEntry(S3CharacterProgress p,string npc,Guid group)
        {
            RequireReputationTarget(npc,group);var r=p.Reputation.SingleOrDefault(x=>x.NpcId==npc&&x.GroupId==group);
            if(r==null){r=new S3Reputation{NpcId=npc,GroupId=group};p.Reputation.Add(r);}return r;
        }
        static void ChangeReputation(S3CharacterProgress p,string npc,Guid group,long amount)
        {var r=ReputationEntry(p,npc,group);r.Value=(int)Math.Max(-1000,Math.Min(1000,(long)r.Value+amount));}
        static void ApplyReputation(S3ProgressState s,S3AuthoritativeEvent e)
        {
            var progress=Progress(s,e.Actor);
            var targets=new List<S3ReputationAward>();
            if(!string.IsNullOrEmpty(e.NpcId))targets.Add(new S3ReputationAward{NpcId=e.NpcId});
            targets.AddRange(e.ReputationGroupIds.Select(x=>new S3ReputationAward{GroupId=x}));
            foreach(var target in targets)
            {
                var r=ReputationEntry(progress,target.NpcId,target.GroupId);
                int before=r.Value;
                if(e.Kind==S3ProgressEventKind.Trade)
                {long total=checked(r.TradeRemainder+e.TradeTurnover);r.TradeRemainder=total%1000;ChangeReputation(progress,target.NpcId,target.GroupId,total/1000);}
                if((e.Kind==S3ProgressEventKind.Heal||e.Kind==S3ProgressEventKind.StopBleeding||e.Kind==S3ProgressEventKind.Rescue)&&e.TargetCharacter!=e.Actor)
                    ChangeReputation(progress,target.NpcId,target.GroupId,1);
                if(e.Kind==S3ProgressEventKind.Combat&&e.Hostile&&e.TargetCharacter!=e.Actor)
                {long total=checked(r.DamageMilliHpRemainder+e.DamageMilliHp);r.DamageMilliHpRemainder=total%10000;ChangeReputation(progress,target.NpcId,target.GroupId,-checked(total/10000+e.AttackPenalty+(e.Killed?20:0)));}
                s.ReputationEvents.Add(new S3ReputationEvent{EventId=e.Id,Actor=e.Actor,TargetCharacter=e.TargetCharacter,GroupId=target.GroupId,NpcId=target.NpcId,
                    Unix=e.Unix,TradeTurnover=e.TradeTurnover,DamageMilliHp=e.DamageMilliHp,AttackPenalty=e.AttackPenalty,ValueDelta=r.Value-before,Hostile=e.Hostile,Killed=e.Killed});
            }
        }
        static void ConsumeProvenance(S3ProgressState s,Guid item,int quantity,Guid? eligibleRun)
        {
            int left=quantity;
            foreach(var record in s.Provenance.Where(x=>x.ItemId==item&&(!eligibleRun.HasValue||x.EligibleRunIds.Contains(eligibleRun.Value))).ToList())
            {int count=Math.Min(left,record.Quantity);record.Quantity-=count;left-=count;if(left==0)break;}
            s.Provenance.RemoveAll(x=>x.Quantity==0);
        }
        static void ValidateAccess(S3ProgressAccess a,long now)
        {
            if(a.CurrentMembers==null||a.CanManageQuestGroups==null||a.GroupRewardBonusPercent==null||a.NearbyEligibleCharacters==null)throw Error("ACCESS","Некорректный авторитетный контекст");
            foreach(var pair in a.CurrentMembers)
                if(pair.Key==Guid.Empty||pair.Value==null||pair.Value.Any(x=>x==null||x.CharacterId==Guid.Empty||x.MembershipId==Guid.Empty||x.JoinedUnix<=0||x.JoinedUnix>now)||pair.Value.Select(x=>x.CharacterId).Distinct().Count()!=pair.Value.Count)
                    throw Error("MEMBERSHIP","Некорректный снимок текущего состава");
        }
        static void ValidateDefinition(S3QuestDefinition d)
        {
            if(d==null||string.IsNullOrWhiteSpace(d.Id)||d.Id.Length>128||string.IsNullOrWhiteSpace(d.Title)||string.IsNullOrWhiteSpace(d.GiverNpcId)||
                !Enum.IsDefined(typeof(S3QuestScope),d.Scope)||d.MinimumLevel<1||d.MinimumLevel>50||d.MinimumNpcReputation< -1000||d.MinimumNpcReputation>1000||d.DurationSeconds<0||
                d.PreviousQuestIds==null||d.ExcludedCompletedQuestIds==null||d.Objectives==null||d.Objectives.Count==0||d.Objectives.Count>32||d.Objectives.Any(x=>x==null)||
                d.Objectives.Select(x=>x.Id).Distinct().Count()!=d.Objectives.Count)throw Error("DEFINITION","Некорректное подготовленное задание");
            foreach(var o in d.Objectives)
            {
                if(string.IsNullOrWhiteSpace(o.Id)||o.Required<1||o.Required>1000000||o.Weight<1||o.Weight>1000000||float.IsNaN(o.MinimumCondition)||float.IsInfinity(o.MinimumCondition)||o.MinimumCondition<0||o.MinimumCondition>100||
                    !Enum.IsDefined(typeof(S3QuestObjectiveKind),o.Kind)||!Enum.IsDefined(typeof(S3QuestMapMark),o.MapMark)||!Enum.IsDefined(typeof(S3ProgressEventKind),o.EventKind))throw Error("OBJECTIVE_DEFINITION","Некорректная цель задания");
                if(o.Kind==S3QuestObjectiveKind.SubmitItem)S1InventoryCatalog.UnitGrams(o.ItemTemplate);
            }
            ValidateReward(d.Reward);
            foreach(var grant in d.Reward.Access)
                if(TryReadSpawnGrant(grant,out var group,out _,out _)&&group&&d.Scope!=S3QuestScope.Group)
                    throw Error("SPAWN_GRANT_SCOPE","Общую точку открывает только групповое задание");
        }
        static void ValidateReward(S3QuestReward reward)
        {
            if(reward==null||reward.Money<0||reward.GeneralXp<0||reward.Items==null||reward.Skills==null||reward.Reputation==null||reward.Access==null||
                reward.Items.Any(x=>x==null||string.IsNullOrWhiteSpace(x.Id)||x.Quantity<=0||x.Quantity>1000000)||reward.Items.Select(x=>x.Id).Distinct().Count()!=reward.Items.Count||
                reward.Skills.Any(x=>x==null||x.Xp<0||x.Skill==S3Skill.None||!Enum.IsDefined(typeof(S3Skill),x.Skill))||
                reward.Reputation.Any(x=>x==null||x.Amount< -2000||x.Amount>2000)||reward.Access.Any(x=>x==null||string.IsNullOrWhiteSpace(x.Key)||x.DurationSeconds<0))throw Error("REWARD_DEFINITION","Некорректная награда задания");
            foreach(var i in reward.Items)
            {S1InventoryCatalog.UnitGrams(i.Template);if(i.Template==S1ItemTemplate.Battery||i.Template==S1ItemTemplate.Artifact||S3WeaponCatalog.IsFirearm(i.Template)||i.Template==S1ItemTemplate.Magazine||i.Template==S1ItemTemplate.M700FixedMagazine||i.Template==S1ItemTemplate.P9Magazine||i.Template==S1ItemTemplate.S9Magazine)throw Error("REWARD_COMPOSITE","Для составной награды нужен подготовленный комплект");}
            foreach(var r in reward.Reputation)RequireReputationTarget(r.NpcId,r.GroupId);
            var spawnKeys=new HashSet<string>(StringComparer.Ordinal);
            foreach(var grant in reward.Access)
                if(TryReadSpawnGrant(grant,out _,out _,out _)&&!spawnKeys.Add(grant.Key))throw Error("SPAWN_GRANT_DUPLICATE","Повтор подготовленного права появления");
        }
        static void ValidateState(S3ProgressState s)
        {
            if(s.ServerId==Guid.Empty||s.Definitions==null||s.Runs==null||s.RewardRights==null||s.Characters==null||s.CompletedGroupQuestIds==null||s.Provenance==null||s.ReputationEvents==null||s.ProcessedEvents==null||s.ProcessedOperations==null||
                s.Runs.Any(x=>x==null||x.Id==Guid.Empty)||s.Runs.Select(x=>x.Id).Distinct().Count()!=s.Runs.Count||s.RewardRights.Any(x=>x==null||x.Id==Guid.Empty)||
                s.RewardRights.Select(x=>x.Id).Distinct().Count()!=s.RewardRights.Count||s.ProcessedEvents.Contains(Guid.Empty)||s.ProcessedOperations.Contains(Guid.Empty))throw Error("STATE","Некорректное сохранение развития");
            if(s.Definitions.Select(d=>d.Id).Distinct().Count()!=s.Definitions.Count)throw Error("DEFINITION","Повтор ID задания");
            foreach(var definition in s.Definitions)ValidateDefinition(definition);
            if(s.CompletedGroupQuestIds.Any(x=>x.Key==Guid.Empty||x.Value==null||x.Value.Any(string.IsNullOrWhiteSpace)||x.Value.Distinct().Count()!=x.Value.Count))throw Error("GROUP_COMPLETIONS","Некорректные завершённые задания объединения");
            foreach(var r in s.Runs)
            {
                ValidateDefinition(r.Definition);
                if(r.AcceptedBy==Guid.Empty||r.AcceptedUnix<=0||r.DeadlineUnix<0||r.CompletedUnix<0||!Enum.IsDefined(typeof(S3QuestStatus),r.Status)||
                    r.Definition.Scope==S3QuestScope.Personal&&(r.CharacterId==Guid.Empty||r.GroupId!=Guid.Empty)||r.Definition.Scope==S3QuestScope.Group&&(r.GroupId==Guid.Empty||r.CharacterId!=Guid.Empty)||
                    r.Progress==null||r.Progress.Count!=r.Definition.Objectives.Count||r.Definition.Objectives.Any(x=>!r.Progress.ContainsKey(x.Id)||r.Progress[x.Id]<0||r.Progress[x.Id]>x.Required)||
                    r.Contributions==null||r.Contributions.Any(x=>x==null||x.CharacterId==Guid.Empty||x.Weight<0||x.PresenceSeconds<0||x.RoleEventId!=Guid.Empty&&!s.ProcessedEvents.Contains(x.RoleEventId)||
                        r.GroupId==Guid.Empty&&(x.MembershipId!=Guid.Empty||x.CharacterId!=r.CharacterId)||r.GroupId!=Guid.Empty&&x.MembershipId==Guid.Empty)||
                    r.Contributions.Select(x=>x.CharacterId.ToString("N")+x.MembershipId.ToString("N")).Distinct().Count()!=r.Contributions.Count||r.RewardRightIds==null||r.RewardRightIds.Distinct().Count()!=r.RewardRightIds.Count||
                    r.RewardRightIds.Any(x=>!s.RewardRights.Any(right=>right.Id==x&&right.RunId==r.Id))||
                    r.Status==S3QuestStatus.Completed&&(r.CompletedUnix<r.AcceptedUnix||r.RewardRightIds.Count==0||r.Definition.Objectives.Any(x=>r.Progress[x.Id]<x.Required))||
                    r.Status!=S3QuestStatus.Completed&&(r.CompletedUnix!=0||r.RewardRightIds.Count!=0))
                    throw Error("RUN_STATE","Некорректное состояние прохождения");
            }
            foreach(var r in s.RewardRights)
            {
                ValidateReward(r.Reward);
                var run=s.Runs.SingleOrDefault(x=>x.Id==r.RunId);
                if(r.CharacterId==Guid.Empty||r.CreatedUnix<=0||r.GroupBonusPercent<0||r.GroupBonusPercent>45||run==null||!run.RewardRightIds.Contains(r.Id)||run.Status!=S3QuestStatus.Completed||
                    r.ItemsClaimed==null||r.ItemsClaimed.Count!=r.Reward.Items.Count||r.Reward.Items.Any(x=>!r.ItemsClaimed.ContainsKey(x.Id)||r.ItemsClaimed[x.Id]<0||r.ItemsClaimed[x.Id]>x.Quantity))throw Error("RIGHT_STATE","Некорректное право на награду");
            }
            foreach(var pair in s.Characters)
            {
                var c=pair.Value;
                if(c==null||pair.Key==Guid.Empty||c.CharacterId!=pair.Key||c.PlayedSeconds<0||c.CompletedQuestIds==null||c.Reputation==null||c.Access==null||
                    c.CompletedQuestIds.Any(string.IsNullOrWhiteSpace)||c.CompletedQuestIds.Distinct().Count()!=c.CompletedQuestIds.Count||
                    c.Reputation.Any(x=>x==null||x.Value< -1000||x.Value>1000||x.TradeRemainder<0||x.TradeRemainder>=1000||x.DamageMilliHpRemainder<0||x.DamageMilliHpRemainder>=10000)||
                    c.Access.Any(x=>x==null||x.SourceRunId==Guid.Empty||string.IsNullOrWhiteSpace(x.Key)||x.GrantedUnix<=0||x.ExpiresUnix<0))throw Error("CHARACTER_STATE","Некорректное сохранение развития персонажа");
                foreach(var r in c.Reputation)RequireReputationTarget(r.NpcId,r.GroupId);
                if(c.Reputation.Select(x=>(x.NpcId??"")+":"+x.GroupId.ToString("N")).Distinct().Count()!=c.Reputation.Count)throw Error("REPUTATION_STATE","Повтор источника репутации");
            }
            foreach(var p in s.Provenance)
            {
                if(p==null||p.ItemId==Guid.Empty||p.ProducerId==Guid.Empty||p.EventId==Guid.Empty||p.ObtainedUnix<=0||p.Quantity<=0||p.EligibleRunIds==null||
                    p.EligibleRunIds.Distinct().Count()!=p.EligibleRunIds.Count||p.EligibleRunIds.Any(x=>!s.Runs.Any(r=>r.Id==x&&r.AcceptedUnix<=p.ObtainedUnix&&(r.GroupId!=Guid.Empty||r.CharacterId==p.ProducerId)))||!s.ProcessedEvents.Contains(p.EventId))throw Error("PROVENANCE_STATE","Некорректное происхождение предмета");
                S1InventoryCatalog.UnitGrams(p.Template);
            }
            foreach(var e in s.ReputationEvents)
            {
                if(e==null||e.EventId==Guid.Empty||e.Actor==Guid.Empty||e.Unix<=0||e.TradeTurnover<0||e.DamageMilliHp<0||e.AttackPenalty<0||!s.ProcessedEvents.Contains(e.EventId))throw Error("REPUTATION_EVENT_STATE","Некорректный журнал репутации");
                RequireReputationTarget(e.NpcId,e.GroupId);
            }
            if(s.ReputationEvents.Select(x=>x.EventId.ToString("N")+":"+(x.NpcId??"")+":"+x.GroupId.ToString("N")).Distinct().Count()!=s.ReputationEvents.Count)throw Error("REPUTATION_EVENT_STATE","Повтор события в журнале репутации");
        }
        static InvalidOperationException Error(string code,string message) => new InvalidOperationException("S3_PROGRESS_"+code+": "+message);
    }
}
