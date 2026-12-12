using DevGame.S1;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// Проверяем непосредственно связанные продуктовые файлы; mock доменов отсутствует.
// JSON обычно означает независимую копию; R4 отдельно пишет синтетические fixtures на диск.
// Ни тот, ни другой маршрут не проверяет WorldTransaction/БД или crash recovery.
static class Probe
{
    const long Now=1800000000;
    static int serial, checks;
    static string filter="";
    static string outputDirectory="";
    static readonly List<object> results=new();
    static Guid G()=>new Guid(++serial,0,0,new byte[8]);
    static T Clone<T>(T value)=>JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(value));
    static void Check(bool condition,string text){if(!condition)throw new Exception(text);checks++;Console.WriteLine("PASS "+text);}
    static void Reject(Action action,string text,string contains=null)
    {
        try{action();}catch(Exception e)when(e is InvalidOperationException or InvalidDataException or ArgumentException or OverflowException)
        {if(contains!=null&&!e.Message.Contains(contains))throw new Exception(text+": иной отказ: "+e.Message);Check(true,text);return;}
        throw new Exception(text+": действие неожиданно разрешено");
    }
    static void Run(string name,Action body)
    {
        if(filter.Length>0&&!filter.Split(',').Any(name.Contains))return;
        int before=checks;
        try{body();results.Add(new{name,status="PASS",checks=checks-before});}
        catch(Exception e){Console.WriteLine("FAIL "+name+": "+e.Message);results.Add(new{name,status="FAIL",checks=checks-before,error=e.ToString()});}
    }
    static ExpeditionState Character(int money=10000,float x=0,float z=0)
    {
        var c=ExpeditionState.Create(G(),x,0,z);c.Money=money;c.BodyId=G();
        var ids=c.Items.ToDictionary(i=>i.Id,i=>G());
        foreach(var item in c.Items){var parent=item.ParentId;item.Id=ids[item.Id];if(parent!=Guid.Empty)item.ParentId=ids[parent];}
        c.Validate();return c;
    }
    static Dictionary<Guid,ExpeditionState> Characters(params ExpeditionState[] c)=>c.ToDictionary(x=>x.CharacterId);
    static Dictionary<Guid,ExpeditionState> Copies(Dictionary<Guid,ExpeditionState> c)=>c.ToDictionary(x=>x.Key,x=>ExpeditionState.Decode(x.Value.Encode()));
    static Guid Add(ExpeditionState c,S1ItemTemplate type,int quantity){var id=G();c.AddS2(type,id,quantity,"qa");c.Validate();return id;}
    static S3TradeAccess TradeAccess()=>new(){Allowed=true,AccessRevision="qa-r1"};
    static (S3EconomyState State,Guid Trader) Economy()
    {var s=S3Economy.Create("qa-world",Now);var t=G();S3Economy.AddTrader(s,t,"Торговец QA",Now);return(s,t);}
    static S3PurchaseLine[] Basket(string id,int n)=>new[]{new S3PurchaseLine{CatalogId=id,Quantity=n}};
    static void EconomyTests()
    {
        Check(S3Money.Round(.4999999999999999999999999999m)==0&&S3Money.Round(.5m)==1&&S3Money.Round(2.5m)==3,"ECO точное half-up без банковского округления");
        Check(S3Money.Fee(50,1)==1&&S3Money.Fee(49,1)==0&&S3Money.Fee(150,1)==2,"ECO комиссия целых сумм на границе половины");
        Reject(()=>S3Money.Round(-.1m),"ECO отрицательные суммы отклонены");
        var (s,t)=Economy();var a=Character(1000);var b=Character(0);var c=Characters(a,b);
        var tq=S3Economy.QuoteTransfer(s,c,a.CharacterId,b.PublicCharacterId,50);
        Check(tq.Fee==1&&tq.Total==51,"ECO квитанция показывает сумму плюс комиссию");
        S3Economy.Transfer(s,c,a.CharacterId,b.PublicCharacterId,50,tq.Token,Now,G());
        Check(a.Money==949&&b.Money==50,"ECO офлайн адресат получает полную сумму; комиссия уничтожена");
        Reject(()=>S3Economy.QuoteTransfer(s,c,a.CharacterId,a.PublicCharacterId,1),"ECO самоперевод отклонён");
        Reject(()=>S3Economy.QuoteTransfer(s,c,a.CharacterId,"chr-несуществующий",1),"ECO чужой адресат отсутствует в наборе мира");
        var row=s.Catalog.Single(r=>r.Template==S1ItemTemplate.Cloth);row.SellMinimum=1;row.SellMaximum=4;row.BuyMinimum=20;row.BuyMaximum=20;row.PriceMinimumStock=0;row.PriceMaximumStock=3;
        var stock=s.Traders[0].Stocks.Single(x=>x.CatalogId==row.Id);stock.Quantity=2;
        var acc=TradeAccess();acc.ReputationBonusPercent=50;
        var q=S3Economy.QuotePurchase(s,c,a.CharacterId,t,Basket(row.Id,2),acc,Now);
        Check(q.Total==3,"TRD рациональные ступени 2 и 3 со скидкой 50% дают 1+2");
        var partState=Clone(s);var partCharacters=Copies(c);int split=0;
        for(int n=0;n<2;n++){var quote=S3Economy.QuotePurchase(partState,partCharacters,a.CharacterId,t,Basket(row.Id,1),acc,Now);split+=quote.Total;S3Economy.Buy(partState,partCharacters,a.CharacterId,t,Basket(row.Id,1),acc,quote.Token,Now,G());}
        Check(split==q.Total,"TRD разбиение партии сохраняет итог");
        S3Economy.Buy(s,c,a.CharacterId,t,Basket(row.Id,2),acc,q.Token,Now,G());
        Check(stock.Quantity==0&&stock.ClosedUntilUnixSeconds==Now+s.Settings.BoundaryPauseSeconds,"TRD нижняя физическая граница закрывает позицию");
        Reject(()=>S3Economy.QuotePurchase(s,c,a.CharacterId,t,Basket(row.Id,1),acc,Now),"TRD запрещён выкуп за границей/во время перерыва");
        S3Economy.Maintain(s,Now+1000000);
        Check(stock.Quantity==row.Target&&stock.ClosedUntilUnixSeconds==0,"TRD один offline шаг завершает перерыв до цели");
        stock.Quantity=10;stock.NextMaintenanceUnixSeconds=Now+1;S3Economy.Maintain(s,Now+1000001);
        Check(stock.Quantity==30,"TRD offline не проигрывает все пропущенные пополнения");
        stock.Quantity=180;stock.NextMaintenanceUnixSeconds=Now+1;S3Economy.Maintain(s,Now+1000002);
        Check(stock.Quantity==160,"TRD обслуживание также уменьшает избыток");
    }
    static void TreasuryAndQuotes()
    {
        var (s,t)=Economy();var c=Character(9);var chars=Characters(c);var row=s.Catalog.Single(r=>r.Template==S1ItemTemplate.Cloth);row.DynamicPricing=false;row.SellMinimum=row.SellMaximum=10;
        var access=TradeAccess();access.GroupId=G();access.TreasuryFundingAllowed=access.TreasuryFundingEnabled=true;access.TreasuryBalance=100;
        var q=S3Economy.QuotePurchase(s,chars,c.CharacterId,t,Basket(row.Id,1),access,Now);
        S3Economy.Buy(s,chars,c.CharacterId,t,Basket(row.Id,1),access,q.Token,Now,G());
        Check(q.UsesTreasury&&c.Money==9&&access.TreasuryBalance==90,"TRD казна оплачивает всю сумму; личный остаток сохранён");
        c.Money=10;q=S3Economy.QuotePurchase(s,chars,c.CharacterId,t,Basket(row.Id,1),access,Now);S3Economy.Buy(s,chars,c.CharacterId,t,Basket(row.Id,1),access,q.Token,Now,G());
        Check(!q.UsesTreasury&&c.Money==0&&access.TreasuryBalance==90,"TRD достаточный личный баланс имеет приоритет");
        q=S3Economy.QuotePurchase(s,chars,c.CharacterId,t,Basket(row.Id,1),access,Now);string token=q.Token;
        Check(S3Economy.QuotePurchase(s,chars,c.CharacterId,t,Basket(row.Id,1),access,Now+1).Token==token,"TRD повтор semantic quote при неизменных условиях стабилен без таймера");
        access.ReputationBonusPercent=10;
        Reject(()=>S3Economy.Buy(s,chars,c.CharacterId,t,Basket(row.Id,1),access,token,Now+1,G()),"TRD изменившаяся репутация требует подтверждения","Условия изменились");
        access.ReputationBonusPercent=0;var other=G();S3Economy.AddTrader(s,other,"Другой NPC",Now);
        Reject(()=>S3Economy.Buy(s,chars,c.CharacterId,other,Basket(row.Id,1),access,token,Now,G()),"TRD котировка другого NPC не подходит","Условия изменились");
        access.TreasuryFundingAllowed=false;
        Reject(()=>S3Economy.QuotePurchase(s,chars,c.CharacterId,t,Basket(row.Id,1),access,Now),"TRD актуальное право казны проверяется заново");
    }
    static void PartialTreeSale()
    {
        var(s,t)=Economy();var c=Character();var chars=Characters(c);var root=c.RifleId;var tree=c.S3ExportTree(root);var mag=tree.Items.Single(i=>i.Template==S1ItemTemplate.Magazine);
        s.Catalog.Single(r=>r.Template==S1ItemTemplate.Magazine).BuyFromPlayer=false;
        var access=TradeAccess();var q=S3Economy.QuoteSale(s,chars,c.CharacterId,t,new[]{root},access,Now);
        Check(q.Lines.Single(l=>l.ItemId==mag.Id).Sold==false&&q.Lines.Single(l=>l.ItemId==root).Sold,"TRD заранее показаны проданный ствол и возвращённый магазин");
        var sold=q.Lines.Where(l=>l.Sold).Select(l=>l.ItemId).ToHashSet();var oldMoney=c.Money;S3Economy.Sell(s,chars,c.CharacterId,t,new[]{root},access,q.Token,Now,G());
        Check(c.Items.All(i=>!sold.Contains(i.Id))&&c.Money==oldMoney+q.Total,"TRD все проданные UID исчезли у продавца");
        var returned=c.Items.Single(i=>i.Id==mag.Id);var ammo=c.Items.Single(i=>i.ParentId==mag.Id);
        Check(returned.ParentId==Guid.Empty&&returned.Slot==S1ItemSlot.Storage&&ammo.Quantity==0&&!sold.Contains(ammo.Id),"TRD магазин возвращён с новым пустым техузлом без повторного боезапаса");
        c.Validate();
    }
    static void EconomyConservation()
    {
        var(s,t)=Economy();var a=Character();var chars=Characters(a);var row=s.Catalog.Single(r=>r.Template==S1ItemTemplate.Cloth);row.DynamicPricing=false;row.SellMaximum=row.SellMinimum=10;row.BuyMinimum=row.BuyMaximum=100;
        var access=TradeAccess();access.GroupBonusPercent=25;access.ReputationBonusPercent=25;
        var q=S3Economy.QuotePurchase(s,chars,a.CharacterId,t,Basket(row.Id,1),access,Now);var before=a.Items.Select(i=>i.Id).ToHashSet();S3Economy.Buy(s,chars,a.CharacterId,t,Basket(row.Id,1),access,q.Token,Now,G());
        var uid=a.Items.Single(i=>!before.Contains(i.Id)).Id;var sale=S3Economy.QuoteSale(s,chars,a.CharacterId,t,new[]{uid},access,Now);
        Check(q.Total==5&&sale.Total==5,"TRD обратный цикл ограничен той же ступенью/суммой скидок без прибыли");
        S3Economy.Sell(s,chars,a.CharacterId,t,new[]{uid},access,sale.Token,Now,G());
        Check(a.Money==10000,"TRD полный обратный цикл сохраняет баланс");
        access.ReputationBonusPercent=200;q=S3Economy.QuotePurchase(s,chars,a.CharacterId,t,Basket(row.Id,1),access,Now);
        Check(q.Total==1,"TRD сумма бонусов выше100% сохраняет положительный минимум цены1");
        var stock=s.Traders[0].Stocks.Single(i=>i.CatalogId==row.Id);var token=q.Token;stock.Quantity--;stock.Revision++;
        Reject(()=>S3Economy.Buy(s,chars,a.CharacterId,t,Basket(row.Id,1),access,token,Now,G()),"TRD даже одинаковая цена при новом остатке требует нового подтверждения");
        for(int n=0;n<20&&!a.Overweight;n++)Add(a,S1ItemTemplate.Metal,20);var state=a.Encode();
        Reject(()=>S3Economy.QuotePurchase(s,chars,a.CharacterId,t,Basket(row.Id,1),access,Now),"TRD перевес запрещает покупку до списания");
        Check(a.Encode().SequenceEqual(state),"TRD отказ по весу сохраняет все деньги/UID/состояние");
    }
    static void AuctionBuyoutCancel()
    {
        var a=Character(1000);var b=Character(1000);var d=Character(1000);var chars=Characters(a,b,d);var s=S3Auction.Create("qa");s.Settings.DurationsSeconds=new long[]{100};
        var root=a.RifleId;var l=S3Auction.List(s,chars,a.CharacterId,root,S3AuctionKind.Bidding,100,150,100,Now,G());var lot=s.Lots.Single();
        S3Auction.Bid(s,chars,b.CharacterId,l.LotId,lot.Version,100,Now+1,G());S3Auction.Bid(s,chars,d.CharacterId,l.LotId,lot.Version,105,Now+2,G());
        S3Auction.Bid(s,chars,b.CharacterId,l.LotId,lot.Version,999,Now+3,G());
        Check(lot.FinalPrice==150&&b.Money==850&&d.Money==1000&&a.Money==1141&&lot.SaleFee==8,"AUC ставка выше buyout списывает150 с учётом своего удержания; excess999 не удержан");
        Check(lot.EndsUnixSeconds==Now+100,"AUC поздняя ставка не изменяет фиксированный конец");
        Reject(()=>S3Auction.BuyNow(s,chars,d.CharacterId,lot.Id,lot.Version,Now+4,G()),"AUC после одного покупателя повторная покупка запрещена");
        var detector=a.DetectorId;l=S3Auction.List(s,chars,a.CharacterId,detector,S3AuctionKind.FixedPrice,100,100,100,Now+4,G());lot=s.Lots.Single(x=>x.Id==l.LotId);int money=a.Money;
        S3Auction.Cancel(s,chars,a.CharacterId,l.LotId,lot.Version,Now+5,G());
        Check(a.Money==money+1&&lot.Outcome==S3AuctionOutcome.Cancelled&&lot.RecipientId==a.CharacterId,"AUC добровольная отмена до ставки возвращает listing fee и право вещи");
        var knife=a.Items.Single(i=>i.Template==S1ItemTemplate.Knife).Id;l=S3Auction.List(s,chars,a.CharacterId,knife,S3AuctionKind.FixedPrice,100,100,100,Now+6,G());lot=s.Lots.Single(x=>x.Id==l.LotId);money=a.Money;
        Reject(()=>S3Auction.TechnicalCancel(s,chars,G(),false,"QA причина",lot.Id,lot.Version,Now+7,G()),"AUC техническая отмена требует проверенного полномочия");
        S3Auction.TechnicalCancel(s,chars,G(),true,"QA причина",lot.Id,lot.Version,Now+7,G());
        Check(a.Money==money+1&&lot.TechnicalReason=="QA причина"&&lot.TechnicalAdministratorId!=Guid.Empty,"AUC техническая отмена сохраняет основание/автора и возвращает fee");
    }
    static void AuctionEscrow()
    {
        var a=Character(1000);var b=Character(1000);var d=Character(1000);var chars=Characters(a,b,d);var state=S3Auction.Create("qa");state.Settings.DurationsSeconds=new long[]{100};
        var tree=a.S3ExportTree(a.RifleId);var l=S3Auction.List(state,chars,a.CharacterId,a.RifleId,S3AuctionKind.Bidding,100,0,100,Now,G());var lot=state.Lots.Single();
        Check(a.Money==999&&tree.Items.All(i=>a.Items.All(j=>j.Id!=i.Id)),"AUC выставление удерживает полный UID tree и плату 1");
        S3Auction.Bid(state,chars,b.CharacterId,l.LotId,lot.Version,100,Now+1,G());S3Auction.Bid(state,chars,d.CharacterId,l.LotId,lot.Version,105,Now+2,G());
        Check(b.Money==900&&d.Money==895&&S3Auction.ReservedMoney(state,b.CharacterId)==100,"AUC перебитая ставка остаётся удержанной");
        S3Auction.Bid(state,chars,b.CharacterId,l.LotId,lot.Version,110,Now+3,G());
        Check(b.Money==890&&S3Auction.ReservedMoney(state,b.CharacterId)==110,"AUC повтор после перебивания удерживает только разницу 10");
        var version=lot.Version;Reject(()=>S3Auction.Bid(state,chars,d.CharacterId,l.LotId,version-1,115,Now+4,G()),"AUC конкурирующая старая версия отклонена");
        Reject(()=>S3Auction.Cancel(state,chars,a.CharacterId,l.LotId,version,Now+4,G()),"AUC продавец не отменяет после первой ставки");
        state.Settings.SaleFeePercent=99;state.Settings.BidStepPercent=99;
        state=Clone(state);chars=Copies(chars);lot=state.Lots.Single();
        S3Auction.SettleDue(state,chars,new HashSet<Guid>(),Now+10000,G());
        Check(lot.SavedSaleFeePercent==5&&lot.SaleFee==6&&chars[a.CharacterId].Money==1103&&chars[d.CharacterId].Money==1000&&chars[b.CharacterId].Money==890,"AUC offline/restart копия: сохранённая комиссия 6, возврат проигравшему и выручка");
        Check(lot.StorageStartedUnixSeconds==Now+100&&lot.RecipientId==b.CharacterId&&lot.Item.Items.Select(i=>i.Id).SequenceEqual(tree.Items.Select(i=>i.Id)),"AUC срок хранения от фактического календарного конца, UID сохранены");
        var money=chars.Values.Sum(c=>(long)c.Money);S3Auction.SettleDue(state,chars,new HashSet<Guid>(),Now+10001,G());
        Check(chars.Values.Sum(c=>(long)c.Money)==money&&S3Auction.ReservedMoney(state,b.CharacterId)==0,"AUC повтор settlement не повторяет деньги");
        S3Auction.Collect(state,chars,b.CharacterId,lot.Id,lot.Version,Now+10002,G());
        Check(lot.Status==S3AuctionStatus.Issued&&tree.Items.All(i=>chars[b.CharacterId].Items.Any(j=>j.Id==i.Id)),"AUC выдаёт полное исходное дерево единственному получателю");
        Reject(()=>S3Auction.Collect(state,chars,b.CharacterId,lot.Id,lot.Version,Now+10003,G()),"AUC повтор выдачи отклонён");
    }
    static void AuctionOverflowAndWarnings()
    {
        var seller=Character(int.MaxValue);var buyer=Character(1000);var chars=Characters(seller,buyer);var s=S3Auction.Create("qa");s.Settings.DurationsSeconds=new long[]{100};s.Settings.ListingFeePercent=0;s.Settings.StorageSeconds=100;s.Settings.ExtraStorageSeconds=20;
        var l=S3Auction.List(s,chars,seller.CharacterId,seller.RifleId,S3AuctionKind.FixedPrice,100,100,100,Now,G());var lot=s.Lots.Single();
        S3Auction.BuyNow(s,chars,buyer.CharacterId,l.LotId,lot.Version,Now+1,G());
        Check(seller.Money==int.MaxValue&&s.PendingCredits[seller.CharacterId]==95&&buyer.Money==900,"AUC переполнение кошелька сохраняет все 95 в PendingCredits");
        s=Clone(s);chars=Copies(chars);seller=chars[seller.CharacterId];buyer=chars[buyer.CharacterId];lot=s.Lots.Single();seller.Money-=50;
        Check(S3Auction.CollectMoney(s,chars,seller.CharacterId)==50&&s.PendingCredits[seller.CharacterId]==45,"AUC частичная выдача денежного права после копии рестарта");
        seller.Money-=45;Check(S3Auction.CollectMoney(s,chars,seller.CharacterId)==45&&!s.PendingCredits.ContainsKey(seller.CharacterId)&&S3Auction.CollectMoney(s,chars,seller.CharacterId)==0,"AUC остаток выдан без потери и повторного начисления");
        S3Auction.SettleDue(s,chars,new HashSet<Guid>(),Now+102,G());
        Check(lot.NeedsLoginWarning&&lot.Item!=null&&S3Auction.DeletionDeadline(s,lot)==0,"AUC offline expiry сохраняет вещь до доставки предупреждения");
        var warnings=S3Auction.StorageWarnings(s,buyer.CharacterId,Now+200);var warning=warnings.Single(w=>w.BlocksControl);
        Check(lot.OfflineWarningDeliveredUnixSeconds==0&&S3Auction.RequiresStorageWarningBeforeControl(s,buyer.CharacterId,Now+200),"AUC чтение DTO не подтверждает доставку");
        S3Auction.ConfirmStorageWarningDelivered(s,buyer.CharacterId,lot.Id,warning.Kind,warning.DeliveryToken,Now+200,G());
        s=Clone(s);lot=s.Lots.Single();S3Auction.ConfirmStorageWarningDelivered(s,buyer.CharacterId,lot.Id,warning.Kind,warning.DeliveryToken,Now+210,G());
        Check(lot.OfflineWarningDeliveredUnixSeconds==Now+200&&S3Auction.DeletionDeadline(s,lot)==Now+220,"AUC повторная доставка/копия рестарта не продлевает grace");
        S3Auction.SettleDue(s,chars,new HashSet<Guid>(),Now+220,G());Check(lot.Status==S3AuctionStatus.Deleted&&lot.Item==null,"AUC после grace удаляет вещь даже офлайн");
    }
    static (Guid World,S3SocietyState Society,S3StorageState Storage,S3SocietySettings Rules,S3StorageSettings StoreRules,Dictionary<Guid,ExpeditionState> Chars,Guid Leader,Guid Member) SocietyFixture()
    {
        var world=G();var a=Character(20000,-6,6);var b=Character(20000,-6,6);var rules=new S3SocietySettings{ServerId=world};
        foreach(var c in new[]{a,b})rules.Eligibility.Add(c.CharacterId,new S3SocietyEligibility{ServerId=world,Level=10,RegistrarReputation=100,PlayedSeconds=18000,IntroductoryChainCompleted=true});
        return(world,S3SocietyRules.CreateState(world),S3StorageRules.CreateState(world),rules,S3StorageRules.CreateDefaultSettings(world,rules),Characters(a,b),a.CharacterId,b.CharacterId);
    }
    static S3SocietyResult GroupCommand(S3SocietyState s,S3StorageState st,Dictionary<Guid,ExpeditionState> c,Guid a,S3SocietySettings r,S3SocietyCommand command,long now=Now)=>S3SocietyRules.Apply(s,st,c,a,G(),now,command,r);
    static void SocietyTests()
    {
        var f=SocietyFixture();var s=f.Society;var st=f.Storage;var c=f.Chars;var rules=f.Rules;
        rules.Eligibility[f.Leader].PlayedSeconds=17999;
        Reject(()=>GroupCommand(s,st,c,f.Leader,rules,new(){Action=S3SocietyAction.Create,Kind=S3SocietyKind.Squad,Name="Отряд QA",Tag="ОQA"}),"GRP отряд требует 5 часов");
        rules.Eligibility[f.Leader].PlayedSeconds=18000;c[f.Leader].Money=2000;
        var created=GroupCommand(s,st,c,f.Leader,rules,new(){Action=S3SocietyAction.Create,Kind=S3SocietyKind.Squad,Name="Отряд QA",Tag="ОQA"});var g=s.Groups.Single();
        Check(c[f.Leader].Money==1000&&g.Id==created.GroupId&&st.Bunkers.Count==1,"GRP минимальный баланс 2000 до отдельной платы 1000 без суммирования");
        Check(g.Members.Count==1,"GRP приглашение не является автоматическим вступлением");
        GroupCommand(s,st,c,f.Leader,rules,new(){Action=S3SocietyAction.Invite,GroupId=g.Id,TargetId=f.Member});
        Check(g.Members.Count==1,"GRP согласие игрока требуется после приглашения");
        GroupCommand(s,st,c,f.Member,rules,new(){Action=S3SocietyAction.AcceptInvitation,GroupId=g.Id});
        var rank=G();GroupCommand(s,st,c,f.Leader,rules,new(){Action=S3SocietyAction.DefineRank,GroupId=g.Id,RankId=rank,Name="Кадровик",Permissions=S3SocietyPermission.Ranks});
        GroupCommand(s,st,c,f.Leader,rules,new(){Action=S3SocietyAction.AssignRank,GroupId=g.Id,TargetId=f.Member,RankId=rank});
        Reject(()=>GroupCommand(s,st,c,f.Member,rules,new(){Action=S3SocietyAction.DefineRank,GroupId=g.Id,Name="Кассир",Permissions=S3SocietyPermission.TreasuryWithdraw}),"GRP ранг не выдаёт отсутствующее у него право");
        Reject(()=>GroupCommand(s,st,c,f.Member,rules,new(){Action=S3SocietyAction.Withdraw,GroupId=g.Id,Amount=1}),"GRP ручное снятие требует отдельного права");
        GroupCommand(s,st,c,f.Leader,rules,new(){Action=S3SocietyAction.Deposit,GroupId=g.Id,Amount=1000});
        var limit=S3SocietyRules.TreasuryLimit(g,rules);g.TreasuryBalance=limit;S3SocietyRules.CreditRefund(s,g.Id,100,f.Leader,G(),Now,"qa-refund",rules);
        Check(g.PendingRefunds==100&&S3SocietyRules.CreditIncome(s,g.Id,100,f.Leader,G(),Now,"qa-income",rules)==0,"GRP переполнение возврата сохранено, обычный избыток дохода потерян");
        S3SocietyRules.SpendTreasury(s,g.Id,f.Leader,70,G(),Now,"qa-spend",rules);
        Check(g.TreasuryBalance==limit&&g.PendingRefunds==30,"GRP расход автоматически освобождает место полному возврату");
        g.ReservedOperationIds.Add(G());
        Reject(()=>GroupCommand(s,st,c,f.Leader,rules,new(){Action=S3SocietyAction.Dissolve,GroupId=g.Id}),"GRP резерв операции блокирует роспуск");g.ReservedOperationIds.Clear();
        var bunker=st.Bunkers.Single();bunker.ProductionOperations.Add(G());
        Reject(()=>GroupCommand(s,st,c,f.Leader,rules,new(){Action=S3SocietyAction.Dissolve,GroupId=g.Id}),"GRP незавершённое производство блокирует роспуск");bunker.ProductionOperations.Clear();
        GroupCommand(s,st,c,f.Leader,rules,new(){Action=S3SocietyAction.Dissolve,GroupId=g.Id});
        Check(g.Dissolved&&g.Members.Count==0&&g.TreasuryBalance==0&&g.PendingRefunds==0&&bunker.Closed,"GRP роспуск аннулирует деньги/ожидающее и закрывает помещение");
        S3SocietyRules.Validate(s);S3StorageRules.Validate(st);
    }
    static void StorageAndTravel()
    {
        var f=SocietyFixture();var c=f.Chars;var a=c[f.Leader];var b=c[f.Member];var s=f.Society;var st=f.Storage;var r=f.StoreRules;
        a.X=4;a.Z=6;var root=a.RifleId;var tree=a.S3ExportTree(root);var ids=tree.Items.Select(x=>x.Id).ToHashSet();
        S3StorageRules.Apply(s,st,c,a.CharacterId,G(),Now,new(){Action=S3StorageAction.DepositPersonal,PointId="storage-main",ItemId=root},r);
        Check(ids.All(id=>a.Items.All(i=>i.Id!=id))&&st.Containers.Single().Items.Select(i=>i.Id).ToHashSet().SetEquals(ids),"BUN физическое личное хранение передаёт всё дерево без смены UID");
        r.PersonalStorageCapacityGrams=0;S3StorageRules.RefreshCalendar(st,Now+1,r);
        a.Z=180;S3StorageRules.Apply(s,st,c,a.CharacterId,G(),Now+1,new(){Action=S3StorageAction.WithdrawPersonal,PointId="storage-road",ItemId=root},r);
        Check(ids.All(id=>a.Items.Any(i=>i.Id==id))&&st.Containers.Single().Items.Count==0,"BUN снижение capacity сохраняет имущество и выдачу из другой точки");
        Reject(()=>S3StorageRules.Apply(s,st,c,a.CharacterId,G(),Now+2,new(){Action=S3StorageAction.DepositPersonal,PointId="storage-road",ItemId=root},r),"BUN сниженный лимит запрещает добавление");
        a.X=-6;a.Z=6;var personal=S3StorageRules.Apply(s,st,c,a.CharacterId,G(),Now,new(){Action=S3StorageAction.BuyPersonalBunker,PointId="shared"},r);var room=st.Bunkers.Single();
        Reject(()=>S3StorageRules.Apply(s,st,c,b.CharacterId,G(),Now,new(){Action=S3StorageAction.EnterBunker,BunkerId=room.Id,PointId="shared"},r),"BUN чужой личный бункер запрещён");
        long expiry=room.PaidUntilUnixSeconds;S3StorageRules.RefreshCalendar(st,expiry+1,r);Check(room.Debt==500&&room.DebtRecorded,"BUN первая просрочка фиксирует один старый период");
        r.PersonalRentPrice=700;st=Clone(st);room=st.Bunkers.Single();S3StorageRules.RefreshCalendar(st,expiry+1000000,r);
        Check(room.Debt==500&&room.RentPrice==700,"BUN копия рестарта/live цена не переписывают долг");
        int cash=a.Money;S3StorageRules.Apply(s,st,c,a.CharacterId,G(),expiry+1000000,new(){Action=S3StorageAction.RenewRent,BunkerId=room.Id},r);
        Check(a.Money==cash-1200&&room.Debt==0&&room.PaidUntilUnixSeconds==expiry+1000000+r.RentPeriodSeconds,"BUN погашение 500 плюс новый период 700 от now");
        a.X=8;a.Z=6;cash=a.Money;var travel=new S3StorageCommand{Action=S3StorageAction.Travel,PointId="guide-main",RouteId="camp-road",DestinationId="backup"};var op=G();
        Reject(()=>S3StorageRules.Apply(s,st,c,a.CharacterId,op,Now,travel,r),"TRV без reservation нет перехода");Check(a.Money==cash&&a.Z==6,"TRV отказ до reservation сохраняет деньги/позицию");
        r.TravelReservations.Add(op,new(){ActorId=a.CharacterId,OperationId=op,RouteId="camp-road",DestinationId="backup",ExpiresUnixSeconds=Now+100});
        S3StorageRules.RecordCombat(st,a.CharacterId,Now);Reject(()=>S3StorageRules.Apply(s,st,c,a.CharacterId,op,Now+119,travel,r),"TRV бой блокирует проводника 120 секунд");
        r.TravelReservations[op].ExpiresUnixSeconds=Now+121;S3StorageRules.Apply(s,st,c,a.CharacterId,op,Now+120,travel,r);
        Check(a.Money==cash-200&&a.Z==380,"TRV на границе combat оплачивает 200 и перемещает в подготовленную точку");
        var wrong=Clone(r);wrong.ServerId=G();Reject(()=>S3StorageRules.Apply(s,st,c,a.CharacterId,G(),Now,travel,wrong),"BUN/TRV другой server_id запрещён");
    }
    static void CupboardMembership()
    {
        var f=SocietyFixture();var a=f.Chars[f.Leader];var b=f.Chars[f.Member];var c=f.Chars;var s=f.Society;var st=f.Storage;var r=f.StoreRules;
        GroupCommand(s,st,c,f.Leader,f.Rules,new(){Action=S3SocietyAction.Create,Kind=S3SocietyKind.Squad,Name="Шкаф QA",Tag="ШQA"});var group=s.Groups.Single();var room=st.Bunkers.Single();
        GroupCommand(s,st,c,f.Leader,f.Rules,new(){Action=S3SocietyAction.Invite,GroupId=group.Id,TargetId=f.Member});GroupCommand(s,st,c,f.Member,f.Rules,new(){Action=S3SocietyAction.AcceptInvitation,GroupId=group.Id});
        foreach(var actor in new[]{f.Leader,f.Member})S3StorageRules.Apply(s,st,c,actor,G(),Now,new(){Action=S3StorageAction.EnterBunker,BunkerId=room.Id,PointId="shared"},r);
        var op=G();S3StorageRules.Apply(s,st,c,f.Member,op,Now,new(){Action=S3StorageAction.BuyEquipment,EquipmentKind=S3StorageEquipmentKind.Cupboard},r);var cupboard=st.Equipment.Single();
        S3StorageRules.Apply(s,st,c,f.Member,G(),Now,new(){Action=S3StorageAction.PlaceEquipment,EquipmentId=cupboard.Id,BunkerId=room.Id,Slot=0},r);
        a.X=b.X=cupboard.Position.X;a.Z=b.Z=cupboard.Position.Z;var uid=Add(a,S1ItemTemplate.Cloth,2);
        S3StorageRules.Apply(s,st,c,f.Leader,G(),Now,new(){Action=S3StorageAction.DepositCupboard,EquipmentId=cupboard.Id,ItemId=uid},r);
        Check(st.Containers.Single().Items.Any(i=>i.Id==uid),"BUN любой член группы пользуется шкафом вне ранговых прав склада");
        Reject(()=>GroupCommand(s,st,c,f.Leader,f.Rules,new(){Action=S3SocietyAction.Dissolve,GroupId=group.Id}),"BUN непустой шкаф блокирует роспуск");
        GroupCommand(s,st,c,f.Member,f.Rules,new(){Action=S3SocietyAction.Leave,GroupId=group.Id},Now+1);
        Check(cupboard.PlacementOwnerLeft&&!S3StorageRules.ServiceAvailable(s,st,cupboard,f.Leader,Now+1,r),"BUN выход владельца отключает работу шкафа и сохраняет собственность");
        Reject(()=>S3StorageRules.Apply(s,st,c,f.Leader,G(),Now+1,new(){Action=S3StorageAction.DepositCupboard,EquipmentId=cupboard.Id,ItemId=a.DetectorId},r),"BUN шкаф ушедшего владельца запрещает добавление");
        S3StorageRules.Apply(s,st,c,f.Leader,G(),Now+1,new(){Action=S3StorageAction.WithdrawCupboard,EquipmentId=cupboard.Id,ItemId=uid},r);
        Check(a.Items.Any(i=>i.Id==uid)&&st.Containers.Single().Items.Count==0,"BUN прежняя группа физически изымает остаток read-only шкафа");
        S3StorageRules.Apply(s,st,c,f.Member,G(),Now+2,new(){Action=S3StorageAction.RemoveEquipment,EquipmentId=cupboard.Id},r);
        Check(cupboard.BunkerId==Guid.Empty&&cupboard.OwnerId==f.Member&&cupboard.PaidUntilUnixSeconds==Now+604800,"BUN ушедший владелец снимает пустой шкаф без входа; срок сохранён");
        var eviction=S3StorageRules.EnforceAccess(s,st,c,Now+31,r);Check(eviction.Single().NeedsSafeExit&&!eviction.Single().Evicted,"BUN при потере членства нужен подготовленный безопасный выход");
        r.SafeExits[f.Member]=new(){X=-6,Z=6};eviction=S3StorageRules.EnforceAccess(s,st,c,Now+32,r);
        Check(eviction.Single().Evicted&&b.X==-6&&b.Z==6&&st.Visits.All(v=>v.CharacterId!=f.Member),"BUN после предупреждения утрата доступа выводит наружу без удаления имущества");
        S3StorageRules.Validate(st);S3SocietyRules.Validate(s);
    }
    static S3ProgressAccess ProgressAccess(Guid world)=>new(){ServerId=world,CanInteract=true,CanAccessPreparedQuest=true,ActionLocationId="zastava-services"};
    static S3QuestDefinition Quest(string id,int count=10,S3QuestScope scope=S3QuestScope.Personal,bool personal=false)=>new(){Id=id,Title="Проверка QA",GiverNpcId="qa-trader",Scope=scope,Repeatable=true,Objectives=new(){new(){Id="metal",Kind=S3QuestObjectiveKind.SubmitItem,ItemTemplate=S1ItemTemplate.Metal,Required=count,PersonalAcquisitionOnly=personal}},Reward=new(){Money=100,GeneralXp=100,Reputation=new(){new(){NpcId="qa-trader",Amount=10}},Items=new(){new(){Id="cloth",Template=S1ItemTemplate.Cloth,Quantity=3}}}};
    static void QuestProvenance()
    {
        var a=Character();var chars=Characters(a);var state=new S3ProgressState{ServerId=G()};var access=ProgressAccess(state.ServerId);var rules=new S3ProgressSettings();
        Check(S3ProgressRules.PreparedDefinitions(state).Count==4,"QST подготовленный каталог содержит четыре связных задания");
        var pre=Add(a,S1ItemTemplate.Metal,3);var accepted=S3ProgressRules.AcceptDefinition(state,chars,a.CharacterId,G(),Now,Quest("qa-personal",3,personal:true),Guid.Empty,access,rules);var run=accepted.RunId;state=accepted.State;chars=accepted.Characters;a=chars[a.CharacterId];
        Reject(()=>S3ProgressRules.Submit(state,chars,a.CharacterId,G(),Now+1,run,"metal",pre,3,access,rules),"QST старая/купленная добыча не удовлетворяет личному происхождению","PROVENANCE");
        var uid=Add(a,S1ItemTemplate.Metal,3);var evt=new S3AuthoritativeEvent{Id=G(),Actor=a.CharacterId,Unix=Now+2,Kind=S3ProgressEventKind.Gather,ItemId=uid,ItemTemplate=S1ItemTemplate.Metal,Quantity=3,Successful=true};
        var p=S3ProgressRules.ApplyEvent(state,chars,a.CharacterId,G(),Now+2,evt,access,rules);state=p.State;chars=p.Characters;
        Reject(()=>S3ProgressRules.ApplyEvent(state,chars,a.CharacterId,G(),Now+3,evt,access,rules),"QST один event_id не учитывается повторно","EVENT_DUPLICATE");
        var before=chars[a.CharacterId].Encode();p=S3ProgressRules.Submit(state,chars,a.CharacterId,G(),Now+3,run,"metal",uid,3,access,rules);
        Check(chars[a.CharacterId].Encode().SequenceEqual(before)&&p.Characters[a.CharacterId].Items.All(i=>i.Id!=uid)&&p.State.Provenance.All(x=>x.ItemId!=uid),"QST сдача атомарно изымает UID/provenance только из предложения");
        p=S3ProgressRules.Complete(p.State,p.Characters,a.CharacterId,G(),Now+4,run,access,rules);state=p.State;chars=p.Characters;var right=state.RewardRights.Single();
        Check(chars[a.CharacterId].Money==a.Money+100&&right.ItemsPending,"QST деньги сразу, предметы остаются бессрочным правом");
        state.Definitions=new(){Quest("qa-personal",3,personal:true)};state.Definitions[0].Reward.Items[0].Quantity=30;
        Check(right.Reward.Items.Single().Quantity==3,"QST награда завершённого прохождения независима от live каталога");
        var heavy=Copies(chars);for(int n=0;n<20&&!heavy[a.CharacterId].Overweight;n++)Add(heavy[a.CharacterId],S1ItemTemplate.Metal,20);
        var heavyBytes=heavy[a.CharacterId].Encode();var beforeRight=JsonConvert.SerializeObject(state);
        Reject(()=>S3ProgressRules.Claim(state,heavy,a.CharacterId,G(),Now+5,right.Id,new[]{new S3RewardChoice{ItemRewardId="cloth",Quantity=1}},access,rules),"QST перевес сохраняет предметы в ожидающем праве","REWARD_CAPACITY");
        Check(heavy[a.CharacterId].Encode().SequenceEqual(heavyBytes)&&JsonConvert.SerializeObject(state)==beforeRight,"QST отказ выдачи по весу не меняет право/инвентарь/деньги");
        Reject(()=>S3ProgressRules.AcceptDefinition(state,chars,a.CharacterId,G(),Now+5,Quest("qa-personal",3,personal:true),Guid.Empty,access,rules),"QST повторяемый квест ждёт полной выдачи награды","QUEST_PENDING");
        var operation=G();p=S3ProgressRules.Claim(state,chars,a.CharacterId,operation,Now+6,right.Id,new[]{new S3RewardChoice{ItemRewardId="cloth",Quantity=1}},access,rules);
        Check(p.State.RewardRights.Single().ItemsClaimed["cloth"]==1&&p.State.RewardRights.Single().ItemsPending,"QST частичная выдача сохраняет остаток 2");
        Reject(()=>S3ProgressRules.Claim(p.State,p.Characters,a.CharacterId,operation,Now+7,right.Id,new[]{new S3RewardChoice{ItemRewardId="cloth",Quantity=1}},access,rules),"QST persisted processed operation предотвращает повтор","OPERATION_DUPLICATE");
        p=S3ProgressRules.Claim(p.State,p.Characters,a.CharacterId,G(),Now+8,right.Id,new[]{new S3RewardChoice{ItemRewardId="cloth",Quantity=2}},access,rules);
        Check(!p.State.RewardRights.Single().ItemsPending,"QST последний остаток закрывает право");
    }
    static void PreparedQuestChain()
    {
        var a=Character();var chars=Characters(a);var state=new S3ProgressState{ServerId=G()};var access=ProgressAccess(state.ServerId);var rules=new S3ProgressSettings();
        Reject(()=>S3ProgressRules.Accept(state,chars,a.CharacterId,G(),Now,"zastava-workshop",Guid.Empty,access,rules),"QST подготовленная цепочка запрещает пропуск первого этапа");
        var p=S3ProgressRules.Accept(state,chars,a.CharacterId,G(),Now,"zastava-supply",Guid.Empty,access,rules);var run=p.RunId;var cloth=Add(p.Characters[a.CharacterId],S1ItemTemplate.Cloth,2);p=S3ProgressRules.Submit(p.State,p.Characters,a.CharacterId,G(),Now+1,run,"cloth",cloth,2,access,rules);p=S3ProgressRules.Complete(p.State,p.Characters,a.CharacterId,G(),Now+2,run,access,rules);
        Check(p.Characters[a.CharacterId].Money==a.Money+150&&p.State.RewardRights.Single().Reward.Items.Single().Quantity==2,"QST первый подготовленный этап выдаёт150 и право на2 бинта");
        p=S3ProgressRules.Accept(p.State,p.Characters,a.CharacterId,G(),Now+3,"zastava-workshop",Guid.Empty,access,rules);run=p.RunId;var metal=Add(p.Characters[a.CharacterId],S1ItemTemplate.Metal,3);var evt=new S3AuthoritativeEvent{Id=G(),Actor=a.CharacterId,Unix=Now+4,Kind=S3ProgressEventKind.Gather,Successful=true,ItemId=metal,ItemTemplate=S1ItemTemplate.Metal,Quantity=3};p=S3ProgressRules.ApplyEvent(p.State,p.Characters,a.CharacterId,G(),Now+4,evt,access,rules);p=S3ProgressRules.Submit(p.State,p.Characters,a.CharacterId,G(),Now+5,run,"metal",metal,3,access,rules);p=S3ProgressRules.Complete(p.State,p.Characters,a.CharacterId,G(),Now+6,run,access,rules);
        Check(S3ProgressRules.Eligibility(p.State,p.Characters[a.CharacterId]).IntroChainComplete&&p.Characters[a.CharacterId].Money==a.Money+400&&S3ProgressRules.HasAccess(p.State,a.CharacterId,"zastava-supply-repeat",Now+7),"QST вводная цепочка открывает eligibility отряда и repeat доступ");
        p=S3ProgressRules.Accept(p.State,p.Characters,a.CharacterId,G(),Now+7,"zastava-supply-repeat",Guid.Empty,access,rules);run=p.RunId;cloth=Add(p.Characters[a.CharacterId],S1ItemTemplate.Cloth,2);metal=Add(p.Characters[a.CharacterId],S1ItemTemplate.Metal,1);p=S3ProgressRules.Submit(p.State,p.Characters,a.CharacterId,G(),Now+8,run,"cloth",cloth,2,access,rules);p=S3ProgressRules.Submit(p.State,p.Characters,a.CharacterId,G(),Now+8,run,"metal",metal,1,access,rules);p=S3ProgressRules.Complete(p.State,p.Characters,a.CharacterId,G(),Now+9,run,access,rules);
        Check(p.State.Characters[a.CharacterId].CompletedQuestIds.Count==3&&p.Characters[a.CharacterId].Money==a.Money+500,"QST три подготовленных этапа завершаются связно без подмены каталога");
        var right=p.State.RewardRights.Single(x=>x.RunId==run);p=S3ProgressRules.Claim(p.State,p.Characters,a.CharacterId,G(),Now+10,right.Id,new[]{new S3RewardChoice{ItemRewardId="bandage",Quantity=1}},access,rules);p=S3ProgressRules.Accept(p.State,p.Characters,a.CharacterId,G(),Now+11,"zastava-supply-repeat",Guid.Empty,access,rules);
        Check(p.State.Runs.Count==4&&p.State.Runs.Last().Status==S3QuestStatus.Active,"QST repeat доступен после полной выдачи именно предыдущей repeat награды");
    }
    static void ReputationEvents()
    {
        var a=Character();var b=Character();var c=Characters(a,b);var s=new S3ProgressState{ServerId=G()};var access=ProgressAccess(s.ServerId);var rules=new S3ProgressSettings();var group=G();
        var damage=new S3AuthoritativeEvent{Id=G(),Actor=a.CharacterId,TargetCharacter=b.CharacterId,Unix=Now,Kind=S3ProgressEventKind.Combat,Successful=true,Hostile=true,Killed=true,DamageMilliHp=10500,AttackPenalty=2,ReputationGroupIds=new(){group}};
        var p=S3ProgressRules.ApplyEvent(s,c,a.CharacterId,G(),Now,damage,access,rules);
        Check(S3ProgressRules.Reputation(p.State,a.CharacterId,groupId:group)==-23&&p.State.ReputationEvents.Single().ValueDelta==-23,"REP attack2+damage10HP1+kill20 складываются в одном damage событии");
        Reject(()=>S3ProgressRules.ApplyEvent(p.State,p.Characters,a.CharacterId,G(),Now+1,damage,access,rules),"REP повтор damage_id не повторяет наказание");
        var help=new S3AuthoritativeEvent{Id=G(),Actor=a.CharacterId,TargetCharacter=b.CharacterId,Unix=Now+2,Kind=S3ProgressEventKind.Heal,Successful=true,Quantity=1,ReputationGroupIds=new(){group}};p=S3ProgressRules.ApplyEvent(p.State,p.Characters,a.CharacterId,G(),Now+2,help,access,rules);
        Check(S3ProgressRules.Reputation(p.State,a.CharacterId,groupId:group)==-22&&p.State.ReputationEvents.Count==2&&p.State.ReputationEvents.First().Hostile,"REP реальная помощь даёт1, журнал нападения остаётся");
        help.Id=G();help.TargetCharacter=a.CharacterId;help.Unix=Now+3;p=S3ProgressRules.ApplyEvent(p.State,p.Characters,a.CharacterId,G(),Now+3,help,access,rules);
        Check(S3ProgressRules.Reputation(p.State,a.CharacterId,groupId:group)==-22,"REP самолечение не считается помощью другому");
        foreach(int turnover in new[]{999,1}){var e=new S3AuthoritativeEvent{Id=G(),Actor=a.CharacterId,Unix=Now+4,Kind=S3ProgressEventKind.Trade,Successful=true,TradeTurnover=turnover,NpcId="qa"};p=S3ProgressRules.ApplyEvent(p.State,p.Characters,a.CharacterId,G(),Now+4,e,access,rules);}
        Check(S3ProgressRules.Reputation(p.State,a.CharacterId,"qa")==1,"REP дробный оборот999+1 накапливается без округления каждого запроса");
    }
    static (S3ProgressState State,Dictionary<Guid,ExpeditionState> Chars,S3ProgressAccess Access,S3ProgressSettings Rules,Guid Leader,Guid Member,Guid Run,Guid Group,List<S3GroupXpAward> GroupXp) GroupQuest(bool tenure=false)
    {
        var a=Character();var b=Character();var chars=Characters(a,b);var state=new S3ProgressState{ServerId=G()};var access=ProgressAccess(state.ServerId);var rules=new S3ProgressSettings();var group=G();
        access.CurrentMembers.Add(group,new(){new(){CharacterId=a.CharacterId,MembershipId=G(),JoinedUnix=Now-100,RewardEligible=true},new(){CharacterId=b.CharacterId,MembershipId=G(),JoinedUnix=Now-100,RewardEligible=true}});access.CanManageQuestGroups.Add(group);access.GroupRewardBonusPercent.Add(group,10);
        var p=S3ProgressRules.AcceptDefinition(state,chars,a.CharacterId,G(),Now,Quest("qa-group",10,S3QuestScope.Group),group,access,rules);var run=p.RunId;
        var metal=Add(p.Characters[a.CharacterId],S1ItemTemplate.Metal,9);p=S3ProgressRules.Submit(p.State,p.Characters,a.CharacterId,G(),Now+1,run,"metal",metal,9,access,rules);
        metal=Add(p.Characters[b.CharacterId],S1ItemTemplate.Metal,1);p=S3ProgressRules.Submit(p.State,p.Characters,b.CharacterId,G(),Now+2,run,"metal",metal,1,access,rules);
        if(tenure){access.CurrentMembers[group][1].MembershipId=G();access.CurrentMembers[group][1].JoinedUnix=Now+3;}
        p=S3ProgressRules.Complete(p.State,p.Characters,a.CharacterId,G(),Now+4,run,access,rules);
        return(p.State,p.Characters,access,rules,a.CharacterId,b.CharacterId,run,group,p.GroupXp);
    }
    static void QuestGroupTests()
    {
        var f=GroupQuest();Check(f.State.RewardRights.Count==2&&f.State.RewardRights.All(r=>r.Reward.Money==110&&r.Reward.GeneralXp==110),"QST ровно 10% вклада допускают личную награду, деньги/XP усилены");
        var t=GroupQuest(true);Check(t.State.RewardRights.Count==1&&t.State.RewardRights[0].CharacterId==t.Leader,"QST уход и вступление с новым tenure не переносят старый вклад");
        var right=f.State.RewardRights.Single(r=>r.CharacterId==f.Member);f.Access.CurrentMembers[f.Group].RemoveAll(m=>m.CharacterId==f.Member);f.Access.GroupRewardBonusPercent[f.Group]=0;
        var p=S3ProgressRules.Claim(f.State,f.Chars,f.Member,G(),Now+100000,right.Id,new[]{new S3RewardChoice{ItemRewardId="cloth",Quantity=1}},f.Access,f.Rules);
        Check(p.State.RewardRights.Single(r=>r.Id==right.Id).Reward.Money==110&&p.State.RewardRights.Single(r=>r.Id==right.Id).ItemsClaimed["cloth"]==1,"QST право не отменяется выходом/офлайн и не пересчитывает старый бонус");
        Check(f.GroupXp.Count==1&&f.GroupXp[0].Xp==100&&f.GroupXp[0].SourceId==f.Run,"QST XP группы формируется один раз на прохождение независимо от двух прав");
        Check(ApplyGroupXp(f.State.ServerId,f.Group,f.Leader,f.GroupXp)==4110,"GRP XP общего задания100 усиливается10% ровно один раз через SocietyRules");
    }
    static long ApplyGroupXp(Guid world,Guid id,Guid leader,List<S3GroupXpAward> awards)
    {
        var rank=G();var group=new S3SocietyGroup{Id=id,LeaderId=leader,InitialRankId=rank,Name="XP QA",Tag="XQA",CreatedUnixSeconds=Now-100,Experience=4000,Ranks=new(){new(){Id=rank}},Members=new(){new(){CharacterId=leader,RankId=rank,MembershipId=G(),JoinedUnixSeconds=Now-100}}};
        var society=S3SocietyRules.CreateState(world);society.Groups.Add(group);var rules=new S3SocietySettings{ServerId=world};S3SocietyRules.Validate(society);
        foreach(var award in awards)S3SocietyRules.AwardGroupExperience(society,award.GroupId,award.Xp,G(),Now+5,rules);return group.Experience;
    }
    static void QuestGroupReputationBonus()
    {var f=GroupQuest();Check(S3ProgressRules.Reputation(f.State,f.Leader,"qa-trader")==11&&S3ProgressRules.Reputation(f.State,f.Member,"qa-trader")==11,"GRP-006 общий бонус 10% усиливает репутацию 10 до 11");}
    static void QuestPersonalGroupBonus()
    {
        var a=Character();var chars=Characters(a);var state=new S3ProgressState{ServerId=G()};var access=ProgressAccess(state.ServerId);var group=G();access.CurrentMembers.Add(group,new(){new(){CharacterId=a.CharacterId,MembershipId=G(),JoinedUnix=Now-1,RewardEligible=true}});access.GroupRewardBonusPercent.Add(group,10);var rules=new S3ProgressSettings();
        var p=S3ProgressRules.AcceptDefinition(state,chars,a.CharacterId,G(),Now,Quest("qa-personal-bonus",1),Guid.Empty,access,rules);var run=p.RunId;var uid=Add(p.Characters[a.CharacterId],S1ItemTemplate.Metal,1);p=S3ProgressRules.Submit(p.State,p.Characters,a.CharacterId,G(),Now+1,run,"metal",uid,1,access,rules);p=S3ProgressRules.Complete(p.State,p.Characters,a.CharacterId,G(),Now+2,run,access,rules);
        Check(p.Characters[a.CharacterId].Money==a.Money+110&&p.Characters[a.CharacterId].Skills.GeneralXp==110&&S3ProgressRules.Reputation(p.State,a.CharacterId,"qa-trader")==11,"GRP-006 бонус группы усиливает личную награду участника");
        Check(p.GroupXp.Count==1&&p.GroupXp[0].Xp==10&&ApplyGroupXp(state.ServerId,group,a.CharacterId,p.GroupXp)==4011,"GRP XP личного задания10 усиливается10% ровно один раз через SocietyRules");
    }
    static byte[] Legacy1(Guid c,Guid rifle,Guid detector)
    {using var m=new MemoryStream();using var w=new BinaryWriter(m);w.Write(1);foreach(var id in new[]{c,rifle,detector,Guid.Empty})w.Write(id.ToByteArray());w.Write(18);w.Write(1500);w.Write(2);w.Write(true);w.Write(1f);w.Write(2f);w.Write(3f);w.Write(80f);return m.ToArray();}
    static byte[] Legacy2(ExpeditionState s)
    {using var m=new MemoryStream();using var w=new BinaryWriter(m);w.Write(2);w.Write(s.CharacterId.ToByteArray());w.Write(s.Money);w.Write(s.Quest);w.Write(s.StashTaken);w.Write(s.X);w.Write(s.Y);w.Write(s.Z);w.Write(s.Health);w.Write(s.Items.Count);foreach(var i in s.Items){w.Write(i.Id.ToByteArray());w.Write((byte)i.Template);w.Write(i.Quantity);w.Write((byte)i.Slot);w.Write(i.ParentId.ToByteArray());w.Write(i.ChargeSeconds);var b=Encoding.UTF8.GetBytes(i.Origin);w.Write((byte)b.Length);w.Write(b);}return m.ToArray();}
    static bool MatchesLegacyItems(ExpeditionState state,JArray expected)
        =>state.Items.Count==expected.Count&&expected.All(e=>state.Items.Any(i=>i.Id.ToString("D")== (string)e["id"]
            &&i.ParentId.ToString("D")== (string)e["parent"]&&(int)i.Template==(int)e["template"]&&(int)i.Slot==(int)e["slot"]
            &&i.Quantity==(int)e["quantity"]&&i.ChargeSeconds==(float)e["charge"]&&i.H==(float)e["h"]&&i.M==(float)e["m"]
            &&i.WaterMl==(int)e["water"]&&i.Contaminated==(bool)e["contaminated"]&&i.Origin==(string)e["origin"]));
    static void FormatsAndSkills()
    {
        var uid=G();var rifle=G();var detector=G();var old=Legacy1(uid,rifle,detector);var a=ExpeditionState.Decode(old);
        Check(old.Length==97&&a.SourceFormat==1&&a.Money==1500&&a.RifleId==rifle&&a.DetectorId==detector&&a.Ammunition==18,"Format1 независимая fixture сохраняет базу денег/UID/боезапаса");
        var twoBytes=Legacy2(a);var two=ExpeditionState.Decode(twoBytes);Check(two.SourceFormat==2&&two.Money==1500&&two.Items.Select(i=>i.Id).SequenceEqual(a.Items.Select(i=>i.Id)),"Format2 независимая fixture сохраняет все UID");
        foreach(var legacy in new[]{a,two})Check(ExpeditionState.Decode(legacy.Encode()).SourceFormat==6&&legacy.Items.All(i=>i.BoltState==S3BoltState.None&&i.ChamberState==S3ChamberState.None),"Format"+legacy.SourceFormat+" мигрирует в6 без выдачи weapon-state старому К-1");
        foreach(var payload in new[]{old,twoBytes})
        {Reject(()=>ExpeditionState.Decode(payload[..^1]),"Format"+BitConverter.ToInt32(payload)+" truncated rejected");Reject(()=>ExpeditionState.Decode(payload.Concat(new byte[]{0}).ToArray()),"Format"+BitConverter.ToInt32(payload)+" trailing rejected");}
        const string fixtures="tests/s3/DomainProbe/Fixtures/";
        var manifest=JObject.Parse(File.ReadAllText(fixtures+"legacy-fixtures.json"));var expectedItems=(JArray)manifest["items"];
        var archived=File.ReadAllBytes(fixtures+"format5-original.bin");
        Check(BitConverter.ToInt32(archived)==5&&Convert.ToHexString(SHA256.HashData(archived)).ToLowerInvariant()==(string)manifest["original_sha256"],"Format5 настоящий архив до M700 совпадает с прежним R4 SHA; Encode6 не использован");
        ExpeditionState legacy5=null;byte[] legacy5Bytes=null;
        foreach(int version in new[]{3,4,5})
        {
            var name="legacy-format"+version+".bin";var bytes=File.ReadAllBytes(fixtures+name);var expected=manifest["fixtures"][name];
            Check(BitConverter.ToInt32(bytes)==version&&bytes.Length==(int)expected["bytes"]&&Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()==(string)expected["sha256"],"Format"+version+" pinned old-layout fixture hash/length");
            var migrated=ExpeditionState.Decode(bytes);
            Check(migrated.SourceFormat==version&&migrated.NeedsMigration&&migrated.CharacterId.ToString("D")== (string)manifest["character_id"]&&migrated.Money==(int)manifest["money"]&&MatchesLegacyItems(migrated,expectedItems),"Format"+version+" сохраняет все старые UID/parent/slot/quantity/condition/water/charge и деньги");
            Check(migrated.Skills.GeneralXp==123456&&migrated.Skills.MedicineXp==5000&&migrated.Skills.CraftingXp==6050&&migrated.Skills.RepairXp==7200&&migrated.SurvivalQuest==(version>=4?4:0),"Format"+version+" ненулевые S2 XP и доступный progression tail сохранены");
            var xp=new[]{migrated.StrengthXp,migrated.EnduranceXp,migrated.WeaponsXp,migrated.GatheringXp,migrated.TradingXp,migrated.ArtifactSearchXp};
            Check(xp.SequenceEqual(version==5?new[]{8450,9800,11250,12800,14450,16200}:new int[6])&&migrated.CombatUntilUnixSeconds==(version==5?Now+120:0),"Format"+version+" Format5 XP/combat читается только при наличии старого хвоста");
            Check(migrated.Items.All(i=>i.BoltState==S3BoltState.None&&i.ChamberState==S3ChamberState.None)&&migrated.RifleId!=Guid.Empty&&migrated.ActiveMagazineCapacity==30&&migrated.ActiveLoadedAmmo==30&&migrated.Ammunition==60&&migrated.Items.All(i=>i.Template<S1ItemTemplate.M700),"Format"+version+" старый комплект К-1/магазины/60патронов сохранён без M700 и bolt/chamber");
            var round=ExpeditionState.Decode(migrated.Encode());
            Check(round.SourceFormat==6&&!round.NeedsMigration&&round.Money==migrated.Money&&MatchesLegacyItems(round,expectedItems)&&round.Skills.GeneralXp==123456&&round.GetSkillXp(S3Skill.Trading)==migrated.TradingXp&&round.CombatUntilUnixSeconds==migrated.CombatUntilUnixSeconds,"Format"+version+"→6 roundtrip без потери старого состояния");
            Reject(()=>ExpeditionState.Decode(bytes[..^1]),"Format"+version+" truncated old fixture rejected");Reject(()=>ExpeditionState.Decode(bytes.Concat(new byte[]{0}).ToArray()),"Format"+version+" trailing old fixture rejected");
            if(version==5){legacy5=migrated;legacy5Bytes=bytes;}
        }
        Check(legacy5.Encode().Length==legacy5Bytes.Length+2*legacy5.Items.Count,"Format6 добавляет ровно два weapon-state bytes на item; независимый Format5 их не содержит");
        var kit=S3SpawnRules.CreateDefaultSettings(G()).Kits.Single(k=>k.Base);var kitOwner=legacy5.Copy();kitOwner.ClearAllItems();kitOwner.ReplaceInventory(S3SpawnRules.BuildKitItems(kit,G()));kitOwner.Validate();var kitIds=kitOwner.Items.Select(i=>i.Id).ToArray();var kitRound=ExpeditionState.Decode(kitOwner.Encode());
        Check(kitRound.SourceFormat==6&&kitRound.Items.Count==16&&kitRound.Items.Select(i=>i.Id).SequenceEqual(kitIds)&&kitRound.RifleId!=Guid.Empty&&kitRound.ActiveMagazineCapacity==30&&kitRound.Ammunition==60&&kitRound.Items.All(i=>i.Template<S1ItemTemplate.M700),"Format6 подготовленный базовый kit сохраняет старый К-1/UID/60патронов без замены на M700");
        var current=a.Encode();Check(BitConverter.ToInt32(current)==6,"Current Encode действительно Format6");
        a.Vitals.Stamina=30;a.SetSkillXp(S3Skill.Endurance,500000);a.SetSkillXp(S3Skill.Strength,500000);a.SetSkillXp(S3Skill.Weapons,500000);a.TradingXp=12345;a.CombatUntilUnixSeconds=Now+120;
        Check(a.StaminaMaximum==125&&a.Vitals.Stamina==30&&a.StrengthCarryBonusGrams==10000&&Math.Abs(a.WeaponInstabilityMultiplier-.85f)<.00001,"PRO навык меняет пределы BAL без бесплатного восстановления stamina");
        a.Vitals.Stamina=125;a.SetSkillXp(S3Skill.Endurance,0);Check(a.Vitals.Stamina==100,"PRO снижение максимума только ограничивает stamina");
        var decoded=ExpeditionState.Decode(a.Encode());Check(decoded.SourceFormat==6&&decoded.CombatUntilUnixSeconds==Now+120&&decoded.TradingXp==12345&&decoded.StrengthXp==500000,"Format6 хранит развитие/combat вместе с персонажем");
        Reject(()=>ExpeditionState.Decode(current.Concat(new byte[]{0}).ToArray()),"Format6 лишний байт отклонён");Reject(()=>ExpeditionState.Decode(current[..^1]),"Format6 обрезанный хвост отклонён");
        a.AddSkillXp(S3Skill.Strength,int.MaxValue);Check(a.StrengthXp==500000,"PRO skill XP ограничен максимумом без переполнения");
    }
    static void SpawnTests()
    {
        var world=G();var a=Character(10000);var chars=Characters(a);var society=S3SocietyRules.CreateState(world);var state=S3SpawnRules.CreateState(world);var rules=S3SpawnRules.CreateDefaultSettings(world);var access=new S3SpawnAccess{ServerId=world,ActorId=a.CharacterId,SupplyOperatorNear=true};
        Reject(()=>S3SpawnRules.ProveNewBody(world,a,G(),Now),"SPN обычный вход не даёт дополнительный комплект");
        S3SpawnRules.Purchase(state,society,chars,a.CharacterId,G(),Now,S3SpawnKind.Kit,"reinforced",access,rules);
        var selection=S3SpawnRules.ResolveSelection(state,society,a.CharacterId,Now,"road","reinforced",access,rules);
        Check(selection.PointFallback&&!selection.KitFallback&&selection.Point.Id=="camp"&&selection.KitId=="reinforced"&&selection.BaseAlternatives.Count==2,"SPN недоступная точка заменяется независимо от доступного комплекта");
        var death=S2LifeRules.ProposeDeath(S2Rules.ProposeDamage(a,S2BodyPart.Head,100),G(),G(),DateTimeOffset.FromUnixTimeSeconds(Now));
        var newborn=S2LifeRules.ProposeRespawn(death.Character,G(),DateTimeOffset.FromUnixTimeSeconds(Now+180),1000,0,1000);var operation=G();var proof=S3SpawnRules.ProveNewBody(world,newborn,operation,Now+180);var money=newborn.Money;var before=newborn.Items.Select(i=>i.Id).ToHashSet();
        var kit=S3SpawnRules.ApplyKit(state,society,newborn,a.CharacterId,operation,Now+180,"reinforced",access,proof,rules);
        Check(kit.KitId=="reinforced"&&newborn.Money==money&&newborn.Items.All(i=>!before.Contains(i.Id))&&newborn.Items.Count==21,"SPN усиленный комплект заменяет базовый, не складывает и не выдаёт денег");
        var encoded=newborn.Encode();var replay=S3SpawnRules.ApplyKit(state,society,newborn,a.CharacterId,operation,Now+180,"reinforced",access,proof,rules);
        Check(replay.AlreadyApplied&&newborn.Encode().SequenceEqual(encoded),"SPN повтор той же выдачи не создаёт новые вещи");
        Reject(()=>S3SpawnRules.ApplyKit(state,society,newborn,a.CharacterId,G(),Now+180,"base",access,proof,rules),"SPN нельзя сменить комплект уже выданному телу");
        var staleDeath=newborn.Copy();staleDeath.BodyId=G();var staleOperation=G();var staleProof=S3SpawnRules.ProveNewBody(world,staleDeath,staleOperation,Now+180);
        Reject(()=>S3SpawnRules.ApplyKit(state,society,staleDeath,a.CharacterId,staleOperation,Now+180,"reinforced",access,staleProof,rules),"SPN прежняя смерть не выдаёт комплект ещё одному body UID","NEW_BODY_REPLAY");
        var originalEnd=state.PersonalRights.Single().ExpiresUnixSeconds;rules.Kits.Single(k=>k.Id=="reinforced").PersonalDurationSeconds=1;
        Check(state.PersonalRights.Single().ExpiresUnixSeconds==originalEnd,"SPN изменение длительности не меняет существующее право");
        selection=S3SpawnRules.ResolveSelection(state,society,a.CharacterId,originalEnd,"camp","reinforced",access,rules);
        Check(!selection.PointFallback&&selection.KitFallback&&selection.KitId=="base","SPN истёкший комплект не отменяет выбранную доступную точку");
    }
    static void AdministrationTests()
    {
        var world=G();var owner=G();var deputy=G();var outsider=G();var s=S3Administration.Create(world,owner);
        S3Administration.AssignRole(s,world,owner,G(),Now,s.Revision,deputy,S3WorldPermission.Economy|S3WorldPermission.Roles,"QA выдача");
        Reject(()=>S3Administration.AssignRole(s,world,deputy,G(),Now,s.Revision,outsider,S3WorldPermission.World,"QA запрет"),"ADM нельзя выдать отсутствующие локальные полномочия");
        Reject(()=>S3Administration.Change(s,G(),owner,G(),Now,s.Revision,"transfer.fee",2,"QA чужой мир"),"ADM другой мир не наследует owner права");
        var revision=s.Revision;var op=G();var audit=S3Administration.Change(s,world,deputy,op,Now,revision,"transfer.fee",2,"QA настройка");
        Check(s.Revision==revision+1&&audit.Before=="1"&&audit.After=="2"&&audit.Actor==deputy&&audit.Id==op,"ADM настройка меняется с автором/причиной/before-after/revision");
        Reject(()=>S3Administration.Change(s,world,deputy,G(),Now,revision,"transfer.fee",3,"QA старая версия"),"ADM конкурентная старая ревизия отклонена");
        Reject(()=>S3Administration.Change(s,world,deputy,G(),Now,s.Revision,"auction.limit",1.5m,"QA дробь"),"ADM целые лимиты не принимают дробь");
    }
    static void ChangeSetting(S3AdministrationState administration,Guid owner,string key,decimal value)
        =>S3Administration.Change(administration,administration.ServerId,owner,G(),Now,administration.Revision,key,value,"QA live T3");
    static (S3SocietyState Society,S3StorageState Storage,S3StorageSettings Settings,Dictionary<Guid,ExpeditionState> Chars,Guid Actor,S3AdministrationState Admin,S3StorageEquipment Equipment) LivePlaced(S3StorageEquipmentKind kind)
    {
        var f=SocietyFixture();var s=f.Society;var st=f.Storage;var chars=f.Chars;var actor=f.Leader;
        GroupCommand(s,st,chars,actor,f.Rules,new(){Action=S3SocietyAction.Create,Kind=S3SocietyKind.Squad,Name="Live QA",Tag="LQA"});
        var room=st.Bunkers.Single();S3StorageRules.Apply(s,st,chars,actor,G(),Now,new(){Action=S3StorageAction.EnterBunker,BunkerId=room.Id,PointId="shared"},f.StoreRules);
        S3StorageRules.Apply(s,st,chars,actor,G(),Now,new(){Action=S3StorageAction.BuyEquipment,EquipmentKind=kind},f.StoreRules);
        var equipment=st.Equipment.Single();S3StorageRules.Apply(s,st,chars,actor,G(),Now,new(){Action=S3StorageAction.PlaceEquipment,EquipmentId=equipment.Id,BunkerId=room.Id,Slot=0},f.StoreRules);
        chars[actor].X=equipment.Position.X;chars[actor].Z=equipment.Position.Z;
        return(s,st,f.StoreRules,chars,actor,S3Administration.Create(f.World,actor),equipment);
    }
    static void LiveServiceEligibility()
    {
        var f=LivePlaced(S3StorageEquipmentKind.Trader);var a=f.Chars[f.Actor];var issued=JsonConvert.SerializeObject(f.Storage);var cash=a.Money;var paid=f.Equipment.PaidUntilUnixSeconds;
        Check(S3StorageRules.ServiceAvailable(f.Society,f.Storage,f.Equipment,f.Actor,Now,f.Settings),"LIVE размещённый оплаченный торговец изначально доступен");
        ChangeSetting(f.Admin,f.Actor,"bunker.equipment.trader.group.level",2);
        var raised=S3LiveConfiguration.ApplyStorage(f.Settings,f.Admin);
        Check(!S3StorageRules.ServiceAvailable(f.Society,f.Storage,f.Equipment,f.Actor,Now+1,raised),"LIVE повышение minGroupLevel сразу отключает уже размещённую услугу");
        Check(JsonConvert.SerializeObject(f.Storage)==issued&&a.Money==cash&&f.Equipment.PaidUntilUnixSeconds==paid,"LIVE новый допуск сохраняет owner/ID/lease/слот/имущество без оплаты");
        Check(f.Settings.EquipmentOffers.Single(o=>o.Kind==S3StorageEquipmentKind.Trader).RequiredGroupLevel==1,"LIVE преобразование возвращает копию и не меняет prepared DTO");
        ChangeSetting(f.Admin,f.Actor,"bunker.equipment.trader.group.level",1);var restored=S3LiveConfiguration.ApplyStorage(f.Settings,f.Admin);
        Check(S3StorageRules.ServiceAvailable(f.Society,f.Storage,f.Equipment,f.Actor,Now+2,restored)&&a.Money==cash&&JsonConvert.SerializeObject(f.Storage)==issued,"LIVE снижение допуска восстанавливает услугу без покупки и потери состояния");
    }
    static void LiveCupboardCapacity()
    {
        var f=LivePlaced(S3StorageEquipmentKind.Cupboard);var a=f.Chars[f.Actor];var uid=Add(a,S1ItemTemplate.Cloth,2);var command=new S3StorageCommand{Action=S3StorageAction.DepositCupboard,EquipmentId=f.Equipment.Id,ItemId=uid};
        S3StorageRules.Apply(f.Society,f.Storage,f.Chars,f.Actor,G(),Now,command,f.Settings);var items=JsonConvert.SerializeObject(f.Storage.Containers.Single().Items);var lease=f.Equipment.PaidUntilUnixSeconds;var owner=f.Equipment.OwnerId;
        ChangeSetting(f.Admin,f.Actor,"bunker.cupboard.capacity",0);var reduced=S3LiveConfiguration.ApplyStorage(f.Settings,f.Admin);S3StorageRules.RefreshCalendar(f.Storage,Now+1,reduced);
        Check(f.Storage.Containers.Single().CapacityGrams==0&&JsonConvert.SerializeObject(f.Storage.Containers.Single().Items)==items,"LIVE снижение capacity шкафа сохраняет все вещи сверх нового лимита");
        var before=JsonConvert.SerializeObject(f.Storage);var characterBefore=a.Encode();command.ItemId=a.DetectorId;
        Reject(()=>S3StorageRules.Apply(f.Society,f.Storage,f.Chars,f.Actor,G(),Now+1,command,reduced),"LIVE reduced capacity запрещает добавление в шкаф","CAPACITY");
        Check(JsonConvert.SerializeObject(f.Storage)==before&&a.Encode().SequenceEqual(characterBefore),"LIVE отказ добавления не меняет имущество/деньги/UID");
        S3StorageRules.Apply(f.Society,f.Storage,f.Chars,f.Actor,G(),Now+1,new(){Action=S3StorageAction.WithdrawCupboard,EquipmentId=f.Equipment.Id,ItemId=uid},reduced);
        Check(a.Items.Single(i=>i.Id==uid).Quantity==2&&f.Storage.Containers.Single().Items.Count==0&&f.Equipment.OwnerId==owner&&f.Equipment.PaidUntilUnixSeconds==lease,"LIVE изъятие после снижения разрешено; UID/owner/lease сохранены");
        ChangeSetting(f.Admin,f.Actor,"bunker.cupboard.maximum",100000);ChangeSetting(f.Admin,f.Actor,"bunker.cupboard.expansion",100000);var hugeStep=S3LiveConfiguration.ApplyStorage(f.Settings,f.Admin);f.Equipment.Expansions=int.MaxValue;
        S3StorageRules.RefreshCalendar(f.Storage,Now+2,hugeStep);
        Check(f.Storage.Containers.Single().CapacityGrams==100000000,"LIVE Int32.MaxValue расширений ×100000000г ограничиваются maximum через long без overflow");
        int money=a.Money;Reject(()=>S3StorageRules.Apply(f.Society,f.Storage,f.Chars,f.Actor,G(),Now+2,new(){Action=S3StorageAction.ExpandCupboard,EquipmentId=f.Equipment.Id},hugeStep),"LIVE расширение предельного шкафа не переполняет saved expansions","CAPACITY");
        Check(a.Money==money&&f.Equipment.Expansions==int.MaxValue,"LIVE отказ предельного расширения не списывает деньги и не меняет expansions");
        S3StorageRules.Validate(f.Storage);
    }
    static void LiveIssuedDurations()
    {
        var f=LivePlaced(S3StorageEquipmentKind.Trader);var a=f.Chars[f.Actor];var room=f.Storage.Bunkers.Single();var roomEnd=room.PaidUntilUnixSeconds;var serviceEnd=f.Equipment.PaidUntilUnixSeconds;
        ChangeSetting(f.Admin,f.Actor,"bunker.equipment.trader.lease.price",77);ChangeSetting(f.Admin,f.Actor,"bunker.equipment.trader.lease.seconds",60);ChangeSetting(f.Admin,f.Actor,"bunker.rent.seconds",3600);
        var updated=S3LiveConfiguration.ApplyStorage(f.Settings,f.Admin);S3StorageRules.RefreshCalendar(f.Storage,Now+1,updated);
        Check(room.PaidUntilUnixSeconds==roomEnd&&f.Equipment.PaidUntilUnixSeconds==serviceEnd,"LIVE новая цена/период не переписывают выданные концы помещения и услуги");
        var money=a.Money;var op=G();S3StorageRules.Apply(f.Society,f.Storage,f.Chars,f.Actor,op,Now+1,new(){Action=S3StorageAction.BuyEquipment,EquipmentKind=S3StorageEquipmentKind.Trader},updated);
        Check(a.Money==money-77&&f.Storage.Equipment.Single(e=>e.Id==op).PaidUntilUnixSeconds==Now+61&&f.Equipment.PaidUntilUnixSeconds==serviceEnd,"LIVE новая покупка использует новую цену77/срок60с отдельно от прежней");
        money=a.Money;S3StorageRules.Apply(f.Society,f.Storage,f.Chars,f.Actor,G(),Now+2,new(){Action=S3StorageAction.RenewEquipment,EquipmentId=f.Equipment.Id},updated);
        Check(a.Money==money-77&&f.Equipment.PaidUntilUnixSeconds==serviceEnd+60,"LIVE продление прибавляет новый период к прежнему оплаченному концу");
        var world=f.Admin.ServerId;var spawn=S3SpawnRules.CreateState(world);var prepared=S3SpawnRules.CreateDefaultSettings(world);var emptySociety=S3SocietyRules.CreateState(world);var actor=Character();var other=Character();var characters=Characters(actor,other);var access=new S3SpawnAccess{ServerId=world,ActorId=actor.CharacterId,SupplyOperatorNear=true};
        foreach(var kind in new[]{S3SpawnKind.Point,S3SpawnKind.Kit})S3SpawnRules.Purchase(spawn,emptySociety,characters,actor.CharacterId,G(),Now,kind,kind==S3SpawnKind.Point?"road":"reinforced",access,prepared);
        var rightsBefore=JsonConvert.SerializeObject(spawn);var kitTree=JsonConvert.SerializeObject(prepared.Kits.Single(k=>k.Id=="reinforced").Items);
        ChangeSetting(f.Admin,f.Actor,"spawn.point.road.seconds",100);ChangeSetting(f.Admin,f.Actor,"spawn.kit.reinforced.seconds",200);ChangeSetting(f.Admin,f.Actor,"spawn.point.road.minimum.level",3);ChangeSetting(f.Admin,f.Actor,"spawn.kit.reinforced.minimum.level",2);
        var spawnSettings=S3LiveConfiguration.ApplySpawn(prepared,f.Admin);
        Check(JsonConvert.SerializeObject(spawn)==rightsBefore&&spawn.PersonalRights.All(r=>r.ExpiresUnixSeconds==Now+604800),"LIVE новые длительности spawn не переписывают уже выданные права");
        var clauses=spawnSettings.Points.Single(p=>p.Id=="road").Alternatives;
        Check(clauses.All(c=>c.MinimumLevel==3)&&clauses.Any(c=>c.RequirePersonalRight)&&clauses.Any(c=>c.RequireMembership&&c.RequireGroupRight)&&JsonConvert.SerializeObject(spawnSettings.Kits.Single(k=>k.Id=="reinforced").Items)==kitTree,"LIVE новые уровни сохраняют AND/OR membership/right и дерево комплекта");
        Check(spawnSettings.Points.Where(p=>p.Base).All(p=>p.Alternatives.Count==0)&&spawnSettings.Kits.Single(k=>k.Base).Alternatives.Count==0,"LIVE базовые fallback определения сохраняют свободный доступ");
        access.ActorId=other.CharacterId;access.Level=5;
        var point=S3SpawnRules.Purchase(spawn,emptySociety,characters,other.CharacterId,G(),Now+1,S3SpawnKind.Point,"road",access,spawnSettings);var kit=S3SpawnRules.Purchase(spawn,emptySociety,characters,other.CharacterId,G(),Now+1,S3SpawnKind.Kit,"reinforced",access,spawnSettings);
        Check(point.ExpiresUnixSeconds==Now+101&&kit.ExpiresUnixSeconds==Now+201,"LIVE новые права используют новые100/200с после изменения");
    }
    static void LiveInvalidChanges()
    {
        var world=G();var owner=G();var s=S3Administration.Create(world,owner);
        foreach(var change in new[]{("bunker.cupboard.maximum",49m),("bunker.room.1.group.level",4m),("bunker.room.2.slots",3m),("bunker.cupboard.capacity",.0005m),("unknown.qa.key",1m)})
        {
            string before=JsonConvert.SerializeObject(s);Reject(()=>ChangeSetting(s,owner,change.Item1,change.Item2),"LIVE недопустимая комбинация/точность/ключ отклонены: "+change.Item1);
            Check(JsonConvert.SerializeObject(s)==before,"LIVE отказ до изменения revision/Values/audit: "+change.Item1);
        }
        s.Revision=long.MaxValue;string snapshot=JsonConvert.SerializeObject(s);Reject(()=>ChangeSetting(s,owner,"guide.fee",201),"LIVE revision overflow отклонён до публикации");
        Check(JsonConvert.SerializeObject(s)==snapshot,"LIVE revision overflow не меняет значения и аудит");
        var prepared=S3SpawnRules.CreateDefaultSettings(G());Reject(()=>S3LiveConfiguration.ApplySpawn(prepared,s),"LIVE настройки другого server_id не применяются к DTO");
    }
    static void LiveLegacyDefaults()
    {
        // Именно 17 ключей присутствуют в исходном старом файле; число18 в handoff — описка.
        string[] legacyKeys={"transfer.fee","auction.listing","auction.sale","auction.step","auction.limit","auction.storage","auction.grace","quest.personal.limit","quest.group.limit","storage.personal.capacity","bunker.personal.rent","bunker.squad.rent","bunker.faction.rent","trader.interval","trader.step","trader.break","guide.fee"};
        var world=G();var owner=G();var current=S3Administration.Create(world,owner);var old=new S3AdministrationState{ServerId=world,Owner=owner,Revision=59,Roles=new(){[owner]=S3WorldPermission.All},Values=current.Values.Where(v=>legacyKeys.Contains(v.Key)).ToDictionary(v=>v.Key,v=>v.Value)};old.Values["guide.fee"]=321;
        var serialized=JsonConvert.SerializeObject(old);old=JsonConvert.DeserializeObject<S3AdministrationState>(serialized);var stateBefore=JsonConvert.SerializeObject(old);S3LiveConfiguration.Validate(old);
        var society=new S3SocietySettings{ServerId=world};var storage=S3StorageRules.CreateDefaultSettings(world,society);var spawn=S3SpawnRules.CreateDefaultSettings(world);var appliedSociety=S3LiveConfiguration.ApplySociety(society,old);var appliedStorage=S3LiveConfiguration.ApplyStorage(storage,old);var appliedSpawn=S3LiveConfiguration.ApplySpawn(spawn,old);
        Check(old.Values.Count==legacyKeys.Length&&old.Revision==59&&JsonConvert.SerializeObject(old)==stateBefore,"LIVE старый JSON без новых ключей читается без миграции/записи/revision");
        Check(appliedSociety.SquadCreationPrice==1000&&appliedSociety.SquadMinimumBalance==2000&&appliedStorage.CupboardMaximumGrams==300000&&appliedStorage.RoomSlots.SequenceEqual(new[]{4,8,12})&&appliedSpawn.Points.Single(p=>p.Id=="road").PersonalDurationSeconds==604800,"LIVE отсутствующие новые ключи получают согласованные Initial defaults");
        Check(appliedStorage.Routes.All(r=>r.FixedPrice==321)&&S3Administration.Value(old,"guide.fee")==321,"LIVE старое сохранённое переопределение продолжает действовать");
    }
    static void LiveMetadataIntegrity()
    {
        var definitions=S3Administration.Definitions;Console.WriteLine("INFO LIVE metadata total="+definitions.Length+" legacy=17 new="+S3LiveConfiguration.Definitions.Length);
        Check(definitions.Length==S3LiveConfiguration.Definitions.Length+17&&definitions.Length<=256&&definitions.Select(d=>d.Key).Distinct(StringComparer.Ordinal).Count()==definitions.Length,"LIVE whitelist сохраняет17 прежних ключей, уникален и помещается в256 entries");
        Check(definitions.All(d=>!string.IsNullOrWhiteSpace(d.Name)&&!string.IsNullOrWhiteSpace(d.Unit)&&d.Initial>=d.Minimum&&d.Initial<=d.Maximum&&d.Permission!=S3WorldPermission.None&&(!d.Integer||decimal.Truncate(d.Initial)==d.Initial)),"LIVE metadata русские названия/единицы/границы/права и целые defaults согласованы");
        var root=Path.GetFullPath("apps/unity/DevGame/Assets/DevGame/S1");var known=new HashSet<string>();var targets=new HashSet<string>{Path.Combine(root,"Runtime/S3LiveConfiguration.cs.meta"),Path.Combine(root,"Server/S3LiveConfigurationServer.cs.meta")};int targetCount=0;
        foreach(var file in Directory.EnumerateFiles(root,"*.meta",SearchOption.AllDirectories))
        {
            var match=System.Text.RegularExpressions.Regex.Match(File.ReadAllText(file),@"(?m)^guid: ([0-9a-f]{32})\s*$");
            if(targets.Contains(file)){Check(match.Success,"LIVE новый Unity GUID корректен: "+Path.GetFileName(file));targetCount++;}
            if(match.Success&&!known.Add(match.Groups[1].Value))throw new Exception("Повтор GUID в S1: "+file);
        }
        Check(targetCount==2,"LIVE оба новых meta присутствуют и GUID уникальны внутри S1");
    }
    static void LiveMemberCapacityBoundary()
    {
        var world=G();var owner=G();var administration=S3Administration.Create(world,owner);var prepared=new S3SocietySettings{ServerId=world};var defaults=S3LiveConfiguration.ApplySociety(prepared,administration);
        var faction=new S3SocietyGroup{Kind=S3SocietyKind.Faction,Experience=81000};var squad=new S3SocietyGroup{Kind=S3SocietyKind.Squad,Experience=81000};
        Check(S3SocietyRules.MemberLimit(faction,defaults)==110&&S3SocietyRules.MemberLimit(squad,defaults)==22,"LIVE member bound сохраняет default состав на уровне10:110/22");
        ChangeSetting(administration,owner,"group.faction.members.base",38);var accepted=S3LiveConfiguration.ApplySociety(prepared,administration);
        Check(S3SocietyRules.MemberLimit(faction,accepted)==128&&administration.Revision==1&&administration.RecentAudit.Count==1,"LIVE boundary38+9×10=128 принимается и публикуется одной revision");
        string before=JsonConvert.SerializeObject(administration);
        Reject(()=>ChangeSetting(administration,owner,"group.faction.members.base",39),"LIVE boundary39+9×10=129 отклоняется по атомарному лимиту128","128");
        Check(JsonConvert.SerializeObject(administration)==before,"LIVE boundary129 отказ сохраняет все Values/revision/roles/audit");
        Reject(()=>ChangeSetting(administration,owner,"group.squad.members.base",111),"LIVE squad111+9×2=129 также отклоняется по лимиту128","128");
        Check(JsonConvert.SerializeObject(administration)==before,"LIVE squad129 отказ до изменения Values/revision/audit");
        var keys=new[]{"group.faction.members.base","group.faction.members.per.level","group.squad.members.base","group.squad.members.per.level"};
        Check(S3Administration.Definitions.Where(d=>keys.Contains(d.Key)).Count()==4&&S3Administration.Definitions.Where(d=>keys.Contains(d.Key)).All(d=>d.Maximum==128&&d.Integer),"LIVE все четыре member metadata ограничены128 и целыми значениями");
    }
    static void R4GuideAt(S3SocietyState society,S3StorageState source,S3StorageSettings settings,Dictionary<Guid,ExpeditionState> characters,Guid actor,long timestamp,bool blocked,string label)
    {
        var state=Clone(source);var copies=Copies(characters);var beforeState=JsonConvert.SerializeObject(state);var beforeCharacter=copies[actor].Encode();var operation=G();
        settings.TravelReservations[operation]=new(){ActorId=actor,OperationId=operation,RouteId="camp-road",DestinationId="backup",ExpiresUnixSeconds=timestamp+1};
        var command=new S3StorageCommand{Action=S3StorageAction.Travel,PointId="guide-main",RouteId="camp-road",DestinationId="backup"};
        if(blocked)
        {
            Reject(()=>S3StorageRules.Apply(society,state,copies,actor,operation,timestamp,command,settings),"R4 Travel заблокирован: "+label,"TRAVEL_RESTRICTED");
            Check(JsonConvert.SerializeObject(state)==beforeState&&copies[actor].Encode().SequenceEqual(beforeCharacter),"R4 отказ сохраняет деньги/позицию/UID/LastCombat: "+label);
        }
        else
        {
            int money=copies[actor].Money;var result=S3StorageRules.Apply(society,state,copies,actor,operation,timestamp,command,settings);
            Check(result.Teleported&&copies[actor].Money==money-200&&copies[actor].X==0&&copies[actor].Z==380,"R4 Travel на разрешённой границе платит200 и перемещает: "+label);
        }
    }
    static void R4CombatLivePeriods()
    {
        var f=SocietyFixture();var actor=f.Leader;var character=f.Chars[actor];character.X=8;character.Z=6;var admin=S3Administration.Create(f.World,actor);var source=f.Storage;
        S3StorageRules.RecordCombat(source,actor,Now,120);
        ChangeSetting(admin,actor,"guide.combat.seconds",60);var shortened=S3LiveConfiguration.ApplyStorage(f.StoreRules,admin);
        Check(S3StorageRules.InCombat(source,actor,Now+60)&&source.Combat.Single().BlockedUntilUnixSeconds==Now+120,"R4 старый cached120 остаётся активным после новой границы60");
        foreach(var offset in new[]{59,60,61})
        {
            bool blocked=offset<60;Check(S3StorageRules.InCombat(source,actor,Now+offset,shortened.CombatPeriodSeconds)==blocked,"R4 period60 timestamp+"+offset);
            R4GuideAt(f.Society,source,shortened,f.Chars,actor,Now+offset,blocked,"period60 +"+offset);
        }
        ChangeSetting(admin,actor,"guide.combat.seconds",240);var extended=S3LiveConfiguration.ApplyStorage(f.StoreRules,admin);
        Check(!S3StorageRules.InCombat(source,actor,Now+180)&&source.Combat.Single().LastCombatUnixSeconds==Now,"R4 старый cached120 уже истёк, LastCombat сохранён для нового240");
        foreach(var offset in new[]{180,239,240,241})
        {
            bool blocked=offset<240;Check(S3StorageRules.InCombat(source,actor,Now+offset,extended.CombatPeriodSeconds)==blocked,"R4 period240 timestamp+"+offset);
            R4GuideAt(f.Society,source,extended,f.Chars,actor,Now+offset,blocked,"period240 +"+offset);
        }
        // Повторное получение известного события по настоящему доменному API обновляет cache,
        // а возврат периода60 должен примениться даже при оставшемся cached240.
        S3StorageRules.RecordCombat(source,actor,Now,240);ChangeSetting(admin,actor,"guide.combat.seconds",60);var restored=S3LiveConfiguration.ApplyStorage(f.StoreRules,admin);
        Check(source.Combat.Single().BlockedUntilUnixSeconds==Now+240&&S3StorageRules.InCombat(source,actor,Now+61)&&!S3StorageRules.InCombat(source,actor,Now+61,restored.CombatPeriodSeconds),"R4 переход240→60 игнорирует cached240 и не меняет LastCombat");
        R4GuideAt(f.Society,source,restored,f.Chars,actor,Now+61,false,"240→60 +61");
    }
    static void R4CombatReloadAndLateExtension()
    {
        if(outputDirectory.Length==0)throw new InvalidOperationException("Для R4 нужен каталог evidence результата");
        Directory.CreateDirectory(outputDirectory);var f=SocietyFixture();var actor=f.Leader;var a=f.Chars[actor];a.X=8;a.Z=6;a.CombatUntilUnixSeconds=Now+120;
        S3StorageRules.RecordCombat(f.Storage,actor,Now,120);var storagePath=Path.Combine(outputDirectory,"combat-storage-fixture.json");var characterPath=Path.Combine(outputDirectory,"combat-character-format5.bin");
        File.WriteAllText(storagePath,JsonConvert.SerializeObject(f.Storage));File.WriteAllBytes(characterPath,a.Encode());
        var reloaded=JsonConvert.DeserializeObject<S3StorageState>(File.ReadAllText(storagePath));var decoded=ExpeditionState.Decode(File.ReadAllBytes(characterPath));S3StorageRules.Validate(reloaded);
        Check(reloaded.Combat.Single().LastCombatUnixSeconds==Now&&reloaded.Combat.Single().BlockedUntilUnixSeconds==Now+120&&decoded.CombatUntilUnixSeconds==Now+120,"R4 дисковый reload synthetic storage/Format5 сохраняет LastCombat и старый конец120");
        var admin=S3Administration.Create(f.World,actor);ChangeSetting(admin,actor,"guide.combat.seconds",240);var settings=S3LiveConfiguration.ApplyStorage(f.StoreRules,admin);
        Check(S3StorageRules.InCombat(reloaded,actor,Now+180,settings.CombatPeriodSeconds)&&!S3StorageRules.InCombat(reloaded,actor,Now+180),"R4 повышение до240 после старых120 действует из persisted LastCombat");
        R4GuideAt(f.Society,reloaded,settings,f.Chars,actor,Now+180,true,"disk reload old120→240 +180");
        // Это чистая граница handoff по реальным RecordCombat/Format5. Сам серверный hook
        // отдельно прочитан в evidence, здесь он не исполняется и не подменяется mock-сервером.
        var rebuilt=S3StorageRules.CreateState(f.World);S3StorageRules.RecordCombat(rebuilt,actor,decoded.CombatUntilUnixSeconds-120,settings.CombatPeriodSeconds);
        Check(rebuilt.Combat.Single().LastCombatUnixSeconds==Now&&rebuilt.Combat.Single().BlockedUntilUnixSeconds==Now+240,"R4 реконструкция доменной записи из reload CombatUntil−120 сохраняет исходное время события");
        R4GuideAt(f.Society,rebuilt,settings,f.Chars,actor,Now+239,true,"reconstructed +239");R4GuideAt(f.Society,rebuilt,settings,f.Chars,actor,Now+240,false,"reconstructed +240");
        S3StorageRules.RecordCombat(reloaded,actor,Now-10,60);
        Check(reloaded.Combat.Single().LastCombatUnixSeconds==Now&&S3StorageRules.InCombat(reloaded,actor,Now+239,240),"R4 replay более старого события не сдвигает LastCombat назад и не снимает новый период240");
        S3StorageRules.RecordCombat(reloaded,actor,Now+200,60);
        Check(reloaded.Combat.Single().LastCombatUnixSeconds==Now+200&&S3StorageRules.InCombat(reloaded,actor,Now+439,240)&&!S3StorageRules.InCombat(reloaded,actor,Now+440,240),"R4 новое событие заново отсчитывает текущие240 от LastCombat с точной границей439/440");
        Reject(()=>S3StorageRules.InCombat(reloaded,actor,Now,0),"R4 неположительный период отклонён","COMBAT_PERIOD");
    }
    static void AuctionTechnicalCancelBids()
    {
        var seller=Character(1000);var first=Character(1000);var second=Character(1000);var unrelated=Character(123);var chars=Characters(seller,first,second,unrelated);var state=S3Auction.Create("qa");state.Settings.DurationsSeconds=new long[]{100};var root=seller.RifleId;var tree=seller.S3ExportTree(root);var listing=S3Auction.List(state,chars,seller.CharacterId,root,S3AuctionKind.Bidding,100,0,100,Now,G());var lot=state.Lots.Single();
        S3Auction.Bid(state,chars,first.CharacterId,lot.Id,lot.Version,100,Now+1,G());S3Auction.Bid(state,chars,second.CharacterId,lot.Id,lot.Version,105,Now+2,G());
        var unrelatedBytes=unrelated.Encode();var admin=G();S3Auction.TechnicalCancel(state,chars,admin,true,"QA отмена после ставок",lot.Id,lot.Version,Now+3,G());
        Check(seller.Money==1000&&first.Money==1000&&second.Money==1000&&unrelated.Encode().SequenceEqual(unrelatedBytes),"AUC техническая отмена после ставок полностью возвращает все escrow+listing fee без чужих money delta");
        Check(lot.Status==S3AuctionStatus.Pending&&lot.RecipientId==seller.CharacterId&&lot.Outcome==S3AuctionOutcome.TechnicalCancellation&&lot.EscrowsReleased&&lot.SaleFee==0,"AUC техническая отмена фиксирует seller itemPending и released escrow без sale fee");
        Check(lot.Item.Items.Select(i=>i.Id).SequenceEqual(tree.Items.Select(i=>i.Id))&&tree.Items.All(i=>chars.Values.All(c=>c.Items.All(j=>j.Id!=i.Id)))&&lot.TechnicalAdministratorId==admin,"AUC возврат сохраняет дерево UID только в pending и автора санкции");
        Reject(()=>S3Auction.TechnicalCancel(state,chars,admin,true,"QA повтор",lot.Id,lot.Version,Now+4,G()),"AUC повтор технической отмены не возвращает деньги повторно");
        Check(chars.Values.Sum(c=>(long)c.Money)==3123,"AUC итоговый денежный баланс равен исходному после полного возврата");
    }
    public static int Main(string[] args)
    {
        if(args.Length>1)filter=args[1];
        if(args.Length>0)outputDirectory=Path.GetDirectoryName(Path.GetFullPath(args[0]));
        Run("economy-exact-and-stock",EconomyTests);Run("treasury-and-semantic-quotes",TreasuryAndQuotes);Run("npc-partial-uid-tree",PartialTreeSale);
        Run("auction-held-offline-restart-copy",AuctionEscrow);Run("auction-overflow-and-warning",AuctionOverflowAndWarnings);
        Run("society-eligibility-ranks-obligations",SocietyTests);Run("storage-rent-travel",StorageAndTravel);
        Run("quest-provenance-partial-right",QuestProvenance);Run("quest-group-threshold-tenure",QuestGroupTests);
        Run("quest-group-reputation-bonus",QuestGroupReputationBonus);Run("quest-personal-group-bonus",QuestPersonalGroupBonus);
        Run("formats1to5-skills",FormatsAndSkills);Run("spawn-newbody-replay-fallback",SpawnTests);Run("administration-rights-audit",AdministrationTests);
        Run("economy-conservation",EconomyConservation);Run("auction-buyout-cancel",AuctionBuyoutCancel);Run("cupboard-membership",CupboardMembership);Run("prepared-quest-chain",PreparedQuestChain);Run("reputation-events",ReputationEvents);
        Run("live-service-eligibility",LiveServiceEligibility);Run("live-cupboard-capacity",LiveCupboardCapacity);Run("live-issued-durations",LiveIssuedDurations);Run("live-invalid-changes",LiveInvalidChanges);Run("live-legacy-defaults",LiveLegacyDefaults);Run("live-metadata-integrity",LiveMetadataIntegrity);Run("auction-technical-cancel-bids",AuctionTechnicalCancelBids);
        Run("live-member-capacity-boundary",LiveMemberCapacityBoundary);
        Run("r4-combat-live-periods",R4CombatLivePeriods);Run("r4-combat-reload-late-extension",R4CombatReloadAndLateExtension);
        var output=new{atUtc=DateTimeOffset.UtcNow,checks,scenarios=results,scope="pure product domains; restart means independent serialization copy, not durable recovery"};
        if(args.Length>0)File.WriteAllText(args[0],System.Text.Json.JsonSerializer.Serialize(output,new System.Text.Json.JsonSerializerOptions{WriteIndented=true}));
        int failures=results.Count(r=>(string)r.GetType().GetProperty("status").GetValue(r)=="FAIL");Console.WriteLine($"ИТОГ: {checks} проверок; {results.Count-failures}/{results.Count} сценариев PASS; {failures} FAIL");return failures==0?0:1;
    }
}
