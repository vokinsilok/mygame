using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
namespace DevGame.S1
{
    [Serializable] public sealed class S4WorldResourceItem
    {public Guid Id;public S1ItemTemplate Template;public int Quantity;public bool Contaminated;}
    [Serializable] public sealed class S4WorldResourceStock
    {public Guid Id;public string Anchor;public long Revision=1,Cycle;public List<S4WorldResourceItem> Items=new List<S4WorldResourceItem>();}
    [Serializable] public sealed class S4WorldResourceState
    {public int Format=1;public Guid World,FactoryOperation,AuthorizationOperation;public string Signature;public long AdoptedWorkingMilliseconds,LastWorkingMilliseconds;public List<S4WorldResourceStock> Sources=new List<S4WorldResourceStock>();}
    public static class S4WorldResourceRules
    {
        public const long RefillMilliseconds=1800000;
        public const int SearchDelaySeconds=2,SearchSeconds=5,WaterSeconds=5;
        // Один roll на свободное место: 10% пусто, 35% ткань(2), 30% металл(2), 5% ремкомплект(1), 15% пища(1), 5% вода(1).
        // Это начальный игровой профиль, не цена/случайный client payload. Просроченные интервалы не накапливают batches.
        public static S4WorldResourceState Create(S4WorldResourceContent content,long clock,Guid authorizationOperation)
        {
            if(clock<0||authorizationOperation==Guid.Empty)throw new InvalidOperationException("S4_RESOURCE_CLOCK");
            var s=new S4WorldResourceState{World=content.World,Signature=content.Signature,AuthorizationOperation=authorizationOperation,FactoryOperation=S1InventoryCatalog.DeterministicId(content.World,"s4-resource-factory:"+content.Signature),AdoptedWorkingMilliseconds=clock,LastWorkingMilliseconds=clock};
            foreach(var d in content.Sources){var stock=new S4WorldResourceStock{Id=d.Id,Anchor=d.Anchor};Fill(s,stock,d,0);s.Sources.Add(stock);}Validate(s,content);return s;
        }
        public static void Validate(S4WorldResourceState state,S4WorldResourceContent content)
        {
            if(state==null||state.Format!=1||state.World!=content.World||state.AuthorizationOperation==Guid.Empty||state.Signature!=content.Signature||state.FactoryOperation!=S1InventoryCatalog.DeterministicId(content.World,"s4-resource-factory:"+content.Signature)||
                state.AdoptedWorkingMilliseconds<0||state.LastWorkingMilliseconds<state.AdoptedWorkingMilliseconds||state.Sources==null||state.Sources.Count!=51||state.Sources.Select(s=>s?.Id).Distinct().Count()!=51)throw new InvalidOperationException("S4_RESOURCE_STATE_OR_CONTENT_MIGRATION_REQUIRED");
            var ids=new HashSet<Guid>();foreach(var s in state.Sources)
            {
                var d=content.Find(s.Id);
                if(s.Anchor!=d.Anchor||s.Revision<1||s.Cycle<0||s.Cycle>(state.LastWorkingMilliseconds-state.AdoptedWorkingMilliseconds)/RefillMilliseconds||s.Items==null||s.Items.Count>d.Capacity)throw new InvalidOperationException("S4_RESOURCE_STOCK");
                foreach(var item in s.Items)if(item==null||item.Id==Guid.Empty||!ids.Add(item.Id)||!Allowed(item.Template)||item.Quantity<1||item.Quantity>2||
                    d.Water&&(item.Template!=S1ItemTemplate.Water||item.Quantity!=1)||item.Contaminated!=(item.Template==S1ItemTemplate.Food||item.Template==S1ItemTemplate.Water))throw new InvalidOperationException("S4_RESOURCE_ITEM");
            }
        }
        public static bool Advance(S4WorldResourceState state,S4WorldResourceContent content,long clock)
        {
            Validate(state,content);if(clock<state.LastWorkingMilliseconds)throw new InvalidOperationException("S4_RESOURCE_CLOCK_REGRESSION");
            long cycle=(clock-state.AdoptedWorkingMilliseconds)/RefillMilliseconds;bool changed=false;
            foreach(var source in state.Sources)
            {if(cycle<=source.Cycle)continue;Fill(state,source,content.Find(source.Id),cycle);source.Cycle=cycle;source.Revision=checked(source.Revision+1);changed=true;}
            if(changed)state.LastWorkingMilliseconds=clock;Validate(state,content);return changed;
        }
        static void Fill(S4WorldResourceState state,S4WorldResourceStock stock,S4WorldResourceDefinition definition,long cycle)
        {
            int room=definition.Capacity-stock.Items.Count;
            for(int i=0;i<room;i++)
            {
                var seed=S1InventoryCatalog.DeterministicId(state.AuthorizationOperation,"s4-source-roll:"+state.World.ToString("D")+":"+definition.Anchor+":"+cycle.ToString(CultureInfo.InvariantCulture)+":"+i.ToString(CultureInfo.InvariantCulture));var bytes=seed.ToByteArray();int roll=(bytes[0]*256+bytes[1])%100;
                if(!definition.Water&&roll<10)continue;
                var type=definition.Water?S1ItemTemplate.Water:roll<45?S1ItemTemplate.Cloth:roll<75?S1ItemTemplate.Metal:roll<80?S1ItemTemplate.RepairKit:roll<95?S1ItemTemplate.Food:S1ItemTemplate.Water;
                stock.Items.Add(new S4WorldResourceItem{Id=S1InventoryCatalog.DeterministicId(state.World,"s4-source-item:"+definition.Anchor+":"+cycle.ToString(CultureInfo.InvariantCulture)+":"+i.ToString(CultureInfo.InvariantCulture)),Template=type,
                    Quantity=type==S1ItemTemplate.Cloth||type==S1ItemTemplate.Metal?2:1,Contaminated=type==S1ItemTemplate.Food||type==S1ItemTemplate.Water});
            }
        }
        public static ExpeditionState Take(S4WorldResourceState state,S4WorldResourceContent content,Guid source,long expected,Guid item,ExpeditionState actor)
        {
            Validate(state,content);var stock=state.Sources.Single(s=>s.Id==source);if(stock.Revision!=expected)throw new InvalidOperationException("Запас изменился. Обновите окно");
            var row=stock.Items.SingleOrDefault(i=>i.Id==item)??throw new InvalidOperationException("Предмет уже забрали");
            var next=row.Template==S1ItemTemplate.Food||row.Template==S1ItemTemplate.Water?S2Rules.ProposeGatherNutrition(actor,row.Template,row.Id,row.Quantity,row.Contaminated):S2Rules.ProposeGather(actor,row.Template,row.Id,row.Quantity);
            stock.Items.Remove(row);stock.Revision=checked(stock.Revision+1);Validate(state,content);return next;
        }
        static bool Allowed(S1ItemTemplate t)=>t==S1ItemTemplate.Cloth||t==S1ItemTemplate.Metal||t==S1ItemTemplate.RepairKit||t==S1ItemTemplate.Food||t==S1ItemTemplate.Water;
        public static string ItemName(S1ItemTemplate t)=>t==S1ItemTemplate.Cloth?"Ткань":t==S1ItemTemplate.Metal?"Металл":t==S1ItemTemplate.RepairKit?"Ремкомплект":t==S1ItemTemplate.Food?"Пища":t==S1ItemTemplate.Water?"Вода":"Предмет";
    }
}
