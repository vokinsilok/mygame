--- Mac65
+++ S4-rebased65
@@ -366,5 +366,5 @@
             =>new S3SpawnOption{Id=id,Name=name,Base=basic,GroupRight=HasGroupRight(state,group,kind,id),PersonalExpiresUnixSeconds=PersonalEnd(state,actor,kind,id,now)};
         static S3SpawnKitItem Item(string key,S1ItemTemplate template,S1ItemSlot slot=S1ItemSlot.Storage,string parent="",int quantity=1)
-            =>new S3SpawnKitItem{Key=key,Template=template,Slot=slot,ParentKey=parent,Quantity=quantity,WaterMl=template==S1ItemTemplate.Water?quantity*1000:0,ChargeSeconds=template==S1ItemTemplate.Battery?S1InventoryCatalog.BatteryCapacitySeconds:template==S1ItemTemplate.Artifact?S1InventoryCatalog.ArtifactCapacitySeconds:0};
+            =>new S3SpawnKitItem{Key=key,Template=template,Slot=slot,ParentKey=parent,Quantity=quantity,WaterMl=template==S1ItemTemplate.Water?quantity*1000:0,ChargeSeconds=S1InventoryCatalog.InitialChargeSeconds(template)};
         static List<S3SpawnKitItem> BaseKitItems()=>new List<S3SpawnKitItem>
         {
