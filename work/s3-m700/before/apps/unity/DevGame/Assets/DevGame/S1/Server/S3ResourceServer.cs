using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DevGame.World.Server;
using Newtonsoft.Json.Linq;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        enum S3ResourcePlace { Character, PersonalStorage, CommunalStorage, AuctionActive, AuctionPending }
        sealed class S3ResourceCustody
        {
            public S3ResourcePlace Place;
            public Guid Holder, ContainerOrLot;
            public bool StrictOwner=>Place!=S3ResourcePlace.CommunalStorage;
        }

        // Вызывается до LockS3Work. Обычная торговля тканью не блокирует постороннего владельца артефакта.
        IEnumerable<Guid> S3ResourceRequiredCharacters(Guid actor,JObject resolvedRequest)
        {
            var resource=field;
            if(resource==null||resource.State!=WorldResourceState.Owned||!resource.OwnerCharacterId.HasValue||resource.OwnerCharacterId.Value==Guid.Empty||s3Realm==null||resolvedRequest==null)yield break;
            var args=S3Args(resolvedRequest);string action=(string)resolvedRequest["action"]??"";Guid item;
            bool touched=false;
            if((action=="shop-sell"||action=="quest-submit"||action=="auction-list")&&Guid.TryParse((string)args["item"],out item))
            {
                var current=sessions.Values.FirstOrDefault(s=>s.Character==actor&&s.State!=null)?.State;
                touched=current!=null&&S3ResourceTreeContains(current.Items,item,resource.ItemId,i=>i.Id,i=>i.ParentId);
            }
            else if(action.StartsWith("auction-",StringComparison.Ordinal)&&Guid.TryParse((string)args["lot"],out var lotId))
            {
                var lot=s3Realm.Auction.Lots.FirstOrDefault(l=>l.Id==lotId);
                touched=lot!=null&&(lot.Status==S3AuctionStatus.Active||lot.Status==S3AuctionStatus.Pending)&&lot.Item!=null&&lot.Item.Items.Any(i=>i.Id==resource.ItemId);
            }
            else if(action=="storage"&&Guid.TryParse((string)args["item"],out item))
            {
                string command=(string)args["command"]??"";
                if(command=="DepositPersonal"||command=="DepositWarehouse"||command=="DepositCupboard")
                {
                    var current=sessions.Values.FirstOrDefault(s=>s.Character==actor&&s.State!=null)?.State;
                    touched=current!=null&&S3ResourceTreeContains(current.Items,item,resource.ItemId,i=>i.Id,i=>i.ParentId);
                }
                else
                {
                    IEnumerable<S3StorageContainer> candidates=Enumerable.Empty<S3StorageContainer>();
                    if(command=="WithdrawPersonal")candidates=s3Realm.Storage.Containers.Where(c=>c.Kind==S3StorageContainerKind.Personal&&c.OwnerId==actor);
                    else if(command=="WithdrawWarehouse")
                    {var group=S3SocietyRules.Membership(s3Realm.Society,actor);if(group!=null)candidates=s3Realm.Storage.Containers.Where(c=>c.Kind==S3StorageContainerKind.Warehouse&&c.OwnerId==group.Id);}
                    else if(command=="WithdrawCupboard"&&Guid.TryParse((string)args["equipment"],out var equipment))candidates=s3Realm.Storage.Containers.Where(c=>c.Kind==S3StorageContainerKind.Cupboard&&c.Id==equipment);
                    touched=candidates.Any(c=>S3ResourceTreeContains(c.Items,item,resource.ItemId,i=>i.Id,i=>i.ParentId));
                }
            }
            if(touched)yield return resource.OwnerCharacterId.Value;
        }

        // Только чтение store + подготовка CAS. Никаких отдельных записей или изменения field до общего commit.
        async Task<WorldResourceMutation> PrepareS3ResourceCustody(S3Work work)
        {
            if(work==null||work.Actor==Guid.Empty||work.Operation==Guid.Empty||work.Realm==null||s3Realm==null)throw S3ResourceError("CONTEXT","Не подготовлена операция общего ресурса");
            var resource=await store.LoadResourceAsync(worldId,FieldKey,lifetime.Token);
            if(resource==null||resource.Key!=FieldKey||resource.ItemId==Guid.Empty||resource.Generation<=0)throw S3ResourceError("STATE","Общий ресурс отсутствует или повреждён");
            var oldCharacters=new Dictionary<Guid,ExpeditionState>();
            foreach(var pair in work.Before)
            {
                var character=ExpeditionState.Decode(pair.Value);
                if(character.CharacterId!=pair.Key||!work.Characters.ContainsKey(pair.Key))throw S3ResourceError("CHARACTER_NAMESPACE","Снимок персонажа не соответствует операции");oldCharacters.Add(pair.Key,character);
            }
            foreach(var pair in work.Characters)if(pair.Value==null||pair.Value.CharacterId!=pair.Key||!oldCharacters.ContainsKey(pair.Key))throw S3ResourceError("CHARACTER_NAMESPACE","Персонаж не имеет исходного снимка операции");
            S3ValidateResourceDocuments(s3Realm.Storage,s3Realm.Auction);S3ValidateResourceDocuments(work.Realm.Storage,work.Realm.Auction);
            var before=S3ResourceLocations(resource.ItemId,s3Realm.Storage,s3Realm.Auction,oldCharacters);
            var after=S3ResourceLocations(resource.ItemId,work.Realm.Storage,work.Realm.Auction,work.Characters);
            if(before.Count>1||after.Count>1)throw S3ResourceError("DUPLICATE_UID","Уникальный предмет обнаружен в нескольких местах");
            if(resource.State!=WorldResourceState.Owned)
            {
                if(before.Count!=0||after.Count!=0)throw S3ResourceError("UNOWNED_UID","Предмет не принадлежит действующему поколению ресурса");return null;
            }
            if(!resource.OwnerCharacterId.HasValue||resource.OwnerCharacterId.Value==Guid.Empty)throw S3ResourceError("OWNER","У общего ресурса отсутствует постоянный владелец");
            // Срез work содержит только участвующих персонажей; UID может оставаться у другого персонажа/на теле.
            if(before.Count==0&&after.Count==0)return null;
            if(before.Count==0)throw S3ResourceError("SOURCE_MISSING","У появления уникального предмета нет исходного места хранения");
            var source=before[0];Guid owner=resource.OwnerCharacterId.Value;
            if(source.StrictOwner&&source.Holder!=owner)throw S3ResourceError("OWNER","Исходный владелец предмета не совпадает с общим ресурсом");
            if(after.Count==1)
            {
                var destination=after[0];Guid nextOwner=destination.StrictOwner?destination.Holder:owner;
                if(nextOwner==Guid.Empty)throw S3ResourceError("OWNER","Не определён получатель уникального предмета");
                if(nextOwner==owner)return null;
                RequireS3ResourceCharacterWrite(work,owner);RequireS3ResourceCharacterWrite(work,nextOwner);
                return WorldResourceMutation.TransferOwnership(FieldKey,resource.Generation,resource.ItemId,owner,nextOwner);
            }
            if(!S3ResourceConsumptionProven(work,source,resource.ItemId,oldCharacters))throw S3ResourceError("UNEXPECTED_REMOVAL","Уникальный предмет исчез без подтверждённой продажи, сдачи или истечения хранения");
            RequireS3ResourceCharacterWrite(work,owner);
            return WorldResourceMutation.RetireOwned(FieldKey,resource.Generation,resource.ItemId,owner,work.Operation);
        }

        // RestoreSurvivalWorld выполняется раньше RestoreS3World: читаем ровно два известных generic entity.
        async Task<int> CountS3ResourceCustody(WorldResourceSnapshot resource)
        {
            if(resource==null)return 0;
            if(resource.Key!=FieldKey||resource.ItemId==Guid.Empty||resource.State==WorldResourceState.Owned&&(!resource.OwnerCharacterId.HasValue||resource.OwnerCharacterId.Value==Guid.Empty))throw S3ResourceError("RESTORE_STATE","Повреждена принадлежность общего ресурса");
            var storageRead=store.ReadEntityAsync(worldId,S3Entity("storage"),lifetime.Token);
            var auctionRead=store.ReadEntityAsync(worldId,S3Entity("auction"),lifetime.Token);
            await Task.WhenAll(storageRead,auctionRead);
            var storageRecord=await storageRead;var auctionRecord=await auctionRead;
            S3StorageState storage=null;S3AuctionState auction=null;
            if(storageRecord!=null)
            {
                if(storageRecord.EntityId!=S3Entity("storage")||storageRecord.Kind!="s3-storage")throw S3ResourceError("STORAGE_KIND","Неверный документ хранилищ мира");
                storage=S3Decode<S3StorageState>(storageRecord);
            }
            if(auctionRecord!=null)
            {
                if(auctionRecord.EntityId!=S3Entity("auction")||auctionRecord.Kind!="s3-auction")throw S3ResourceError("AUCTION_KIND","Неверный документ аукциона мира");
                auction=S3Decode<S3AuctionState>(auctionRecord);
            }
            S3ValidateResourceDocuments(storage,auction);
            var locations=S3ResourceLocations(resource.ItemId,storage,auction,null);
            if(locations.Count>1)throw S3ResourceError("RESTORE_DUPLICATE_UID","Уникальный предмет дублируется в хранилищах или аукционе");
            if(locations.Count>0&&resource.State!=WorldResourceState.Owned)throw S3ResourceError("RESTORE_UNOWNED_UID","В хранилище остался предмет без действующего права общего ресурса");
            foreach(var location in locations)if(location.StrictOwner&&location.Holder!=resource.OwnerCharacterId.Value)throw S3ResourceError("RESTORE_OWNER","Владелец хранилища или лота не совпадает с общим ресурсом");
            return locations.Count;
        }
        void S3ValidateResourceDocuments(S3StorageState storage,S3AuctionState auction)
        {
            if(storage!=null){if(storage.ServerId!=worldId)throw S3ResourceError("STORAGE_WORLD","Хранилища принадлежат другому миру");S3StorageRules.Validate(storage);}
            if(auction!=null){if(auction.ServerId!=serverId)throw S3ResourceError("AUCTION_WORLD","Аукцион принадлежит другому миру");auction.Validate();}
        }
        static List<S3ResourceCustody> S3ResourceLocations(Guid uid,S3StorageState storage,S3AuctionState auction,IDictionary<Guid,ExpeditionState> characters)
        {
            var locations=new List<S3ResourceCustody>();
            if(characters!=null)foreach(var pair in characters)foreach(var item in pair.Value.Items.Where(i=>i.Id==uid))
            {S3ResourceArtifact(item.Template,item.Quantity);locations.Add(new S3ResourceCustody{Place=S3ResourcePlace.Character,Holder=pair.Key});}
            if(storage!=null)foreach(var container in storage.Containers)foreach(var item in container.Items.Where(i=>i.Id==uid))
            {
                S3ResourceArtifact(item.Template,item.Quantity);bool personal=container.Kind==S3StorageContainerKind.Personal;
                locations.Add(new S3ResourceCustody{Place=personal?S3ResourcePlace.PersonalStorage:S3ResourcePlace.CommunalStorage,Holder=personal?container.OwnerId:Guid.Empty,ContainerOrLot=container.Id});
            }
            if(auction!=null)foreach(var lot in auction.Lots.Where(l=>l.Status==S3AuctionStatus.Active||l.Status==S3AuctionStatus.Pending))
            {
                if(lot.Item==null)throw S3ResourceError("AUCTION_ITEM","У действующего лота отсутствует предмет");
                foreach(var item in lot.Item.Items.Where(i=>i.Id==uid))
                {
                    S3ResourceArtifact(item.Template,item.Quantity);bool active=lot.Status==S3AuctionStatus.Active;
                    locations.Add(new S3ResourceCustody{Place=active?S3ResourcePlace.AuctionActive:S3ResourcePlace.AuctionPending,Holder=active?lot.SellerId:lot.RecipientId,ContainerOrLot=lot.Id});
                }
            }
            return locations;
        }
        static void S3ResourceArtifact(S1ItemTemplate template,int quantity)
        {if(template!=S1ItemTemplate.Artifact||quantity!=1)throw S3ResourceError("ITEM_IDENTITY","UID общего артефакта присвоен другому предмету");}
        static void RequireS3ResourceCharacterWrite(S3Work work,Guid character)
        {
            ExpeditionState state;
            if(character==Guid.Empty||!work.Characters.TryGetValue(character,out state)||state==null||state.CharacterId!=character||!work.Before.ContainsKey(character)||!work.Versions.ContainsKey(character))throw S3ResourceError("REQUIRED_CHARACTER","Участник передачи ресурса не загружен; повторите операцию");
            work.RequiredCharacterWrites.Add(character);
        }
        bool S3ResourceConsumptionProven(S3Work work,S3ResourceCustody source,Guid uid,IDictionary<Guid,ExpeditionState> beforeCharacters)
        {
            string action=(string)work.Request?["action"]??"";var args=S3Args(work.Request??new JObject());
            if(source.Place==S3ResourcePlace.Character&&source.Holder==work.Actor&&beforeCharacters.TryGetValue(work.Actor,out var actor))
            {
                if(action=="shop-sell"&&Guid.TryParse((string)args["item"],out var selected)&&S3ResourceTreeContains(actor.Items,selected,uid,i=>i.Id,i=>i.ParentId))return true;
                if(action=="quest-submit"&&Guid.TryParse((string)args["item"],out var submitted)&&submitted==uid&&Guid.TryParse((string)args["run"],out var runId))
                {
                    string objectiveId=(string)args["objective"];int quantity=(int?)args["quantity"]??0;
                    var oldRun=s3Realm.Progress.Runs.FirstOrDefault(r=>r.Id==runId);var newRun=work.Realm.Progress.Runs.FirstOrDefault(r=>r.Id==runId);
                    var objective=oldRun?.Definition.Objectives.FirstOrDefault(o=>o.Id==objectiveId);int prior,completed;
                    if(quantity==1&&objective!=null&&objective.Kind==S3QuestObjectiveKind.SubmitItem&&objective.ItemTemplate==S1ItemTemplate.Artifact&&oldRun.Progress.TryGetValue(objectiveId,out prior)&&newRun!=null&&newRun.Progress.TryGetValue(objectiveId,out completed)&&completed==prior+quantity)return true;
                }
            }
            if(source.Place!=S3ResourcePlace.AuctionActive&&source.Place!=S3ResourcePlace.AuctionPending)return false;
            if(action!="calendar-settle"&&action!="calendar-maintenance")return false;
            var oldLot=s3Realm.Auction.Lots.FirstOrDefault(l=>l.Id==source.ContainerOrLot);var newLot=work.Realm.Auction.Lots.FirstOrDefault(l=>l.Id==source.ContainerOrLot);
            if(oldLot==null||newLot==null||newLot.Status!=S3AuctionStatus.Deleted||newLot.Item!=null||oldLot.Item==null||!oldLot.Item.Items.Any(i=>i.Id==uid))return false;
            // SettleDue может в одном предложении завершить старый Active и удалить уже просроченный Pending.
            long deadline=S3Auction.DeletionDeadline(work.Realm.Auction,newLot);
            return deadline>0&&deadline<=work.Now;
        }
        static bool S3ResourceTreeContains<T>(IEnumerable<T> items,Guid root,Guid uid,Func<T,Guid> itemId,Func<T,Guid> parentId)
        {
            if(root==Guid.Empty||uid==Guid.Empty)return false;
            var parents=items.ToDictionary(itemId,parentId);Guid parent;
            if(!parents.TryGetValue(root,out parent)||parent!=Guid.Empty)return false;
            var seen=new HashSet<Guid>();Guid current=uid;
            while(parents.TryGetValue(current,out parent))
            {if(!seen.Add(current))throw S3ResourceError("ITEM_TREE","Обнаружен цикл дерева уникального предмета");if(current==root)return true;if(parent==Guid.Empty)return false;current=parent;}
            return false;
        }
        static InvalidOperationException S3ResourceError(string code,string message)=>new InvalidOperationException("S3_RESOURCE_"+code+": "+message);
    }
}
