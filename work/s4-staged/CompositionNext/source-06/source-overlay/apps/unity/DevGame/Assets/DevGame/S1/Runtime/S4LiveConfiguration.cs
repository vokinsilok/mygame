using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace DevGame.S1
{
    // Расширяет существующий registry встроенной админки. Никакого второго хранилища.
    // Начальные значения BAL-060..063; отсутствующие ключи старых документов не дописываются.
    public static class S4LiveConfiguration
    {
        public static readonly S3SettingDefinition[] Definitions=BuildDefinitions();
        static S3SettingDefinition[] BuildDefinitions()
        {
            var result=new List<S3SettingDefinition>();
            Action<string,string,decimal,decimal,decimal,string,bool> add=(key,name,initial,min,max,unit,integer)=>
                result.Add(new S3SettingDefinition("territory."+key,name,initial,min,max,unit,S3WorldPermission.World,integer));
            add("faction.limit","Территории: предел группировки",5,0,1000,"шт.",true);
            add("squad.limit","Территории: предел отряда",2,0,1000,"шт.",true);
            add("parallel.limit","Территории: параллельные бои основной стороны",1,1,128,"шт.",true);
            add("declaration.fee","Территории: плата за новую атаку",3000,0,1000000000,"₽",true);
            add("lead.seconds","Территории: минимальное опережение нового объявления",86400,0,604800,"с",true);
            add("horizon.seconds","Территории: горизонт новых объявлений",604800,1,2592000,"с",true);
            add("rest.seconds","Территории: перерыв после завершения боя",86400,0,2592000,"с",true);
            add("battle.seconds","Территории: длительность нового боя",2700,1,86400,"с",true);
            add("progress.maximum","Территории: шкала нового боя",100,1,100000,"п.п.",false);
            add("progress.rate","Территории: скорость за разницу участников нового боя",.2m,.001m,100,"п.п./с",false);
            add("progress.difference","Территории: предел разницы участников нового боя",5,1,128,"чел.",true);
            add("default.radius","Территории: исходный радиус зоны",60,1,10000,"м",false);
            add("default.lower","Территории: нижняя граница от центра",-10,-10000,10000,"м",false);
            add("default.upper","Территории: верхняя граница от центра",20,-10000,10000,"м",false);
            add("window.start","Территории: начало глобального окна МСК",1080,0,1439,"мин. от 00:00",true);
            add("window.end","Территории: конец глобального окна МСК",1380,1,1440,"мин. от 00:00",true);
            add("capture.money","Территории: казне за захват",5000,0,1000000000,"₽",true);
            add("capture.xp","Территории: группе за захват",500,0,1000000000,"XP",true);
            add("income.money.hour","Территории: доход казны за час",1000,0,1000000000,"₽/ч",true);
            add("income.xp.hour","Территории: развитие группы за час",100,0,1000000000,"XP/ч",true);
            add("income.period.seconds","Территории: период выплаты дохода",3600,60,2592000,"с",true);
            add("supply.percent","Территории: бонус снабжения",10,0,1000,"%",true);
            add("reward.zone.rate","Захват: вклад за секунду в зоне",.1m,0,1000,"балл/с",false);
            add("reward.useful.rate","Захват: вклад за полезную секунду",.2m,0,1000,"балл/с",false);
            add("reward.damage.rate","Захват: вклад за урон",.1m,0,1000,"балл/HP",false);
            add("reward.kill","Захват: вклад за убийство",20,0,1000000,"балл",false);
            add("reward.heal.rate","Захват: вклад за лечение",.1m,0,1000,"балл/HP",false);
            add("reward.rescue","Захват: вклад за спасение",30,0,1000000,"балл",false);
            add("reward.minimum","Захват: минимальный личный вклад",100,0,1000000000,"балл",false);
            add("reward.top","Захват: число мест награды с равными",5,1,128,"мест",true);
            add("reward.money.base","Захват: основа личных денег",100,0,1000000,"₽",true);
            add("reward.money.rate","Захват: деньги за балл",.5m,0,1000,"₽/балл",false);
            add("reward.money.cap","Захват: предел личных денег до множителя",2000,0,1000000,"₽",true);
            add("reward.xp.base","Захват: основа личного опыта",50,0,1000000,"XP",true);
            add("reward.xp.rate","Захват: опыт за балл",.2m,0,1000,"XP/балл",false);
            add("reward.xp.cap","Захват: предел личного опыта до множителя",1000,0,1000000,"XP",true);
            add("reward.winner.multiplier","Захват: множитель победившей стороны",1.25m,0,100,"×",false);
            add("reward.reputation.winner","Захват: репутация победившей стороны",5,0,2000,"балл",true);
            add("reward.reputation.other","Захват: репутация остальных",2,0,2000,"балл",true);
            add("reward.item.second.threshold","Захват: вклад для второй ступени предметов",500,0,1000000000,"балл",false);
            add("reward.item.first.count","Захват: меднаборы первой ступени",1,0,1000,"шт.",true);
            add("reward.item.second.count","Захват: меднаборы второй ступени",2,0,1000,"шт.",true);
            Action<string,string,decimal,decimal,decimal,string> vehicle=(key,name,initial,min,max,unit)=>
                result.Add(new S3SettingDefinition("vehicle."+key,name,initial,min,max,unit,S3WorldPermission.World,true));
            vehicle("garage.personal.limit","Транспорт: предел личного гаража",3,1,1000,"шт.");
            vehicle("garage.group.limit","Транспорт: предел гаража группы",10,1,1000,"шт.");
            vehicle("cargo.items.limit","Транспорт: новые места груза",1024,1,100000,"шт.");
            vehicle("hack.seconds","Транспорт: длительность нового взлома",120,1,86400,"с");
            vehicle("node.work.seconds","Транспорт: новая работа с узлом",60,1,86400,"с");
            vehicle("engine.work.seconds","Транспорт: новая работа с двигателем",300,1,86400,"с");
            vehicle("evacuation.seconds","Транспорт: длительность новой эвакуации",600,1,86400,"с");
            string[] ids={"car","offroad","truck","bus","motorcycle","quad","bicycle","boat","helicopter"};
            string[] names={"легковая","внедорожник","грузовик","автобус","мотоцикл","квадроцикл","велосипед","лодка","вертолёт"};
            int[] kilos={200,300,1500,500,30,60,15,200,400};
            for(int i=0;i<ids.Length;i++)
                result.Add(new S3SettingDefinition("vehicle.cargo."+ids[i],"Транспорт: груз, "+names[i],kilos[i],0,100000,"кг",S3WorldPermission.World));
            return result.ToArray();
        }

        public static void Validate(S3AdministrationState administration)
        {
            if(administration==null||administration.ServerId==Guid.Empty||administration.Revision<0||administration.Values==null)
                throw new InvalidOperationException("S4_LIVE_WORLD: повреждён профиль мира");
            foreach(var definition in Definitions)
            {
                decimal value=S3Administration.Value(administration,definition.Key);
                if(value<definition.Minimum||value>definition.Maximum||definition.Integer&&decimal.Truncate(value)!=value||
                    definition.Unit=="кг"&&decimal.Truncate(value*1000)!=value*1000)
                    throw new InvalidOperationException("Значение вне допустимых границ: "+definition.Name);
            }
            S4ZoneClimateConfiguration.Validate(administration);
            BuildTerritories(administration).Validate();
            S4VehicleRules.ValidateSettings(BuildVehicles(administration,S4VehicleSettings.Initial(administration.ServerId)));
        }

        public static S4PublishedProfile Prepare(Guid world,S3AdministrationState administration,S4VehicleSettings vehicleContent=null,S4ClimateSettings climateContent=null)
        {
            if(world==Guid.Empty||administration==null||administration.ServerId!=world)
                throw new InvalidOperationException("S4_LIVE_WORLD: настройки принадлежат другому миру");
            Validate(administration);
            var vehicles=vehicleContent==null?null:BuildVehicles(administration,vehicleContent);
            return new S4PublishedProfile(world,administration.Revision,BuildTerritories(administration),vehicles,S4ZoneClimateConfiguration.Zone(administration),S4ZoneClimateConfiguration.Climate(administration,climateContent));
        }

        static S4TerritorySettings BuildTerritories(S3AdministrationState a)
        {
            var r=new S4TerritoryRewardSettings{
                ZonePointsPerSecond=Read(a,"reward.zone.rate"),UsefulPointsPerSecond=Read(a,"reward.useful.rate"),
                DamagePointsPerHp=Read(a,"reward.damage.rate"),KillPoints=Read(a,"reward.kill"),
                HealPointsPerHp=Read(a,"reward.heal.rate"),RescuePoints=Read(a,"reward.rescue"),
                MinimumPoints=Read(a,"reward.minimum"),TopCount=Int(a,"reward.top"),
                MoneyBase=Int(a,"reward.money.base"),MoneyPerPoint=Read(a,"reward.money.rate"),MoneyCap=Int(a,"reward.money.cap"),
                XpBase=Int(a,"reward.xp.base"),XpPerPoint=Read(a,"reward.xp.rate"),XpCap=Int(a,"reward.xp.cap"),
                WinnerMultiplier=Read(a,"reward.winner.multiplier"),WinnerReputation=Int(a,"reward.reputation.winner"),OtherReputation=Int(a,"reward.reputation.other"),
                SecondItemPoints=Read(a,"reward.item.second.threshold"),FirstItemCount=Int(a,"reward.item.first.count"),SecondItemCount=Int(a,"reward.item.second.count")};
            return new S4TerritorySettings{
                FactionLimit=Int(a,"faction.limit"),SquadLimit=Int(a,"squad.limit"),MaximumParallelMainBattles=Int(a,"parallel.limit"),
                DeclarationFee=Long(a,"declaration.fee"),MinimumLeadMilliseconds=Milliseconds(a,"lead.seconds"),PlanningHorizonMilliseconds=Milliseconds(a,"horizon.seconds"),
                RestMilliseconds=Milliseconds(a,"rest.seconds"),BattleMilliseconds=Milliseconds(a,"battle.seconds"),
                MaximumProgress=Read(a,"progress.maximum"),ProgressPerDifferencePerSecond=Read(a,"progress.rate"),MaximumCountDifference=Int(a,"progress.difference"),Rewards=r,
                DefaultRadius=(double)Read(a,"default.radius"),DefaultLowerOffset=(double)Read(a,"default.lower"),DefaultUpperOffset=(double)Read(a,"default.upper"),
                DefaultWindows=new List<S4TerritoryWindow>{new S4TerritoryWindow{StartMinute=Int(a,"window.start"),EndMinute=Int(a,"window.end")}},
                DefaultBenefits=new S4TerritoryBenefits{CaptureMoney=Long(a,"capture.money"),CaptureGroupXp=Long(a,"capture.xp"),MoneyPerHour=Long(a,"income.money.hour"),
                    GroupXpPerHour=Long(a,"income.xp.hour"),PayoutPeriodMilliseconds=Milliseconds(a,"income.period.seconds"),SupplyBonusPercent=Int(a,"supply.percent")}};
        }

        static S4VehicleSettings BuildVehicles(S3AdministrationState a,S4VehicleSettings authored)
        {
            if(authored==null||authored.ServerId!=a.ServerId)throw new InvalidOperationException("S4_LIVE_VEHICLE_WORLD");
            var v=JsonConvert.DeserializeObject<S4VehicleSettings>(JsonConvert.SerializeObject(authored));
            Func<string,decimal> value=key=>S3Administration.Value(a,"vehicle."+key);
            v.PersonalGarageLimit=checked((int)value("garage.personal.limit"));v.GroupGarageLimit=checked((int)value("garage.group.limit"));
            v.MaximumCargoItems=checked((int)value("cargo.items.limit"));
            v.HackMilliseconds=checked((long)value("hack.seconds")*1000);v.NodeWorkMilliseconds=checked((long)value("node.work.seconds")*1000);
            v.EngineWorkMilliseconds=checked((long)value("engine.work.seconds")*1000);v.EvacuationMilliseconds=checked((long)value("evacuation.seconds")*1000);
            foreach(var model in v.Models)
            {
                string key="vehicle.cargo."+model.Id;
                if(Definitions.Any(d=>d.Key==key))model.CargoGrams=checked((int)(S3Administration.Value(a,key)*1000));
            }
            S4VehicleRules.ValidateSettings(v);return v;
        }

        // Авторские значения сохраняются. Только явно привязанные блоки следуют global revision.
        public static S4TerritoryDefinition ResolveDefinition(S4TerritoryDefinition source,S4TerritorySettings profile)
        {
            if(source==null||source.Windows==null||source.Windows.Any(x=>x==null)||source.Benefits==null)throw new InvalidOperationException("S4_LIVE_DEFINITION");
            var result=source.Copy();
            if(source.UseGlobalGeometry)
            {result.Radius=profile.DefaultRadius;result.HalfWidth=profile.DefaultRadius;result.HalfDepth=profile.DefaultRadius;
                result.LowerOffset=profile.DefaultLowerOffset;result.UpperOffset=profile.DefaultUpperOffset;}
            if(source.UseGlobalWindows)result.Windows=profile.DefaultWindows.Select(x=>x.Copy()).ToList();
            if(source.UseGlobalBenefits)
            {
                result.Benefits=profile.DefaultBenefits.Copy();
                // Услуги требуют отдельного контента/назначения и остаются свойством территории.
                result.Benefits.SpawnEnabled=source.Benefits.SpawnEnabled;result.Benefits.NpcEnabled=source.Benefits.NpcEnabled;result.Benefits.SupplyEnabled=source.Benefits.SupplyEnabled;
            }
            return result;
        }
        static decimal Read(S3AdministrationState a,string key)=>S3Administration.Value(a,"territory."+key);
        static int Int(S3AdministrationState a,string key)=>checked((int)Read(a,key));
        static long Long(S3AdministrationState a,string key)=>checked((long)Read(a,key));
        static long Milliseconds(S3AdministrationState a,string key)=>checked(Long(a,key)*1000);
    }

    // Опубликованный объект не отдаёт внутренние изменяемые DTO даже серверному caller.
    // Подготовка кандидата не публикует его; revision и world меняются единым immutable snapshot.
    public sealed class S4PublishedProfile
    {
        public Guid WorldId { get; }
        public long AdministrationRevision { get; }
        readonly S4TerritorySettings territories;
        readonly S4VehicleSettings vehicles;
        readonly S4ZoneSettings zone;
        readonly S4ClimateSettings climate;
        internal S4PublishedProfile(Guid world,long revision,S4TerritorySettings source,S4VehicleSettings vehicleSource,S4ZoneSettings zoneSource,S4ClimateSettings climateSource)
        {WorldId=world;AdministrationRevision=revision;territories=source.Copy();vehicles=CopyVehicles(vehicleSource);zone=zoneSource.Copy();climate=CopyClimate(climateSource);}
        public S4TerritorySettings Territories()=>territories.Copy();
        public S4ZoneSettings Zone()=>zone.Copy();
        public S4ClimateSettings Climate()=>CopyClimate(climate);
        static S4ClimateSettings CopyClimate(S4ClimateSettings source)=>JsonConvert.DeserializeObject<S4ClimateSettings>(JsonConvert.SerializeObject(source));
        public int MaximumParallelMainBattles=>territories.MaximumParallelMainBattles;
        public S4VehicleSettings Vehicles()=>CopyVehicles(vehicles);
        static S4VehicleSettings CopyVehicles(S4VehicleSettings source)=>source==null?null:
            JsonConvert.DeserializeObject<S4VehicleSettings>(JsonConvert.SerializeObject(source));
    }
}
