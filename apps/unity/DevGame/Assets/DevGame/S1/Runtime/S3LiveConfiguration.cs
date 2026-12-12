using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace DevGame.S1
{
    // Только подготовленные числовые поля установленного S3. Здесь нет состояния мира,
    // выданных прав, содержимого хранилищ или произвольных выражений администратора.
    public static class S3LiveConfiguration
    {
        public static readonly S3SettingDefinition[] Definitions=CreateDefinitions();

        static S3SettingDefinition[] CreateDefinitions()
        {
            var definitions=new List<S3SettingDefinition>();
            Action<string,string,decimal,decimal,decimal,string,S3WorldPermission,bool> add=(key,name,initial,min,max,unit,permission,integer)=>
                definitions.Add(new S3SettingDefinition(key,name,initial,min,max,unit,permission,integer));
            var economy=S3WorldPermission.Economy;var world=S3WorldPermission.World;var content=S3WorldPermission.Content;
            add("group.faction.creation.level","Создание группировки: уровень персонажа",10,1,50,"ур.",world,true);
            add("group.faction.creation.reputation","Создание группировки: репутация регистратора",100,0,1000,"ед.",world,true);
            add("group.faction.creation.price","Создание группировки: плата",10000,0,1000000,"₽",economy,true);
            add("group.squad.minimum.balance","Создание отряда: баланс до отдельной платы",2000,0,1000000,"₽",economy,true);
            add("group.squad.creation.price","Создание отряда: отдельная плата",1000,0,1000000,"₽",economy,true);
            add("group.squad.played.seconds","Создание отряда: наигранное время",18000,0,31536000,"с",world,true);
            add("group.squad.intro.required","Создание отряда: обязательная вводная цепочка",1,0,1,"0 — нет; 1 — да",content,true);
            add("group.maximum.level","Максимальный уровень объединения",10,1,10,"ур.",world,true);
            add("group.faction.members.base","Группировка: состав первого уровня",20,1,128,"чел.",world,true);
            add("group.faction.members.per.level","Группировка: прибавка состава за уровень",10,0,128,"чел. / ур.",world,true);
            add("group.squad.members.base","Отряд: состав первого уровня",4,1,128,"чел.",world,true);
            add("group.squad.members.per.level","Отряд: прибавка состава за уровень",2,0,128,"чел. / ур.",world,true);
            add("group.faction.treasury.per.level","Группировка: ёмкость казны за уровень",100000,1,1000000000,"₽ / ур.",economy,true);
            add("group.squad.treasury.per.level","Отряд: ёмкость казны за уровень",20000,1,1000000000,"₽ / ур.",economy,true);
            add("group.ranks.limit","Объединение: предел рангов",32,2,128,"шт.",world,true);
            add("group.requests.limit","Объединение: предел ожидающих согласий",128,1,1024,"шт.",world,true);
            add("group.consent.seconds","Срок приглашения и запроса контакта",604800,1,31536000,"с",world,true);
            add("storage.group.capacity","Общий склад группировки: вместимость",500,0,100000,"кг",economy,false);
            add("storage.container.items","Хранилище: предел предметов при добавлении",1024,1,10000,"шт.",world,true);
            add("bunker.personal.price","Покупка личной комнаты",5000,0,1000000,"₽",economy,true);
            add("bunker.rent.seconds","Новый оплачиваемый период помещения",604800,1,31536000,"с",economy,true);
            add("bunker.eviction.warning","Предупреждение перед выводом из комнаты",30,0,3600,"с",world,true);
            add("bunker.equipment.radius","Расстояние доступа к оснащению",3,.5m,5,"м",world,false);
            int[] slots={4,8,12},levels={1,3,6};
            for(int i=0;i<3;i++)
            {
                string prefix="bunker.room."+(i+1)+".";
                add(prefix+"slots","Комната уровня "+(i+1)+": места оснащения",slots[i],1,slots[i],"шт.",world,true);
                add(prefix+"group.level","Комната уровня "+(i+1)+": уровень группы",levels[i],1,10,"ур.",world,true);
                if(i>0)add(prefix+"price","Улучшение комнаты до уровня "+(i+1),i==1?10000:30000,0,1000000,"₽",economy,true);
            }
            var equipment=new[]{
                new{Key="cupboard",Name="Шкаф",Permanent=2000,Lease=200},
                new{Key="trader",Name="Торговец",Permanent=5000,Lease=1000},
                new{Key="quest",Name="Квестовый оператор",Permanent=5000,Lease=1000},
                new{Key="auction",Name="Аукционист",Permanent=5000,Lease=1000},
                new{Key="repair",Name="Ремонтный стол",Permanent=5000,Lease=1000},
                new{Key="guide",Name="Проводник",Permanent=5000,Lease=1000}
            };
            foreach(var item in equipment)
            {
                string prefix="bunker.equipment."+item.Key+".";
                add(prefix+"group.level",item.Name+": минимальный уровень группы",1,1,10,"ур.",world,true);
                add(prefix+"permanent.price",item.Name+": постоянная покупка",item.Permanent,0,1000000,"₽",economy,true);
                add(prefix+"lease.price",item.Name+": продление на период",item.Lease,0,1000000,"₽ / период",economy,true);
                add(prefix+"lease.seconds",item.Name+": новый оплачиваемый период",604800,1,31536000,"с",economy,true);
            }
            add("bunker.cupboard.capacity","Шкаф: начальная вместимость",100,0,100000,"кг",economy,false);
            add("bunker.cupboard.maximum","Шкаф: предельная вместимость",300,.001m,100000,"кг",economy,false);
            add("bunker.cupboard.expansion","Шкаф: прибавка вместимости",50,.001m,100000,"кг",economy,false);
            add("bunker.cupboard.expansion.price","Шкаф: цена расширения",1000,0,1000000,"₽",economy,true);
            add("guide.combat.seconds","Проводник: запрет после боевого события",120,1,3600,"с",world,true);
            add("guide.minimum.level","Проводник: минимальный уровень персонажа",1,1,50,"ур.",world,true);
            add("spawn.group.minimum.level","Покупка и использование групповой точки: уровень группы",3,1,10,"ур.",world,true);
            add("spawn.group.price","Групповая точка: плата из казны",10000,0,1000000,"₽",economy,true);
            add("spawn.point.road.enabled","Дорожный пост: доступность точки",1,0,1,"0 — нет; 1 — да",content,true);
            add("spawn.point.road.minimum.level","Дорожный пост: уровень персонажа",1,1,50,"ур.",world,true);
            add("spawn.point.road.price","Дорожный пост: личная покупка/продление",1000,0,1000000,"₽",economy,true);
            add("spawn.point.road.seconds","Дорожный пост: новый срок личного права",604800,1,31536000,"с",economy,true);
            add("spawn.kit.reinforced.enabled","Усиленное снабжение: доступность комплекта",1,0,1,"0 — нет; 1 — да",content,true);
            add("spawn.kit.reinforced.minimum.level","Усиленное снабжение: уровень персонажа",1,1,50,"ур.",world,true);
            add("spawn.kit.reinforced.price","Усиленное снабжение: покупка/продление права",2000,0,1000000,"₽",economy,true);
            add("spawn.kit.reinforced.seconds","Усиленное снабжение: новый срок личного права",604800,1,31536000,"с",economy,true);
            return definitions.ToArray();
        }

        public static void ValidateChange(S3AdministrationState administration,string key,decimal value)
        {
            if(administration==null||administration.Values==null)throw new InvalidOperationException("Повреждены настройки игрового мира");
            var candidate=new S3AdministrationState{ServerId=administration.ServerId,Revision=administration.Revision,
                Values=new Dictionary<string,decimal>(administration.Values,StringComparer.Ordinal)};
            candidate.Values[key]=value;Validate(candidate);
        }

        public static void Validate(S3AdministrationState administration)
        {
            if(administration==null||administration.ServerId==Guid.Empty||administration.Revision<0||administration.Values==null)
                throw new InvalidOperationException("Повреждены настройки игрового мира");
            // Старые документы не дописываются: отсутствующее поле читается как Initial.
            foreach(var definition in S3Administration.Definitions)
            {
                decimal value=administration.Values.TryGetValue(definition.Key,out var saved)?saved:definition.Initial;
                if(value<definition.Minimum||value>definition.Maximum||definition.Integer&&decimal.Truncate(value)!=value)
                    throw new InvalidOperationException("Значение вне допустимых границ: "+definition.Name);
                if(definition.Unit=="кг"&&decimal.Truncate(value*1000)!=value*1000)
                    throw new InvalidOperationException("Вместимость задаётся с точностью до одного грамма: "+definition.Name);
            }
            S4LiveConfiguration.Validate(administration);
            // Group completion and dissolution load all participants in one durable world transaction.
            decimal maxLevel=Read(administration,"group.maximum.level");
            foreach(string kind in new[]{"faction","squad"})if(Read(administration,"group."+kind+".members.base")+(maxLevel-1)*Read(administration,"group."+kind+".members.per.level")>128)
                throw new InvalidOperationException("Предельный состав объединения не должен превышать 128 человек: завершение заданий и роспуск сохраняются целиком");
            if(Read(administration,"bunker.cupboard.capacity")>Read(administration,"bunker.cupboard.maximum")||
                Read(administration,"bunker.cupboard.expansion")>Read(administration,"bunker.cupboard.maximum"))
                throw new InvalidOperationException("Начальная вместимость и шаг расширения шкафа не могут превышать его предел");
            for(int level=1;level<3;level++)
            {
                if(Read(administration,"bunker.room."+level+".slots")>Read(administration,"bunker.room."+(level+1)+".slots"))
                    throw new InvalidOperationException("Число мест оснащения не должно уменьшаться с уровнем комнаты");
                if(Read(administration,"bunker.room."+level+".group.level")>Read(administration,"bunker.room."+(level+1)+".group.level"))
                    throw new InvalidOperationException("Требуемый уровень группы не должен уменьшаться с уровнем комнаты");
            }
        }

        public static S3SocietySettings ApplySociety(S3SocietySettings prepared,S3AdministrationState administration)
        {
            RequireWorld(prepared?.ServerId??Guid.Empty,administration);return ApplySocietyCore(Copy(prepared),administration);
        }
        // Только свежий DTO с исключительно принадлежащими вызывающему изменяемыми дочерними объектами.
        // При ошибке DTO отбрасывается; авторитетные или разделяемые настройки сюда не передаются.
        public static S3SocietySettings ApplySocietyOwned(S3SocietySettings prepared,S3AdministrationState administration)
        {
            RequireWorld(prepared?.ServerId??Guid.Empty,administration);return ApplySocietyCore(prepared,administration);
        }
        static S3SocietySettings ApplySocietyCore(S3SocietySettings settings,S3AdministrationState administration)
        {
            settings.FactionCreationLevel=Int(administration,"group.faction.creation.level");
            settings.FactionCreationReputation=Int(administration,"group.faction.creation.reputation");
            settings.FactionCreationPrice=Int(administration,"group.faction.creation.price");
            settings.SquadMinimumBalance=Int(administration,"group.squad.minimum.balance");
            settings.SquadCreationPrice=Int(administration,"group.squad.creation.price");
            settings.SquadPlayedSeconds=Long(administration,"group.squad.played.seconds");
            settings.SquadRequiresIntroductoryChain=Int(administration,"group.squad.intro.required")==1;
            settings.MaximumLevel=Int(administration,"group.maximum.level");
            settings.FactionMemberBase=Int(administration,"group.faction.members.base");
            settings.FactionMemberPerLevel=Int(administration,"group.faction.members.per.level");
            settings.SquadMemberBase=Int(administration,"group.squad.members.base");
            settings.SquadMemberPerLevel=Int(administration,"group.squad.members.per.level");
            settings.FactionTreasuryPerLevel=Long(administration,"group.faction.treasury.per.level");
            settings.SquadTreasuryPerLevel=Long(administration,"group.squad.treasury.per.level");
            settings.GroupWarehouseGrams=Grams(administration,"storage.group.capacity");
            settings.MaximumRanks=Int(administration,"group.ranks.limit");
            settings.MaximumPendingRequests=Int(administration,"group.requests.limit");
            settings.ConsentLifetimeSeconds=Long(administration,"group.consent.seconds");
            settings.InitialRentPeriodSeconds=Long(administration,"bunker.rent.seconds");
            settings.InitialFactionRentPrice=Int(administration,"bunker.faction.rent");
            settings.InitialSquadRentPrice=Int(administration,"bunker.squad.rent");
            settings.Validate();return settings;
        }

        public static S3StorageSettings ApplyStorage(S3StorageSettings prepared,S3AdministrationState administration)
        {
            RequireWorld(prepared?.ServerId??Guid.Empty,administration);return ApplyStorageCore(Copy(prepared),administration,false);
        }
        // Только свежий DTO с исключительно принадлежащими вызывающему изменяемыми дочерними объектами.
        // При ошибке DTO отбрасывается; авторитетные или разделяемые настройки сюда не передаются.
        public static S3StorageSettings ApplyStorageOwned(S3StorageSettings prepared,S3AdministrationState administration)
        {
            RequireWorld(prepared?.ServerId??Guid.Empty,administration);return ApplyStorageCore(prepared,administration,true);
        }
        static S3StorageSettings ApplyStorageCore(S3StorageSettings settings,S3AdministrationState administration,bool ownsSociety)
        {
            settings.Society=ownsSociety?ApplySocietyOwned(settings.Society,administration):ApplySociety(settings.Society,administration);
            settings.PersonalStorageCapacityGrams=Grams(administration,"storage.personal.capacity");
            settings.MaximumContainerItems=Int(administration,"storage.container.items");
            settings.PersonalBunkerPrice=Int(administration,"bunker.personal.price");
            settings.PersonalRentPrice=Int(administration,"bunker.personal.rent");
            settings.SquadRentPrice=Int(administration,"bunker.squad.rent");
            settings.FactionRentPrice=Int(administration,"bunker.faction.rent");
            settings.RentPeriodSeconds=Long(administration,"bunker.rent.seconds");
            settings.EvictionWarningSeconds=Long(administration,"bunker.eviction.warning");
            settings.CombatPeriodSeconds=Long(administration,"guide.combat.seconds");
            settings.EquipmentAccessRadius=(float)Read(administration,"bunker.equipment.radius");
            settings.CupboardExpansionGrams=Grams(administration,"bunker.cupboard.expansion");
            settings.CupboardExpansionPrice=Int(administration,"bunker.cupboard.expansion.price");
            settings.CupboardMaximumGrams=Grams(administration,"bunker.cupboard.maximum");
            for(int i=0;i<3;i++)
            {
                settings.RoomSlots[i]=Int(administration,"bunker.room."+(i+1)+".slots");
                settings.RoomGroupLevels[i]=Int(administration,"bunker.room."+(i+1)+".group.level");
                if(i>0)settings.RoomUpgradePrices[i-1]=Int(administration,"bunker.room."+(i+1)+".price");
            }
            foreach(var offer in settings.EquipmentOffers)
            {
                string prefix="bunker.equipment."+EquipmentKey(offer.Kind)+".";
                offer.RequiredGroupLevel=Int(administration,prefix+"group.level");
                offer.PermanentPrice=Int(administration,prefix+"permanent.price");
                offer.LeasePrice=Int(administration,prefix+"lease.price");
                offer.LeasePeriodSeconds=Long(administration,prefix+"lease.seconds");
                if(offer.Kind==S3StorageEquipmentKind.Cupboard)offer.CapacityGrams=Grams(administration,"bunker.cupboard.capacity");
            }
            foreach(var route in settings.Routes)
            {
                route.FixedPrice=Int(administration,"guide.fee");
                if(route.Alternatives.Count==0)route.Alternatives.Add(new S3StorageTravelClause());
                // Каждая исходная AND-ветвь сохраняет репутацию/задания/места.
                foreach(var clause in route.Alternatives)clause.MinimumLevel=Math.Max(clause.MinimumLevel,Int(administration,"guide.minimum.level"));
            }
            settings.Validate();return settings;
        }

        public static S3SpawnSettings ApplySpawn(S3SpawnSettings prepared,S3AdministrationState administration)
        {
            RequireWorld(prepared?.ServerId??Guid.Empty,administration);return ApplySpawnCore(Copy(prepared),administration,false);
        }
        // Только свежий DTO с исключительно принадлежащими вызывающему изменяемыми дочерними объектами.
        // При ошибке DTO отбрасывается; авторитетные или разделяемые настройки сюда не передаются.
        public static S3SpawnSettings ApplySpawnOwned(S3SpawnSettings prepared,S3AdministrationState administration)
        {
            RequireWorld(prepared?.ServerId??Guid.Empty,administration);return ApplySpawnCore(prepared,administration,true);
        }
        static S3SpawnSettings ApplySpawnCore(S3SpawnSettings settings,S3AdministrationState administration,bool ownsSociety)
        {
            settings.Society=ownsSociety?ApplySocietyOwned(settings.Society,administration):ApplySociety(settings.Society,administration);
            settings.GroupPointMinimumLevel=Int(administration,"spawn.group.minimum.level");
            settings.GroupPointPrice=Int(administration,"spawn.group.price");
            var road=settings.Points.Single(p=>p.Id=="road");
            road.Enabled=Int(administration,"spawn.point.road.enabled")==1;
            road.PersonalPrice=Int(administration,"spawn.point.road.price");
            road.PersonalDurationSeconds=Long(administration,"spawn.point.road.seconds");
            foreach(var clause in road.Alternatives)
            {
                clause.MinimumLevel=Int(administration,"spawn.point.road.minimum.level");
                if(clause.RequireGroupRight)clause.MinimumGroupLevel=settings.GroupPointMinimumLevel;
            }
            var reinforced=settings.Kits.Single(k=>k.Id=="reinforced");
            reinforced.Enabled=Int(administration,"spawn.kit.reinforced.enabled")==1;
            reinforced.PersonalPrice=Int(administration,"spawn.kit.reinforced.price");
            reinforced.PersonalDurationSeconds=Long(administration,"spawn.kit.reinforced.seconds");
            foreach(var clause in reinforced.Alternatives)clause.MinimumLevel=Int(administration,"spawn.kit.reinforced.minimum.level");
            // Ни право доступа, ни выданный конец, ни дерево комплекта не меняются.
            // Base point/kit и AND/OR-флаги остаются подготовленным контентом.
            settings.Validate();return settings;
        }

        static string EquipmentKey(S3StorageEquipmentKind kind)
        {
            switch(kind)
            {
                case S3StorageEquipmentKind.Cupboard:return "cupboard";
                case S3StorageEquipmentKind.Trader:return "trader";
                case S3StorageEquipmentKind.QuestOperator:return "quest";
                case S3StorageEquipmentKind.Auction:return "auction";
                case S3StorageEquipmentKind.RepairTable:return "repair";
                case S3StorageEquipmentKind.Guide:return "guide";
                default:throw new InvalidOperationException("Неизвестный вид установленного оснащения");
            }
        }
        static void RequireWorld(Guid server,S3AdministrationState administration)
        {
            Validate(administration);
            if(server==Guid.Empty||server!=administration.ServerId)throw new InvalidOperationException("Настройки принадлежат другому игровому миру");
        }
        static T Copy<T>(T prepared)=>JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(prepared),
            new JsonSerializerSettings{ObjectCreationHandling=ObjectCreationHandling.Replace});
        static decimal Read(S3AdministrationState administration,string key)=>S3Administration.Value(administration,key);
        static int Int(S3AdministrationState administration,string key)=>checked((int)Read(administration,key));
        static long Long(S3AdministrationState administration,string key)=>checked((long)Read(administration,key));
        static int Grams(S3AdministrationState administration,string key)=>checked((int)(Read(administration,key)*1000));
    }
}
