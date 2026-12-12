--- Mac65
+++ S4-rebased65
@@ -35,5 +35,5 @@
                     return S3ProjectionError(operation,"Сведения относятся к другому игровому миру");
                 long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
-                var self=actor.State.Copy();var physical=actor.Player.transform.position;self.X=physical.x;self.Y=physical.y;self.Z=physical.z;
+                var self=actor.State.Copy();if(S4WorldEnabled&&realm.Zone!=null)S4ZoneArtifactRules.Bind(self,realm.Zone.LiveSettings);var physical=actor.Player.transform.position;self.X=physical.x;self.Y=physical.y;self.Z=physical.z;
                 var characters=new Dictionary<Guid,ExpeditionState>{{actor.Character,self}};
                 var societySettings=SocietySettings(realm,characters);var storageSettings=StorageSettings(realm,characters);
@@ -105,5 +105,5 @@
                 S3TimingEnd(S3TimingPart.ProjectionStorage,timingSection);timingSection=S3TimingBegin();
                 var work=new S3Work{Actor=actor.Character,Now=now,Realm=realm,Characters=characters};
-                var traders=realm.Economy.Traders.Where(t=>t.Id==S3MainTrader||t.Id==S3BackupTrader||S3TraderVisible(realm,t,room,roomAccess,actor.Character,now,storageSettings));
+                var traders=realm.Economy.Traders.Where(t=>t.Id==S3MainTrader||t.Id==S3BackupTrader||S4TerritoryTraderVisible(realm,t,actor.Character)||S3TraderVisible(realm,t,room,roomAccess,actor.Character,now,storageSettings));
                 S3ProjectionPage(reply,"traders",traders,t=>S3ProjectTrader(realm,work,t,conscious),budget);
                 var lots=realm.Auction.Lots.Where(l=>l.Status==S3AuctionStatus.Active||l.Status==S3AuctionStatus.Pending&&(l.SellerId==actor.Character||l.RecipientId==actor.Character))
@@ -302,6 +302,7 @@
             foreach(var permission in new[]{S3WorldPermission.Moderation,S3WorldPermission.Economy,S3WorldPermission.World,S3WorldPermission.Content,S3WorldPermission.Audit,S3WorldPermission.Roles})if(S3Administration.Has(admin,worldId,actor,permission))rights|=permission;
             var settings=new JObject{["revision"]=rights==S3WorldPermission.None?0:admin.Revision,["rights"]=(int)rights};
-            S3ProjectionPage(settings,"entries",S3Administration.Definitions.Where(d=>S3Administration.Has(admin,worldId,actor,d.Permission)),d=>new JObject{["key"]=d.Key,["name"]=S3ProjectionText(d.Name,100),["value"]=S3Administration.Value(admin,d.Key),["min"]=d.Minimum,["max"]=d.Maximum,["unit"]=S3ProjectionText(d.Unit,48)},budget);
+            S3ProjectionPage(settings,"entries",S3Administration.Definitions.Where(d=>(S4WorldEnabled||!d.Key.StartsWith("zone.",StringComparison.Ordinal)&&!d.Key.StartsWith("climate.",StringComparison.Ordinal))&&S3Administration.Has(admin,worldId,actor,d.Permission)),d=>new JObject{["key"]=d.Key,["name"]=S3ProjectionText(d.Name,100),["value"]=S3Administration.Value(admin,d.Key),["initial"]=d.Initial,["integer"]=d.Integer,["min"]=d.Minimum,["max"]=d.Maximum,["unit"]=S3ProjectionText(d.Unit,48)},budget);
             reply["settings"]=settings;
+            if(S4WorldEnabled&&(rights&S3WorldPermission.World)!=0)reply["worldOperator"]=ProjectS4ZoneClimateOperator(realm);
             if(S3Administration.Has(admin,worldId,actor,S3WorldPermission.Audit))S3ProjectionPage(reply,"audit",admin.RecentAudit.OrderByDescending(e=>e.Unix).ThenByDescending(e=>e.Revision),e=>new JObject
             { ["unix"]=e.Unix,["actor"]=S3ProjectionCallsign(e.Actor),["action"]=S3ProjectionText(e.Action,160),["reason"]=S3ProjectionText(e.Reason,256),["before"]=S3ProjectionText(e.Before,256),["after"]=S3ProjectionText(e.After,256) },budget);
@@ -323,4 +324,6 @@
         static string S3ItemName(S1ItemTemplate template)
         {
+            if(S1InventoryCatalog.IsZoneEquipment(template))return S1InventoryCatalog.ZoneEquipmentName(template);
+            if(DevGame.S1.Zone.ZonePartCatalog.TryGet(template,out var zonePart))return zonePart.Name;
             switch(template)
             {
