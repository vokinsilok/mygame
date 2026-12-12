using System;
using System.Collections.Generic;
using System.Linq;

namespace DevGame.S1
{
    public enum S3SocietyKind { Faction, Squad }
    public enum S3SocietyRecruitment { Invitation, Application, Open }
    [Flags]
    public enum S3SocietyPermission
    {
        None=0, Members=1, Applications=2, Ranks=4, TreasuryServices=8,
        TreasuryWithdraw=16, Warehouse=32, Publish=64, MapMarks=128, Quests=256,
        Attacks=512, Alliances=1024, SpawnPoints=2048, TradeFunding=4096, All=8191
    }
    public enum S3SocietyAction
    {
        Create, Rename, Recruitment, Invite, AcceptInvitation, ApplyToJoin, ApproveApplication,
        RejectApplication, JoinOpen, Leave, Kick, TransferLeadership, Dissolve, DefineRank,
        AssignRank, Deposit, Withdraw, SetTradeFunding, RequestContact, AcceptContact,
        RemoveContact, SavePersonalNote, DeletePersonalNote, SaveGroupMark, DeleteGroupMark
    }
    [Serializable] public sealed class S3SocietyEligibility
    {
        public Guid ServerId;
        public int Level=1, RegistrarReputation;
        public long PlayedSeconds;
        public bool IntroductoryChainCompleted;
        public List<string> CompletedQuests=new List<string>(), DiscoveredPlaces=new List<string>();
        public Dictionary<string,int> Reputation=new Dictionary<string,int>();
    }
    [Serializable] public sealed class S3SocietySettings
    {
        public Guid ServerId;
        // Заполняется сервером из авторитетной прогрессии; не является частью команды клиента.
        public Dictionary<Guid,S3SocietyEligibility> Eligibility=new Dictionary<Guid,S3SocietyEligibility>();
        public int FactionCreationLevel=10, FactionCreationReputation=100, FactionCreationPrice=10000;
        public int SquadMinimumBalance=2000, SquadCreationPrice=1000;
        public long SquadPlayedSeconds=18000;
        public bool SquadRequiresIntroductoryChain=true;
        public int MaximumLevel=10, FactionMemberBase=20, FactionMemberPerLevel=10;
        public int SquadMemberBase=4, SquadMemberPerLevel=2;
        public long FactionTreasuryPerLevel=100000, SquadTreasuryPerLevel=20000;
        public int PersonalNoteLimit=200, GroupMarkLimit=500, GroupWarehouseGrams=500000;
        public int MaximumRanks=32, MaximumPendingRequests=128;
        public long ConsentLifetimeSeconds=604800, InitialRentPeriodSeconds=604800;
        public int InitialFactionRentPrice=2000, InitialSquadRentPrice=1000;
        public float DocumentsDistance=3;
        public string FactionEntranceId="faction", SharedEntranceId="shared";
        public List<string> FactionEntranceIds=new List<string>{"faction"};
        public void Validate()
        {
            if(ServerId==Guid.Empty||Eligibility==null||FactionCreationLevel<1||FactionCreationReputation<0||FactionCreationPrice<0||SquadMinimumBalance<0||SquadCreationPrice<0||SquadPlayedSeconds<0||MaximumLevel<1||MaximumLevel>10||FactionMemberBase<1||SquadMemberBase<1||FactionMemberPerLevel<0||SquadMemberPerLevel<0||FactionTreasuryPerLevel<1||SquadTreasuryPerLevel<1||PersonalNoteLimit<1||GroupMarkLimit<1||GroupWarehouseGrams<0||MaximumRanks<2||MaximumPendingRequests<1||ConsentLifetimeSeconds<1||InitialRentPeriodSeconds<1||InitialFactionRentPrice<0||InitialSquadRentPrice<0||float.IsNaN(DocumentsDistance)||float.IsInfinity(DocumentsDistance)||DocumentsDistance<=0||string.IsNullOrWhiteSpace(FactionEntranceId)||string.IsNullOrWhiteSpace(SharedEntranceId)||FactionEntranceIds==null||FactionEntranceIds.Count==0||FactionEntranceIds.Any(string.IsNullOrWhiteSpace)||FactionEntranceIds.Distinct(StringComparer.Ordinal).Count()!=FactionEntranceIds.Count)
                throw new InvalidOperationException("S3_SOCIETY_SETTINGS: недопустимый профиль");
        }
    }
    [Serializable] public sealed class S3SocietyRank
    {
        public Guid Id;
        public string Name="Участник";
        public S3SocietyPermission Permissions;
    }
    [Serializable] public sealed class S3SocietyMember
    {
        public Guid CharacterId, RankId, MembershipId;
        public long JoinedUnixSeconds;
    }
    [Serializable] public sealed class S3SocietyConsent
    {
        public Guid CharacterId, Initiator;
        public long ExpiresUnixSeconds;
    }
    [Serializable] public sealed class S3SocietyMark
    {
        public Guid Id, AuthorId;
        public string Text="";
        public float X,Y,Z;
        public bool Destination;
        public S3SocietyMark Copy()=>(S3SocietyMark)MemberwiseClone();
    }
    [Serializable] public sealed class S3SocietyGroup
    {
        public Guid Id, LeaderId, InitialRankId;
        public Guid MainTraderId; // S4: только серверное назначение администрацией; Guid.Empty — услуги нет.
        public S3SocietyKind Kind;
        public string Name="", Tag="";
        public S3SocietyRecruitment Recruitment;
        public bool Dissolved, TreasuryFunding;
        public long CreatedUnixSeconds, DissolvedUnixSeconds, Experience, TreasuryBalance, PendingRefunds;
        public List<S3SocietyMember> Members=new List<S3SocietyMember>();
        public List<S3SocietyRank> Ranks=new List<S3SocietyRank>();
        public List<S3SocietyConsent> Invitations=new List<S3SocietyConsent>(), Applications=new List<S3SocietyConsent>();
        public List<S3SocietyMark> Marks=new List<S3SocietyMark>();
        // Резервы S4 заполняются сервером в том же атомарном агрегате; клиент их не задаёт.
        public List<Guid> TerritoryIds=new List<Guid>(), AttackIds=new List<Guid>(), DefenseIds=new List<Guid>();
        public List<Guid> AllianceBattleIds=new List<Guid>(), ReservedOperationIds=new List<Guid>();
    }
    [Serializable] public sealed class S3SocietyAudit
    {
        public Guid OperationId, GroupId, ActorId, RecipientId;
        public long UnixSeconds, Delta, BalanceAfter, PendingAfter;
        public string Reason="";
    }
    [Serializable] public sealed class S3SocietyContact
    {
        public Guid First, Second;
    }
    [Serializable] public sealed class S3SocietyContactRequest
    {
        public Guid Sender, Recipient;
        public long ExpiresUnixSeconds;
    }
    [Serializable] public sealed class S3SocietyPersonalNotes
    {
        public Guid OwnerId;
        public List<S3SocietyMark> Notes=new List<S3SocietyMark>();
        public List<string> DiscoveredAreas=new List<string>();
    }
    [Serializable] public sealed class S3SocietyState
    {
        public int Format=1;
        public Guid ServerId;
        public List<S3SocietyGroup> Groups=new List<S3SocietyGroup>();
        public List<S3SocietyAudit> Audit=new List<S3SocietyAudit>();
        public List<S3SocietyContact> Contacts=new List<S3SocietyContact>();
        public List<S3SocietyContactRequest> ContactRequests=new List<S3SocietyContactRequest>();
        public List<S3SocietyPersonalNotes> PersonalNotes=new List<S3SocietyPersonalNotes>();
    }
    [Serializable] public sealed class S3SocietyCommand
    {
        public S3SocietyAction Action;
        public Guid GroupId, TargetId, RankId, MarkId, SuccessorId;
        public S3SocietyKind Kind;
        public S3SocietyRecruitment Recruitment;
        public S3SocietyPermission Permissions;
        public string Name="", Tag="", Text="";
        public int Amount;
        public bool Enabled, Destination;
        public float X,Y,Z;
    }
    [Serializable] public sealed class S3SocietyResult
    {
        public Guid GroupId, EntityId;
        public string Message="";
        public long TreasuryBalance, PendingRefunds;
    }
    [Serializable] public sealed class S3SocietyDocument
    {
        public string PublicId="", Callsign="", Biography="";
    }
    [Serializable] public sealed class S3SocietyPosition
    {
        public string PublicId="", Callsign="";
        public float X,Y,Z;
        public long ObservedUnixSeconds;
    }
    [Serializable] public sealed class S3SocietyNavigation
    {
        public Guid GroupId;
        public List<S3SocietyMark> PersonalNotes=new List<S3SocietyMark>(), GroupMarks=new List<S3SocietyMark>();
        public List<S3SocietyPosition> Members=new List<S3SocietyPosition>();
        public List<string> DiscoveredAreas=new List<string>();
    }

    // Все методы меняют только предоставленные копии. Исключение отменяет ВСЁ предложение.
    // Проверка durable operation receipt, геометрии и commit нескольких агрегатов — обязанность сервера.
    public static class S3SocietyRules
    {
        public static S3SocietyState CreateState(Guid serverId)
        {
            if(serverId==Guid.Empty)Fail("WORLD","Не задан мир");return new S3SocietyState{ServerId=serverId};
        }
        public static void Validate(S3SocietyState state)
        {
            if(state==null||state.Format!=1||state.ServerId==Guid.Empty||state.Groups==null||state.Audit==null||state.Contacts==null||state.ContactRequests==null||state.PersonalNotes==null)Fail("SOCIETY_STATE","Повреждённое состояние общества");
            var ids=new HashSet<Guid>();var members=new HashSet<Guid>();var tenures=new HashSet<Guid>();var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var tags=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var group in state.Groups)
            {
                if(group==null||group.Id==Guid.Empty||!ids.Add(group.Id)||group.LeaderId==Guid.Empty||group.Experience<0||group.TreasuryBalance<0||group.PendingRefunds<0||group.CreatedUnixSeconds<=0||group.DissolvedUnixSeconds<0||!Enum.IsDefined(typeof(S3SocietyKind),group.Kind)||!Enum.IsDefined(typeof(S3SocietyRecruitment),group.Recruitment)||group.Members==null||group.Ranks==null||group.Invitations==null||group.Applications==null||group.Marks==null||group.TerritoryIds==null||group.AttackIds==null||group.DefenseIds==null||group.AllianceBattleIds==null||group.ReservedOperationIds==null)Fail("GROUP_STATE","Повреждённое объединение");
                new S2Identity{Callsign=group.Name}.Validate();new S2Identity{Callsign=group.Tag}.Validate();
                var ranks=new HashSet<Guid>();foreach(var rank in group.Ranks){if(rank==null||rank.Id==Guid.Empty||!ranks.Add(rank.Id)||(rank.Permissions&~S3SocietyPermission.All)!=0)Fail("RANK_STATE","Повреждённый ранг");new S2Identity{Callsign=rank.Name}.Validate();}
                if(!group.Ranks.Any(x=>x.Id==group.InitialRankId&&x.Permissions==S3SocietyPermission.None))Fail("INITIAL_RANK","Отсутствует первоначальный безопасный ранг");
                if(group.Dissolved){if(group.Members.Count!=0||group.TreasuryBalance!=0||group.PendingRefunds!=0||group.DissolvedUnixSeconds<=0)Fail("DISSOLVED_STATE","Роспуск не завершён атомарно");}
                else
                {
                    if(!names.Add(group.Name)||!tags.Add(group.Tag)||!group.Members.Any(x=>x.CharacterId==group.LeaderId))Fail("GROUP_STATE","Повтор имени либо отсутствующий лидер");
                    foreach(var member in group.Members)if(member==null||member.CharacterId==Guid.Empty||member.MembershipId==Guid.Empty||!members.Add(member.CharacterId)||!tenures.Add(member.MembershipId)||!ranks.Contains(member.RankId)||member.JoinedUnixSeconds<=0)Fail("MEMBERSHIP_STATE","Повтор либо повреждённое членство");
                }
                foreach(var request in group.Invitations.Concat(group.Applications))if(request==null||request.CharacterId==Guid.Empty||request.Initiator==Guid.Empty||request.ExpiresUnixSeconds<=0)Fail("CONSENT_STATE","Повреждённое согласие");ValidateMarks(group.Marks);
            }
            ids.Clear();foreach(var notes in state.PersonalNotes){if(notes==null||notes.OwnerId==Guid.Empty||!ids.Add(notes.OwnerId)||notes.Notes==null||notes.DiscoveredAreas==null||notes.DiscoveredAreas.Any(string.IsNullOrWhiteSpace))Fail("NOTES_STATE","Повреждённые личные заметки");ValidateMarks(notes.Notes);}
            var pairs=new HashSet<string>();foreach(var contact in state.Contacts)
            {
                if(contact==null||contact.First==Guid.Empty||contact.Second==Guid.Empty||contact.First==contact.Second)Fail("CONTACT_STATE","Повреждённый контакт");
                string a=contact.First.ToString("D"),b=contact.Second.ToString("D");if(!pairs.Add(string.CompareOrdinal(a,b)<0?a+b:b+a))Fail("CONTACT_STATE","Повтор контакта");
            }
            foreach(var request in state.ContactRequests)if(request==null||request.Sender==Guid.Empty||request.Recipient==Guid.Empty||request.Sender==request.Recipient||request.ExpiresUnixSeconds<=0)Fail("CONSENT_STATE","Повреждённый запрос контакта");
            foreach(var entry in state.Audit)if(entry==null||entry.OperationId==Guid.Empty||entry.GroupId==Guid.Empty||entry.ActorId==Guid.Empty||entry.UnixSeconds<=0||entry.BalanceAfter<0||entry.PendingAfter<0||string.IsNullOrWhiteSpace(entry.Reason))Fail("AUDIT_STATE","Повреждённый аудит казны");
        }
        static void ValidateMarks(List<S3SocietyMark> marks)
        {
            var ids=new HashSet<Guid>();foreach(var mark in marks){if(mark==null||mark.Id==Guid.Empty||mark.AuthorId==Guid.Empty||!ids.Add(mark.Id)||mark.Text==null||mark.Text.Length>200||mark.Text.Any(char.IsControl))Fail("MARK_STATE","Повреждённая метка");ExpeditionState.Point(mark.X,mark.Y,mark.Z);}
            if(marks.Count(x=>x.Destination)>1)Fail("MARK_STATE","Несколько назначений одновременно");
        }
        public static S3SocietyResult Apply(S3SocietyState state,S3StorageState storage,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid operation,long now,S3SocietyCommand command,S3SocietySettings settings)
        {
            Check(state,settings,actor,operation,now);Character(characters,actor);Eligibility(settings,actor);
            if(storage==null||storage.ServerId!=state.ServerId||command==null)Fail("WORLD","Объект другого мира или команда отсутствует");
            foreach(var live in state.Groups.Where(g=>!g.Dissolved))DrainRefunds(state,live,actor,operation,now,settings);
            S3SocietyGroup group=null;
            var result=new S3SocietyResult();
            switch(command.Action)
            {
                case S3SocietyAction.Create:
                    group=Create(state,storage,characters,actor,operation,now,command,settings);result.Message="Объединение создано";break;
                case S3SocietyAction.RequestContact:
                case S3SocietyAction.AcceptContact:
                case S3SocietyAction.RemoveContact:
                    Contacts(state,characters,actor,now,command,settings);result.Message="Контакты обновлены";break;
                case S3SocietyAction.SavePersonalNote:
                case S3SocietyAction.DeletePersonalNote:
                    PersonalNote(state,actor,operation,command,settings);result.Message="Личные заметки сохранены";break;
                default:
                    group=RequireGroup(state,command.GroupId);
                    switch(command.Action)
                    {
                        case S3SocietyAction.Rename:
                            RequireLeader(group,actor);ValidateNames(state,command.Name,command.Tag,group.Id);group.Name=command.Name;group.Tag=command.Tag;break;
                        case S3SocietyAction.Recruitment:
                            RequireLeader(group,actor);if(!Enum.IsDefined(typeof(S3SocietyRecruitment),command.Recruitment))Fail("RECRUITMENT","Неизвестный режим набора");group.Recruitment=command.Recruitment;break;
                        case S3SocietyAction.Invite:
                            RequirePermission(group,actor,S3SocietyPermission.Members);Character(characters,command.TargetId);Eligibility(settings,command.TargetId);RequireNoMembership(state,command.TargetId);
                            group.Invitations.RemoveAll(x=>x.ExpiresUnixSeconds<=now||x.CharacterId==command.TargetId);
                            if(group.Invitations.Count>=settings.MaximumPendingRequests)Fail("REQUEST_LIMIT","Лимит приглашений");
                            group.Invitations.Add(new S3SocietyConsent{CharacterId=command.TargetId,Initiator=actor,ExpiresUnixSeconds=checked(now+settings.ConsentLifetimeSeconds)});break;
                        case S3SocietyAction.AcceptInvitation:
                            if(!group.Invitations.Any(x=>x.CharacterId==actor&&x.ExpiresUnixSeconds>now))Fail("CONSENT","Действующего приглашения нет");
                            Join(state,group,actor,operation,now,settings);break;
                        case S3SocietyAction.ApplyToJoin:
                            RequireNoMembership(state,actor);if(group.Recruitment!=S3SocietyRecruitment.Application)Fail("RECRUITMENT","Заявки не принимаются");
                            group.Applications.RemoveAll(x=>x.ExpiresUnixSeconds<=now||x.CharacterId==actor);
                            if(group.Applications.Count>=settings.MaximumPendingRequests)Fail("REQUEST_LIMIT","Лимит заявок");
                            group.Applications.Add(new S3SocietyConsent{CharacterId=actor,Initiator=actor,ExpiresUnixSeconds=checked(now+settings.ConsentLifetimeSeconds)});break;
                        case S3SocietyAction.ApproveApplication:
                            RequirePermission(group,actor,S3SocietyPermission.Applications);Character(characters,command.TargetId);Eligibility(settings,command.TargetId);
                            if(!group.Applications.Any(x=>x.CharacterId==command.TargetId&&x.Initiator==command.TargetId&&x.ExpiresUnixSeconds>now))Fail("CONSENT","Действующей добровольной заявки нет");
                            Join(state,group,command.TargetId,operation,now,settings);break;
                        case S3SocietyAction.RejectApplication:
                            RequirePermission(group,actor,S3SocietyPermission.Applications);group.Applications.RemoveAll(x=>x.CharacterId==command.TargetId);break;
                        case S3SocietyAction.JoinOpen:
                            if(group.Recruitment!=S3SocietyRecruitment.Open)Fail("RECRUITMENT","Открытый набор выключен");Join(state,group,actor,operation,now,settings);break;
                        case S3SocietyAction.TransferLeadership:
                            RequireLeader(group,actor);Member(group,command.TargetId);group.LeaderId=command.TargetId;break;
                        case S3SocietyAction.Leave:
                            Member(group,actor);if(group.Members.Count==1)Fail("DISSOLVE_REQUIRED","Последний участник выходит через роспуск");
                            if(group.LeaderId==actor){if(command.SuccessorId==actor)Fail("SUCCESSOR","Выберите другого преемника");Member(group,command.SuccessorId);group.LeaderId=command.SuccessorId;}
                            group.Members.RemoveAll(x=>x.CharacterId==actor);S3StorageRules.MembershipChanged(storage,state,actor,now);break;
                        case S3SocietyAction.Kick:
                            RequirePermission(group,actor,S3SocietyPermission.Members);if(command.TargetId==group.LeaderId)Fail("LEADER","Лидера исключить нельзя");Member(group,command.TargetId);
                            group.Members.RemoveAll(x=>x.CharacterId==command.TargetId);S3StorageRules.MembershipChanged(storage,state,command.TargetId,now);break;
                        case S3SocietyAction.Dissolve:
                            RequireLeader(group,actor);
                            if(group.TerritoryIds.Count+group.AttackIds.Count+group.DefenseIds.Count+group.AllianceBattleIds.Count+group.ReservedOperationIds.Count!=0)Fail("OBLIGATIONS","Остались территории, бои, союзное участие или резервы");
                            S3StorageRules.PrepareDissolve(storage,state,group.Id,now);
                            long forfeited=group.TreasuryBalance;group.TreasuryBalance=0;group.PendingRefunds=0;Audit(state,group,actor,Guid.Empty,operation,now,-forfeited,"dissolve-forfeit");
                            var former=group.Members.Select(x=>x.CharacterId).ToArray();group.Dissolved=true;group.DissolvedUnixSeconds=now;group.TreasuryFunding=false;group.Members.Clear();group.Invitations.Clear();group.Applications.Clear();
                            foreach(var id in former)S3StorageRules.MembershipChanged(storage,state,id,now);break;
                        case S3SocietyAction.DefineRank:
                            DefineRank(group,actor,operation,command,settings);break;
                        case S3SocietyAction.AssignRank:
                            RequirePermission(group,actor,S3SocietyPermission.Ranks);var rank=group.Ranks.FirstOrDefault(x=>x.Id==command.RankId);if(rank==null)Fail("RANK","Ранг не найден");
                            NoEscalation(group,actor,rank.Permissions);Member(group,command.TargetId).RankId=rank.Id;break;
                        case S3SocietyAction.Deposit:
                            Member(group,actor);Positive(command.Amount);var depositor=Character(characters,actor);
                            if(depositor.Money<command.Amount||group.TreasuryBalance>checked(TreasuryLimit(group,settings)-command.Amount))Fail("TREASURY","Недостаточно денег либо ёмкости казны");
                            depositor.Money-=command.Amount;group.TreasuryBalance=checked(group.TreasuryBalance+command.Amount);Audit(state,group,actor,group.Id,operation,now,command.Amount,"member-deposit");break;
                        case S3SocietyAction.Withdraw:
                            RequirePermission(group,actor,S3SocietyPermission.TreasuryWithdraw);Positive(command.Amount);var receiver=Character(characters,actor);
                            if(receiver.Money>int.MaxValue-command.Amount)Fail("MONEY_LIMIT","Личный баланс переполнится");
                            Spend(state,group,actor,actor,command.Amount,operation,now,"member-withdraw",settings);receiver.Money+=command.Amount;break;
                        case S3SocietyAction.SetTradeFunding:
                            RequirePermission(group,actor,S3SocietyPermission.TradeFunding);group.TreasuryFunding=command.Enabled;Audit(state,group,actor,group.Id,operation,now,0,command.Enabled?"trade-funding-on":"trade-funding-off");break;
                        case S3SocietyAction.SaveGroupMark:
                        case S3SocietyAction.DeleteGroupMark:
                            RequirePermission(group,actor,S3SocietyPermission.MapMarks);EditMark(group.Marks,actor,operation,command,settings.GroupMarkLimit,command.Action==S3SocietyAction.DeleteGroupMark);break;
                        default:throw new ArgumentOutOfRangeException(nameof(command.Action));
                    }
                    result.Message="Изменение объединения сохранено";break;
            }
            if(group!=null){result.GroupId=group.Id;result.TreasuryBalance=group.TreasuryBalance;result.PendingRefunds=group.PendingRefunds;}
            result.EntityId=command.MarkId==Guid.Empty?operation:command.MarkId;
            return result;
        }
        public static S3SocietyGroup Membership(S3SocietyState state,Guid character)
            =>state.Groups.SingleOrDefault(g=>!g.Dissolved&&g.Members.Any(m=>m.CharacterId==character));
        public static bool HasPermission(S3SocietyGroup group,Guid actor,S3SocietyPermission permission)
        {
            if(group==null||group.Dissolved||!group.Members.Any(x=>x.CharacterId==actor))return false;
            if(group.LeaderId==actor)return true;
            var member=group.Members.Single(x=>x.CharacterId==actor);var rank=group.Ranks.FirstOrDefault(x=>x.Id==member.RankId);
            return rank!=null&&(rank.Permissions&permission)==permission;
        }
        public static int Level(S3SocietyGroup group,S3SocietySettings settings)
            =>Math.Min(settings.MaximumLevel,1+(int)Math.Sqrt(Math.Max(0,group.Experience)/1000d));
        public static int MemberLimit(S3SocietyGroup group,S3SocietySettings settings)
            =>group.Kind==S3SocietyKind.Faction?checked(settings.FactionMemberBase+settings.FactionMemberPerLevel*(Level(group,settings)-1)):checked(settings.SquadMemberBase+settings.SquadMemberPerLevel*(Level(group,settings)-1));
        public static long TreasuryLimit(S3SocietyGroup group,S3SocietySettings settings)
            =>checked((group.Kind==S3SocietyKind.Faction?settings.FactionTreasuryPerLevel:settings.SquadTreasuryPerLevel)*Level(group,settings));
        public static decimal TradeBonusPercent(S3SocietyGroup group,S3SocietySettings settings)=>2m*(Level(group,settings)-1);
        public static decimal RewardBonusPercent(S3SocietyGroup group,S3SocietySettings settings)=>5m*(Level(group,settings)-1);

        public static S3SocietyGroup CheckedSpendByTrade(S3SocietyState state,Guid actor,long amount,Guid operation,long now,S3SocietySettings settings)
        {
            Check(state,settings,actor,operation,now);var group=Membership(state,actor);
            if(group==null||!group.TreasuryFunding)Fail("TRADE_FUNDING","Финансирование покупок текущей группой выключено");
            Spend(state,group,actor,actor,amount,operation,now,"trader-purchase",settings);return group;
        }
        public static void SpendTreasury(S3SocietyState state,Guid groupId,Guid actor,long amount,Guid operation,long now,string reason,S3SocietySettings settings)
        {
            Check(state,settings,actor,operation,now);var group=RequireGroup(state,groupId);RequirePermission(group,actor,S3SocietyPermission.TreasuryServices);
            Spend(state,group,actor,Guid.Empty,amount,operation,now,reason,settings);
        }
        // Только авторитетные события сервера. Доход и возврат намеренно имеют разные правила переполнения.
        public static long CreditIncome(S3SocietyState state,Guid groupId,long amount,Guid source,Guid operation,long now,string reason,S3SocietySettings settings)
        {
            Check(state,settings,source,operation,now);Positive(amount);var group=RequireGroup(state,groupId);DrainRefunds(state,group,source,operation,now,settings);
            long accepted=Math.Min(amount,Math.Max(0,TreasuryLimit(group,settings)-group.TreasuryBalance));group.TreasuryBalance=checked(group.TreasuryBalance+accepted);
            Audit(state,group,source,group.Id,operation,now,accepted,reason);return accepted;
        }
        public static void CreditRefund(S3SocietyState state,Guid groupId,long amount,Guid source,Guid operation,long now,string reason,S3SocietySettings settings)
        {
            Check(state,settings,source,operation,now);Positive(amount);var group=RequireGroup(state,groupId);group.PendingRefunds=checked(group.PendingRefunds+amount);
            Audit(state,group,source,group.Id,operation,now,0,"refund-pending:"+reason);DrainRefunds(state,group,source,operation,now,settings);
        }
        public static void AwardExperience(S3SocietyState state,Guid character,long baseExperience,Guid operation,long now,S3SocietySettings settings)
        {
            Check(state,settings,character,operation,now);Positive(baseExperience);var group=Membership(state,character);if(group==null)return;
            AwardGroupExperience(state,group.Id,baseExperience,operation,now,settings);
        }
        public static void AwardGroupExperience(S3SocietyState state,Guid groupId,long baseExperience,Guid operation,long now,S3SocietySettings settings)
        {
            Check(state,settings,groupId,operation,now);Positive(baseExperience);var group=RequireGroup(state,groupId);
            long amount=checked((long)decimal.Round(baseExperience*(100m+RewardBonusPercent(group,settings))/100m,0,MidpointRounding.AwayFromZero));
            group.Experience=checked(group.Experience+amount);DrainRefunds(state,group,groupId,operation,now,settings);
        }
        public static S3SocietyDocument ShowDocuments(S3SocietyState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid target,S3SocietySettings settings)
        {
            if(state.ServerId!=settings.ServerId)Fail("WORLD","Другой мир");Eligibility(settings,actor);Eligibility(settings,target);
            var viewer=Character(characters,actor);var owner=Character(characters,target);Conscious(viewer);
            if(DistanceSquared(viewer.X,viewer.Y,viewer.Z,owner.X,owner.Y,owner.Z)>settings.DocumentsDistance*settings.DocumentsDistance)Fail("DISTANCE","Документы показываются только вблизи");
            return Document(owner);
        }
        public static List<S3SocietyDocument> ContactDocuments(S3SocietyState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,S3SocietySettings settings)
        {
            if(state.ServerId!=settings.ServerId)Fail("WORLD","Другой мир");Eligibility(settings,actor);var result=new List<S3SocietyDocument>();
            foreach(var contact in state.Contacts.Where(x=>x.First==actor||x.Second==actor))
            {
                Guid target=contact.First==actor?contact.Second:contact.First;Eligibility(settings,target);result.Add(Document(Character(characters,target)));
            }
            return result;
        }
        public static S3SocietyNavigation ProjectNavigation(S3SocietyState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,IDictionary<Guid,long> connectedPositionTimes,long now)
        {
            var result=new S3SocietyNavigation();var notes=state.PersonalNotes.SingleOrDefault(x=>x.OwnerId==actor);
            if(notes!=null){result.PersonalNotes=notes.Notes.Select(x=>x.Copy()).ToList();result.DiscoveredAreas=new List<string>(notes.DiscoveredAreas);}
            var group=Membership(state,actor);if(group==null)return result;result.GroupId=group.Id;result.GroupMarks=group.Marks.Select(x=>x.Copy()).ToList();
            foreach(var member in group.Members)
            {
                ExpeditionState character;long observed;
                if(!connectedPositionTimes.TryGetValue(member.CharacterId,out observed)||observed>now||now-observed>=3||!characters.TryGetValue(member.CharacterId,out character)||character.Vitals.Life==S2LifeState.Dead)continue;
                result.Members.Add(new S3SocietyPosition{PublicId=character.PublicCharacterId,Callsign=character.Identity.Callsign,X=character.X,Y=character.Y,Z=character.Z,ObservedUnixSeconds=observed});
            }
            return result;
        }
        public static void DiscoverArea(S3SocietyState state,Guid actor,string areaId)
        {
            if(actor==Guid.Empty||string.IsNullOrWhiteSpace(areaId)||areaId.Length>100)Fail("AREA","Некорректная область");
            var notes=Notes(state,actor);if(!notes.DiscoveredAreas.Contains(areaId))notes.DiscoveredAreas.Add(areaId);
        }
        public static S3SocietyEligibility Eligibility(S3SocietySettings settings,Guid actor)
        {
            S3SocietyEligibility value;if(actor==Guid.Empty||!settings.Eligibility.TryGetValue(actor,out value)||value==null||value.ServerId!=settings.ServerId)Fail("WORLD","Персонаж отсутствует в текущем мире");
            return settings.Eligibility[actor];
        }
        internal static ExpeditionState Character(IDictionary<Guid,ExpeditionState> characters,Guid actor)
        {
            ExpeditionState character;if(characters==null||!characters.TryGetValue(actor,out character)||character==null||character.CharacterId!=actor)Fail("CHARACTER","Сервер не загрузил персонажа");return characters[actor];
        }
        internal static S3SocietyGroup RequireGroup(S3SocietyState state,Guid id)
        {
            var group=state.Groups.SingleOrDefault(g=>g.Id==id&&!g.Dissolved);if(group==null)Fail("GROUP","Объединение отсутствует");return group;
        }
        internal static void RequirePermission(S3SocietyGroup group,Guid actor,S3SocietyPermission permission)
        {if(!HasPermission(group,actor,permission))Fail("PERMISSION","Нет действующего права объединения");}
        internal static void Conscious(ExpeditionState character)
        {if(character.Vitals.Life!=S2LifeState.Conscious||character.Health<=0)Fail("LIFE","Действие требует сознания");}
        internal static double DistanceSquared(float x,float y,float z,float a,float b,float c)
        {double dx=(double)x-a,dy=(double)y-b,dz=(double)z-c;return dx*dx+dy*dy+dz*dz;}
        internal static void Fail(string code,string message)=>throw new InvalidOperationException("S3_"+code+": "+message);
        static void Positive(long value){if(value<=0)Fail("AMOUNT","Сумма должна быть положительной");}
        static void Check(S3SocietyState state,S3SocietySettings settings,Guid actor,Guid operation,long now)
        {
            if(settings==null)throw new ArgumentNullException(nameof(settings));settings.Validate();
            if(state==null||state.Format!=1||state.ServerId!=settings.ServerId||actor==Guid.Empty||operation==Guid.Empty||now<=0||now>253402293719)Fail("CONTEXT","Некорректный мир, участник, операция или время");
        }
        static S3SocietyGroup Create(S3SocietyState state,S3StorageState storage,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid operation,long now,S3SocietyCommand command,S3SocietySettings settings)
        {
            RequireNoMembership(state,actor);ValidateNames(state,command.Name,command.Tag,Guid.Empty);if(!Enum.IsDefined(typeof(S3SocietyKind),command.Kind))Fail("KIND","Неизвестный тип объединения");
            Guid id=command.GroupId==Guid.Empty?operation:command.GroupId;if(state.Groups.Any(g=>g.Id==id))Fail("GROUP_ID","ID уже использован");
            var eligibility=Eligibility(settings,actor);var character=Character(characters,actor);int price;
            if(command.Kind==S3SocietyKind.Faction)
            {
                if(eligibility.Level<settings.FactionCreationLevel||eligibility.RegistrarReputation<settings.FactionCreationReputation)Fail("CREATION_REQUIREMENTS","Не достигнут уровень или репутация регистратора");price=settings.FactionCreationPrice;
            }
            else
            {
                if(eligibility.PlayedSeconds<settings.SquadPlayedSeconds||settings.SquadRequiresIntroductoryChain&&!eligibility.IntroductoryChainCompleted||character.Money<settings.SquadMinimumBalance)Fail("CREATION_REQUIREMENTS","Нужны время игры, вводная цепочка и минимальный баланс до платы");price=settings.SquadCreationPrice;
            }
            if(character.Money<price)Fail("FUNDS","Не хватает денег на создание");
            var rankId=S1InventoryCatalog.DeterministicId(id,"s3-initial-rank");
            var group=new S3SocietyGroup{Id=id,LeaderId=actor,InitialRankId=rankId,Kind=command.Kind,Name=command.Name,Tag=command.Tag,CreatedUnixSeconds=now};
            group.Ranks.Add(new S3SocietyRank{Id=rankId});group.Members.Add(new S3SocietyMember{CharacterId=actor,RankId=rankId,MembershipId=S1InventoryCatalog.DeterministicId(operation,"s3-membership:"+actor.ToString("D")),JoinedUnixSeconds=now});
            character.Money-=price;state.Groups.Add(group);S3StorageRules.CreateGroupBunker(storage,group,now,settings);Audit(state,group,actor,id,operation,now,0,"group-created");return group;
        }
        static void ValidateNames(S3SocietyState state,string name,string tag,Guid except)
        {
            new S2Identity{Callsign=name}.Validate();new S2Identity{Callsign=tag}.Validate();
            if(state.Groups.Any(g=>!g.Dissolved&&g.Id!=except&&(string.Equals(g.Name,name,StringComparison.OrdinalIgnoreCase)||string.Equals(g.Tag,tag,StringComparison.OrdinalIgnoreCase))))Fail("GROUP_NAME","Имя или тег уже заняты в мире");
        }
        static void Join(S3SocietyState state,S3SocietyGroup group,Guid target,Guid operation,long now,S3SocietySettings settings)
        {
            RequireNoMembership(state,target);if(group.Members.Count>=MemberLimit(group,settings))Fail("MEMBER_LIMIT","Достигнут текущий лимит состава");
            group.Members.Add(new S3SocietyMember{CharacterId=target,RankId=group.InitialRankId,MembershipId=S1InventoryCatalog.DeterministicId(operation,"s3-membership:"+target.ToString("D")),JoinedUnixSeconds=now});
            foreach(var other in state.Groups){other.Applications.RemoveAll(x=>x.CharacterId==target);other.Invitations.RemoveAll(x=>x.CharacterId==target);}
        }
        static void RequireNoMembership(S3SocietyState state,Guid actor){if(Membership(state,actor)!=null)Fail("MEMBERSHIP","Персонаж уже состоит в объединении");}
        static S3SocietyMember Member(S3SocietyGroup group,Guid actor)
        {var member=group.Members.SingleOrDefault(m=>m.CharacterId==actor);if(member==null||group.Dissolved)Fail("MEMBERSHIP","Нет текущего членства");return member;}
        static void RequireLeader(S3SocietyGroup group,Guid actor)
        {Member(group,actor);if(group.LeaderId!=actor)Fail("LEADER","Действие доступно только лидеру");}
        static S3SocietyPermission Permissions(S3SocietyGroup group,Guid actor)
        {var member=Member(group,actor);return group.LeaderId==actor?S3SocietyPermission.All:group.Ranks.Single(r=>r.Id==member.RankId).Permissions;}
        static void NoEscalation(S3SocietyGroup group,Guid actor,S3SocietyPermission permissions)
        {if((permissions&~S3SocietyPermission.All)!=0||(permissions&~Permissions(group,actor))!=0)Fail("RANK_ESCALATION","Нельзя выдавать отсутствующие у выдающего полномочия");}
        static void DefineRank(S3SocietyGroup group,Guid actor,Guid operation,S3SocietyCommand command,S3SocietySettings settings)
        {
            RequirePermission(group,actor,S3SocietyPermission.Ranks);NoEscalation(group,actor,command.Permissions);new S2Identity{Callsign=command.Name}.Validate();
            Guid id=command.RankId==Guid.Empty?operation:command.RankId;var rank=group.Ranks.SingleOrDefault(x=>x.Id==id);
            if(id==group.InitialRankId&&command.Permissions!=S3SocietyPermission.None)Fail("INITIAL_RANK","Первоначальный ранг не имеет управляющих прав");
            if(rank==null){if(group.Ranks.Count>=settings.MaximumRanks)Fail("RANK_LIMIT","Лимит рангов");rank=new S3SocietyRank{Id=id};group.Ranks.Add(rank);}
            else NoEscalation(group,actor,rank.Permissions);
            rank.Name=command.Name;rank.Permissions=command.Permissions;
        }
        static void Spend(S3SocietyState state,S3SocietyGroup group,Guid actor,Guid recipient,long amount,Guid operation,long now,string reason,S3SocietySettings settings)
        {
            Positive(amount);if(string.IsNullOrWhiteSpace(reason)||reason.Length>150)Fail("REASON","Не указано основание движения");
            if(group.TreasuryBalance<amount)Fail("TREASURY_FUNDS","Недостаточно денег в казне");group.TreasuryBalance-=amount;Audit(state,group,actor,recipient,operation,now,-amount,reason);DrainRefunds(state,group,actor,operation,now,settings);
        }
        static void DrainRefunds(S3SocietyState state,S3SocietyGroup group,Guid actor,Guid operation,long now,S3SocietySettings settings)
        {
            long accepted=Math.Min(group.PendingRefunds,Math.Max(0,TreasuryLimit(group,settings)-group.TreasuryBalance));if(accepted<=0)return;
            group.PendingRefunds-=accepted;group.TreasuryBalance=checked(group.TreasuryBalance+accepted);Audit(state,group,actor,group.Id,operation,now,accepted,"pending-refund-released");
        }
        static void Audit(S3SocietyState state,S3SocietyGroup group,Guid actor,Guid recipient,Guid operation,long now,long delta,string reason)
        {state.Audit.Add(new S3SocietyAudit{OperationId=operation,GroupId=group.Id,ActorId=actor,RecipientId=recipient,UnixSeconds=now,Delta=delta,BalanceAfter=group.TreasuryBalance,PendingAfter=group.PendingRefunds,Reason=reason});}
        static void Contacts(S3SocietyState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,long now,S3SocietyCommand command,S3SocietySettings settings)
        {
            Guid target=command.TargetId;if(target==actor)Fail("CONTACT","Нельзя обменяться контактами с собой");Eligibility(settings,target);var other=Character(characters,target);var own=Character(characters,actor);
            bool linked=state.Contacts.Any(x=>x.First==actor&&x.Second==target||x.First==target&&x.Second==actor);
            if(command.Action==S3SocietyAction.RemoveContact){state.Contacts.RemoveAll(x=>x.First==actor&&x.Second==target||x.First==target&&x.Second==actor);return;}
            Conscious(own);Conscious(other);if(DistanceSquared(own.X,own.Y,own.Z,other.X,other.Y,other.Z)>settings.DocumentsDistance*settings.DocumentsDistance)Fail("DISTANCE","Обмен контактами требует близости");
            state.ContactRequests.RemoveAll(x=>x.ExpiresUnixSeconds<=now);
            if(command.Action==S3SocietyAction.RequestContact)
            {
                if(linked)Fail("CONTACT","Контакт уже сохранён");state.ContactRequests.RemoveAll(x=>x.Sender==actor&&x.Recipient==target);
                if(state.ContactRequests.Count(x=>x.Sender==actor||x.Recipient==actor)>=settings.MaximumPendingRequests)Fail("REQUEST_LIMIT","Лимит запросов обмена");
                state.ContactRequests.Add(new S3SocietyContactRequest{Sender=actor,Recipient=target,ExpiresUnixSeconds=checked(now+settings.ConsentLifetimeSeconds)});return;
            }
            if(!state.ContactRequests.Any(x=>x.Sender==target&&x.Recipient==actor&&x.ExpiresUnixSeconds>now))Fail("CONSENT","Встречного согласия нет");
            if(!linked)state.Contacts.Add(new S3SocietyContact{First=actor,Second=target});state.ContactRequests.RemoveAll(x=>x.Sender==actor&&x.Recipient==target||x.Sender==target&&x.Recipient==actor);
        }
        static S3SocietyDocument Document(ExpeditionState character)=>new S3SocietyDocument{PublicId=character.PublicCharacterId,Callsign=character.Identity.Callsign,Biography=character.Identity.Biography};
        static S3SocietyPersonalNotes Notes(S3SocietyState state,Guid actor)
        {var notes=state.PersonalNotes.SingleOrDefault(x=>x.OwnerId==actor);if(notes==null){notes=new S3SocietyPersonalNotes{OwnerId=actor};state.PersonalNotes.Add(notes);}return notes;}
        static void PersonalNote(S3SocietyState state,Guid actor,Guid operation,S3SocietyCommand command,S3SocietySettings settings)
        {EditMark(Notes(state,actor).Notes,actor,operation,command,settings.PersonalNoteLimit,command.Action==S3SocietyAction.DeletePersonalNote);}
        static void EditMark(List<S3SocietyMark> marks,Guid actor,Guid operation,S3SocietyCommand command,int limit,bool delete)
        {
            Guid id=command.MarkId==Guid.Empty?operation:command.MarkId;var mark=marks.SingleOrDefault(x=>x.Id==id);
            if(delete){if(mark==null)Fail("MARK","Метка не найдена");marks.Remove(mark);return;}
            if(command.Text==null||command.Text.Length>200||command.Text.Any(char.IsControl))Fail("MARK_TEXT","Некорректный текст метки");ExpeditionState.Point(command.X,command.Y,command.Z);
            if(mark==null){if(marks.Count>=limit)Fail("MARK_LIMIT","Лимит меток");mark=new S3SocietyMark{Id=id,AuthorId=actor};marks.Add(mark);}
            if(command.Destination)foreach(var other in marks)other.Destination=false;
            mark.Text=command.Text;mark.X=command.X;mark.Y=command.Y;mark.Z=command.Z;mark.Destination=command.Destination;
        }
    }
}
