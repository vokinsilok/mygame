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
        const int S3ProjectionPageLimit=256;
        // SendS3 reserves twice the UTF-8 length for its string transport. Keep room for detail/quote.
        const int S3ProjectionByteBudget=180000;
        sealed class S3ProjectionBudget
        {
            int remaining;
            public S3ProjectionBudget(int maximum=S3ProjectionByteBudget){remaining=maximum;}
            public bool Take(JToken token)
            {
                int bytes=Encoding.UTF8.GetByteCount(token.ToString(Formatting.None))+8;
                if(bytes>remaining)return false;remaining-=bytes;return true;
            }
        }
        JObject ProjectS3(Session actor,Guid operation,S3TimingPart timingCaller=S3TimingPart.ProjectionOther)
        {
            long timingProjection=S3TimingBegin();var reply=S3ProjectionEnvelope(operation);
            try
            {
                long timingSection=S3TimingBegin();var realm=s3Realm;
                if(!s3Ready||realm==null||actor?.State==null||actor.Player==null||actor.Closing||actor.Detached||actor.Character!=actor.State.CharacterId)
                    return S3ProjectionError(operation,"Персонаж или сведения мира пока недоступны");
                if(realm.Society.ServerId!=worldId||realm.Storage.ServerId!=worldId||realm.Progress.ServerId!=worldId||realm.Administration.ServerId!=worldId||realm.Economy.ServerId!=serverId||realm.Auction.ServerId!=serverId)
                    return S3ProjectionError(operation,"Сведения относятся к другому игровому миру");
                long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                var self=actor.State.Copy();if(S4WorldEnabled&&realm.Zone!=null)S4ZoneArtifactRules.Bind(self,realm.Zone.LiveSettings);var physical=actor.Player.transform.position;self.X=physical.x;self.Y=physical.y;self.Z=physical.z;
                var characters=new Dictionary<Guid,ExpeditionState>{{actor.Character,self}};
                var societySettings=SocietySettings(realm,characters);var storageSettings=StorageSettings(realm,characters);
                var group=S3SocietyRules.Membership(realm.Society,actor.Character);
                var visit=realm.Storage.Visits.FirstOrDefault(v=>v.CharacterId==actor.Character);
                var room=visit==null?null:realm.Storage.Bunkers.FirstOrDefault(b=>b.Id==visit.BunkerId);
                bool roomAccess=room!=null&&S3StorageRules.CanEnter(realm.Society,realm.Storage,room,actor.Character,now);
                bool conscious=self.Vitals.Life==S2LifeState.Conscious&&!self.Vitals.Sleeping;
                var budget=new S3ProjectionBudget();

                S3TimingEnd(S3TimingPart.ProjectionSetup,timingSection);timingSection=S3TimingBegin();
                // Mandatory delivery is first in the budget and never exposes another recipient.
                S3ProjectionPage(reply,"warnings",S3Auction.StorageWarnings(realm.Auction,actor.Character,now).OrderByDescending(w=>w.BlocksControl),w=>new JObject
                {
                    ["lot"]=S3ProjectionId(w.LotId),["kind"]=(int)w.Kind,["token"]=S3ProjectionText(w.DeliveryToken,128),
                    ["blocks"]=w.BlocksControl,["message"]=S3ProjectionText(w.Message,512)
                },budget);
                long reserved=realm.Auction.Lots.Where(l=>l.Status==S3AuctionStatus.Active&&!l.EscrowsReleased&&l.Escrows.ContainsKey(actor.Character)).Sum(l=>(long)l.Escrows[actor.Character]);
                reply["self"]=new JObject{["publicId"]=S3ProjectionText(self.PublicCharacterId,96),["callsign"]=S3ProjectionText(self.Identity.Callsign,48),["money"]=self.Money,["level"]=S3ProgressRules.GeneralLevel(self.Skills.GeneralXp),["reserved"]=reserved,["pendingAuctionCredit"]=realm.Auction.PendingCredits.TryGetValue(actor.Character,out var pendingCredit)?pendingCredit:0};
                string profileContext=S3ClientProjectionContext(actor);
                if(profileContext.Length>0)reply["self"]["profile"]=new JObject{["clientContext"]=profileContext,
                    ["callsign"]=self.Identity.Callsign,["biography"]=self.Identity.Biography,["appearance"]=(int)self.Identity.Appearance,
                    ["skin"]=(int)self.Identity.SkinTone,["hair"]=(int)self.Identity.Hair};
                reply["group"]=S3ProjectGroup(group,actor.Character,now,budget);
                reply["map"]=S3ProjectMap(realm,actor,group,now,budget);
                reply["navigation"]=S3NavigationEnvelope(actor);
                S3ProjectionPage(reply,"nearbyDocuments",S3DocumentRecipients(actor),peer=>new JObject
                { ["publicId"]=S3ProjectionText(peer.State.PublicCharacterId,96),["callsign"]=S3ProjectionText(peer.State.Identity.Callsign,48) },budget,32);

                S3ProjectionPage(reply,"groups",realm.Society.Groups.Where(g=>!g.Dissolved).OrderBy(g=>g.Name,StringComparer.OrdinalIgnoreCase),g=>new JObject
                {
                    ["id"]=S3ProjectionId(g.Id),["name"]=S3ProjectionText(g.Name,48),["tag"]=S3ProjectionText(g.Tag,48),["kind"]=g.Kind.ToString(),["recruitment"]=g.Recruitment.ToString(),
                    ["invited"]=g.Invitations.Any(x=>x.CharacterId==actor.Character&&x.ExpiresUnixSeconds>now),
                    ["applied"]=g.Applications.Any(x=>x.CharacterId==actor.Character&&x.Initiator==actor.Character&&x.ExpiresUnixSeconds>now)
                },budget);
                var contactIds=realm.Society.Contacts.Where(c=>c.First==actor.Character||c.Second==actor.Character).Select(c=>c.First==actor.Character?c.Second:c.First).Distinct();
                S3ProjectionPage(reply,"contacts",contactIds,id=>S3ProjectIdentity(id),budget);
                S3ProjectionPage(reply,"contactRequests",realm.Society.ContactRequests.Where(c=>c.Recipient==actor.Character&&c.ExpiresUnixSeconds>now).Select(c=>c.Sender).Distinct(),id=>S3ProjectIdentity(id),budget);

                S3TimingEnd(S3TimingPart.ProjectionSociety,timingSection);timingSection=S3TimingBegin();
                S3ProjectionPage(reply,"bunkers",realm.Storage.Bunkers.Where(b=>!b.Closed&&(b.Kind==S3StorageBunkerKind.Personal?b.OwnerId==actor.Character:group!=null&&b.OwnerId==group.Id)).OrderBy(b=>b.Kind),b=>new JObject
                {
                    ["id"]=S3ProjectionId(b.Id),["title"]=S3BunkerTitle(b,group),["level"]=b.Level,["paid"]=b.PaidUntilUnixSeconds,["debt"]=b.Debt,
                    ["inside"]=visit!=null&&visit.BunkerId==b.Id
                },budget);
                var equipment=realm.Storage.Equipment.Where(e=>e.OwnerId==actor.Character||roomAccess&&e.BunkerId==room.Id).OrderByDescending(e=>e.OwnerId==actor.Character).ThenBy(e=>e.Kind);
                S3ProjectionPage(reply,"equipment",equipment,e=>new JObject
                {
                    ["id"]=S3ProjectionId(e.Id),["title"]=S3EquipmentName(e.Kind),["kind"]=e.Kind.ToString(),["bunker"]=e.BunkerId==Guid.Empty?"":S3ProjectionId(e.BunkerId),["slot"]=e.Slot,
                    ["permanent"]=e.Permanent,["paid"]=e.PaidUntilUnixSeconds,["usable"]=S3StorageRules.ServiceAvailable(realm.Society,realm.Storage,e,actor.Character,now,storageSettings),["owned"]=e.OwnerId==actor.Character
                },budget);
                var visibleContainers=S3AccessibleContainers(realm,self,group,visit,room,roomAccess,conscious,storageSettings).ToArray();
                S3ProjectionPage(reply,"containers",visibleContainers,c=>S3ProjectContainer(realm,c,group),budget);
                var visiblePoints=storageSettings.AccessPoints.Where(p=>S3PointVisible(realm,p,actor.Character,group,room,roomAccess));
                S3ProjectionPage(reply,"points",visiblePoints,p=>new JObject
                {
                    ["id"]=S3ProjectionText(p.Id,100),["name"]=S3PointName(p),["kind"]=p.Kind.ToString(),
                    ["near"]=conscious&&S3AtPoint(self,p,visit,room,roomAccess)
                },budget);
                var nearGuides=visiblePoints.Where(p=>p.Kind==S3StorageAccessKind.Guide&&conscious&&S3AtPoint(self,p,visit,room,roomAccess)).Select(p=>p.Id).ToHashSet(StringComparer.Ordinal);
                S3ProjectionPage(reply,"guideRoutes",storageSettings.Routes.Where(r=>r.SourceIds.Any(nearGuides.Contains)).SelectMany(r=>r.SourceIds.Where(nearGuides.Contains).SelectMany(source=>r.Destinations.Select(d=>new{Route=r,Point=source,Destination=d}))),r=>new JObject{
                    ["id"]=r.Route.Id,["point"]=r.Point,["destination"]=r.Destination.Id,["title"]=S4HubName(r.Destination.Id),["price"]=r.Route.FixedPrice},budget);
                // Render geometry for this exact visited instance only, including the bounded evacuation grace.
                bool geometryVisible=room!=null&&(roomAccess||visit.InvalidSinceUnixSeconds>0&&now<visit.InvalidSinceUnixSeconds+storageSettings.EvictionWarningSeconds);
                if(geometryVisible)
                {
                    var geometryBudget=new S3ProjectionBudget(10000);
                    S3ProjectionPage(reply,"rooms",new[]{room},S3ProjectRoom,geometryBudget,1);
                    S3ProjectionPage(reply,"roomEquipment",realm.Storage.Equipment.Where(e=>e.BunkerId==room.Id),S3ProjectRoomEquipment,geometryBudget,12);
                }

                S3TimingEnd(S3TimingPart.ProjectionStorage,timingSection);timingSection=S3TimingBegin();
                var work=new S3Work{Actor=actor.Character,Now=now,Realm=realm,Characters=characters};
                var traders=realm.Economy.Traders.Where(t=>S4HubTraderKnown(realm,t.Id)||t.Id==S3MainTrader||t.Id==S3BackupTrader||S4TerritoryTraderVisible(realm,t,actor.Character)||S3TraderVisible(realm,t,room,roomAccess,actor.Character,now,storageSettings));
                S3ProjectionPage(reply,"traders",traders,t=>S3ProjectTrader(realm,work,t,conscious),budget);
                var lots=realm.Auction.Lots.Where(l=>l.Status==S3AuctionStatus.Active||l.Status==S3AuctionStatus.Pending&&(l.SellerId==actor.Character||l.RecipientId==actor.Character))
                    .OrderByDescending(l=>l.Status==S3AuctionStatus.Pending&&l.RecipientId==actor.Character).ThenByDescending(l=>l.SellerId==actor.Character).ThenBy(l=>l.EndsUnixSeconds).ThenBy(l=>l.Id);
                S3ProjectionPage(reply,"lots",lots,l=>new JObject
                {
                    ["id"]=S3ProjectionId(l.Id),["version"]=l.Version,["title"]=S3LotTitle(l),["seller"]=S3ProjectionCallsign(l.SellerId),
                    ["kind"]=(int)l.Kind-1,["status"]=(int)l.Status-1,["initial"]=l.InitialPrice,["bid"]=l.CurrentBid,["buyout"]=l.BuyoutPrice,["end"]=l.EndsUnixSeconds,
                    ["own"]=l.SellerId==actor.Character,["recipient"]=l.RecipientId==actor.Character
                },budget);
                S3TimingEnd(S3TimingPart.ProjectionTrade,timingSection);timingSection=S3TimingBegin();
                S3ProjectProgress(reply,realm,self,group,now,budget);S3TimingEnd(S3TimingPart.ProjectionProgress,timingSection);timingSection=S3TimingBegin();
                S3ProjectAdministration(reply,realm,actor.Character,budget);S3TimingEnd(S3TimingPart.ProjectionAdministration,timingSection);timingSection=S3TimingBegin();
                reply["dataEditors"]=ProjectS3DataEditors(actor);S3TimingEnd(S3TimingPart.ProjectionDataEditors,timingSection);
                long timingPart=S3TimingBegin();reply["spawns"]=ProjectS3Spawns(actor);S3TimingEnd(S3TimingPart.Spawns,timingPart);
                timingPart=S3TimingBegin();reply["inventory"]=ProjectS3Inventory(actor);S3TimingEnd(S3TimingPart.Inventory,timingPart);
                reply["auctionTerms"]=new JObject{["listingFeePercent"]=realm.Auction.Settings.ListingFeePercent,["saleFeePercent"]=realm.Auction.Settings.SaleFeePercent,["bidStepPercent"]=realm.Auction.Settings.BidStepPercent,["durations"]=JArray.FromObject(realm.Auction.Settings.DurationsSeconds),["maximumActiveLots"]=realm.Auction.Settings.MaximumActiveLots};
                timingPart=S3TimingBegin();var availability=ProjectS3Availability(actor);S3TimingEnd(S3TimingPart.Availability,timingPart);reply["groupAvailability"]=availability["group"];reply["storageAvailability"]=availability["storage"];
                reply["message"]="Сведения обновлены";
                timingSection=S3TimingBegin();bool timingBudgetExceeded=Encoding.UTF8.GetByteCount(reply.ToString(Formatting.None))>240000;S3TimingEnd(S3TimingPart.ProjectionFinalBudget,timingSection);
                if(timingBudgetExceeded)return S3ProjectionError(operation,"Сведения слишком объёмны. Повторите обновление");
                return reply;
            }
            catch(Exception)
            {
                // A projection never sends source exceptions, persisted documents or partial unrestricted DTOs.
                return S3ProjectionError(operation,"Сведения временно недоступны. Повторите обновление");
            }finally{S3TimingEnd(S3TimingPart.Projection,timingProjection);S3TimingEnd(timingCaller,timingProjection);}
        }
        JObject S3ProjectionEnvelope(Guid operation)
        {
            var reply=new JObject{["server"]=serverId,["operation"]=S3ProjectionId(operation),["message"]="",["error"]="",["replayed"]=false,["self"]=new JObject(),["group"]=JValue.CreateNull(),["map"]=new JObject(),["settings"]=new JObject(),["pages"]=new JObject()};
            foreach(var key in new[]{"traders","lots","questDefinitions","runs","rewards","groups","contacts","contactRequests","nearbyDocuments","points","bunkers","equipment","containers","audit","warnings","rooms","roomEquipment"})reply[key]=new JArray();
            return reply;
        }
        JObject S3ProjectionError(Guid operation,string message)
        {return new JObject{["server"]=serverId,["operation"]=S3ProjectionId(operation),["error"]=S3ProjectionText(message,200)};}
        static string S3ProjectionId(Guid id)=>id.ToString("D");
        static string S3ProjectionText(string value,int maximum)
        {if(string.IsNullOrEmpty(value))return "";return value.Length<=maximum?value:value.Substring(0,maximum);}
        static void S3ProjectionPage<T>(JObject parent,string name,IEnumerable<T> source,Func<T,JObject> project,S3ProjectionBudget budget,int limit=S3ProjectionPageLimit)
        {
            var array=new JArray();bool more=false;
            foreach(var value in source)
            {
                if(array.Count>=limit){more=true;break;}
                var row=project(value);if(row==null)continue;
                if(!budget.Take(row)){more=true;break;}array.Add(row);
            }
            parent[name]=array;
            var pages=parent["pages"] as JObject;if(pages==null){pages=new JObject();parent["pages"]=pages;}
            pages[name]=new JObject{["count"]=array.Count,["limit"]=limit,["hasMore"]=more};
        }
        static JArray S3ProjectionNested<T>(IEnumerable<T> source,Func<T,JObject> project,out bool more,int limit=S3ProjectionPageLimit)
        {
            var array=new JArray();more=false;
            foreach(var value in source){if(array.Count>=limit){more=true;break;}var row=project(value);if(row!=null)array.Add(row);}return array;
        }
        JObject S3ProjectIdentity(Guid character)
        {
            S3Identity identity;if(!s3Identities.TryGetValue(character,out identity)||string.IsNullOrWhiteSpace(identity.PublicId))return null;
            return new JObject{["publicId"]=S3ProjectionText(identity.PublicId,96),["callsign"]=S3ProjectionText(identity.Callsign,48)};
        }
        string S3ProjectionCallsign(Guid character)
        {S3Identity identity;return s3Identities.TryGetValue(character,out identity)?S3ProjectionText(identity.Callsign,48):"Участник мира";}
        JObject S3ProjectGroup(S3SocietyGroup group,Guid actor,long now,S3ProjectionBudget budget)
        {
            if(group==null)return null;
            var result=new JObject{["id"]=S3ProjectionId(group.Id),["name"]=S3ProjectionText(group.Name,48),["tag"]=S3ProjectionText(group.Tag,48),["kind"]=group.Kind.ToString(),["leaderSelf"]=group.LeaderId==actor,["treasury"]=group.TreasuryBalance,["tradeFunding"]=group.TreasuryFunding};
            bool more;
            result["members"]=S3ProjectionNested(group.Members,m=>
            {
                var identity=S3ProjectIdentity(m.CharacterId);if(identity==null)return null;var rank=group.Ranks.FirstOrDefault(r=>r.Id==m.RankId);
                identity["rankId"]=S3ProjectionId(m.RankId);identity["rank"]=group.LeaderId==m.CharacterId?"Лидер":S3ProjectionText(rank?.Name??"Участник",48);return identity;
            },out more);result["membersHasMore"]=more;
            result["ranks"]=S3ProjectionNested(group.Ranks,r=>new JObject{["id"]=S3ProjectionId(r.Id),["name"]=S3ProjectionText(r.Name,48),["permissions"]=(int)r.Permissions},out more);result["ranksHasMore"]=more;
            result["invitations"]=new JArray();result["applications"]=new JArray();
            if(S3SocietyRules.HasPermission(group,actor,S3SocietyPermission.Members))
            {result["invitations"]=S3ProjectionNested(group.Invitations.Where(x=>x.ExpiresUnixSeconds>now),x=>S3ProjectIdentity(x.CharacterId),out more);result["invitationsHasMore"]=more;}
            if(S3SocietyRules.HasPermission(group,actor,S3SocietyPermission.Applications))
            {result["applications"]=S3ProjectionNested(group.Applications.Where(x=>x.ExpiresUnixSeconds>now),x=>S3ProjectIdentity(x.CharacterId),out more);result["applicationsHasMore"]=more;}
            if(budget.Take(result))return result;
            result["members"]=new JArray();result["ranks"]=new JArray();result["invitations"]=new JArray();result["applications"]=new JArray();result["membersHasMore"]=true;result["ranksHasMore"]=true;return result;
        }
        JObject S3ProjectMap(S3Realm realm,Session owner,S3SocietyGroup group,long now,S3ProjectionBudget budget)
        {
            var result=new JObject{["updated"]=now,["members"]=new JArray(),["notes"]=new JArray(),["groupMarks"]=new JArray(),["places"]=new JArray(),["lastDeath"]=JValue.CreateNull(),["nlrZones"]=new JArray()};
            // This state belongs to the admitted recipient, never to group members or visible corpses.
            if(!CurrentS3Admission(owner))return result;
            Guid actor=owner.Character;var state=owner.State;
            var death=state.Death;
            if(death!=null)
            {
                var zone=state.NlrZones.FirstOrDefault(z=>z.DeathOperationId==death.OperationId);
                bool pending=death.BodyId==state.BodyId;
                var row=new JObject{["id"]=S3ProjectionId(death.OperationId),["x"]=death.X,["y"]=death.Y,["z"]=death.Z,["radius"]=300,
                    ["died"]=death.DeathUnixSeconds,["state"]=pending?"pending":zone!=null&&zone.ActiveUnixSeconds<=now&&zone.ExpiresUnixSeconds>now?"active":"expired",
                    ["active"]=zone?.ActiveUnixSeconds??0,["expires"]=zone?.ExpiresUnixSeconds??0,["remaining"]=pending?0:Math.Max(0,(zone?.ExpiresUnixSeconds??0)-now)};
                if(budget.Take(row))result["lastDeath"]=row;else result["lastDeathHasMore"]=true;
            }
            // Life metadata allows at most 64 zones. Reserve these owner-only rows before optional marks.
            S3ProjectionPage(result,"nlrZones",state.NlrZones.Where(z=>z.ActiveUnixSeconds<=now&&z.ExpiresUnixSeconds>now).OrderByDescending(z=>z.ActiveUnixSeconds),z=>new JObject
            {
                ["id"]=S3ProjectionId(z.DeathOperationId),["x"]=z.X,["y"]=z.Y,["z"]=z.Z,["radius"]=300,
                ["active"]=z.ActiveUnixSeconds,["expires"]=z.ExpiresUnixSeconds,["remaining"]=Math.Max(0,z.ExpiresUnixSeconds-now)
            },budget,64);
            var own=realm.Society.PersonalNotes.FirstOrDefault(n=>n.OwnerId==actor);
            S3ProjectionPage(result,"notes",own?.Notes??Enumerable.Empty<S3SocietyMark>(),S3ProjectMark,budget);
            S3ProjectionPage(result,"groupMarks",group?.Marks??Enumerable.Empty<S3SocietyMark>(),S3ProjectMark,budget);
            if(group!=null)
            {
                var members=new HashSet<Guid>(group.Members.Select(m=>m.CharacterId));double realtime=Time.realtimeSinceStartupAsDouble;
                var online=sessions.Values.Where(s=>(!S4WorldEnabled||S4CharacterSpace(s.Character)==S4InterestIndex.Surface)&&members.Contains(s.Character)&&s.State!=null&&s.Player!=null&&!s.Closing&&!s.Detached&&!s.Freezing&&s.Authority!=null&&s.Authority.IsActive(realtime)&&s.State.Vitals.Life!=S2LifeState.Dead&&s.State.Health>0).GroupBy(s=>s.Character).Select(g=>g.First());
                S3ProjectionPage(result,"members",online,s=>
                {
                    var identity=S3ProjectIdentity(s.Character);if(identity==null)return null;var p=s.Player.transform.position;
                    identity["x"]=p.x;identity["z"]=p.z;return identity;
                },budget);
            }
            if(S4WorldEnabled&&s4Services!=null)
            {
                var bounds=s4Services.ReadMapBounds();result["bounds"]=new JObject{["minX"]=bounds.x,["maxX"]=bounds.y,["minZ"]=bounds.z,["maxZ"]=bounds.w};
                var discovered=new System.Collections.Generic.HashSet<string>(own?.DiscoveredAreas??new System.Collections.Generic.List<string>(),StringComparer.Ordinal);
                result["places"]=new JArray(s4Services.ReadMapPlaces(discovered).Select(p=>new JObject{["id"]=p.Id,["name"]=S3ProjectionText(p.Name,100),["x"]=p.GroundAnchor.x,["z"]=p.GroundAnchor.z}));
                if(S4CharacterSpace(actor)!=S4InterestIndex.Surface)result["members"]=new JArray();
                return result;
            }
            result["places"]=new JArray{new JObject{["name"]="Застава",["x"]=0,["z"]=6},new JObject{["name"]="Дорожный пост",["x"]=0,["z"]=180},new JObject{["name"]="Запасной лагерь",["x"]=0,["z"]=380}};
            return result;
        }
        static JObject S3ProjectMark(S3SocietyMark mark)=>new JObject{["id"]=S3ProjectionId(mark.Id),["text"]=S3ProjectionText(mark.Text,200),["x"]=mark.X,["z"]=mark.Z,["destination"]=mark.Destination};
        IEnumerable<S3StorageContainer> S3AccessibleContainers(S3Realm realm,ExpeditionState actor,S3SocietyGroup group,S3StorageVisit visit,S3StorageBunker room,bool roomAccess,bool conscious,S3StorageSettings settings)
        {
            if(!conscious)yield break;
            bool personal=settings.AccessPoints.Any(p=>p.Kind==S3StorageAccessKind.PersonalStorage&&S3AtPoint(actor,p,visit,room,roomAccess));
            bool warehouse=group!=null&&group.Kind==S3SocietyKind.Faction&&S3SocietyRules.HasPermission(group,actor.CharacterId,S3SocietyPermission.Warehouse)&&settings.AccessPoints.Any(p=>p.Kind==S3StorageAccessKind.Warehouse&&S3PointVisible(realm,p,actor.CharacterId,group,room,roomAccess)&&S3AtPoint(actor,p,visit,room,roomAccess));
            foreach(var container in realm.Storage.Containers)
            {
                if(container.Kind==S3StorageContainerKind.Personal&&container.OwnerId==actor.CharacterId&&personal)yield return container;
                else if(container.Kind==S3StorageContainerKind.Warehouse&&group!=null&&container.OwnerId==group.Id&&warehouse)yield return container;
                else if(container.Kind==S3StorageContainerKind.Cupboard&&roomAccess)
                {
                    var item=realm.Storage.Equipment.FirstOrDefault(e=>e.Id==container.Id&&e.Kind==S3StorageEquipmentKind.Cupboard&&e.BunkerId==room.Id);
                    if(item!=null&&Near(actor,new Vector3(item.Position.X,item.Position.Y,item.Position.Z),settings.EquipmentAccessRadius))yield return container;
                }
            }
        }
        JObject S3ProjectContainer(S3Realm realm,S3StorageContainer container,S3SocietyGroup group)
        {
            var item=container.Kind==S3StorageContainerKind.Cupboard?realm.Storage.Equipment.FirstOrDefault(e=>e.Id==container.Id):null;
            var room=container.Kind==S3StorageContainerKind.Warehouse?realm.Storage.Bunkers.FirstOrDefault(b=>b.Kind!=S3StorageBunkerKind.Personal&&b.OwnerId==container.OwnerId):item==null?null:realm.Storage.Bunkers.FirstOrDefault(b=>b.Id==item.BunkerId);
            string title=container.Kind==S3StorageContainerKind.Personal?"Личное хранилище":container.Kind==S3StorageContainerKind.Warehouse?"Склад группировки":"Бункерный шкаф";
            bool more;var items=S3ProjectionNested(container.Items.Where(i=>i.ParentId==Guid.Empty),i=>new JObject{["id"]=S3ProjectionId(i.Id),["name"]=S3ItemName(i.Template),["quantity"]=i.Quantity},out more);
            return new JObject{["id"]=S3ProjectionId(container.Id),["title"]=title,["kind"]=container.Kind.ToString(),["weight"]=S3StorageRules.WeightGrams(container),["capacity"]=container.CapacityGrams,["items"]=items,["itemsHasMore"]=more,["equipment"]=item==null?"":S3ProjectionId(item.Id),["bunker"]=room==null?"":S3ProjectionId(room.Id)};
        }
        static bool S3AtPoint(ExpeditionState actor,S3StorageAccessPoint point,S3StorageVisit visit,S3StorageBunker room,bool roomAccess)
        {
            if(point.InsideBunker)
            {if(visit==null||room==null||!roomAccess)return false;var p=S3StorageRules.InteriorPoint(room,point.Position);return Near(actor,new Vector3(p.X,p.Y,p.Z),point.Radius);}
            return visit==null&&Near(actor,new Vector3(point.Position.X,point.Position.Y,point.Position.Z),point.Radius);
        }
        bool S3PointVisible(S3Realm realm,S3StorageAccessPoint point,Guid actor,S3SocietyGroup group,S3StorageBunker room,bool roomAccess)
        {
            if(point.Kind==S3StorageAccessKind.Warehouse)
                return group!=null&&group.Kind==S3SocietyKind.Faction&&S3SocietyRules.HasPermission(group,actor,S3SocietyPermission.Warehouse)&&(point.InsideBunker?roomAccess&&room.OwnerId==group.Id:point.GroupId==group.Id);
            if(point.InsideBunker)return roomAccess;
            if(point.Kind==S3StorageAccessKind.Entrance&&point.Id!="shared")
            {var assigned=realm.Storage.Bunkers.FirstOrDefault(b=>!b.Closed&&b.Kind==S3StorageBunkerKind.Faction&&b.EntranceId==point.Id);return assigned==null||group!=null&&assigned.OwnerId==group.Id;}
            return true;
        }
        static JObject S3ProjectRoom(S3StorageBunker room)=>new JObject
        {
            ["Id"]=S3ProjectionId(room.Id),["Kind"]=(int)room.Kind,["Level"]=room.Level,["EntranceId"]=S3ProjectionText(room.EntranceId,100),["Closed"]=room.Closed,
            ["InteriorOrigin"]=new JObject{["X"]=room.InteriorOrigin.X,["Y"]=room.InteriorOrigin.Y,["Z"]=room.InteriorOrigin.Z}
        };
        static JObject S3ProjectRoomEquipment(S3StorageEquipment equipment)=>new JObject
        {
            ["Id"]=S3ProjectionId(equipment.Id),["BunkerId"]=S3ProjectionId(equipment.BunkerId),["Kind"]=(int)equipment.Kind,["Slot"]=equipment.Slot,
            ["Permanent"]=equipment.Permanent,["PaidUntilUnixSeconds"]=equipment.PaidUntilUnixSeconds,
            ["Position"]=new JObject{["X"]=equipment.Position.X,["Y"]=equipment.Position.Y,["Z"]=equipment.Position.Z}
        };
        bool S3TraderVisible(S3Realm realm,S3NpcTrader trader,S3StorageBunker room,bool roomAccess,Guid actor,long now,S3StorageSettings settings)
        {
            if(!roomAccess)return false;var equipment=realm.Storage.Equipment.FirstOrDefault(e=>e.Id==trader.Id&&e.Kind==S3StorageEquipmentKind.Trader&&e.BunkerId==room.Id);
            return equipment!=null&&S3StorageRules.ServiceAvailable(realm.Society,realm.Storage,equipment,actor,now,settings);
        }
        JObject S3ProjectTrader(S3Realm realm,S3Work work,S3NpcTrader trader,bool conscious)
        {
            var access=TradeAccess(work,trader.Id);bool near=conscious&&access.Allowed;
            var result=new JObject{["id"]=S3ProjectionId(trader.Id),["name"]=S3ProjectionText(trader.Name,96),["near"]=near,["rows"]=new JArray(),["ownedSaleItems"]=ProjectS3OwnedSaleItems(work,trader.Id)};
            if(!near)return result;
            var owner=trader.StockOwnerId==Guid.Empty?trader:realm.Economy.Traders.FirstOrDefault(t=>t.Id==trader.StockOwnerId);if(owner==null)return result;
            bool more;result["rows"]=S3ProjectionNested(realm.Economy.Catalog.OrderBy(c=>c.Order),row=>
            {
                var stock=owner.Stocks.FirstOrDefault(s=>s.CatalogId==row.Id);if(stock==null)return null;bool open=work.Now>=stock.ClosedUntilUnixSeconds;
                return new JObject{["id"]=S3ProjectionText(row.Id,64),["name"]=S3ItemName(row.Template),["template"]=(int)row.Template,["stock"]=stock.Quantity,["sell"]=open&&row.SellToPlayer,["buy"]=open&&row.BuyFromPlayer,
                    ["catalogSellMin"]=row.SellMinimum,["catalogSellMax"]=row.SellMaximum,["catalogBuyMin"]=row.BuyMinimum,["catalogBuyMax"]=row.BuyMaximum};
            },out more);result["rowsHasMore"]=more;return result;
        }
        void S3ProjectProgress(JObject reply,S3Realm realm,ExpeditionState actor,S3SocietyGroup group,long now,S3ProjectionBudget budget)
        {
            S3CharacterProgress progress;realm.Progress.Characters.TryGetValue(actor.CharacterId,out progress);
            var completed=progress==null?new HashSet<string>():new HashSet<string>(progress.CompletedQuestIds);
            var available=S3ProgressRules.PreparedDefinitions(realm.Progress).Where(d=>S3ProgressRules.GeneralLevel(actor.Skills.GeneralXp)>=d.MinimumLevel&&S3ProgressRules.Reputation(realm.Progress,actor.CharacterId,d.GiverNpcId)>=d.MinimumNpcReputation&&d.PreviousQuestIds.All(completed.Contains)&&!d.ExcludedCompletedQuestIds.Any(completed.Contains)&&(d.Repeatable||!completed.Contains(d.Id))&&(d.Scope==S3QuestScope.Personal||group!=null&&S3SocietyRules.HasPermission(group,actor.CharacterId,S3SocietyPermission.Quests))&&!realm.Progress.Runs.Any(r=>r.Status==S3QuestStatus.Active&&r.Definition.Id==d.Id&&(d.Scope==S3QuestScope.Personal?r.CharacterId==actor.CharacterId:group!=null&&r.GroupId==group.Id)));
            S3ProjectionPage(reply,"questDefinitions",available,d=>new JObject{["id"]=S3ProjectionText(d.Id,100),["title"]=S3ProjectionText(d.Title,160),["description"]=S3ProjectionText(d.Description,1000),["group"]=d.Scope==S3QuestScope.Group},budget);
            var runs=realm.Progress.Runs.Where(r=>r.CharacterId==actor.CharacterId||group!=null&&r.GroupId==group.Id).OrderBy(r=>r.Status).ThenByDescending(r=>r.AcceptedUnix);
            S3ProjectionPage(reply,"runs",runs,r=>
            {
                bool more;var objectives=S3ProjectionNested(r.Definition.Objectives,o=>{int count;r.Progress.TryGetValue(o.Id,out count);return new JObject{["id"]=S3ProjectionText(o.Id,100),["title"]=S3ProjectionText(o.Description,240),["count"]=count,["required"]=o.Required,["template"]=o.Kind==S3QuestObjectiveKind.SubmitItem?o.ItemTemplate.ToString():""};},out more);
                return new JObject{["id"]=S3ProjectionId(r.Id),["title"]=S3ProjectionText(r.Definition.Title,160),["status"]=(int)r.Status,["group"]=r.GroupId!=Guid.Empty,["objectives"]=objectives,["objectivesHasMore"]=more};
            },budget);
            var rewards=realm.Progress.RewardRights.Where(r=>r.CharacterId==actor.CharacterId&&r.ItemsPending).OrderBy(r=>r.CreatedUnix);
            S3ProjectionPage(reply,"rewards",rewards,r=>
            {
                var run=realm.Progress.Runs.FirstOrDefault(q=>q.Id==r.RunId);bool more;
                var items=S3ProjectionNested(r.Reward.Items.Where(i=>i.Quantity>(r.ItemsClaimed.TryGetValue(i.Id,out var claimed)?claimed:0)),i=>new JObject{["id"]=S3ProjectionText(i.Id,100),["name"]=S3ItemName(i.Template),["remaining"]=Math.Max(0,i.Quantity-(r.ItemsClaimed.TryGetValue(i.Id,out var claimed)?claimed:0))},out more);
                return new JObject{["id"]=S3ProjectionId(r.Id),["title"]=S3ProjectionText(run?.Definition.Title??"Сохранённая награда",160),["items"]=items,["itemsHasMore"]=more};
            },budget);
        }
        void S3ProjectAdministration(JObject reply,S3Realm realm,Guid actor,S3ProjectionBudget budget)
        {
            var admin=realm.Administration;S3WorldPermission rights=S3WorldPermission.None;
            foreach(var permission in new[]{S3WorldPermission.Moderation,S3WorldPermission.Economy,S3WorldPermission.World,S3WorldPermission.Content,S3WorldPermission.Audit,S3WorldPermission.Roles})if(S3Administration.Has(admin,worldId,actor,permission))rights|=permission;
            var settings=new JObject{["revision"]=rights==S3WorldPermission.None?0:admin.Revision,["rights"]=(int)rights};
            S3ProjectionPage(settings,"entries",S3Administration.Definitions.Where(d=>(S4WorldEnabled||!d.Key.StartsWith("zone.",StringComparison.Ordinal)&&!d.Key.StartsWith("climate.",StringComparison.Ordinal))&&S3Administration.Has(admin,worldId,actor,d.Permission)),d=>new JObject{["key"]=d.Key,["name"]=S3ProjectionText(d.Name,100),["value"]=S3Administration.Value(admin,d.Key),["initial"]=d.Initial,["integer"]=d.Integer,["min"]=d.Minimum,["max"]=d.Maximum,["unit"]=S3ProjectionText(d.Unit,48)},budget);
            reply["settings"]=settings;
            if(S4WorldEnabled&&(rights&S3WorldPermission.World)!=0)reply["worldOperator"]=ProjectS4ZoneClimateOperator(realm);
            if(S4WorldEnabled&&(rights&(S3WorldPermission.World|S3WorldPermission.Content))==(S3WorldPermission.World|S3WorldPermission.Content))reply["worldContent"]=S4WorldContentSummary(realm);
            else reply["worldContent"]=new JObject();
            if(S3Administration.Has(admin,worldId,actor,S3WorldPermission.Audit))S3ProjectionPage(reply,"audit",admin.RecentAudit.OrderByDescending(e=>e.Unix).ThenByDescending(e=>e.Revision),e=>new JObject
            { ["unix"]=e.Unix,["actor"]=S3ProjectionCallsign(e.Actor),["action"]=S3ProjectionText(e.Action,160),["reason"]=S3ProjectionText(e.Reason,256),["before"]=S3ProjectionText(e.Before,256),["after"]=S3ProjectionText(e.After,256) },budget);
        }
        static string S3LotTitle(S3AuctionLot lot)
        {
            var root=lot.Item?.Items.FirstOrDefault(i=>i.Id==lot.Item.RootId);return root==null?"Предмет аукциона":S3ItemName(root.Template)+(root.Quantity>1?" ×"+root.Quantity:"");
        }
        static string S3BunkerTitle(S3StorageBunker room,S3SocietyGroup group)
        {return room.Kind==S3StorageBunkerKind.Personal?"Личный бункер":(room.Kind==S3StorageBunkerKind.Faction?"Бункер группировки":"Бункер отряда")+(group==null?"":" «"+S3ProjectionText(group.Name,48)+"»");}
        static string S3EquipmentName(S3StorageEquipmentKind kind)
        {
            switch(kind){case S3StorageEquipmentKind.Cupboard:return "Шкаф";case S3StorageEquipmentKind.Trader:return "Торговец";case S3StorageEquipmentKind.QuestOperator:return "Квестовый оператор";case S3StorageEquipmentKind.Auction:return "Аукционист";case S3StorageEquipmentKind.RepairTable:return "Ремонтный стол";case S3StorageEquipmentKind.Guide:return "Проводник";default:return "Оснащение";}
        }
        static string S4HubName(string id)
        {switch(id){case "zastava":case "main":return "Застава";case "depot":return "Депо";case "station":return "Станция";case "backup":return "Запасной лагерь";default:return id;}}
        static string S3PointName(S3StorageAccessPoint point)
        {
            switch(point.Id){case "storage-depot":return "Хранилище Депо";case "storage-station":return "Хранилище Станции";case "guide-depot":return "Проводник Депо";case "guide-station":return "Проводник Станции";case "storage-main":return "Хранилище заставы";case "storage-road":return "Хранилище дорожного поста";case "storage-backup":return "Хранилище запасного лагеря";case "shared":return "Общий спуск в бункеры";case "faction":return "Вход группировки";case "guide-main":return "Проводник заставы";case "guide-backup":return "Проводник запасного лагеря";case "bunker-guide":return "Проводник бункера";case "warehouse-bunker":return "Физический склад группировки";default:return point.Kind==S3StorageAccessKind.Entrance?"Вход в бункер":"Сервисная точка";}
        }
        static string S3ItemName(S1ItemTemplate template)
        {
            if(S1InventoryCatalog.IsZoneEquipment(template))return S1InventoryCatalog.ZoneEquipmentName(template);
            if(DevGame.S1.Zone.ZonePartCatalog.TryGet(template,out var zonePart))return zonePart.Name;
            switch(template)
            {
                case S1ItemTemplate.S9:case S1ItemTemplate.S9Magazine:case S1ItemTemplate.P9:case S1ItemTemplate.P9Magazine:case S1ItemTemplate.Ammo9x19:case S1ItemTemplate.M700:case S1ItemTemplate.M700FixedMagazine:case S1ItemTemplate.Ammo308:return S3WeaponCatalog.Name(template);
                case S1ItemTemplate.Rifle:return "Карабин";case S1ItemTemplate.Magazine:return "Магазин";case S1ItemTemplate.Ammo:return "Патроны";
                case S1ItemTemplate.Torso:return "Куртка";case S1ItemTemplate.Pants:return "Брюки";case S1ItemTemplate.Boots:return "Ботинки";case S1ItemTemplate.Backpack:return "Рюкзак";case S1ItemTemplate.Knife:return "Нож";
                case S1ItemTemplate.Food:return "Еда";case S1ItemTemplate.Water:return "Вода";case S1ItemTemplate.Bandage:return "Бинт";case S1ItemTemplate.Medkit:return "Аптечка";
                case S1ItemTemplate.Detector:return "Детектор";case S1ItemTemplate.Battery:return "Батарея";case S1ItemTemplate.ArtifactCase:return "Защитный футляр";case S1ItemTemplate.Artifact:return "Артефакт";
                case S1ItemTemplate.Cloth:return "Ткань";case S1ItemTemplate.RepairKit:return "Ремонтный набор";case S1ItemTemplate.Metal:return "Металл";case S1ItemTemplate.Saline:return "Физраствор";
                case S1ItemTemplate.Sedative:return "Седативное";case S1ItemTemplate.Splint:return "Шина";case S1ItemTemplate.Painkiller:return "Обезболивающее";case S1ItemTemplate.Antiseptic:return "Антисептик";
                case S1ItemTemplate.Enterosorbent:return "Энтеросорбент";case S1ItemTemplate.Antibiotic:return "Антибиотик";case S1ItemTemplate.Radio:return "Рация";case S1ItemTemplate.ArmorVest:return "Бронежилет";case S1ItemTemplate.Helmet:return "Шлем";
                default:return "Предмет";
            }
        }
    }
}
