using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace DevGame.S1
{
    // Модуль не выполняет I/O. Вызывающий код передаёт глубокие копии агрегатов,
    // сохраняет их одной транзакцией с receipt OperationId и лишь затем подтверждает действие.
    [Serializable]
    public sealed class S3EconomySettings
    {
        public decimal TransferFeePercent=1;
        public int MaintenanceStep=20, MaintenanceSeconds=1800, BoundaryPauseSeconds=900;
        public int MaxTraders=128, MaxCatalogRows=128, MaxBasketUnits=1000;
        public void Validate()
        {
            S3Money.Percent(TransferFeePercent);
            if(MaintenanceStep<1||MaintenanceSeconds<1||BoundaryPauseSeconds<1||MaxTraders<1||MaxTraders>1024||MaxCatalogRows<1||MaxCatalogRows>1024||MaxBasketUnits<1||MaxBasketUnits>10000)
                throw new InvalidDataException("S3_ECONOMY_SETTINGS");
        }
    }
    [Serializable]
    public sealed class S3NpcCatalogRow
    {
        public string Id;
        public int Order, Revision=1;
        public S1ItemTemplate Template;
        public bool SellToPlayer=true, BuyFromPlayer=true, AcceptDestroyed;
        public bool? DynamicPricing;
        public int PhysicalMinimum, Target=100, PhysicalMaximum=200, PriceMinimumStock, PriceMaximumStock=200;
        public decimal SellMinimum, SellMaximum, BuyMinimum, BuyMaximum;
        public void Validate()
        {
            if(string.IsNullOrEmpty(Id)||Id.Length>64||Revision<1||PhysicalMinimum<0||PhysicalMinimum>=Target||Target>=PhysicalMaximum||PhysicalMaximum>1000000||PriceMinimumStock<0||PriceMaximumStock<=PriceMinimumStock||SellMinimum<0||SellMaximum<SellMinimum||BuyMinimum<0||BuyMaximum<BuyMinimum)
                throw new InvalidDataException("S3_NPC_CATALOG");
            S1InventoryCatalog.UnitGrams(Template);
            if(SellToPlayer&&(Template==S1ItemTemplate.Battery||Template==S1ItemTemplate.Artifact||Template==S1ItemTemplate.M700FixedMagazine))
                throw new InvalidDataException("Для выдачи этой позиции необходим каталог полной сборки");
        }
    }
    [Serializable]
    public sealed class S3NpcStock
    {
        public string CatalogId;
        public int Quantity;
        public long NextMaintenanceUnixSeconds, ClosedUntilUnixSeconds, Revision=1;
    }
    [Serializable]
    public sealed class S3NpcTrader
    {
        public Guid Id, StockOwnerId;
        public string Name;
        public bool DynamicPricing=true;
        public decimal TerritoryRestockBonusPercent;
        public List<S3NpcStock> Stocks=new List<S3NpcStock>();
    }
    [Serializable]
    public sealed class S3EconomyState
    {
        public string ServerId;
        public int WeaponContentRevision;
        public S3EconomySettings Settings=new S3EconomySettings();
        public List<S3NpcCatalogRow> Catalog=new List<S3NpcCatalogRow>();
        public List<S3NpcTrader> Traders=new List<S3NpcTrader>();
        public void Validate()
        {
            if(string.IsNullOrEmpty(ServerId)||ServerId.Length>128||Settings==null||Catalog==null||Traders==null)throw new InvalidDataException("S3_ECONOMY_STATE");
            Settings.Validate();
            if(Catalog.Count>Settings.MaxCatalogRows||Traders.Count>Settings.MaxTraders||Catalog.Any(x=>x==null)||Traders.Any(x=>x==null)||Catalog.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()!=Catalog.Count||Catalog.Select(x=>x.Template).Distinct().Count()!=Catalog.Count||Traders.Any(x=>x.Id==Guid.Empty)||Traders.Select(x=>x.Id).Distinct().Count()!=Traders.Count)
                throw new InvalidDataException("S3_ECONOMY_LIMITS");
            foreach(var row in Catalog)row.Validate();
            foreach(var trader in Traders)
            {
                if(string.IsNullOrWhiteSpace(trader.Name)||trader.Name.Length>96||trader.TerritoryRestockBonusPercent<0||trader.Stocks==null||trader.Stocks.Any(x=>x==null)||trader.Stocks.Count>Catalog.Count||trader.Stocks.Select(x=>x.CatalogId).Distinct(StringComparer.Ordinal).Count()!=trader.Stocks.Count)throw new InvalidDataException("S3_NPC_TRADER");
                if(trader.StockOwnerId!=Guid.Empty)
                {
                    var owner=Traders.SingleOrDefault(x=>x.Id==trader.StockOwnerId);
                    if(owner==null||owner.Id==trader.Id||owner.StockOwnerId!=Guid.Empty||trader.Stocks.Count!=0)throw new InvalidDataException("S3_NPC_STOCK_OWNER");
                }
                foreach(var stock in trader.Stocks)
                {
                    var row=Catalog.SingleOrDefault(x=>x.Id==stock.CatalogId);
                    if(row==null||stock.Quantity<0||stock.Quantity>row.PhysicalMaximum||stock.Revision<1||stock.NextMaintenanceUnixSeconds<=0||stock.ClosedUntilUnixSeconds<0)throw new InvalidDataException("S3_NPC_STOCK");
                }
            }
        }
    }
    // Только сервер создаёт этот снимок из текущих прав, репутации, членства и казны.
    public sealed class S3TradeAccess
    {
        public bool Allowed;
        public string AccessRevision="";
        public Guid GroupId;
        public decimal GroupBonusPercent, ReputationBonusPercent, SkillBonusPercent;
        public bool TreasuryFundingEnabled, TreasuryFundingAllowed;
        public int TreasuryBalance;
        public decimal BonusPercent=>GroupBonusPercent+ReputationBonusPercent+SkillBonusPercent;
        internal string Stamp()
        {
            if(!Allowed)throw new InvalidOperationException("Нет доступа к торговцу");
            if(AccessRevision==null||AccessRevision.Length>1024||TreasuryBalance<0||((TreasuryFundingEnabled||TreasuryFundingAllowed)&&GroupId==Guid.Empty))throw new InvalidDataException("S3_TRADE_ACCESS");
            return string.Join("|",AccessRevision,GroupId.ToString("D"),S3Money.Text(GroupBonusPercent),S3Money.Text(ReputationBonusPercent),S3Money.Text(SkillBonusPercent),TreasuryFundingEnabled,TreasuryFundingAllowed,TreasuryBalance);
        }
    }
    public sealed class S3PurchaseLine { public string CatalogId; public int Quantity; }
    public sealed class S3TradeLine
    {
        public string CatalogId, Reason="";
        public Guid ItemId;
        public S1ItemTemplate Template;
        public int Quantity, Total;
        public bool Sold;
    }
    public sealed class S3TradeQuote
    {
        public Guid ActorId, TraderId;
        public string Token;
        public int Total;
        public bool UsesTreasury;
        public List<S3TradeLine> Lines=new List<S3TradeLine>();
    }
    public sealed class S3TransferQuote
    {
        public Guid SenderId, RecipientId;
        public string RecipientPublicId, RecipientCallsign, Token;
        public int Amount, Fee, Total;
    }
    public sealed class S3EconomyResult
    {
        public Guid OperationId;
        public string Message;
        public int Total, Fee;
        public bool UsesTreasury;
        public List<Guid> ChangedCharacters=new List<Guid>();
    }
    public static class S3Money
    {
        public static int Round(decimal value)
        {
            if(value<0)throw new ArgumentOutOfRangeException(nameof(value));
            return S3Exact.From(value).Round();
        }
        public static int Fee(int amount,decimal percent){Percent(percent);return Percentage(amount,percent);}
        public static int Percentage(int amount,decimal percent){if(amount<0||percent<0)throw new ArgumentOutOfRangeException(nameof(amount));return (S3Exact.From(amount)*S3Exact.From(percent)/100).Round();}
        public static void Percent(decimal value){if(value<0||value>100)throw new ArgumentOutOfRangeException(nameof(value));}
        internal static string Text(decimal value)=>value.ToString("G29",CultureInfo.InvariantCulture);
        internal static string Hash(string value){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-","").ToLowerInvariant();}
        internal static void Now(long now){if(now<=0||now>253402000000L)throw new ArgumentOutOfRangeException(nameof(now));}
        internal static void Operation(Guid id){if(id==Guid.Empty)throw new ArgumentException("Не задан ID операции");}
        internal static ExpeditionState Character(IDictionary<Guid,ExpeditionState> characters,Guid id,bool conscious=false)
        {
            if(characters==null||id==Guid.Empty||!characters.TryGetValue(id,out var actor)||actor==null||actor.CharacterId!=id)throw new InvalidOperationException("Персонаж не принадлежит этому игровому серверу");
            actor.Validate();if(conscious&&(actor.Vitals.Life!=S2LifeState.Conscious||actor.Health<=0))throw new InvalidOperationException("Персонаж не может действовать");return actor;
        }
        internal static void Confirm(string expected,string actual){if(string.IsNullOrEmpty(expected)||expected!=actual)throw new InvalidOperationException("Условия изменились; требуется новая котировка и подтверждение");}
    }
    // Десятичные параметры и произвольный целый диапазон запаса образуют точную
    // рациональную дробь. Даже деление на3 не смещает границу half-up из-за масштаба decimal.
    internal struct S3Exact
    {
        private readonly BigInteger numerator,denominator;
        private S3Exact(BigInteger n,BigInteger d){if(d.Sign<=0)throw new ArgumentOutOfRangeException(nameof(d));numerator=n;denominator=d;}
        internal static S3Exact From(decimal value)
        {
            int[] bits=decimal.GetBits(value);BigInteger n=(BigInteger)(uint)bits[0]+((BigInteger)(uint)bits[1]<<32)+((BigInteger)(uint)bits[2]<<64);
            if((bits[3]&int.MinValue)!=0)n=-n;return new S3Exact(n,BigInteger.Pow(10,(bits[3]>>16)&255));
        }
        internal S3Exact Nonnegative()=>numerator.Sign<0?From(0):this;
        internal S3Exact Min(S3Exact other)=>numerator*other.denominator<=other.numerator*denominator?this:other;
        internal int Round()
        {
            if(numerator.Sign<0)throw new ArgumentOutOfRangeException(nameof(numerator));
            var whole=BigInteger.DivRem(numerator,denominator,out var remainder);if(remainder*2>=denominator)whole++;return (int)whole;
        }
        public static S3Exact operator +(S3Exact a,S3Exact b)=>new S3Exact(a.numerator*b.denominator+b.numerator*a.denominator,a.denominator*b.denominator);
        public static S3Exact operator -(S3Exact a,S3Exact b)=>new S3Exact(a.numerator*b.denominator-b.numerator*a.denominator,a.denominator*b.denominator);
        public static S3Exact operator *(S3Exact a,S3Exact b)=>new S3Exact(a.numerator*b.numerator,a.denominator*b.denominator);
        public static S3Exact operator /(S3Exact a,int b)=>new S3Exact(a.numerator,a.denominator*b);
    }

    [Serializable]
    public sealed class S3StoredItem
    {
        public Guid Id, ParentId;
        public S1ItemTemplate Template;
        public S1ItemSlot Slot;
        public int Quantity, WaterMl;
        public float H, M, ChargeSeconds;
        public bool Contaminated;
        public S3BoltState BoltState;
        public S3ChamberState ChamberState;
        public string Origin;
        internal static S3StoredItem From(S1InventoryItem i)=>new S3StoredItem{Id=i.Id,ParentId=i.ParentId,Template=i.Template,Slot=i.Slot,Quantity=i.Quantity,WaterMl=i.WaterMl,H=i.H,M=i.M,ChargeSeconds=i.ChargeSeconds,Contaminated=i.Contaminated,BoltState=i.BoltState,ChamberState=i.ChamberState,Origin=i.Origin};
        internal S1InventoryItem ToItem()=>new S1InventoryItem{Id=Id,ParentId=ParentId,Template=Template,Slot=Slot,Quantity=Quantity,WaterMl=WaterMl,H=H,M=M,ChargeSeconds=ChargeSeconds,Contaminated=Contaminated,BoltState=BoltState,ChamberState=ChamberState,Origin=Origin};
        public S3StoredItem Copy()=>(S3StoredItem)MemberwiseClone();
        internal string Stamp()=>string.Join(":",Id,ParentId,(int)Template,(int)Slot,Quantity,WaterMl,H.ToString("R",CultureInfo.InvariantCulture),M.ToString("R",CultureInfo.InvariantCulture),ChargeSeconds.ToString("R",CultureInfo.InvariantCulture),Contaminated,Origin)+((BoltState!=S3BoltState.None||ChamberState!=S3ChamberState.None)?":weapon:"+(int)BoltState+":"+(int)ChamberState:"");
    }
    [Serializable]
    public sealed class S3ItemTree
    {
        public Guid RootId;
        public List<S3StoredItem> Items=new List<S3StoredItem>();
        public S3ItemTree Copy()=>new S3ItemTree{RootId=RootId,Items=Items.Select(i=>i.Copy()).ToList()};
        public void Validate()
        {
            if(RootId==Guid.Empty||Items==null||Items.Count<1||Items.Count>ExpeditionState.MaximumInventoryNodes||Items.Any(i=>i==null)||Items.Count(i=>i.Id==RootId)!=1)throw new InvalidDataException("S3_ITEM_TREE");
            var scratch=new ExpeditionState();scratch.ReplaceInventory(Items.Select(i=>i.ToItem()));scratch.ValidateLooseItems();
            var root=Items.Single(i=>i.Id==RootId);if(root.ParentId!=Guid.Empty)throw new InvalidDataException("S3_ITEM_TREE_ROOT");
            var visited=new HashSet<Guid>{RootId};bool changed=true;while(changed){changed=false;foreach(var item in Items)if(visited.Contains(item.ParentId)&&visited.Add(item.Id))changed=true;}
            if(visited.Count!=Items.Count)throw new InvalidDataException("S3_ITEM_TREE_DISCONNECTED");
        }
        public string Stamp(){Validate();return string.Join("|",Items.OrderBy(i=>i.Id).Select(i=>i.Stamp()));}
        internal static S3ItemTree Template(S1ItemTemplate template,int quantity,Guid operation,string role)
        {
            Guid id=S1InventoryCatalog.DeterministicId(operation,"s3-npc:"+role);
            var root=new S3StoredItem{Id=id,Template=template,Quantity=quantity,Slot=S1ItemSlot.Storage,Origin="npc",H=100,M=100,ChargeSeconds=S1InventoryCatalog.InitialChargeSeconds(template),WaterMl=template==S1ItemTemplate.Water?quantity*1000:0};
            var tree=new S3ItemTree{RootId=id,Items=new List<S3StoredItem>{root}};
            if(template==S1ItemTemplate.Rifle)
            {
                root.BoltState=S3BoltState.Closed;root.ChamberState=S3ChamberState.Empty;
                tree.Items.Add(new S3StoredItem{Id=S1InventoryCatalog.DeterministicId(id,"k1-chamber-ammo-v1"),ParentId=id,Template=S1ItemTemplate.Ammo,Slot=S1ItemSlot.Chamber,Quantity=0,H=100,M=100,Origin="npc"});
            }
            if(template==S1ItemTemplate.S9)
            {
                root.BoltState=S3BoltState.Closed;root.ChamberState=S3ChamberState.Empty;
                tree.Items.Add(new S3StoredItem{Id=S1InventoryCatalog.DeterministicId(id,"s9-chamber-ammo-v1"),ParentId=id,Template=S1ItemTemplate.Ammo9x19,Slot=S1ItemSlot.Chamber,Quantity=0,H=100,M=100,Origin="npc"});
            }
            if(template==S1ItemTemplate.S9Magazine)tree.Items.Add(new S3StoredItem{Id=S1InventoryCatalog.DeterministicId(id,"empty-ammo"),ParentId=id,Template=S1ItemTemplate.Ammo9x19,Slot=S1ItemSlot.Attachment,Quantity=0,H=100,M=100,Origin="npc"});
            if(template==S1ItemTemplate.P9)
            {
                root.BoltState=S3BoltState.Closed;root.ChamberState=S3ChamberState.Empty;
                tree.Items.Add(new S3StoredItem{Id=S1InventoryCatalog.DeterministicId(id,"p9-chamber-ammo-v1"),ParentId=id,Template=S1ItemTemplate.Ammo9x19,Slot=S1ItemSlot.Chamber,Quantity=0,H=100,M=100,Origin="npc"});
            }
            if(template==S1ItemTemplate.P9Magazine)tree.Items.Add(new S3StoredItem{Id=S1InventoryCatalog.DeterministicId(id,"empty-ammo"),ParentId=id,Template=S1ItemTemplate.Ammo9x19,Slot=S1ItemSlot.Attachment,Quantity=0,H=100,M=100,Origin="npc"});
            if(template==S1ItemTemplate.M700)
            {
                root.BoltState=S3BoltState.Closed;root.ChamberState=S3ChamberState.Empty;
                Guid magazine=S1InventoryCatalog.DeterministicId(id,"fixed-magazine");
                tree.Items.Add(new S3StoredItem{Id=magazine,ParentId=id,Template=S1ItemTemplate.M700FixedMagazine,Slot=S1ItemSlot.Attachment,Quantity=1,H=100,M=100,Origin="npc"});
                tree.Items.Add(new S3StoredItem{Id=S1InventoryCatalog.DeterministicId(id,"magazine-ammo"),ParentId=magazine,Template=S1ItemTemplate.Ammo308,Slot=S1ItemSlot.Attachment,Quantity=0,H=100,M=100,Origin="npc"});
                tree.Items.Add(new S3StoredItem{Id=S1InventoryCatalog.DeterministicId(id,"chamber-ammo"),ParentId=id,Template=S1ItemTemplate.Ammo308,Slot=S1ItemSlot.Chamber,Quantity=0,H=100,M=100,Origin="npc"});
            }
            if(template==S1ItemTemplate.Magazine)tree.Items.Add(new S3StoredItem{Id=S1InventoryCatalog.DeterministicId(id,"empty-ammo"),ParentId=id,Template=S1ItemTemplate.Ammo,Slot=S1ItemSlot.Attachment,Quantity=0,H=100,M=100,Origin="npc"});
            tree.Validate();return tree;
        }
    }
    public sealed partial class ExpeditionState
    {
        public S3ItemTree S3ExportTree(Guid rootId)
        {
            Validate();var tree=new S3ItemTree{RootId=rootId,Items=S2Corpse.Tree(Items,rootId).Select(S3StoredItem.From).ToList()};tree.Validate();return tree;
        }
        public void S3ImportTree(S3ItemTree tree)
        {
            if(tree==null)throw new ArgumentNullException(nameof(tree));tree.Validate();
            var next=Copy();next.ReceiveTree(tree.Items.Select(i=>i.ToItem()),tree.RootId);next.Validate();ReplaceInventory(next.Items);
        }
        public void S3RemoveTree(Guid rootId)
        {
            var tree=S3ExportTree(rootId);RemoveTree(new HashSet<Guid>(tree.Items.Select(i=>i.Id)));Validate();
        }
        internal void S3ReplaceItems(IEnumerable<S3StoredItem> replacement)
        {
            var next=Copy();next.ReplaceInventory(replacement.Select(i=>i.ToItem()));
            if(!next.items.Any(i=>i.Id==next.RadioItemId)){next.RadioItemId=Guid.Empty;next.RadioActive=false;}
            if(next.RadioActive&&!next.items.Any(i=>i.Template==S1ItemTemplate.Battery&&i.ParentId==next.RadioItemId&&i.ChargeSeconds>0))next.RadioActive=false;
            next.Validate();ReplaceInventory(next.Items);RadioItemId=next.RadioItemId;RadioActive=next.RadioActive;
        }
    }

    public static class S3Economy
    {
        public static S3EconomyState Create(string serverId,long serverNow)
        {
            S3Money.Now(serverNow);var state=new S3EconomyState{ServerId=serverId};
            // BAL-041: выкуп стартового набора значительно ниже100, в том числе патронов.
            foreach(S1ItemTemplate template in Enum.GetValues(typeof(S1ItemTemplate)))
            {
                if(Zone.ZonePartCatalog.IsPart(template)||S1InventoryCatalog.IsZoneEquipment(template))continue; // Специализированные S4 не получают дефолтную цену/stock.
                if(template==S1ItemTemplate.M700||template==S1ItemTemplate.M700FixedMagazine||template==S1ItemTemplate.Ammo308||template==S1ItemTemplate.P9||template==S1ItemTemplate.P9Magazine||template==S1ItemTemplate.Ammo9x19||template==S1ItemTemplate.S9||template==S1ItemTemplate.S9Magazine)continue;
                decimal value=template==S1ItemTemplate.Rifle?60:template==S1ItemTemplate.Magazine?8:template==S1ItemTemplate.Ammo?.2m:template==S1ItemTemplate.Backpack?15:template==S1ItemTemplate.Detector?20:template==S1ItemTemplate.Medkit?10:template==S1ItemTemplate.ArmorVest?200:template==S1ItemTemplate.Helmet?80:template==S1ItemTemplate.Artifact?500:5;
                state.Catalog.Add(new S3NpcCatalogRow{Id=template.ToString(),Order=(int)template,Template=template,SellToPlayer=template!=S1ItemTemplate.Battery&&template!=S1ItemTemplate.Artifact,SellMinimum=value*.75m,SellMaximum=value*1.25m,BuyMinimum=value*.2m,BuyMaximum=value*.4m});
            }
            EnsureWeaponContent(state,serverNow);EnsureZoneContent(state,serverNow);state.Validate();return state;
        }
        // Additive revision: не пересоздаёт прежние строки, запасы или spawn kits.
        public static bool EnsureWeaponContent(S3EconomyState state,long now)
        {
            state.Validate();S3Money.Now(now);
            if(state.WeaponContentRevision>S3WeaponCatalog.ContentRevision)throw new InvalidOperationException("S3_WEAPON_CONTENT_NEWER");
            if(state.WeaponContentRevision==S3WeaponCatalog.ContentRevision)return false;
            var types=state.WeaponContentRevision<1?new[]{S1ItemTemplate.M700,S1ItemTemplate.Ammo308,S1ItemTemplate.P9,S1ItemTemplate.P9Magazine,S1ItemTemplate.Ammo9x19,S1ItemTemplate.S9,S1ItemTemplate.S9Magazine}:state.WeaponContentRevision<2?new[]{S1ItemTemplate.P9,S1ItemTemplate.P9Magazine,S1ItemTemplate.Ammo9x19,S1ItemTemplate.S9,S1ItemTemplate.S9Magazine}:new[]{S1ItemTemplate.S9,S1ItemTemplate.S9Magazine};
            // Validate every conflict and calendar bound before mutating this proposal.
            foreach(var type in types)if(state.Catalog.Any(r=>r.Template==type||r.Id==type.ToString()))throw new InvalidOperationException("S3_WEAPON_CATALOG_CONFLICT");
            long nextMaintenance=checked(now+state.Settings.MaintenanceSeconds);
            foreach(var type in types)
            {
                decimal price=type==S1ItemTemplate.M700?S3WeaponCatalog.M700Price:type==S1ItemTemplate.Ammo308?S3WeaponCatalog.Ammo308Price:type==S1ItemTemplate.P9?S3WeaponCatalog.P9Price:type==S1ItemTemplate.P9Magazine?S3WeaponCatalog.P9MagazinePrice:type==S1ItemTemplate.S9?S3WeaponCatalog.S9Price:type==S1ItemTemplate.S9Magazine?S3WeaponCatalog.S9MagazinePrice:S3WeaponCatalog.Ammo9Price;
                var row=new S3NpcCatalogRow{Id=type.ToString(),Order=(int)type,Template=type,DynamicPricing=false,SellMinimum=price,SellMaximum=price,BuyMinimum=price*.2m,BuyMaximum=price*.4m};
                state.Catalog.Add(row);
                foreach(var owner in state.Traders.Where(t=>t.StockOwnerId==Guid.Empty))owner.Stocks.Add(new S3NpcStock{CatalogId=row.Id,Quantity=row.Target,NextMaintenanceUnixSeconds=nextMaintenance});
            }
            state.WeaponContentRevision=S3WeaponCatalog.ContentRevision;state.Validate();return true;
        }
        // Additive S4 content: цены — authored начальный профиль, не новый BAL-1.
        // При restore Root сохраняет возвращённое changed тем же CAS economy; старые строки/stock не сбрасываются.
        public static bool EnsureZoneContent(S3EconomyState state,long now)
        {
            state.Validate();S3Money.Now(now);bool changed=false;
            var types=new[]{S1ItemTemplate.ArtifactBelt,S1ItemTemplate.RadiationMedicine,S1ItemTemplate.PsiMedicine,S1ItemTemplate.EmissionProtection,S1ItemTemplate.PsiProtection};
            // Validate every conflict before appending any row or trader stock.
            foreach(var type in types)
            {var old=state.Catalog.SingleOrDefault(r=>r.Template==type||r.Id==type.ToString());if(old!=null&&(old.Template!=type||old.Id!=type.ToString()))throw new InvalidOperationException("S4_ZONE_CATALOG_CONFLICT");}
            long nextMaintenance=checked(now+state.Settings.MaintenanceSeconds);
            foreach(var type in types)
            {
                string id=type.ToString();var existing=state.Catalog.SingleOrDefault(r=>r.Template==type||r.Id==id);
                if(existing!=null){if(existing.Template!=type||existing.Id!=id)throw new InvalidOperationException("S4_ZONE_CATALOG_CONFLICT");continue;}
                decimal price=type==S1ItemTemplate.ArtifactBelt?600:type==S1ItemTemplate.EmissionProtection?5000:type==S1ItemTemplate.PsiProtection?2500:120;
                var row=new S3NpcCatalogRow{Id=id,Order=(int)type,Template=type,DynamicPricing=false,SellMinimum=price,SellMaximum=price,BuyMinimum=price*.2m,BuyMaximum=price*.4m};
                state.Catalog.Add(row);changed=true;
                foreach(var owner in state.Traders.Where(t=>t.StockOwnerId==Guid.Empty))owner.Stocks.Add(new S3NpcStock{CatalogId=row.Id,Quantity=row.Target,NextMaintenanceUnixSeconds=nextMaintenance});
            }
            var artifact=state.Catalog.SingleOrDefault(r=>r.Template==S1ItemTemplate.Artifact);
            if(artifact!=null&&(!artifact.BuyFromPlayer||artifact.SellToPlayer||!artifact.AcceptDestroyed))
            {artifact.BuyFromPlayer=true;artifact.SellToPlayer=false;artifact.AcceptDestroyed=true;artifact.Revision=checked(artifact.Revision+1);changed=true;}
            state.Validate();return changed;
        }
        public static void AddTrader(S3EconomyState state,Guid traderId,string name,long serverNow,Guid stockOwner=default)
        {
            state.Validate();S3Money.Now(serverNow);if(traderId==Guid.Empty||state.Traders.Any(t=>t.Id==traderId)||state.Traders.Count>=state.Settings.MaxTraders)throw new InvalidOperationException("Нельзя добавить торговца");
            var trader=new S3NpcTrader{Id=traderId,Name=name,StockOwnerId=stockOwner};
            if(stockOwner==Guid.Empty)foreach(var row in state.Catalog)trader.Stocks.Add(new S3NpcStock{CatalogId=row.Id,Quantity=row.Target,NextMaintenanceUnixSeconds=checked(serverNow+state.Settings.MaintenanceSeconds)});
            state.Traders.Add(trader);state.Validate();
        }
        public static bool Maintain(S3EconomyState state,long serverNow)
        {
            state.Validate();S3Money.Now(serverNow);bool changed=false;
            foreach(var owner in state.Traders.Where(t=>t.StockOwnerId==Guid.Empty))foreach(var stock in owner.Stocks)
            {
                var row=state.Catalog.Single(r=>r.Id==stock.CatalogId);
                if(stock.ClosedUntilUnixSeconds>0)
                {
                    if(serverNow<stock.ClosedUntilUnixSeconds)continue;
                    stock.Quantity=row.Target;stock.ClosedUntilUnixSeconds=0;
                }
                else
                {
                    if(serverNow<stock.NextMaintenanceUnixSeconds)continue;
                    int step=state.Settings.MaintenanceStep;
                    if(stock.Quantity<row.Target)step=Math.Max(1,(S3Exact.From(step)*(S3Exact.From(1)+S3Exact.From(owner.TerritoryRestockBonusPercent)/100)).Round());
                    stock.Quantity=stock.Quantity<row.Target?Math.Min(row.Target,checked(stock.Quantity+step)):Math.Max(row.Target,stock.Quantity-step);
                }
                stock.NextMaintenanceUnixSeconds=checked(serverNow+state.Settings.MaintenanceSeconds);stock.Revision=checked(stock.Revision+1);changed=true;
            }
            return changed;
        }
        public static S3TransferQuote QuoteTransfer(S3EconomyState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,string recipientPublicId,int amount)
        {
            state.Validate();var sender=S3Money.Character(characters,actor,true);
            if(amount<1||string.IsNullOrEmpty(recipientPublicId))throw new InvalidOperationException("Нужны положительная сумма и публичный ID получателя");
            var matches=characters.Values.Where(c=>c!=null&&c.PublicCharacterId==recipientPublicId).ToArray();
            if(matches.Length!=1)throw new InvalidOperationException("Получатель не найден на этом сервере");
            var recipient=S3Money.Character(characters,matches[0].CharacterId);if(recipient.CharacterId==actor)throw new InvalidOperationException("Перевод самому себе запрещён");
            int fee=S3Money.Fee(amount,state.Settings.TransferFeePercent),total=checked(amount+fee);
            if(sender.Money<total)throw new InvalidOperationException("Недостаточно денег для перевода и комиссии");
            _=checked(recipient.Money+amount);
            var q=new S3TransferQuote{SenderId=actor,RecipientId=recipient.CharacterId,RecipientPublicId=recipient.PublicCharacterId,RecipientCallsign=recipient.Identity.Callsign,Amount=amount,Fee=fee,Total=total};
            q.Token=S3Money.Hash(string.Join("|",state.ServerId,actor,q.RecipientId,q.RecipientPublicId,q.RecipientCallsign,amount,fee));return q;
        }
        public static S3EconomyResult Transfer(S3EconomyState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,string recipientPublicId,int amount,string confirmedQuote,long serverNow,Guid operation)
        {
            S3Money.Now(serverNow);S3Money.Operation(operation);var q=QuoteTransfer(state,characters,actor,recipientPublicId,amount);S3Money.Confirm(confirmedQuote,q.Token);
            characters[actor].Money-=q.Total;characters[q.RecipientId].Money=checked(characters[q.RecipientId].Money+amount);
            return new S3EconomyResult{OperationId=operation,Message="Перевод выполнен",Total=q.Total,Fee=q.Fee,ChangedCharacters=new List<Guid>{actor,q.RecipientId}};
        }
        public static S3TradeQuote QuotePurchase(S3EconomyState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid traderId,IEnumerable<S3PurchaseLine> basket,S3TradeAccess access,long serverNow)
        {
            state.Validate();S3Money.Now(serverNow);var character=S3Money.Character(characters,actor,true);string stamp=access?.Stamp()??throw new ArgumentNullException(nameof(access));
            var trader=Trader(state,traderId);var owner=Owner(state,trader);var lines=Basket(state,basket);var q=new S3TradeQuote{ActorId=actor,TraderId=traderId};var canonical=new StringBuilder("buy|").Append(state.ServerId).Append('|').Append(actor).Append('|').Append(traderId).Append('|').Append(stamp);
            foreach(var line in lines)
            {
                var row=state.Catalog.Single(r=>r.Id==line.CatalogId);var stock=Stock(owner,row.Id);Open(stock,serverNow);
                if(!row.SellToPlayer||stock.Quantity-line.Quantity<row.PhysicalMinimum)throw new InvalidOperationException("Недостаточно доступного товара: "+row.Id);
                int subtotal=0;for(int n=0;n<line.Quantity;n++)subtotal=checked(subtotal+SellUnit(trader,row,stock.Quantity-n,access.BonusPercent));
                q.Total=checked(q.Total+subtotal);q.Lines.Add(new S3TradeLine{CatalogId=row.Id,Template=row.Template,Quantity=line.Quantity,Total=subtotal,Sold=true});
                canonical.Append('|').Append(row.Id).Append(':').Append(row.Revision).Append(':').Append(stock.Revision).Append(':').Append(stock.Quantity).Append(':').Append(line.Quantity).Append(':').Append(subtotal);
            }
            q.UsesTreasury=character.Money<q.Total;
            if(q.UsesTreasury&&(!access.TreasuryFundingEnabled||!access.TreasuryFundingAllowed||access.GroupId==Guid.Empty||access.TreasuryBalance<q.Total))throw new InvalidOperationException("Недостаточно личных денег; финансирование из казны недоступно");
            // Проверяем реальную массу и ограничения графа до списания. Детерминированные
            // временные UID нужны только для моделирования; выдача использует OperationId.
            var scratch=character.Copy();Deliver(scratch,lines,state,S1InventoryCatalog.DeterministicId(actor,"quote:"+S3Money.Hash(canonical.ToString())));
            q.Token=S3Money.Hash(canonical.Append('|').Append(q.UsesTreasury).Append('|').Append(q.Total).ToString());return q;
        }
        public static S3EconomyResult Buy(S3EconomyState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid traderId,IEnumerable<S3PurchaseLine> basket,S3TradeAccess access,string confirmedQuote,long serverNow,Guid operation)
        {
            S3Money.Operation(operation);var lines=Basket(state,basket);var q=QuotePurchase(state,characters,actor,traderId,lines,access,serverNow);S3Money.Confirm(confirmedQuote,q.Token);
            var character=characters[actor];Deliver(character,lines,state,operation);
            if(q.UsesTreasury)access.TreasuryBalance-=q.Total;else character.Money-=q.Total;
            var owner=Owner(state,Trader(state,traderId));foreach(var line in lines){var row=state.Catalog.Single(r=>r.Id==line.CatalogId);var stock=Stock(owner,row.Id);stock.Quantity-=line.Quantity;ChangedStock(state,row,stock,serverNow);}
            character.Validate();return new S3EconomyResult{OperationId=operation,Message="Покупка выдана в инвентарь",Total=q.Total,UsesTreasury=q.UsesTreasury,ChangedCharacters=new List<Guid>{actor}};
        }
        public static S3TradeQuote QuoteSale(S3EconomyState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid traderId,IEnumerable<Guid> roots,S3TradeAccess access,long serverNow)
        {
            return SalePlan(state,characters,actor,traderId,roots,access,serverNow).Quote;
        }
        public static S3EconomyResult Sell(S3EconomyState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid traderId,IEnumerable<Guid> roots,S3TradeAccess access,string confirmedQuote,long serverNow,Guid operation)
        {
            S3Money.Operation(operation);var plan=SalePlan(state,characters,actor,traderId,roots,access,serverNow);S3Money.Confirm(confirmedQuote,plan.Quote.Token);
            if(!plan.Quote.Lines.Any(l=>l.Sold&&l.Quantity>0))throw new InvalidOperationException("Нет принимаемых частей для продажи");
            var character=characters[actor];int money=checked(character.Money+plan.Quote.Total);
            // Сначала проверенный граф возвращаемых частей, затем деньги и запас.
            character.S3ReplaceItems(plan.Remaining);character.Money=money;
            var owner=Owner(state,Trader(state,traderId));foreach(var entry in plan.Added){var row=state.Catalog.Single(r=>r.Id==entry.Key);var stock=Stock(owner,entry.Key);stock.Quantity+=entry.Value;ChangedStock(state,row,stock,serverNow);}
            return new S3EconomyResult{OperationId=operation,Message="Продажа завершена; непринятые части возвращены",Total=plan.Quote.Total,ChangedCharacters=new List<Guid>{actor}};
        }
        private sealed class Sale
        {
            internal S3TradeQuote Quote;
            internal List<S3StoredItem> Remaining;
            internal Dictionary<string,int> Added=new Dictionary<string,int>(StringComparer.Ordinal);
        }
        private static Sale SalePlan(S3EconomyState state,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid traderId,IEnumerable<Guid> roots,S3TradeAccess access,long now)
        {
            state.Validate();S3Money.Now(now);var character=S3Money.Character(characters,actor,true);string stamp=access?.Stamp()??throw new ArgumentNullException(nameof(access));var trader=Trader(state,traderId);var owner=Owner(state,trader);
            var selected=roots?.ToList()??throw new ArgumentNullException(nameof(roots));if(selected.Count<1||selected.Count>64||selected.Distinct().Count()!=selected.Count)throw new InvalidOperationException("Некорректный набор предметов");
            var trees=selected.Select(character.S3ExportTree).ToList();var all=trees.SelectMany(t=>t.Items).ToList();if(all.Select(i=>i.Id).Distinct().Count()!=all.Count)throw new InvalidOperationException("Сборки пересекаются");
            var returned=new Dictionary<Guid,string>();var stockLevels=owner.Stocks.ToDictionary(s=>s.CatalogId,s=>s.Quantity,StringComparer.Ordinal);
            foreach(var item in all)
            {
                var row=state.Catalog.SingleOrDefault(r=>r.Template==item.Template);string reason="";
                if(character.Craft!=null&&character.Craft.IngredientId==item.Id)reason="Часть закреплена производством";
                else if(item.Template==S1ItemTemplate.Water&&item.WaterMl!=item.Quantity*1000)reason="Неполная ёмкость; торговец принимает только полные единицы воды";
                else if(item.Contaminated)reason="Загрязнённое содержимое не принимается";
                else if(row==null||!row.BuyFromPlayer)reason="Торговец не принимает эту часть";
                else if(item.H<=0&&!row.AcceptDestroyed)reason="Разрушенное состояние не принимается";
                else if(!owner.Stocks.Any(s=>s.CatalogId==row.Id))reason="Позиция отсутствует у торговца";
                else if(Stock(owner,row.Id).ClosedUntilUnixSeconds>0)reason="Позиция на общем перерыве";
                if(reason.Length>0)returned[item.Id]=reason;
            }
            // Нельзя оставить отдельную батарею/артефакт без допустимого крепления.
            bool changed=true;while(changed){changed=false;foreach(var item in all)if(returned.ContainsKey(item.Id)&&(item.Template==S1ItemTemplate.Battery||item.Template==S1ItemTemplate.Artifact)&&item.ParentId!=Guid.Empty&&!returned.ContainsKey(item.ParentId)){returned[item.ParentId]="Сохранено крепление возвращаемой части";changed=true;}}
            foreach(var tree in trees.Where(t=>t.Items.Any(i=>i.Id==t.RootId&&i.Template==S1ItemTemplate.M700)))
            {
                var root=tree.Items.Single(i=>i.Id==tree.RootId);
                foreach(var part in tree.Items.Where(i=>i.Id!=tree.RootId))returned[part.Id]="Встроенная часть M700 продаётся вместе с оружием";
                if(root.ChamberState==S3ChamberState.Live||tree.Items.Any(i=>i.Template==S1ItemTemplate.Ammo308&&i.Quantity>0))
                    returned[root.Id]="Разрядите M700 перед продажей";
                // NPC accepts an unloaded complete M700; internal nodes are consumed together below.
                else if(!returned.ContainsKey(root.Id))foreach(var part in tree.Items.Where(i=>i.Id!=tree.RootId))returned.Remove(part.Id);
            }
            var ordered=all.OrderBy(i=>state.Catalog.SingleOrDefault(r=>r.Template==i.Template)?.Order??int.MaxValue).ThenBy(i=>state.Catalog.SingleOrDefault(r=>r.Template==i.Template)?.Id,StringComparer.Ordinal).ThenBy(i=>i.Id).ToList();
            foreach(var item in ordered.Where(i=>!returned.ContainsKey(i.Id)))
            {
                var row=state.Catalog.SingleOrDefault(r=>r.Template==item.Template);
                if(row==null&&item.Template==S1ItemTemplate.M700FixedMagazine)continue;
                if(row==null)throw new InvalidOperationException("S3_WEAPON_SALE_PART");
                if(stockLevels[row.Id]+item.Quantity>row.PhysicalMaximum)returned[item.Id]="Запас заполнен; часть возвращается целиком";else stockLevels[row.Id]+=item.Quantity;
            }
            // Возврат из-за заполнения тоже требует безопасного крепления.
            foreach(var item in all.Where(i=>returned.ContainsKey(i.Id)&&(i.Template==S1ItemTemplate.Battery||i.Template==S1ItemTemplate.Artifact)))
                if(!returned.ContainsKey(item.ParentId))returned[item.ParentId]="Сохранено крепление возвращаемой части";
            foreach(var tree in trees.Where(t=>t.Items.Any(i=>i.Id==t.RootId&&i.Template==S1ItemTemplate.M700)))
                if(tree.Items.Any(i=>returned.ContainsKey(i.Id)))foreach(var part in tree.Items)returned[part.Id]="M700 возвращается целиком; разрядите оружие и проверьте доступность выкупа";
            var q=new S3TradeQuote{ActorId=actor,TraderId=traderId};var plan=new Sale{Quote=q};var levels=owner.Stocks.ToDictionary(s=>s.CatalogId,s=>s.Quantity,StringComparer.Ordinal);
            foreach(var item in ordered)
            {
                var row=state.Catalog.SingleOrDefault(r=>r.Template==item.Template);bool sold=!returned.ContainsKey(item.Id);int price=0;
                if(sold)
                {
                    if(row==null&&item.Template==S1ItemTemplate.M700FixedMagazine){q.Lines.Add(new S3TradeLine{ItemId=item.Id,Template=item.Template,Quantity=0,Sold=true,Reason="В составе M700"});continue;}
                    if(row==null)throw new InvalidOperationException("S3_WEAPON_SALE_PART");
                    for(int n=0;n<item.Quantity;n++)price=checked(price+BuyUnit(trader,row,++levels[row.Id],access.BonusPercent,item));
                    if(item.Quantity>0)plan.Added[row.Id]=plan.Added.TryGetValue(row.Id,out var count)?checked(count+item.Quantity):item.Quantity;
                }
                q.Lines.Add(new S3TradeLine{ItemId=item.Id,CatalogId=row?.Id,Template=item.Template,Quantity=item.Quantity,Sold=sold,Reason=sold?"":returned[item.Id],Total=price});q.Total=checked(q.Total+price);
            }
            var selectedIds=new HashSet<Guid>(all.Select(i=>i.Id));plan.Remaining=character.Items.Where(i=>!selectedIds.Contains(i.Id)).Select(S3StoredItem.From).ToList();
            foreach(var item in all.Where(i=>returned.ContainsKey(i.Id)))
            {
                var copy=item.Copy();if(copy.ParentId!=Guid.Empty&&!returned.ContainsKey(copy.ParentId)){if(copy.Quantity==0)continue;copy.ParentId=Guid.Empty;copy.Slot=S1ItemSlot.Storage;}plan.Remaining.Add(copy);
            }
            // При продаже патронов из возвращаемого магазина сохраняется новый пустой
            // технический узел. Проданный UID исчезает; патроны не появляются снова.
            foreach(var magazine in plan.Remaining.Where(i=>i.Template==S1ItemTemplate.Magazine).ToArray())
                if(!plan.Remaining.Any(i=>i.ParentId==magazine.Id))plan.Remaining.Add(new S3StoredItem{Id=S1InventoryCatalog.DeterministicId(magazine.Id,"s3-empty-after:"+string.Join(",",all.Select(i=>i.Id).OrderBy(i=>i))),Template=S1ItemTemplate.Ammo,ParentId=magazine.Id,Slot=S1ItemSlot.Attachment,Quantity=0,H=100,M=100,Origin="ordinary"});
            var scratch=character.Copy();scratch.S3ReplaceItems(plan.Remaining);if(scratch.WeightGrams>scratch.CarryLimitGrams&&scratch.WeightGrams>character.WeightGrams)throw new InvalidOperationException("Возвращаемым частям не хватает допустимого веса");
            _=checked(character.Money+q.Total);
            var canonical=new StringBuilder("sell|").Append(state.ServerId).Append('|').Append(actor).Append('|').Append(traderId).Append('|').Append(stamp);
            foreach(var item in ordered)canonical.Append('|').Append(item.Stamp());
            foreach(var line in q.Lines){canonical.Append('|').Append(line.ItemId).Append(':').Append(line.Sold).Append(':').Append(line.Reason).Append(':').Append(line.Total);if(line.CatalogId!=null){var row=state.Catalog.Single(r=>r.Id==line.CatalogId);canonical.Append(':').Append(row.Revision);var stock=owner.Stocks.SingleOrDefault(s=>s.CatalogId==row.Id);if(stock!=null)canonical.Append(':').Append(stock.Revision).Append(':').Append(stock.Quantity);}}
            q.Token=S3Money.Hash(canonical.ToString());return plan;
        }
        private static List<S3PurchaseLine> Basket(S3EconomyState state,IEnumerable<S3PurchaseLine> source)
        {
            if(source==null)throw new ArgumentNullException(nameof(source));var lines=source.ToList();
            if(lines.Count<1||lines.Count>state.Settings.MaxCatalogRows||lines.Any(l=>l==null||string.IsNullOrEmpty(l.CatalogId)||l.Quantity<1)||lines.Select(l=>l.CatalogId).Distinct(StringComparer.Ordinal).Count()!=lines.Count||lines.Sum(l=>(long)l.Quantity)>state.Settings.MaxBasketUnits||lines.Any(l=>!state.Catalog.Any(r=>r.Id==l.CatalogId)))throw new InvalidOperationException("Некорректная корзина");
            return lines.OrderBy(l=>state.Catalog.Single(r=>r.Id==l.CatalogId).Order).ThenBy(l=>l.CatalogId,StringComparer.Ordinal).Select(l=>new S3PurchaseLine{CatalogId=l.CatalogId,Quantity=l.Quantity}).ToList();
        }
        private static void Deliver(ExpeditionState character,IEnumerable<S3PurchaseLine> lines,S3EconomyState state,Guid operation)
        {
            character.RequireAdditionAllowed();foreach(var line in lines){var row=state.Catalog.Single(r=>r.Id==line.CatalogId);int remaining=line.Quantity,index=0;while(remaining>0){int count=Math.Min(remaining,S1InventoryCatalog.StackLimit(row.Template));character.S3ImportTree(S3ItemTree.Template(row.Template,count,operation,row.Id+":"+index++));remaining-=count;}}character.Validate();
        }
        private static S3NpcTrader Trader(S3EconomyState state,Guid id)=>state.Traders.SingleOrDefault(t=>t.Id==id)??throw new InvalidOperationException("Торговец недоступен");
        private static S3NpcTrader Owner(S3EconomyState state,S3NpcTrader trader)=>trader.StockOwnerId==Guid.Empty?trader:Trader(state,trader.StockOwnerId);
        private static S3NpcStock Stock(S3NpcTrader trader,string id)=>trader.Stocks.SingleOrDefault(s=>s.CatalogId==id)??throw new InvalidOperationException("Позиция отсутствует у торговца");
        private static void Open(S3NpcStock stock,long now){if(stock.ClosedUntilUnixSeconds>0)throw new InvalidOperationException("Позиция на общем перерыве; требуется обслуживание");}
        private static S3Exact BasePrice(S3NpcTrader trader,S3NpcCatalogRow row,int quantity,bool selling)
        {
            var min=S3Exact.From(selling?row.SellMinimum:row.BuyMinimum);var max=S3Exact.From(selling?row.SellMaximum:row.BuyMaximum);
            if(!(row.DynamicPricing??trader.DynamicPricing))return max;
            int clamped=Math.Max(row.PriceMinimumStock,Math.Min(row.PriceMaximumStock,quantity));
            return min+(max-min)*S3Exact.From(row.PriceMaximumStock-clamped)/(row.PriceMaximumStock-row.PriceMinimumStock);
        }
        private static int SellUnit(S3NpcTrader trader,S3NpcCatalogRow row,int quantity,decimal bonus)=>Math.Max(1,(BasePrice(trader,row,quantity,true)*(S3Exact.From(1)-S3Exact.From(bonus)/100)).Nonnegative().Round());
        private static int BuyUnit(S3NpcTrader trader,S3NpcCatalogRow row,int quantity,decimal bonus,S3StoredItem item)
        {
            var condition=S3Exact.From(.2m)+S3Exact.From(.8m)*S3Exact.From((decimal)item.H)/100;
            if(item.Template==S1ItemTemplate.Artifact)condition=condition*S3Exact.From(S4ZoneArtifactRules.PriceFactor(item.ChargeSeconds));
            var offered=(BasePrice(trader,row,quantity,false)*(S3Exact.From(1)+S3Exact.From(bonus)/100)*condition).Nonnegative();
            var reverse=S3Exact.From(SellUnit(trader,row,quantity,bonus))*condition;
            return offered.Min(reverse).Round();
        }
        private static void ChangedStock(S3EconomyState state,S3NpcCatalogRow row,S3NpcStock stock,long now)
        {
            stock.Revision=checked(stock.Revision+1);
            if(stock.Quantity<=row.PhysicalMinimum||stock.Quantity>=row.PhysicalMaximum)stock.ClosedUntilUnixSeconds=checked(now+state.Settings.BoundaryPauseSeconds);
        }
    }
}
