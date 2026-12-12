using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        Guid S4TerritoryTrader(Guid territory)=>S1InventoryCatalog.DeterministicId(territory,"s4-territory-trader");
        static string S4TerritorySpawn(Guid territory)=>"territory-"+territory.ToString("N");
        bool S4TerritoryTraderVisible(S3Realm realm,S3NpcTrader trader,Guid actor)
        {
            var group=S3SocietyRules.Membership(realm.Society,actor);
            return group!=null&&realm.Territories.Territories.Any(t=>t.OwnerGroupId==group.Id&&t.Definition.Benefits.NpcEnabled&&S4TerritoryTrader(t.Definition.Id)==trader.Id);
        }

        void ApplyS4MainTraderAssignment(S3Work work,JObject args)
        {
            RequireS4Args(args,"group","trader","revision","reason");RequireS4WorldEdit(work,args);StageS4TerritoryBoundary(work);
            Guid groupId=S3Id(args,"group"),traderId=S3Id(args,"trader",true);
            var group=work.Realm.Society.Groups.SingleOrDefault(g=>g.Id==groupId&&!g.Dissolved)??throw new InvalidOperationException("Объединение отсутствует");
            if(traderId!=Guid.Empty)
            {
                if(!work.Realm.Economy.Traders.Any(t=>t.Id==traderId&&t.StockOwnerId==Guid.Empty))throw new InvalidOperationException("Выберите существующий основной каталог NPC");
                if(work.Realm.Society.Groups.Any(g=>!g.Dissolved&&g.Id!=groupId&&g.MainTraderId==traderId))throw new InvalidOperationException("Основной NPC уже назначен другому объединению");
            }
            Guid before=group.MainTraderId;group.MainTraderId=traderId;ApplyS4TerritoryServices(work.Realm,work.Now);
            RecordS4WorldEdit(work,args,"territory-main-trader",new JObject{["group"]=groupId.ToString("D"),["before"]=before.ToString("D"),["after"]=traderId.ToString("D")});
            work.Message=traderId==Guid.Empty?"Назначение основного NPC снято":"Основной NPC назначен; территориальные точки используют его каталог и остатки";
        }

        void ApplyS4TerritoryServices(S3Realm realm,long now)
        {
            if(realm.Territories==null)return;
            foreach(var trader in realm.Economy.Traders.Where(t=>t.StockOwnerId==Guid.Empty))trader.TerritoryRestockBonusPercent=0;
            var assigned=realm.Society.Groups.Where(g=>!g.Dissolved&&g.MainTraderId!=Guid.Empty).ToArray();
            if(assigned.Select(g=>g.MainTraderId).Distinct().Count()!=assigned.Length)throw new InvalidOperationException("S4_MAIN_TRADER_ASSIGNMENT_CONFLICT");
            foreach(var group in assigned)
            {
                var main=realm.Economy.Traders.SingleOrDefault(t=>t.Id==group.MainTraderId&&t.StockOwnerId==Guid.Empty);
                if(main==null)continue; // Назначение не создаёт пустой каталог или запас по умолчанию.
                main.TerritoryRestockBonusPercent=realm.Territories.Territories.Where(t=>t.OwnerGroupId==group.Id&&t.Definition.Benefits.SupplyEnabled)
                    .Aggregate(0m,(sum,t)=>checked(sum+t.Definition.Benefits.SupplyBonusPercent));
            }
            foreach(var territory in realm.Territories.Territories)
            {
                Guid id=S4TerritoryTrader(territory.Definition.Id);
                var alias=realm.Economy.Traders.SingleOrDefault(t=>t.Id==id);
                var group=realm.Society.Groups.SingleOrDefault(g=>g.Id==territory.OwnerGroupId&&!g.Dissolved);
                var main=group==null?null:realm.Economy.Traders.SingleOrDefault(t=>t.Id==group.MainTraderId&&t.StockOwnerId==Guid.Empty);
                bool enabled=territory.Definition.Benefits.NpcEnabled&&main!=null;
                if(!enabled)
                {
                    if(alias!=null)
                    {
                        if(alias.StockOwnerId==Guid.Empty||alias.Stocks.Count!=0)throw new InvalidOperationException("S4_TERRITORY_TRADER_NAMESPACE_COLLISION");
                        realm.Economy.Traders.Remove(alias);
                    }
                    continue;
                }
                if(alias==null)
                {
                    string name=territory.Definition.Name;name=name.Length>96?name.Substring(0,96):name;
                    S3Economy.AddTrader(realm.Economy,id,name,now,main.Id);
                }
                else
                {
                    if(alias.StockOwnerId==Guid.Empty||alias.Stocks.Count!=0)throw new InvalidOperationException("S4_TERRITORY_TRADER_NAMESPACE_COLLISION");
                    alias.StockOwnerId=main.Id;
                }
            }
            // S3Economy.Maintain усиливает только нижний запас; верхний уменьшает базовым шагом.
        }

        S3TradeAccess ApplyS4TerritoryTradeAccess(S3Work work,Guid trader,S3TradeAccess access)
        {
            var territory=work.Realm.Territories.Territories.SingleOrDefault(t=>S4TerritoryTrader(t.Definition.Id)==trader);
            if(territory==null)return access;
            var character=work.Characters[work.Actor];var group=S3SocietyRules.Membership(work.Realm.Society,work.Actor);
            var main=group==null?null:work.Realm.Economy.Traders.SingleOrDefault(t=>t.Id==group.MainTraderId&&t.StockOwnerId==Guid.Empty);
            bool fighting=work.Realm.Territories.Battles.Any(b=>b.TerritoryId==territory.Definition.Id&&
                (b.Status==S4TerritoryBattleStatus.Running||b.Status==S4TerritoryBattleStatus.Suspended));
            bool personal=character.Vitals.Life==S2LifeState.Conscious&&!character.Vitals.Sleeping;
            bool nearby=Near(character,new Vector3((float)territory.Definition.X,(float)territory.Definition.Y,(float)territory.Definition.Z),3);
            access.Allowed=territory.Definition.Benefits.NpcEnabled&&group!=null&&group.Id==territory.OwnerGroupId&&main!=null&&personal&&nearby&&!fighting;
            access.AccessRevision+="|s4:"+territory.OwnerGroupId.ToString("N")+":"+(main?.Id.ToString("N")??"")+":"+fighting;
            return access;
        }

        void AddS4TerritorySpawnDefinitions(S3Realm realm,S3SpawnSettings settings)
        {
            foreach(var t in realm.Territories.Territories.Where(t=>t.Definition.Benefits.SpawnEnabled&&t.OwnerGroupId!=Guid.Empty))
            {
                string name=t.Definition.Name;name=name.Length>96?name.Substring(0,96):name;
                settings.Points.Add(new S3SpawnPoint{Id=S4TerritorySpawn(t.Definition.Id),Name=name,TerritoryId=t.Definition.Id,
                    X=(float)t.Definition.X,Y=(float)t.Definition.Y,Z=(float)t.Definition.Z,
                    OutsideX=(float)t.Definition.X,OutsideY=(float)t.Definition.Y,OutsideZ=(float)t.Definition.Z,
                    Alternatives=new List<S3SpawnClause>{new S3SpawnClause{RequireMembership=true,RequiredGroupId=t.OwnerGroupId}}});
            }
        }
        void AddS4TerritorySpawnAccess(S3Realm realm,Guid actor,S3SpawnAccess access)
        {
            var group=S3SocietyRules.Membership(realm.Society,actor);if(group==null)return;
            foreach(var territory in realm.Territories.Territories.Where(t=>t.OwnerGroupId==group.Id&&t.Definition.Benefits.SpawnEnabled))
            {
                bool fighting=realm.Territories.Battles.Any(b=>b.TerritoryId==territory.Definition.Id&&
                    (b.Status==S4TerritoryBattleStatus.Running||b.Status==S4TerritoryBattleStatus.Suspended));
                if(!fighting)access.AvailableTerritories.Add(territory.Definition.Id);
            }
            // ResolveSelection и ReserveS3Point штатно повторяют право/ownership, NLR, занятость и поддержку пола.
        }
        void ApplyS4PersonalSpawnRights(S3Work work,IEnumerable<Guid> rightIds)
        {
            foreach(var id in rightIds)
            {
                var right=work.Realm.Territories.RewardRights.Single(r=>r.Id==id);
                foreach(var grant in right.Reward.Access)
                {
                    if(!S3ProgressRules.TryReadSpawnGrant(grant,out var group,out var kind,out var definition))continue;
                    if(group)throw new InvalidOperationException("S4_PERSONAL_REWARD_CANNOT_GRANT_GROUP_SPAWN");
                    var character=work.Characters[right.CharacterId];var settings=SpawnSettings(work.Realm,right.CharacterId,work.Characters);
                    var access=SpawnAccess(work.Realm,right.CharacterId,character);access.CanGrantRights=true;
                    S3SpawnRules.GrantReward(work.Realm.Spawn,right.CharacterId,right.DeliveryOperationId,work.Now,right.GrantedUnixMilliseconds/1000,
                        right.Id,kind,definition,grant.DurationSeconds,access,settings);
                }
            }
        }
    }
}
