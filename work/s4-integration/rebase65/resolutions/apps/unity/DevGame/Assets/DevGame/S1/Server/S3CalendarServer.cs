using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        S3WorldPresentation s3Presentation;
        bool S3SleepRoomAvailable(Session actor)
        {
            if(!s3Ready||actor?.Player==null||s3Presentation==null)return false;
            var visit=s3Realm.Storage.Visits.FirstOrDefault(v=>v.CharacterId==actor.Character&&v.InvalidSinceUnixSeconds==0);
            if(visit==null)return false;var room=s3Realm.Storage.Bunkers.FirstOrDefault(b=>b.Id==visit.BunkerId);
            return room!=null&&S3StorageRules.CanEnter(s3Realm.Society,s3Realm.Storage,room,actor.Character,DateTimeOffset.UtcNow.ToUnixTimeSeconds())&&(S4WorldEnabled?s3Presentation.IsRoomCollisionReady(room.Id,actor.Player.transform.position,.3f):s3Presentation.IsRoomCollisionReady(actor.Player.transform.position,.3f));
        }
        void PresentS3Geometry(S3Realm realm)
        {
            if(s3Presentation==null)s3Presentation=game.GetComponent<S3WorldPresentation>()??game.gameObject.AddComponent<S3WorldPresentation>();
            if(S4WorldEnabled)s3Presentation.ConfigureS4RoomScope(worldId,S4Content.GeometryGeneration);
            s3Presentation.ApplyRooms(realm.Storage.Bunkers);s3Presentation.ApplyEquipment(realm.Storage.Equipment);
        }
        S3StoragePoint ReserveS3Point(S3Work work,Guid characterId,S3StoragePoint around,bool searchNearby=true,Guid destinationRoom=default)
        {
            var state=work.Characters[characterId];var owner=work.Sessions.FirstOrDefault(s=>s.Character==characterId)?.Player;
            var offsets=searchNearby?new[]{Vector2.zero,new Vector2(1.5f,0),new Vector2(-1.5f,0),new Vector2(0,1.5f),new Vector2(0,-1.5f),new Vector2(3,0),new Vector2(-3,0)}:new[]{Vector2.zero};
            if(!RequireS4Destination(work,characterId,destinationRoom,new Vector3(around.X,around.Y,around.Z),destinationRoom==Guid.Empty?(searchNearby?6:2):.5f))return null;
            Physics.SyncTransforms();
            var physics=S4PhysicsScene(S4WorldBootstrap.Space(destinationRoom));
            foreach(var offset in offsets){
                Vector3 near=new Vector3(around.X+offset.x,around.Y,around.Z+offset.y);
                if(S4WorldEnabled&&!S4Content.CollisionReady(S4WorldBootstrap.Space(destinationRoom),near,.4f))continue;
                var supports=S4PhysicsQuery.RaycastAll(physics,near+Vector3.up*4,Vector3.down,10,Physics.DefaultRaycastLayers).Where(h=>h.normal.y>=.7f).OrderBy(h=>Math.Abs(h.point.y-near.y));
                foreach(var hit in supports){
                    var foot=new Vector3(near.x,hit.point.y+.09f,near.z);
                    if(state.NlrZones.Any(z=>z.ExpiresUnixSeconds>work.Now&&Vector3.Distance(foot,new Vector3(z.X,z.Y,z.Z))<300))continue;
                    var hits=S4PhysicsQuery.OverlapCapsule(physics,foot+Vector3.up*.34f,foot+Vector3.up*1.5f,.3f,Physics.DefaultRaycastLayers);
                    if(hits.Any(c=>owner==null||!c.transform.IsChildOf(owner.transform)))continue;
                    var reservation=new GameObject("Резерв перехода S3");if(S4WorldEnabled)S4Content.PhysicsSpaces.MoveTransient(reservation,S4WorldBootstrap.Space(destinationRoom));reservation.transform.position=foot+Vector3.up*.9f;var capsule=reservation.AddComponent<CapsuleCollider>();capsule.height=1.8f;capsule.radius=.32f;work.Reservations.Add(reservation);
                    var ownerController=owner!=null?owner.GetComponent<CharacterController>():null;
                    if(ownerController!=null)Physics.IgnoreCollision(capsule,ownerController,true);
                    Physics.SyncTransforms();
                    return new S3StoragePoint{X=foot.x,Y=foot.y,Z=foot.z};
                }
            }
            return null;
        }
        S3StoragePoint SafeS3Exit(S3Work work,Guid characterId,S3StoragePoint preferred)
        {
            var candidate=ReserveS3Point(work,characterId,preferred);if(candidate!=null)return candidate;
            var state=work.Characters[characterId];var starts=new[]{new S3StoragePoint{X=game.spawnA.position.x,Y=game.spawnA.position.y,Z=game.spawnA.position.z},new S3StoragePoint{X=game.spawnB.position.x,Y=game.spawnB.position.y,Z=game.spawnB.position.z}};
            foreach(var start in starts.OrderBy(p=>(p.X-state.X)*(p.X-state.X)+(p.Z-state.Z)*(p.Z-state.Z))){candidate=ReserveS3Point(work,characterId,start);if(candidate!=null)return candidate;}
            return null;
        }
        void ApplyS3Storage(S3Work work,JObject args)
        {
            var realm=work.Realm;var settings=StorageSettings(realm,work.Characters);var actor=work.Characters[work.Actor];
            var command=new S3StorageCommand{Action=S3Enum<S3StorageAction>(args,"command"),BunkerId=S3Id(args,"bunker",true),EquipmentId=S3Id(args,"equipment",true),ItemId=S3Id(args,"item",true),EquipmentKind=S3Enum<S3StorageEquipmentKind>(args,"kind"),PointId=(string)args["point"]??"",RouteId=(string)args["route"]??"",DestinationId=(string)args["destination"]??"",Permanent=(bool?)args["permanent"]??false,Slot=(int?)args["slot"]??0};
            PresentS3Geometry(realm);
            if(command.Action==S3StorageAction.EnterBunker){
                var bunker=realm.Storage.Bunkers.SingleOrDefault(b=>b.Id==command.BunkerId)??throw new InvalidOperationException("Помещение не найдено");var entrance=settings.Entrances.Single(e=>e.Id==bunker.EntranceId);
                var destination=ReserveS3Point(work,work.Actor,S3StorageRules.InteriorPoint(bunker,entrance.Interior),false,bunker.Id)??throw new InvalidOperationException("Вход занят. Дождитесь освобождения");
                entrance.Interior=new S3StoragePoint{X=destination.X-bunker.InteriorOrigin.X,Y=destination.Y-bunker.InteriorOrigin.Y,Z=destination.Z-bunker.InteriorOrigin.Z};
            }
            if(command.Action==S3StorageAction.ExitBunker){
                var visit=realm.Storage.Visits.SingleOrDefault(v=>v.CharacterId==work.Actor)??throw new InvalidOperationException("Вы сейчас снаружи");
                settings.SafeExits[work.Actor]=SafeS3Exit(work,work.Actor,visit.Outside)??throw new InvalidOperationException("Все безопасные выходы заняты. Переход пока недоступен");
            }
            if(command.Action==S3StorageAction.Travel){
                var route=settings.Routes.SingleOrDefault(r=>r.Id==command.RouteId)??throw new InvalidOperationException("Маршрут не найден");
                var destination=route.Destinations.SingleOrDefault(d=>d.Id==command.DestinationId&&d.Enabled)??throw new InvalidOperationException("Назначение недоступно");
                destination.Position=ReserveS3Point(work,work.Actor,destination.Position)??throw new InvalidOperationException("Нет свободной безопасной точки назначения");
                settings.TravelReservations[work.Operation]=new S3StorageTravelReservation{ActorId=work.Actor,OperationId=work.Operation,RouteId=route.Id,DestinationId=destination.Id,ExpiresUnixSeconds=work.Now+10};
            }
            var result=S3StorageRules.Apply(realm.Society,realm.Storage,work.Characters,work.Actor,work.Operation,work.Now,command,settings);work.Message=result.Message;
            foreach(var equipment in realm.Storage.Equipment.Where(e=>e.Kind==S3StorageEquipmentKind.Trader))if(!realm.Economy.Traders.Any(t=>t.Id==equipment.Id))S3Economy.AddTrader(realm.Economy,equipment.Id,"Бункерный торговец",work.Now);
            work.Detail["storage"]=JObject.FromObject(result);
        }
        IEnumerable<Guid> PendingS3ResourceActors(long now)
        {
            if(field==null||field.State!=DevGame.World.Server.WorldResourceState.Owned||!field.OwnerCharacterId.HasValue)yield break;
            if(s3Realm.Auction.Lots.Any(l=>l.Status==S3AuctionStatus.Pending&&l.Item!=null&&l.Item.Items.Any(i=>i.Id==field.ItemId)&&S3Auction.MainDeadline(s3Realm.Auction,l)<=now))yield return field.OwnerCharacterId.Value;
        }
        async Task RestoreS3Deadlines()
        {
            PresentS3Geometry(s3Realm);
            while(S3Auction.DueLotIds(s3Realm.Auction,DateTimeOffset.UtcNow.ToUnixTimeSeconds()).Count>0)await SettleOneS3Lot();
            // Без просроченного активного лота всё равно обрабатываются pending storage и rent.
            await MaintainS3Calendar(false);
        }
        async Task SettleOneS3Lot()
        {
            long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();var id=S3Auction.DueLotIds(s3Realm.Auction,now).First();var lot=s3Realm.Auction.Lots.Single(l=>l.Id==id);
            Guid operation=S1InventoryCatalog.DeterministicId(id,"s3-calendar-settlement");S3Work work=null;
            try{
                work=await LockS3Work(lot.SellerId,operation,new JObject{["action"]="calendar-settle"},S3Auction.AffectedCharacters(s3Realm.Auction,id,lot.SellerId).Concat(PendingS3ResourceActors(now)));
                work.Message=S3Auction.SettleDue(work.Realm.Auction,work.Characters,new HashSet<Guid>(sessions.Values.Where(s=>!s.Detached&&!s.Closing).Select(s=>s.Character)),work.Now,operation,1).Message;
                await CommitS3Work(work,"calendar-settle:"+id);
            }finally{UnlockS3Work(work);}
        }
        void StepS3()
        {
            if(!s3Ready)return;
            SendS3Navigation();
            foreach(var session in sessions.Values.Where(s=>s.State!=null&&s.Player!=null)){
                bool blocked=S3Auction.RequiresStorageWarningBeforeControl(s3Realm.Auction,session.Character,DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                session.Player.S3ControlBlocked.Value=blocked;
                if(blocked)session.Player.Avatar.ServerMovementAllowed=false;
            }
            if(s3MaintenanceRunning||Time.realtimeSinceStartupAsDouble<s3NextMaintenance)return;
            s3NextMaintenance=Time.realtimeSinceStartupAsDouble+1;s3MaintenanceRunning=true;_ = RunS3Calendar();
        }
        async Task RunS3Calendar()
        {
            long timingWait=S3TimingBegin();var timingLaneWait=s3Lane.WaitAsync(lifetime.Token);S3TimingWaiting(timingLaneWait);await timingLaneWait;S3TimingEnd(S3TimingPart.CalendarWait,timingWait);
            long timingHold=S3TimingBegin();S3TimingOwn(S3TimingPart.CalendarHold,timingHold);
            try{await DispatchS4ZoneCalendar();if(S3Auction.DueLotIds(s3Realm.Auction,DateTimeOffset.UtcNow.ToUnixTimeSeconds()).Count>0)await SettleOneS3Lot();if(S3Auction.DueLotIds(s3Realm.Auction,DateTimeOffset.UtcNow.ToUnixTimeSeconds()).Count==0){long timingPart=S3TimingBegin();await MaintainS3Calendar(true);S3TimingEnd(S3TimingPart.CalendarMaintain,timingPart);}long timingPlayed=S3TimingBegin();await CheckpointS3PlayedTime();S3TimingEnd(S3TimingPart.PlayedCheckpoint,timingPlayed);await CheckpointS4Territories();KickS4AwardDelivery();}
            catch(OperationCanceledException){}
            catch(Exception e){Debug.LogWarning("S3_CALENDAR_PENDING "+e.GetType().Name);}
            finally{s3MaintenanceRunning=false;S3TimingRelease(S3TimingPart.CalendarHold,timingHold);s3Lane.ReleaseInline();}
        }
        async Task MaintainS3Calendar(bool live)
        {
            long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();var clone=s3Realm.Copy();bool maintained=S3Economy.Maintain(clone.Economy,now);
            bool pending=clone.Auction.Lots.Any(l=>l.Status==S3AuctionStatus.Pending&&S3Auction.MainDeadline(clone.Auction,l)<=now);
            var storageSettings=StorageSettings(clone,null);string beforeStorage=S3Json(clone.Storage);S3StorageRules.RefreshCalendar(clone.Storage,now,storageSettings);
            bool invalidVisit=clone.Storage.Visits.Any(v=>{var b=clone.Storage.Bunkers.SingleOrDefault(x=>x.Id==v.BunkerId);return b==null||!S3StorageRules.CanEnter(clone.Society,clone.Storage,b,v.CharacterId,now);});
            if(!maintained&&!pending&&!invalidVisit&&beforeStorage==S3Json(clone.Storage))return;
            var ids=clone.Storage.Visits.Select(v=>v.CharacterId).Concat(PendingS3ResourceActors(now)).Distinct().ToList();
            Guid actor=ids.FirstOrDefault();if(actor==Guid.Empty)actor=sessions.Values.FirstOrDefault(s=>s.State!=null)?.Character??Guid.Empty;
            if(actor==Guid.Empty){var page=await store.ReadCharactersPageAsync(worldId,null,1,lifetime.Token);if(page.Count==0)return;actor=page[0].CharacterId;}
            ids.Add(actor);var operation=Guid.NewGuid();S3Work work=null;
            try{
                work=await LockS3Work(actor,operation,new JObject{["action"]="calendar-maintenance"},ids);S3Economy.Maintain(work.Realm.Economy,work.Now);
                S3Auction.SettleDue(work.Realm.Auction,work.Characters,new HashSet<Guid>(sessions.Values.Where(s=>!s.Detached&&!s.Closing).Select(s=>s.Character)),work.Now,operation);
                storageSettings=StorageSettings(work.Realm,work.Characters);S3StorageRules.RefreshCalendar(work.Realm.Storage,work.Now,storageSettings);
                foreach(var visit in work.Realm.Storage.Visits){var bunker=work.Realm.Storage.Bunkers.Single(b=>b.Id==visit.BunkerId);if(S3StorageRules.CanEnter(work.Realm.Society,work.Realm.Storage,bunker,visit.CharacterId,work.Now))continue;var safe=SafeS3Exit(work,visit.CharacterId,visit.Outside);if(safe!=null)storageSettings.SafeExits[visit.CharacterId]=safe;}
                var evictions=S3StorageRules.EnforceAccess(work.Realm.Society,work.Realm.Storage,work.Characters,work.Now,storageSettings);
                work.Message="Календарные сроки обработаны";
                if(S3Json(work.Realm.Documents())==S3Json(s3Realm.Documents()))return;
                await CommitS3Work(work,"calendar:"+operation);
                foreach(var eviction in evictions){var session=work.Sessions.FirstOrDefault(s=>s.Character==eviction.CharacterId);if(session!=null)Say(session,eviction.Evicted?"Доступ к комнате закрыт. Вы выведены в безопасную точку":"Доступ к комнате закрыт. Выход через "+Math.Max(0,eviction.EvictAtUnixSeconds-work.Now)+" с");}
                if(live)foreach(var session in sessions.Values.Where(s=>s.Player!=null&&!s.Closing))SendS3(session,ProjectS3(session,Guid.Empty,S3TimingPart.ProjectionCalendar));
            }finally{UnlockS3Work(work);}
        }
    }
}
