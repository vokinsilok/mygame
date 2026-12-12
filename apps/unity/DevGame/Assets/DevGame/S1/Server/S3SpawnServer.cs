using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        S3SpawnSettings SpawnSettings(S3Realm realm,Guid actor,IDictionary<Guid,ExpeditionState> characters)
        {
            var settings=S3SpawnRules.CreateDefaultSettings(worldId);settings.Society=SocietySettings(realm,characters);
            settings.MaximumKitIssues=2048;settings.MaximumPersonalRights=4096;settings.MaximumGroupRights=1024;
            if(S4WorldEnabled)
            {
                BindS4SpawnPoint(settings.Points.Single(p=>p.Id=="camp"),"zastava","Застава");
                BindS4SpawnPoint(settings.Points.Single(p=>p.Id=="backup"),"depot","Депо");
                var station=new S3SpawnPoint{Id="station",Base=true,PersonalPrice=0};
                BindS4SpawnPoint(station,"station","Станция");settings.Points.Add(station);
            }
            else foreach(var point in settings.Points){
                if(point.Id=="camp"){point.X=game.spawnA.position.x;point.Y=game.spawnA.position.y;point.Z=game.spawnA.position.z;}
                if(point.Id=="backup"){point.X=game.spawnB.position.x;point.Y=game.spawnB.position.y;point.Z=game.spawnB.position.z;}
            }
            var storage=StorageSettings(realm,characters);
            foreach(var room in realm.Storage.Bunkers.Where(b=>S3StorageRules.CanEnter(realm.Society,realm.Storage,b,actor,DateTimeOffset.UtcNow.ToUnixTimeSeconds()))){
                var entrance=storage.Entrances.Single(e=>e.Id==room.EntranceId);var inside=S3StorageRules.InteriorPoint(room,entrance.Interior);
                settings.Points.Add(new S3SpawnPoint{Id="bunker-"+room.Id.ToString("N"),Name=room.Kind==S3StorageBunkerKind.Personal?"Личная комната":"Комната объединения",BunkerId=room.Id,X=inside.X,Y=inside.Y,Z=inside.Z,OutsideX=entrance.Outside.X,OutsideY=entrance.Outside.Y,OutsideZ=entrance.Outside.Z});
            }
            settings=ApplyS3SpawnConfiguration(realm,settings);AddS4TerritorySpawnDefinitions(realm,settings);settings.Validate();return settings;
        }
        void BindS4SpawnPoint(S3SpawnPoint point,string placeId,string name)
        {
            var position=S4Content.PreparedSpawnArrival(placeId);point.Name=name;
            point.X=point.OutsideX=position.x;point.Y=point.OutsideY=position.y;point.Z=point.OutsideZ=position.z;
        }
        S3SpawnAccess SpawnAccess(S3Realm realm,Guid actor,ExpeditionState state)
        {
            var group=S3SocietyRules.Membership(realm.Society,actor);var characters=new Dictionary<Guid,ExpeditionState>{{actor,state}};var society=SocietySettings(realm,characters);
            var access=new S3SpawnAccess{ServerId=worldId,ActorId=actor,Level=S3ProgressRules.GeneralLevel(state.Skills.GeneralXp),CurrentGroupId=group?.Id??Guid.Empty,CurrentGroupLevel=group==null?0:S3SocietyRules.Level(group,society),SupplyOperatorNear=ProgressAccess(realm,actor,characters).CanAccessPreparedQuest};
            if(realm.Progress.Characters.TryGetValue(actor,out var progress)){access.CompletedQuests=new List<string>(progress.CompletedQuestIds);foreach(var rep in progress.Reputation.Where(r=>!string.IsNullOrEmpty(r.NpcId)))access.Reputation[rep.NpcId]=rep.Value;}
            foreach(var room in realm.Storage.Bunkers.Where(b=>S3StorageRules.CanEnter(realm.Society,realm.Storage,b,actor,DateTimeOffset.UtcNow.ToUnixTimeSeconds())))access.AccessibleBunkers.Add(room.Id);
            AddS4TerritorySpawnAccess(realm,actor,access);return access;
        }
        void ApplyS3SpawnPurchase(S3Work work,JObject args)
        {
            var settings=SpawnSettings(work.Realm,work.Actor,work.Characters);var access=SpawnAccess(work.Realm,work.Actor,work.Characters[work.Actor]);
            S3SpawnRight right;
            if((bool?)args["group"]==true)right=S3SpawnRules.PurchaseGroupPoint(work.Realm.Spawn,work.Realm.Society,work.Characters,work.Actor,work.Operation,work.Now,(string)args["id"],access,settings);
            else right=S3SpawnRules.Purchase(work.Realm.Spawn,work.Realm.Society,work.Characters,work.Actor,work.Operation,work.Now,S3Enum<S3SpawnKind>(args,"kind"),(string)args["id"],access,settings);
            work.Message=right.GroupId==Guid.Empty?"Личное право оплачено до "+DateTimeOffset.FromUnixTimeSeconds(right.ExpiresUnixSeconds).ToString("dd.MM.yyyy HH:mm 'UTC'"):"Групповая точка оплачена из казны и открыта текущим участникам";
        }
        void ApplyS3SpawnSelection(S3Work work,JObject args)
        {
            var session=work.Sessions.FirstOrDefault(s=>s.Character==work.Actor)??throw new InvalidOperationException("Персонаж не подключён");var original=work.Characters[work.Actor];bool dead=original.Vitals.Life==S2LifeState.Dead;
            if(!dead&&!session.Player.ArrivalSelectionAllowed.Value)throw new InvalidOperationException("Выбор входа доступен после запуска мира");
            string requested=(string)args["point"]??"camp",kit=(string)args["kit"]??"base";
            if(!dead&&requested=="continue"){
                var safe=ReserveS3Point(work,work.Actor,new S3StoragePoint{X=original.X,Y=original.Y,Z=original.Z},false,CurrentBunkerId(work.Realm,work.Actor));
                if(safe!=null){original.X=safe.X;original.Y=safe.Y;original.Z=safe.Z;work.Message="Продолжение с сохранённым телом и имуществом";return;}
                if(S4WorldEnabled)throw new InvalidOperationException("Сохранённая точка пока не готова. Координаты сохранены; повторите позже");
                requested="camp";
            }
            var settings=SpawnSettings(work.Realm,work.Actor,work.Characters);var access=SpawnAccess(work.Realm,work.Actor,original);var selection=S3SpawnRules.ResolveSelection(work.Realm.Spawn,work.Realm.Society,work.Actor,work.Now,requested,kit,access,settings);
            PresentS3Geometry(work.Realm);ExpeditionState next=null;S3SpawnPoint chosen=null;
            Guid body=S1InventoryCatalog.DeterministicId(work.Operation,"s3-new-body");
            foreach(var point in new[]{selection.Point}.Concat(selection.BaseAlternatives).GroupBy(p=>p.Id).Select(g=>g.First())){
                var candidate=dead?S2LifeRules.ProposeRespawn(original,body,DateTimeOffset.FromUnixTimeSeconds(work.Now),point.X,point.Y,point.Z):original.Copy();work.Characters[work.Actor]=candidate;
                var safe=ReserveS3Point(work,work.Actor,new S3StoragePoint{X=point.X,Y=point.Y,Z=point.Z},true,point.BunkerId);if(safe==null)continue;
                candidate.X=safe.X;candidate.Y=safe.Y;candidate.Z=safe.Z;next=candidate;chosen=point;break;
            }
            if(next==null)throw new InvalidOperationException("Все разрешённые стартовые точки заняты или находятся в NLR. Останьтесь в меню и повторите позже");
            work.Characters[work.Actor]=next;
            if(dead){var proof=S3SpawnRules.ProveNewBody(worldId,next,work.Operation,work.Now);S3SpawnRules.ApplyKit(work.Realm.Spawn,work.Realm.Society,next,work.Actor,work.Operation,work.Now,selection.KitId,access,proof,settings);}
            if(chosen.BunkerId!=Guid.Empty)S3StorageRules.RegisterInteriorSpawn(work.Realm.Society,work.Realm.Storage,work.Actor,chosen.BunkerId,work.Now,StorageSettings(work.Realm,work.Characters));
            else work.Realm.Storage.Visits.RemoveAll(v=>v.CharacterId==work.Actor);
            next.Validate();work.Message=(dead?"Новое тело и комплект сохранены":"Вход с прежним телом и имуществом")+" · "+chosen.Name+(selection.PointFallback||selection.KitFallback?" · недоступный вариант заменён базовым":"");
        }
        JObject ProjectS3Spawns(Session session)
        {
            var state=session.State.Copy();var position=session.Player.transform.position;state.X=position.x;state.Y=position.y;state.Z=position.z;
            var characters=new Dictionary<Guid,ExpeditionState>{{session.Character,state}};var settings=SpawnSettings(s3Realm,session.Character,characters);var access=SpawnAccess(s3Realm,session.Character,state);long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var available=S3SpawnRules.Available(s3Realm.Spawn,s3Realm.Society,session.Character,now,access,settings);
            Func<S3SpawnOption,JObject> option=o=>new JObject{["id"]=o.Id,["name"]=o.Name,["base"]=o.Base,["group"]=o.GroupRight,["expires"]=o.PersonalExpiresUnixSeconds};
            var offers=new JArray();string spawnJson=null,societyJson=null;
            foreach(var point in settings.Points.Where(p=>p.PersonalPurchasable))offers.Add(SpawnOffer(session,state,settings,access,S3SpawnKind.Point,point.Id,point.Name,point.PersonalPrice,point.PersonalDurationSeconds,false,ref spawnJson,ref societyJson));
            foreach(var kit in settings.Kits.Where(k=>k.PersonalPurchasable))offers.Add(SpawnOffer(session,state,settings,access,S3SpawnKind.Kit,kit.Id,kit.Name,kit.PersonalPrice,kit.PersonalDurationSeconds,false,ref spawnJson,ref societyJson));
            if(access.CurrentGroupId!=Guid.Empty)foreach(var point in settings.Points.Where(p=>p.GroupPurchasable))offers.Add(SpawnOffer(session,state,settings,access,S3SpawnKind.Point,point.Id,point.Name,settings.GroupPointPrice,0,true,ref spawnJson,ref societyJson));
            return new JObject{["points"]=new JArray(available.Points.Select(option)),["kits"]=new JArray(available.Kits.Select(option)),["offers"]=offers,["arrivalAllowed"]=session.Player.ArrivalSelectionAllowed.Value,["respawnAt"]=state.Death?.RespawnAvailableUnixSeconds??0,["canRespawn"]=state.Vitals.Life==S2LifeState.Dead&&state.Death!=null&&now>=state.Death.RespawnAvailableUnixSeconds,["dead"]=state.Vitals.Life==S2LifeState.Dead};
        }
        JObject SpawnOffer(Session session,ExpeditionState state,S3SpawnSettings settings,S3SpawnAccess access,S3SpawnKind kind,string id,string name,int price,long duration,bool group,ref string spawnJson,ref string societyJson)
        {
            bool can=false;string reason="";
            try{
                long personalNow=group?0:DateTimeOffset.UtcNow.ToUnixTimeSeconds();Guid personalOperation=group?Guid.Empty:Guid.NewGuid();
                if(!group)S3SpawnRules.RequirePersonalPurchaseSupply(s3Realm.Spawn,s3Realm.Society,
                    new Dictionary<Guid,ExpeditionState>{{session.Character,state}},session.Character,personalOperation,personalNow,access,settings);
                // Один синхронный просмотр разделяет только исходный JSON; у каждого предложения свежие изменяемые копии.
                if(spawnJson==null)spawnJson=S3Json(s3Realm.Spawn);
                var spawn=JsonConvert.DeserializeObject<S3SpawnState>(spawnJson);
                if(societyJson==null)societyJson=S3Json(s3Realm.Society);
                var society=JsonConvert.DeserializeObject<S3SocietyState>(societyJson);var characters=new Dictionary<Guid,ExpeditionState>{{session.Character,state.Copy()}};long now=group?DateTimeOffset.UtcNow.ToUnixTimeSeconds():personalNow;
                if(group)S3SpawnRules.PurchaseGroupPoint(spawn,society,characters,session.Character,Guid.NewGuid(),now,id,access,settings);else S3SpawnRules.Purchase(spawn,society,characters,session.Character,personalOperation,now,kind,id,access,settings);can=true;
            }catch(InvalidOperationException e){reason=e.Message;}
            return new JObject{["kind"]=kind.ToString(),["id"]=id,["name"]=name,["price"]=price,["duration"]=duration,["group"]=group,["available"]=can,["reason"]=reason};
        }
    }
}
