using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DevGame.World.Server;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        Guid CorpseRoomAtSnapshot(S3StorageState storage,Guid character)
        {
            if(storage==null||storage.ServerId!=worldId||storage.Visits==null||storage.Bunkers==null)
                throw new InvalidOperationException("S2_CORPSE_SCOPE_SNAPSHOT_REQUIRED: исходное пространство смерти недоступно");
            var visits=storage.Visits.Where(v=>v.CharacterId==character).ToArray();
            if(visits.Length>1)throw new InvalidDataException("S2_CORPSE_SCOPE_DUPLICATE_VISIT");
            if(visits.Length==0)return Guid.Empty; // Отсутствие посещения авторитетно только в этом точном снимке мира.
            Guid room=visits[0].BunkerId;
            if(room==Guid.Empty||storage.Bunkers.Count(b=>b.Id==room)!=1)
                throw new InvalidOperationException("S2_CORPSE_SCOPE_ROOM_MISSING: исходное помещение смерти не найдено");
            return room;
        }

        // Вызывается при подготовке, никогда внутри CommitWorldDurableAsync/recovery.
        // beforeStorage — тот же исходный снимок смерти, до изменений перехода и возрождения.
        WorldTransaction PrepareCorpseScopes(WorldTransaction raw,S3StorageState beforeStorage,IDictionary<Guid,ExpeditionState> poststates)
        {
            if(raw.ServerId!=worldId)throw new InvalidDataException("S2_CORPSE_SCOPE_WORLD_PARTITION");
            var entities=raw.Entities.Select(entity=>
            {
                if(entity.Kind!="corpse"||entity.Tombstone)return entity;
                var body=S2Corpse.Decode(entity.Payload);
                if(body.Id!=entity.EntityId||!S2Corpse.SupportsFormat(entity.FormatVersion)||BitConverter.ToInt32(entity.Payload,0)!=entity.FormatVersion)
                    throw new InvalidDataException("S2_CORPSE_SCOPE_ENTITY_BINDING");
                if(body.HasKnownSpace&&body.WorldId!=worldId)throw new InvalidDataException("S2_CORPSE_WORLD_MISMATCH");
                if(entity.ExpectedVersion!=0)return entity; // Пространство старого тела никогда не угадывается по владельцу.
                if(!poststates.TryGetValue(body.OwnerCharacterId,out var state)||state.CharacterId!=body.OwnerCharacterId||
                    state.Vitals.Life!=S2LifeState.Dead||state.BodyId!=body.BodyId||state.Items.Count!=0||
                    state.Death==null||state.Death.BodyId!=body.BodyId||state.Death.CorpseId!=body.Id||
                    state.Death.OperationId!=body.DeathOperationId||state.Death.DeathUnixSeconds!=body.DeathUnixSeconds||
                    state.Death.X!=body.X||state.Death.Y!=body.Y||state.Death.Z!=body.Z||
                    !raw.Characters.Any(c=>c.CharacterId==body.OwnerCharacterId)||
                    entity.ExpiresAt!=DateTimeOffset.FromUnixTimeSeconds(body.ExpiresUnixSeconds))
                    throw new InvalidDataException("S2_CORPSE_DEATH_SCOPE_BINDING");
                Guid room=CorpseRoomAtSnapshot(beforeStorage,body.OwnerCharacterId);
                if(body.HasKnownSpace&&(body.RoomId!=room||body.Space!=(room==Guid.Empty?S2CorpseSpace.Surface:S2CorpseSpace.Room)))
                    throw new InvalidDataException("S2_CORPSE_DEATH_SCOPE_MISMATCH");
                var scoped=body.WithSpace(worldId,room);
                return new EntityWrite(entity.EntityId,entity.Kind,entity.ExpectedVersion,S2Corpse.Format,scoped.Encode(),false,entity.ExpiresAt);
            }).ToArray();
            return new WorldTransaction(raw.ServerId,raw.ActorCharacterId,raw.OperationId,raw.Characters,entities,raw.Result,raw.OptionalResourceMutation,raw.OptionalIdentityWrite);
        }

        async Task<WorldTransaction> PrepareRestoreCorpseScope(WorldTransaction raw,ExpeditionState character)
        {
            // Startup имеет одного writer, recovery уже завершён. Читаем исходные durable посещения;
            // отсутствие загруженного s3Realm ещё не означает поверхность.
            var record=await store.ReadEntityAsync(worldId,S3Entity("storage"),lifetime.Token);
            S3StorageState storage;
            if(record==null){
                if(S4WorldEnabled)throw new InvalidOperationException("S2_CORPSE_SCOPE_RESTORE_STORAGE_REQUIRED");
                storage=new S3StorageState{ServerId=worldId}; // Доказанно прежний S2-мир без storage document.
            }
            else{
                if(record.Kind!="s3-storage")throw new InvalidDataException("S2_CORPSE_SCOPE_STORAGE_KIND");
                storage=S3Decode<S3StorageState>(record);S3StorageRules.Validate(storage);
            }
            return PrepareCorpseScopes(raw,storage,new Dictionary<Guid,ExpeditionState>{{character.CharacterId,character}});
        }

        S2Corpse DecodeStoredCorpse(WorldEntityRecord record)
        {
            if(record==null||record.Kind!="corpse"||!S2Corpse.SupportsFormat(record.FormatVersion))throw new InvalidDataException("S2_CORPSE_ENTITY_FORMAT");
            var bytes=record.Payload;var body=S2Corpse.Decode(bytes);
            if(BitConverter.ToInt32(bytes,0)!=record.FormatVersion||body.Id!=record.EntityId||
                record.ExpiresAt!=DateTimeOffset.FromUnixTimeSeconds(body.ExpiresUnixSeconds))throw new InvalidDataException("S2_CORPSE_ENTITY_BINDING");
            if(body.HasKnownSpace&&body.WorldId!=worldId)throw new InvalidDataException("S2_CORPSE_WORLD_MISMATCH");
            return body;
        }
        bool SameCorpseSpace(S2Corpse body,S3StorageState storage,Guid character)
        {
            if(body==null||!body.HasKnownSpace||body.WorldId!=worldId||storage==null||storage.ServerId!=worldId)return false;
            var visits=storage.Visits.Where(v=>v.CharacterId==character).ToArray();
            if(visits.Length>1)return false;
            if(visits.Length==0)return body.Space==S2CorpseSpace.Surface&&body.RoomId==Guid.Empty;
            return body.Space==S2CorpseSpace.Room&&body.RoomId!=Guid.Empty&&body.RoomId==visits[0].BunkerId&&storage.Bunkers.Count(b=>b.Id==body.RoomId)==1;
        }
        void RequireNewCorpseLootIntent(Session session)
        {
            if(session?.Player==null||session.Closing||session.Detached||session.Authority==null||!session.Authority.IsActive(Time.realtimeSinceStartupAsDouble))throw new InvalidOperationException("Сессия обыска завершена");
            if(session.Player.S3ControlBlocked.Value||session.Player.ArrivalSelectionAllowed.Value||session.Pending!=null||session.SurvivalJob!=null)throw new InvalidOperationException("Сначала завершите текущее действие или выберите вход в мир");
            if(session.State.Vitals.Life!=S2LifeState.Conscious||session.State.Vitals.Sleeping)throw new InvalidOperationException("Обыск сейчас недоступен");
        }
        void RequireCorpseAccess(Session session,WorldEntityRecord record,S2Corpse body)
        {
            if(!body.HasKnownSpace)throw new InvalidOperationException("Пространство старого тела не подтверждено. Обратитесь к администратору мира");
            if(session?.Player==null||session.Closing||session.Detached||session.Authority==null||!session.Authority.IsActive(Time.realtimeSinceStartupAsDouble)||
                session.State.Vitals.Life!=S2LifeState.Conscious||session.State.Vitals.Sleeping||record.Tombstone||
                DateTimeOffset.UtcNow>=record.ExpiresAt||!SameCorpseSpace(body,s3Realm?.Storage,session.Character)||
                Vector3.Distance(session.Player.transform.position,new Vector3(body.X,body.Y,body.Z))>2.5f)
                throw new InvalidOperationException("Тело недоступно в вашем пространстве или слишком далеко");
        }

        static Guid CorpsePageCursor(JObject args,string key)
        {
            if(args[key]?.Type!=JTokenType.String)throw new InvalidOperationException("Недопустимая страница разрешения тел");
            string text=(string)args[key];if(text=="")return Guid.Empty;
            if(!Guid.TryParseExact(text,"D",out var id)||id==Guid.Empty)throw new InvalidOperationException("Недопустимая страница разрешения тел");return id;
        }
        void ProjectCorpseScopeAdministration(S3Work work,JObject args)
        {
            if(!S3Administration.Has(work.Realm.Administration,worldId,work.Actor,S3WorldPermission.World))throw new InvalidOperationException("Нет локального права Мир");
            if(args.Properties().Count()!=2||args.Properties().Any(p=>p.Name!="afterCorpses"&&p.Name!="afterRooms"))throw new InvalidOperationException("Недопустимые поля страницы разрешения тел");
            Guid afterCorpse=CorpsePageCursor(args,"afterCorpses"),afterRoom=CorpsePageCursor(args,"afterRooms");
            var bodies=corpses.Values.Where(r=>!r.Tombstone&&r.ExpiresAt>DateTimeOffset.FromUnixTimeSeconds(work.Now)&&r.EntityId.CompareTo(afterCorpse)>0)
                .OrderBy(r=>r.EntityId).Select(r=>new{Record=r,Body=DecodeStoredCorpse(r)}).Where(r=>!r.Body.HasKnownSpace).Take(33).ToArray();
            var rooms=work.Realm.Storage.Bunkers.Where(b=>b.Id.CompareTo(afterRoom)>0).OrderBy(b=>b.Id).Take(33).ToArray();
            work.Detail["corpseScope"]=new JObject{
                ["revision"]=work.Realm.Administration.Revision,["afterCorpses"]=afterCorpse==Guid.Empty?"":afterCorpse.ToString("D"),["afterRooms"]=afterRoom==Guid.Empty?"":afterRoom.ToString("D"),
                ["corpses"]=new JArray(bodies.Take(32).Select(r=>new JObject{["id"]=r.Body.Id.ToString("D"),["version"]=r.Record.Version,["death"]=r.Body.DeathUnixSeconds,["expires"]=r.Body.ExpiresUnixSeconds,["x"]=r.Body.X,["y"]=r.Body.Y,["z"]=r.Body.Z})),
                ["rooms"]=new JArray(rooms.Take(32).Select(b=>new JObject{["id"]=b.Id.ToString("D"),["title"]=b.Kind.ToString()+" · "+b.Id.ToString("D"),["closed"]=b.Closed})),
                ["nextCorpses"]=bodies.Length>32?bodies[31].Body.Id.ToString("D"):"",["nextRooms"]=rooms.Length>32?rooms[31].Id.ToString("D"):""
            };
            work.Message="Закрытая страница старых тел: содержимое и чужие личные данные не передаются";
        }
        async Task ResolveLegacyCorpseScope(S3Work work,JObject args)
        {
            string reason=RequireS3DataEditor(work,args,S3WorldPermission.World,new[]{"corpse","version","revision","space","room","reason"});
            Guid id=S3Id(args,"corpse");
            if(args["version"]?.Type!=JTokenType.Integer||(long)args["version"]<1||args["space"]?.Type!=JTokenType.String||args["room"]?.Type!=JTokenType.String)
                throw new InvalidOperationException("Обновите версию и выберите пространство тела");
            string space=(string)args["space"],roomText=(string)args["room"];Guid room=Guid.Empty;
            if(space=="Surface"){if(roomText!="")throw new InvalidOperationException("Поверхность не принимает помещение");}
            else if(space=="Room"){
                if(!Guid.TryParseExact(roomText,"D",out room)||room==Guid.Empty||work.Realm.Storage.Bunkers.Count(b=>b.Id==room)!=1)
                    throw new InvalidOperationException("Выберите существующее помещение этого мира");
            }
            else throw new InvalidOperationException("Выберите поверхность или существующее помещение");
            if(!busyEntities.Add(id))throw new InvalidOperationException("Тело занято");work.CorpseLocks.Add(id);
            var record=await store.ReadEntityAsync(worldId,id,lifetime.Token);
            if(record==null||record.Tombstone||record.ExpiresAt<=DateTimeOffset.FromUnixTimeSeconds(work.Now))throw new InvalidOperationException("Тело недоступно или уже исчезло");
            var body=DecodeStoredCorpse(record);
            if(record.Version!=(long)args["version"]||body.HasKnownSpace)throw new InvalidOperationException("Тело уже изменилось. Обновите закрытую страницу и подтвердите заново");
            var resolved=body.WithSpace(worldId,room);
            work.AdditionalEntities.Add(new EntityWrite(id,"corpse",record.Version,S2Corpse.Format,resolved.Encode(),false,record.ExpiresAt));
            var before=new JObject{["corpse"]=id.ToString("D"),["version"]=record.Version,["space"]="Unknown",["expires"]=body.ExpiresUnixSeconds};
            var after=new JObject{["corpse"]=id.ToString("D"),["version"]=record.Version+1,["space"]=resolved.Space.ToString(),["world"]=worldId.ToString("D"),["room"]=room==Guid.Empty?"":room.ToString("D"),["expires"]=body.ExpiresUnixSeconds};
            RecordS3DataEdit(work,"Подтверждение исходного пространства старого тела",reason,before,after);
            work.Message="Исходное пространство тела подтверждено; вещи и срок исчезновения сохранены";
        }
        async Task RefreshResolvedCorpse(Guid id)
        {
            var record=await store.ReadEntityAsync(worldId,id,lifetime.Token);
            if(record==null||record.Tombstone)corpses.Remove(id);else{DecodeStoredCorpse(record);corpses[id]=record;}
        }
        async Task RefreshResolvedCorpses(S3Work work)
        {
            foreach(var id in work.CorpseLocks)await RefreshResolvedCorpse(id);
        }
    }
}
