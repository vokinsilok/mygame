using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace DevGame.S1
{
    [Flags]
    public enum S3WorldPermission { None=0, Moderation=1, Economy=2, World=4, Content=8, Audit=16, Roles=32, All=63 }
    [Serializable]
    public sealed class S3SettingDefinition
    {
        public string Key, Name, Unit;
        public decimal Minimum, Maximum, Initial;
        public S3WorldPermission Permission;
        public bool Integer;
        public S3SettingDefinition(string key,string name,decimal initial,decimal minimum,decimal maximum,string unit,S3WorldPermission permission,bool integer=false)
        {Key=key;Name=name;Initial=initial;Minimum=minimum;Maximum=maximum;Unit=unit;Permission=permission;Integer=integer;}
    }
    [Serializable]
    public sealed class S3AuditEntry
    {
        public Guid Id, Actor, Subject;
        public long Unix, Revision;
        public string Action, Reason, Before, After;
    }
    [Serializable]
    public sealed class S3AdministrationState
    {
        public Guid ServerId, Owner;
        public long Revision;
        public Dictionary<Guid,S3WorldPermission> Roles=new Dictionary<Guid,S3WorldPermission>();
        public Dictionary<string,decimal> Values=new Dictionary<string,decimal>();
        public S4WorldContentAdoption WorldContent;
        public List<S4ZoneCalendarEntry> ZoneCalendar=new List<S4ZoneCalendarEntry>();
        public List<S3AuditEntry> RecentAudit=new List<S3AuditEntry>();
        public S3AdministrationState Copy()=>JsonConvert.DeserializeObject<S3AdministrationState>(JsonConvert.SerializeObject(this));
    }
    public static class S3Administration
    {
        public static readonly S3SettingDefinition[] Definitions=new[]{
            new S3SettingDefinition("transfer.fee","Комиссия перевода",1,0,100,"%",S3WorldPermission.Economy),
            new S3SettingDefinition("auction.listing","Выставление лота",1,0,100,"%",S3WorldPermission.Economy),
            new S3SettingDefinition("auction.sale","Комиссия продажи",5,0,100,"%",S3WorldPermission.Economy),
            new S3SettingDefinition("auction.step","Шаг новых торгов",5,.01m,100,"%",S3WorldPermission.Economy),
            new S3SettingDefinition("auction.limit","Новые активные лоты",5,1,100,"шт.",S3WorldPermission.Economy,true),
            new S3SettingDefinition("auction.storage","Основное хранение",604800,60,31536000,"с",S3WorldPermission.Economy,true),
            new S3SettingDefinition("auction.grace","После офлайн-предупреждения",86400,60,31536000,"с",S3WorldPermission.Economy,true),
            new S3SettingDefinition("quest.personal.limit","Личные задания",10,1,100,"шт.",S3WorldPermission.Content,true),
            new S3SettingDefinition("quest.group.limit","Групповые задания",3,1,100,"шт.",S3WorldPermission.Content,true),
            new S3SettingDefinition("storage.personal.capacity","Личное хранилище",500,0,100000,"кг",S3WorldPermission.Economy),
            new S3SettingDefinition("bunker.personal.rent","Содержание личной комнаты",500,0,1000000,"₽ / период",S3WorldPermission.Economy,true),
            new S3SettingDefinition("bunker.squad.rent","Содержание отрядной комнаты",1000,0,1000000,"₽ / период",S3WorldPermission.Economy,true),
            new S3SettingDefinition("bunker.faction.rent","Содержание комнаты группировки",2000,0,1000000,"₽ / период",S3WorldPermission.Economy,true),
            new S3SettingDefinition("trader.interval","Обслуживание торговца",1800,1,31536000,"с",S3WorldPermission.Economy,true),
            new S3SettingDefinition("trader.step","Изменение запаса",20,1,200,"шт.",S3WorldPermission.Economy,true),
            new S3SettingDefinition("trader.break","Перерыв на границе запаса",900,1,31536000,"с",S3WorldPermission.Economy,true),
            new S3SettingDefinition("guide.fee","Услуга проводника",200,1,1000000,"₽",S3WorldPermission.Economy,true)
        }.Concat(S3LiveConfiguration.Definitions).Concat(S4LiveConfiguration.Definitions).Concat(S4ZoneClimateConfiguration.Definitions).ToArray();
        public static S3AdministrationState Create(Guid server,Guid owner)
        {
            if(server==Guid.Empty)throw new ArgumentException("Не указан игровой мир");
            var state=new S3AdministrationState{ServerId=server,Owner=owner};
            foreach(var d in Definitions)state.Values.Add(d.Key,d.Initial);
            if(owner!=Guid.Empty)state.Roles.Add(owner,S3WorldPermission.All);
            return state;
        }
        public static bool Has(S3AdministrationState state,Guid server,Guid actor,S3WorldPermission permission)
        {return state!=null&&state.ServerId==server&&actor!=Guid.Empty&&state.Roles.TryGetValue(actor,out var rights)&&(rights&permission)==permission;}
        public static decimal Value(S3AdministrationState state,string key)
        {var d=Definitions.Single(x=>x.Key==key);return state.Values.TryGetValue(key,out var value)?value:d.Initial;}
        public static S3AuditEntry Change(S3AdministrationState state,Guid server,Guid actor,Guid operation,long now,long expected,string key,decimal value,string reason)
        {
            var definition=Definitions.SingleOrDefault(d=>d.Key==key)??throw new InvalidOperationException("Настройка установленного контента не найдена");
            Require(state,server,actor,definition.Permission,expected,operation,reason);
            if(value<definition.Minimum||value>definition.Maximum||(definition.Integer&&decimal.Truncate(value)!=value))throw new InvalidOperationException("Значение вне допустимых границ: "+definition.Name);
            decimal before=Value(state,key);if(before==value)throw new InvalidOperationException("Значение не изменилось");
            S3LiveConfiguration.ValidateChange(state,key,value);
            long revision=checked(state.Revision+1);
            state.Values[key]=value;state.Revision=revision;
            return Record(state,actor,Guid.Empty,operation,now,"Настройка: "+key,reason,before.ToString(System.Globalization.CultureInfo.InvariantCulture),value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        public static S3AuditEntry AssignRole(S3AdministrationState state,Guid server,Guid actor,Guid operation,long now,long expected,Guid recipient,S3WorldPermission rights,string reason)
        {
            Require(state,server,actor,S3WorldPermission.Roles,expected,operation,reason);
            if(recipient==Guid.Empty||recipient==state.Owner||((int)rights&~(int)S3WorldPermission.All)!=0)throw new InvalidOperationException("Нельзя изменить эту локальную роль");
            var own=state.Roles[actor];if((own&rights)!=rights)throw new InvalidOperationException("Нельзя выдать отсутствующие у вас полномочия");
            state.Roles.TryGetValue(recipient,out var old);if(old==rights)throw new InvalidOperationException("Права не изменились");
            if(rights==S3WorldPermission.None)state.Roles.Remove(recipient);else state.Roles[recipient]=rights;
            state.Revision=checked(state.Revision+1);return Record(state,actor,recipient,operation,now,"Локальные права",reason,old.ToString(),rights.ToString());
        }
        public static S3AuditEntry CorrectMoney(S3AdministrationState state,Guid server,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid operation,long now,long expected,Guid recipient,int balance,string reason)
        {
            Require(state,server,actor,S3WorldPermission.Economy,expected,operation,reason);
            if(balance<0||!characters.TryGetValue(recipient,out var target))throw new InvalidOperationException("Недопустимый баланс или чужой персонаж");
            int old=target.Money;if(old==balance)throw new InvalidOperationException("Баланс не изменился");target.Money=balance;target.Validate();
            state.Revision=checked(state.Revision+1);return Record(state,actor,recipient,operation,now,"Коррекция денег",reason,old.ToString(),balance.ToString());
        }
        static void Require(S3AdministrationState state,Guid server,Guid actor,S3WorldPermission permission,long expected,Guid operation,string reason)
        {
            if(!Has(state,server,actor,permission))throw new InvalidOperationException("Нет локального права на эту операцию");
            if(expected!=state.Revision)throw new InvalidOperationException("Настройки изменились. Получите актуальную версию и подтвердите заново");
            if(operation==Guid.Empty||string.IsNullOrWhiteSpace(reason)||reason.Trim().Length<3||reason.Length>256)throw new InvalidOperationException("Укажите основание операции (3–256 символов)");
            if(state.RecentAudit.Any(e=>e.Id==operation))throw new InvalidOperationException("Операция уже применена");
        }
        static S3AuditEntry Record(S3AdministrationState state,Guid actor,Guid subject,Guid operation,long now,string action,string reason,string before,string after)
        {
            var entry=new S3AuditEntry{Id=operation,Actor=actor,Subject=subject,Unix=now,Revision=state.Revision,Action=action,Reason=reason.Trim(),Before=before,After=after};
            state.RecentAudit.Add(entry);while(state.RecentAudit.Count>200)state.RecentAudit.RemoveAt(0);
            // Полная запись отдельно входит в ту же world-транзакцию. Этот список — только окно UI.
            return entry;
        }
    }
}
