using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        // View drafts never reach ApplyS3Storage: that path creates live geometry and reservations.
        sealed class S3AvailabilityContext
        {
            public Session Session;
            public S3Realm Realm;
            public ExpeditionState State;
            public long Now;
            public int Remaining=64, SectionRemaining;
            public bool Limited;
            // Только один синхронный просмотр; изменяемые предложения не переиспользуются.
            public string SocietyJson,StorageJson;
        }
        sealed class S3AvailabilityDraft
        {
            public S3SocietyState Society;
            public S3StorageState Storage;
            public Dictionary<Guid,ExpeditionState> Characters;
            public Guid Operation=Guid.NewGuid();
        }
        JObject ProjectS3Availability(Session actor)
        {
            var result=new JObject{["group"]=new JObject(),["storage"]=new JObject()};
            if(!s3Ready||s3Realm==null||actor?.State==null||actor.Player==null||actor.Closing||actor.Detached||actor.Character!=actor.State.CharacterId||actor.Authority==null||!actor.Authority.IsActive(Time.realtimeSinceStartupAsDouble))
            {result["error"]="Персонаж пока недоступен";return result;}
            if(s3Realm.Society.ServerId!=worldId||s3Realm.Storage.ServerId!=worldId)return result;
            var state=actor.State.Copy();var point=actor.Player.transform.position;state.X=point.x;state.Y=point.y;state.Z=point.z;
            var context=new S3AvailabilityContext{Session=actor,Realm=s3Realm,State=state,Now=DateTimeOffset.UtcNow.ToUnixTimeSeconds()};
            context.SectionRemaining=24;result["group"]=ProjectS3GroupAvailability(context);
            context.SectionRemaining=40;result["storage"]=ProjectS3StorageAvailability(context);
            return result;
        }
        static JObject S3AvailabilityPermission(bool can,string code="",string reason="",bool needsInput=false,bool paid=false)
        {
            return new JObject{["can"]=can&&!paid,["canQuote"]=can&&paid,["needsInput"]=needsInput,["requiresQuote"]=paid,
                ["code"]=S3ProjectionText(code,48),["reason"]=S3ProjectionText(reason,240),["recheck"]=true};
        }
        static JObject S3AvailabilityInput(string reason,bool paid=false)=>S3AvailabilityPermission(false,"INPUT",reason,true,paid);
        JObject S3AvailabilityInput(S3AvailabilityContext context,string reason,bool paid=false)
        {
            string gate=S3AvailabilityGate(context);return gate.Length==0?S3AvailabilityInput(reason,paid):S3AvailabilityDenied("ACTOR_STATE",gate);
        }
        static JObject S3AvailabilityDenied(string code,string reason)=>S3AvailabilityPermission(false,code,reason);
        string S3AvailabilityGate(S3AvailabilityContext context)
        {
            if(context.State.Health<=0)return "Персонаж сейчас не может действовать";
            return S3InventoryBlockReason(context.Session,context.State);
        }
        S3AvailabilityDraft S3AvailabilityCopy(S3AvailabilityContext context,Guid target)
        {
            var draft=new S3AvailabilityDraft{
                Society=JsonConvert.DeserializeObject<S3SocietyState>(context.SocietyJson??(context.SocietyJson=S3Json(context.Realm.Society))),
                Storage=JsonConvert.DeserializeObject<S3StorageState>(context.StorageJson??(context.StorageJson=S3Json(context.Realm.Storage))),
                Characters=new Dictionary<Guid,ExpeditionState>{{context.Session.Character,context.State.Copy()}}
            };
            // Only a live authoritative character can supply another applicant's eligibility.
            // Nothing from that character is serialized into the view.
            if(target!=Guid.Empty&&target!=context.Session.Character){
                var session=sessions.Values.FirstOrDefault(s=>s.Character==target&&s.State!=null&&s.Player!=null&&!s.Detached&&!s.Closing&&s.Authority!=null&&s.Authority.IsActive(Time.realtimeSinceStartupAsDouble));
                if(session!=null)draft.Characters[target]=session.State.Copy();
            }
            if(context.State.CombatUntilUnixSeconds>120)S3StorageRules.RecordCombat(draft.Storage,context.Session.Character,context.State.CombatUntilUnixSeconds-120,StorageSettings(context.Realm,draft.Characters).CombatPeriodSeconds);
            return draft;
        }
        JObject S3AvailabilityProbe(S3AvailabilityContext context,Guid target,Action<S3AvailabilityDraft> propose,bool paid=false)
        {
            string gate=S3AvailabilityGate(context);if(gate.Length!=0)return S3AvailabilityDenied("ACTOR_STATE",gate);
            if(context.Remaining<=0||context.SectionRemaining<=0){context.Limited=true;return S3AvailabilityPermission(false,"VIEW_LIMIT","Для этого действия нужна точная серверная проверка",true,paid);}
            context.Remaining--;context.SectionRemaining--;
            try{
                var draft=S3AvailabilityCopy(context,target);
                if(target!=Guid.Empty&&!draft.Characters.ContainsKey(target))return S3AvailabilityPermission(false,"TARGET_RECHECK","Условия адресата проверяются сервером при выбранном действии",true,paid);
                propose(draft);foreach(var character in draft.Characters.Values)character.Validate();
                return S3AvailabilityPermission(true,paid?"QUOTE_REQUIRED":"",paid?"Получите предложение услуги и подтвердите полную стоимость":"",false,paid);
            }catch(InvalidOperationException error){
                // Domain messages are authored strings; unrelated exceptions never leave the server.
                string message=error.Message??"";int colon=message.IndexOf(':');
                if(message.StartsWith("S3_",StringComparison.Ordinal)&&colon>3&&colon<52)return S3AvailabilityDenied(message.Substring(0,colon),message.Substring(colon+1).Trim());
                return S3AvailabilityDenied("STATE_RECHECK","Текущее состояние не позволяет выполнить действие. Обновите сведения");
            }catch(Exception){return S3AvailabilityDenied("UNAVAILABLE","Проверка действия временно недоступна");}
        }
        JObject S3AvailabilitySociety(S3AvailabilityContext context,S3SocietyCommand command,bool targetRequired=false)
        {
            return S3AvailabilityProbe(context,targetRequired?command.TargetId:Guid.Empty,draft=>S3SocietyRules.Apply(draft.Society,draft.Storage,draft.Characters,context.Session.Character,draft.Operation,context.Now,command,SocietySettings(context.Realm,draft.Characters)));
        }
        JObject S3AvailabilityNeeds(S3AvailabilityContext context,S3SocietyGroup group,S3SocietyPermission permission,string reason)
        {
            string gate=S3AvailabilityGate(context);if(gate.Length!=0)return S3AvailabilityDenied("ACTOR_STATE",gate);
            if(!S3SocietyRules.HasPermission(group,context.Session.Character,permission))return S3AvailabilityDenied("PERMISSION","Нет действующего права объединения");
            return S3AvailabilityInput(reason);
        }
        static JObject S3AvailabilityRequireInput(JObject permission,string reason)
        {
            if((bool?)permission["can"]!=true)return permission;
            return S3AvailabilityInput(reason);
        }
        JObject ProjectS3GroupAvailability(S3AvailabilityContext context)
        {
            Guid actor=context.Session.Character;var realm=context.Realm;var group=S3SocietyRules.Membership(realm.Society,actor);
            var budget=new S3ProjectionBudget(18000);var result=new JObject{["revision"]=S3AvailabilityRevision(context),["current"]=JValue.CreateNull(),["pages"]=new JObject()};
            if(group!=null){
                var settings=SocietySettings(realm,new Dictionary<Guid,ExpeditionState>{{actor,context.State}});var permissions=new JObject();int flags=0;
                foreach(S3SocietyPermission permission in Enum.GetValues(typeof(S3SocietyPermission))){
                    if(permission==S3SocietyPermission.None||permission==S3SocietyPermission.All)continue;
                    bool allowed=S3SocietyRules.HasPermission(group,actor,permission);permissions[permission.ToString()]=allowed;if(allowed)flags|=(int)permission;
                }
                Func<S3SocietyAction,S3SocietyCommand> command=action=>new S3SocietyCommand{Action=action,GroupId=group.Id};
                var deposit=command(S3SocietyAction.Deposit);deposit.Amount=1;
                var withdraw=command(S3SocietyAction.Withdraw);withdraw.Amount=1;
                var funding=command(S3SocietyAction.SetTradeFunding);funding.Enabled=!group.TreasuryFunding;
                var leave=command(S3SocietyAction.Leave);
                if(group.LeaderId==actor&&group.Members.Count>1)leave.SuccessorId=group.Members.First(m=>m.CharacterId!=actor).CharacterId;
                var leavePermission=S3AvailabilitySociety(context,leave);
                if(leave.SuccessorId!=Guid.Empty)leavePermission=S3AvailabilityRequireInput(leavePermission,"Выберите преемника перед выходом лидера");
                var current=new JObject{["id"]=S3ProjectionId(group.Id),["treasuryLimit"]=S3SocietyRules.TreasuryLimit(group,settings),["pendingRefunds"]=group.PendingRefunds,["effectivePermissions"]=permissions,["effectivePermissionFlags"]=flags,
                    ["actions"]=new JObject{
                        ["invite"]=S3AvailabilityNeeds(context,group,S3SocietyPermission.Members,"Укажите публичный ID адресата"),
                        ["deposit"]=S3AvailabilityRequireInput(S3AvailabilitySociety(context,deposit),"Укажите сумму внесения; сервер проверит деньги и ёмкость казны"),
                        ["withdraw"]=S3AvailabilityRequireInput(S3AvailabilitySociety(context,withdraw),"Укажите сумму снятия; сервер проверит казну и личный баланс"),
                        ["setTradeFunding"]=S3AvailabilitySociety(context,funding),["setTradeFundingEnabled"]=funding.Enabled,
                        ["leave"]=leavePermission,["dissolve"]=S3AvailabilitySociety(context,command(S3SocietyAction.Dissolve)),
                        ["assignRank"]=S3AvailabilityNeeds(context,group,S3SocietyPermission.Ranks,"Выберите участника и ранг; сервер проверит запрет повышения собственных прав"),
                        ["defineRank"]=S3AvailabilityNeeds(context,group,S3SocietyPermission.Ranks,"Укажите название и права ранга")}};
                S3ProjectionPage(current,"members",group.Members,m=>{
                    var row=S3ProjectIdentity(m.CharacterId);if(row==null)return null;
                    var kick=command(S3SocietyAction.Kick);kick.TargetId=m.CharacterId;var transfer=command(S3SocietyAction.TransferLeadership);transfer.TargetId=m.CharacterId;
                    row["actions"]=new JObject{["kick"]=S3AvailabilitySociety(context,kick),["transferLeadership"]=S3AvailabilitySociety(context,transfer)};return row;
                },budget,16);
                if(S3SocietyRules.HasPermission(group,actor,S3SocietyPermission.Applications))S3ProjectionPage(current,"applications",group.Applications.Where(a=>a.ExpiresUnixSeconds>context.Now&&a.Initiator==a.CharacterId),a=>{
                    var row=S3ProjectIdentity(a.CharacterId);if(row==null)return null;
                    var approve=command(S3SocietyAction.ApproveApplication);approve.TargetId=a.CharacterId;var reject=command(S3SocietyAction.RejectApplication);reject.TargetId=a.CharacterId;
                    row["actions"]=new JObject{["approve"]=S3AvailabilitySociety(context,approve,true),["reject"]=S3AvailabilitySociety(context,reject)};return row;
                },budget,16);
                else{current["applications"]=new JArray();current["applicationsAccess"]=S3AvailabilityDenied("PERMISSION","Нет действующего права просмотра заявок");}
                result["current"]=current;
            }
            S3ProjectionPage(result,"groups",realm.Society.Groups.Where(g=>!g.Dissolved).OrderBy(g=>g.Name,StringComparer.OrdinalIgnoreCase),g=>{
                var actions=new JObject();foreach(var pair in new[]{new{Key="join",Action=S3SocietyAction.JoinOpen},new{Key="apply",Action=S3SocietyAction.ApplyToJoin},new{Key="acceptInvitation",Action=S3SocietyAction.AcceptInvitation}})
                    actions[pair.Key]=S3AvailabilitySociety(context,new S3SocietyCommand{Action=pair.Action,GroupId=g.Id});
                return new JObject{["id"]=S3ProjectionId(g.Id),["actions"]=actions};
            },budget,16);
            result["hasMore"]=context.Limited||S3AvailabilityHasMore(result);return S3AvailabilityBound(result);
        }
        string S3AvailabilityRevision(S3AvailabilityContext context)
        {
            return S3Hash(context.Session.Version+":"+context.Realm.Administration.Revision+":"+context.Now+":"+string.Join(";",s3Versions.OrderBy(p=>p.Key).Select(p=>p.Key+"="+p.Value))).Substring(0,24);
        }
        static bool S3AvailabilityHasMore(JToken value)
        {
            if(value is JObject obj)return obj.Properties().Any(p=>p.Name=="hasMore"&&(bool?)p.Value==true||S3AvailabilityHasMore(p.Value));
            return value is JArray array&&array.Any(S3AvailabilityHasMore);
        }
        static JObject S3AvailabilityBound(JObject value)
        {
            if(Encoding.UTF8.GetByteCount(value.ToString(Formatting.None))<=24000)return value;
            return new JObject{["revision"]=value["revision"],["hasMore"]=true,["error"]="Объём доступных действий ограничен. Нужна точная серверная проверка"};
        }
        JObject S3AvailabilityStorage(S3AvailabilityContext context,S3StorageCommand command)
        {
            bool paid=S3PaidStorageCommands.Contains(command.Action.ToString());
            return S3AvailabilityProbe(context,Guid.Empty,draft=>{
                var settings=StorageSettings(context.Realm,draft.Characters);
                PrepareS3AvailabilityDestination(context,draft,command,settings);
                S3StorageRules.Apply(draft.Society,draft.Storage,draft.Characters,context.Session.Character,draft.Operation,context.Now,command,settings);
            },paid);
        }
        JObject ProjectS3StorageAvailability(S3AvailabilityContext context)
        {
            context.Limited=false;
            var realm=context.Realm;var actor=context.State;Guid character=context.Session.Character;
            var settings=StorageSettings(realm,new Dictionary<Guid,ExpeditionState>{{character,actor}});var group=S3SocietyRules.Membership(realm.Society,character);
            var visit=realm.Storage.Visits.FirstOrDefault(v=>v.CharacterId==character);var room=visit==null?null:realm.Storage.Bunkers.FirstOrDefault(b=>b.Id==visit.BunkerId);
            bool access=room!=null&&S3StorageRules.CanEnter(realm.Society,realm.Storage,room,character,context.Now);
            bool conscious=actor.Vitals.Life==S2LifeState.Conscious&&!actor.Vitals.Sleeping&&actor.Health>0;
            var readable=new HashSet<Guid>(S3AccessibleContainers(realm,actor,group,visit,room,access,conscious,settings).Select(c=>c.Id));
            int ownRootCount=actor.Items.Count(i=>i.ParentId==Guid.Empty);
            var ownRoots=actor.Items.Where(i=>i.ParentId==Guid.Empty).OrderBy(i=>i.Id).Take(32).ToArray();int itemsRemaining=64;
            var budget=new S3ProjectionBudget(18000);var result=new JObject{["revision"]=S3AvailabilityRevision(context),["pages"]=new JObject(),["ownItemsHasMore"]=ownRootCount>ownRoots.Length};
            var visible=realm.Storage.Containers.Where(c=>c.Kind==S3StorageContainerKind.Personal&&c.OwnerId==character||c.Kind==S3StorageContainerKind.Warehouse&&group!=null&&c.OwnerId==group.Id||c.Kind==S3StorageContainerKind.Cupboard&&realm.Storage.Equipment.Any(e=>e.Id==c.Id&&(e.OwnerId==character||access&&e.BunkerId==room.Id)));
            S3ProjectionPage(result,"containers",visible,c=>{
                var equipment=c.Kind==S3StorageContainerKind.Cupboard?realm.Storage.Equipment.FirstOrDefault(e=>e.Id==c.Id):null;
                var bunker=c.Kind==S3StorageContainerKind.Warehouse?realm.Storage.Bunkers.FirstOrDefault(b=>!b.Closed&&b.OwnerId==c.OwnerId&&b.Kind!=S3StorageBunkerKind.Personal):equipment==null?null:realm.Storage.Bunkers.FirstOrDefault(b=>b.Id==equipment.BunkerId);
                var point=c.Kind==S3StorageContainerKind.Cupboard?null:S3AvailabilityAccessPoint(context,settings,c.Kind,group,visit,room,access);
                bool canRead=readable.Contains(c.Id);string reason=S3AvailabilityStorageAccessReason(context,c,canRead,group);
                var row=new JObject{["id"]=S3ProjectionId(c.Id),["kind"]=c.Kind.ToString(),["canRead"]=canRead,["accessReason"]=reason,["point"]=point?.Id??"",["pointName"]=point==null?"":S3PointName(point),["bunker"]=bunker==null?"":S3ProjectionId(bunker.Id),["equipment"]=equipment==null?"":S3ProjectionId(equipment.Id),["depositItems"]=new JArray(),["items"]=new JArray()};
                row["deposit"]=canRead?S3AvailabilityInput(context,"Выберите собственный предмет; вместимость, дерево и резервы проверяет сервер"):S3AvailabilityDenied("PHYSICAL_ACCESS",reason);
                if(canRead&&equipment!=null&&!S3StorageRules.ServiceAvailable(realm.Society,realm.Storage,equipment,character,context.Now,settings))row["deposit"]=S3AvailabilityDenied("CUPBOARD_READ_ONLY","Шкаф доступен только для изъятия");
                if(canRead&&ownRoots.Length==0)row["deposit"]=S3AvailabilityDenied("NO_ITEM","Нет собственного предмета для внесения");
                if(ownRootCount>ownRoots.Length)row["hasMore"]=true;
                if(!canRead)return row;
                var deposits=(JArray)row["depositItems"];foreach(var item in ownRoots){if(itemsRemaining<=0){row["hasMore"]=true;break;}itemsRemaining--;var command=S3AvailabilityTransfer(c,point,equipment,item.Id,true);deposits.Add(new JObject{["item"]=S3ProjectionId(item.Id),["permission"]=S3AvailabilityStorage(context,command)});}
                var items=(JArray)row["items"];foreach(var item in c.Items.Where(i=>i.ParentId==Guid.Empty)){if(itemsRemaining<=0){row["hasMore"]=true;break;}itemsRemaining--;var command=S3AvailabilityTransfer(c,point,equipment,item.Id,false);items.Add(new JObject{["id"]=S3ProjectionId(item.Id),["withdraw"]=S3AvailabilityStorage(context,command)});}
                return row;
            },budget,32);
            var first=S3AvailabilityAccessPoint(context,settings,S3StorageContainerKind.Personal,group,visit,room,access);
            result["firstPersonalPoint"]=first?.Id??"";result["firstPersonalPointName"]=first==null?"":S3PointName(first);result["firstPersonalItems"]=new JArray();
            if(realm.Storage.Containers.Any(c=>c.Kind==S3StorageContainerKind.Personal&&c.OwnerId==character))result["firstPersonalDeposit"]=S3AvailabilityDenied("CONTAINER_EXISTS","Личное хранилище уже создано");
            else if(first==null||!conscious||!S3AtPoint(actor,first,visit,room,access))result["firstPersonalDeposit"]=S3AvailabilityDenied("PHYSICAL_ACCESS","Подойдите к доступной точке личного хранения");
            else{
                string gate=S3AvailabilityGate(context);result["firstPersonalDeposit"]=gate.Length==0?S3AvailabilityInput("Выберите собственный предмет для первого внесения"):S3AvailabilityDenied("ACTOR_STATE",gate);
                var items=(JArray)result["firstPersonalItems"];foreach(var item in ownRoots){if(itemsRemaining<=0){result["hasMore"]=true;break;}itemsRemaining--;items.Add(new JObject{["item"]=S3ProjectionId(item.Id),["permission"]=S3AvailabilityStorage(context,new S3StorageCommand{Action=S3StorageAction.DepositPersonal,PointId=first.Id,ItemId=item.Id})});}
            }
            S3ProjectionPage(result,"bunkers",realm.Storage.Bunkers.Where(b=>!b.Closed&&(b.Kind==S3StorageBunkerKind.Personal?b.OwnerId==character:group!=null&&b.OwnerId==group.Id)),b=>new JObject{["id"]=S3ProjectionId(b.Id),["actions"]=new JObject{
                ["enter"]=S3AvailabilityStorage(context,new S3StorageCommand{Action=S3StorageAction.EnterBunker,BunkerId=b.Id,PointId=b.EntranceId}),
                ["renew"]=S3AvailabilityStorage(context,new S3StorageCommand{Action=S3StorageAction.RenewRent,BunkerId=b.Id}),
                ["upgrade"]=S3AvailabilityStorage(context,new S3StorageCommand{Action=S3StorageAction.UpgradeBunker,BunkerId=b.Id})}},budget,16);
            result["exit"]=visit==null?S3AvailabilityDenied("VISIT","Персонаж находится снаружи"):S3AvailabilityStorage(context,new S3StorageCommand{Action=S3StorageAction.ExitBunker});
            S3ProjectionPage(result,"equipment",realm.Storage.Equipment.Where(e=>e.OwnerId==character),e=>new JObject{["id"]=S3ProjectionId(e.Id),["actions"]=new JObject{
                ["renew"]=S3AvailabilityStorage(context,new S3StorageCommand{Action=S3StorageAction.RenewEquipment,EquipmentId=e.Id}),
                ["remove"]=S3AvailabilityStorage(context,new S3StorageCommand{Action=S3StorageAction.RemoveEquipment,EquipmentId=e.Id}),
                ["expand"]=e.Kind==S3StorageEquipmentKind.Cupboard?S3AvailabilityStorage(context,new S3StorageCommand{Action=S3StorageAction.ExpandCupboard,EquipmentId=e.Id}):S3AvailabilityDenied("CUPBOARD","Это оснащение не является шкафом"),
                ["place"]=S3AvailabilityInput(context,"Выберите доступную комнату и свободное место оснащения")}},budget,16);
            S3ProjectionPage(result,"routes",settings.Routes.Where(r=>r.Enabled).SelectMany(r=>r.SourceIds.SelectMany(p=>r.Destinations.Where(d=>d.Enabled).Select(d=>new{Route=r,Point=p,Destination=d}))).Where(r=>settings.AccessPoints.Any(p=>p.Id==r.Point&&S3PointVisible(realm,p,character,group,room,access))),r=>new JObject{["route"]=r.Route.Id,["point"]=r.Point,["destination"]=r.Destination.Id,["permission"]=S3AvailabilityStorage(context,new S3StorageCommand{Action=S3StorageAction.Travel,RouteId=r.Route.Id,PointId=r.Point,DestinationId=r.Destination.Id})},budget,16);
            result["buyPersonalBunker"]=S3AvailabilityStorage(context,new S3StorageCommand{Action=S3StorageAction.BuyPersonalBunker,PointId=settings.SharedEntranceId});
            result["buyEquipment"]=S3AvailabilityInput(context,"Выберите вид оснащения и срок; получите предложение услуги",true);
            result["hasMore"]=(bool?)result["hasMore"]==true||ownRootCount>ownRoots.Length||context.Limited||S3AvailabilityHasMore(result);return S3AvailabilityBound(result);
        }
        S3StorageAccessPoint S3AvailabilityAccessPoint(S3AvailabilityContext context,S3StorageSettings settings,S3StorageContainerKind kind,S3SocietyGroup group,S3StorageVisit visit,S3StorageBunker room,bool access)
        {
            var expected=kind==S3StorageContainerKind.Personal?S3StorageAccessKind.PersonalStorage:S3StorageAccessKind.Warehouse;
            return settings.AccessPoints.Where(p=>p.Kind==expected&&S3PointVisible(context.Realm,p,context.Session.Character,group,room,access)).OrderByDescending(p=>S3AtPoint(context.State,p,visit,room,access)).ThenBy(p=>p.Id,StringComparer.Ordinal).FirstOrDefault();
        }
        static S3StorageCommand S3AvailabilityTransfer(S3StorageContainer container,S3StorageAccessPoint point,S3StorageEquipment equipment,Guid item,bool deposit)
        {
            return new S3StorageCommand{Action=container.Kind==S3StorageContainerKind.Personal?(deposit?S3StorageAction.DepositPersonal:S3StorageAction.WithdrawPersonal):container.Kind==S3StorageContainerKind.Warehouse?(deposit?S3StorageAction.DepositWarehouse:S3StorageAction.WithdrawWarehouse):(deposit?S3StorageAction.DepositCupboard:S3StorageAction.WithdrawCupboard),PointId=point?.Id??"",EquipmentId=equipment?.Id??Guid.Empty,ItemId=item};
        }
        string S3AvailabilityStorageAccessReason(S3AvailabilityContext context,S3StorageContainer container,bool canRead,S3SocietyGroup group)
        {
            if(canRead)return "";
            if(context.State.Vitals.Life!=S2LifeState.Conscious||context.State.Vitals.Sleeping||context.State.Health<=0)return "Для доступа требуется сознание";
            if(container.Kind==S3StorageContainerKind.Warehouse&&!S3SocietyRules.HasPermission(group,context.Session.Character,S3SocietyPermission.Warehouse))return "Нет действующего права склада группировки";
            return container.Kind==S3StorageContainerKind.Cupboard?"Войдите в доступную оплаченную комнату и подойдите к размещённому шкафу":"Подойдите к разрешённой физической точке хранения";
        }
        void PrepareS3AvailabilityDestination(S3AvailabilityContext context,S3AvailabilityDraft draft,S3StorageCommand command,S3StorageSettings settings)
        {
            Guid actor=context.Session.Character;
            if(command.Action==S3StorageAction.EnterBunker){
                var bunker=draft.Storage.Bunkers.FirstOrDefault(b=>b.Id==command.BunkerId);if(bunker==null)throw new InvalidOperationException("S3_BUNKER: Помещение отсутствует");
                var entrance=settings.Entrances.FirstOrDefault(e=>e.Id==bunker.EntranceId);if(entrance==null)throw new InvalidOperationException("S3_ENTRANCE: Вход не подготовлен");
                var destination=ProbeS3AvailabilityPoint(context,S3StorageRules.InteriorPoint(bunker,entrance.Interior),false);
                if(destination==null)throw new InvalidOperationException("S3_GEOMETRY: Вход занят либо геометрия ещё недоступна для проверки");
                entrance.Interior=new S3StoragePoint{X=destination.X-bunker.InteriorOrigin.X,Y=destination.Y-bunker.InteriorOrigin.Y,Z=destination.Z-bunker.InteriorOrigin.Z};
            }
            if(command.Action==S3StorageAction.ExitBunker){
                var visit=draft.Storage.Visits.FirstOrDefault(v=>v.CharacterId==actor);if(visit==null)throw new InvalidOperationException("S3_VISIT: Персонаж находится снаружи");
                var destination=ProbeS3AvailabilityPoint(context,visit.Outside,true);
                if(destination==null)foreach(var start in new[]{game.spawnA.position,game.spawnB.position}.OrderBy(p=>(p.x-context.State.X)*(p.x-context.State.X)+(p.z-context.State.Z)*(p.z-context.State.Z))){destination=ProbeS3AvailabilityPoint(context,new S3StoragePoint{X=start.x,Y=start.y,Z=start.z},true);if(destination!=null)break;}
                if(destination==null)throw new InvalidOperationException("S3_GEOMETRY: Все безопасные выходы заняты или недоступны");settings.SafeExits[actor]=destination;
            }
            if(command.Action==S3StorageAction.Travel){
                var route=settings.Routes.FirstOrDefault(r=>r.Id==command.RouteId);var destination=route?.Destinations.FirstOrDefault(d=>d.Id==command.DestinationId&&d.Enabled);
                if(destination==null)throw new InvalidOperationException("S3_DESTINATION: Назначение недоступно");
                var safe=ProbeS3AvailabilityPoint(context,destination.Position,true);if(safe==null)throw new InvalidOperationException("S3_GEOMETRY: Нет свободной безопасной точки назначения");
                destination.Position=safe;
                // A proof in this detached settings object is not a live world reservation.
                settings.TravelReservations[draft.Operation]=new S3StorageTravelReservation{ActorId=actor,OperationId=draft.Operation,RouteId=route.Id,DestinationId=destination.Id,ExpiresUnixSeconds=context.Now+10};
            }
        }
        S3StoragePoint ProbeS3AvailabilityPoint(S3AvailabilityContext context,S3StoragePoint around,bool searchNearby)
        {
            var owner=context.Session.Player;var offsets=searchNearby?new[]{Vector2.zero,new Vector2(1.5f,0),new Vector2(-1.5f,0),new Vector2(0,1.5f),new Vector2(0,-1.5f),new Vector2(3,0),new Vector2(-3,0)}:new[]{Vector2.zero};
            foreach(var offset in offsets){
                var near=new Vector3(around.X+offset.x,around.Y,around.Z+offset.y);
                foreach(var support in Physics.RaycastAll(near+Vector3.up*4,Vector3.down,10,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore).Where(h=>h.normal.y>=.7f).OrderBy(h=>Math.Abs(h.point.y-near.y))){
                    var foot=new Vector3(near.x,support.point.y+.09f,near.z);
                    if(context.State.NlrZones.Any(z=>z.ExpiresUnixSeconds>context.Now&&Vector3.Distance(foot,new Vector3(z.X,z.Y,z.Z))<300))continue;
                    // Existing reservations are colliders too; this read creates none of its own.
                    if(Physics.OverlapCapsule(foot+Vector3.up*.34f,foot+Vector3.up*1.5f,.3f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore).Any(c=>owner==null||!c.transform.IsChildOf(owner.transform)))continue;
                    return new S3StoragePoint{X=foot.x,Y=foot.y,Z=foot.z};
                }
            }
            return null;
        }
    }
}
