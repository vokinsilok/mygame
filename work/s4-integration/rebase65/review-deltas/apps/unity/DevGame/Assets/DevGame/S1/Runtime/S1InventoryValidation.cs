--- Mac65
+++ S4-rebased65
@@ -25,5 +25,5 @@
                 try {if(originUtf8.GetByteCount(item.Origin)>64)throw new InvalidDataException("S1_ITEM_ORIGIN");}
                 catch(EncoderFallbackException error){throw new InvalidDataException("S1_ITEM_ORIGIN",error);}
-                float capacity=item.Template==S1ItemTemplate.Battery?S1InventoryCatalog.BatteryCapacitySeconds:item.Template==S1ItemTemplate.Artifact?S1InventoryCatalog.ArtifactCapacitySeconds:0;
+                float capacity=item.Template==S4ZoneItems.EmissionProtection||item.Template==S4ZoneItems.PsiProtection?180:item.Template==S1ItemTemplate.Battery?S1InventoryCatalog.BatteryCapacitySeconds:item.Template==S1ItemTemplate.Artifact?S1InventoryCatalog.ArtifactCapacitySeconds:0;
                 if(!Finite(item.ChargeSeconds)||item.ChargeSeconds<0||item.ChargeSeconds>capacity)throw new InvalidDataException("S1_ITEM_CHARGE");
                 if(item.Slot!=S1ItemSlot.Storage&&item.Slot!=S1ItemSlot.Attachment&&item.Slot!=S1ItemSlot.Chamber&&!slots.Add(item.Slot))throw new InvalidDataException("S1_SLOT_OCCUPIED");
@@ -31,5 +31,7 @@
             foreach(var item in items)
             {
-                if(item.Slot==S1ItemSlot.Chamber)
+                if(S4ZoneItems.ActiveSlot(item.Slot))
+                {if(item.Template!=S1ItemTemplate.Artifact||!ids.TryGetValue(item.ParentId,out var beltParent)||beltParent.Template!=S4ZoneItems.Belt)throw new InvalidDataException("S4_ARTIFACT_BELT_PARENT");}
+                else if(item.Slot==S1ItemSlot.Chamber)
                 {if(!ids.TryGetValue(item.ParentId,out var chamberParent)||chamberParent.Template!=S1ItemTemplate.M700||item.Template!=S1ItemTemplate.Ammo308)throw new InvalidDataException("S3_CHAMBER_PARENT");}
                 else if(item.Slot==S1ItemSlot.Attachment)
@@ -63,7 +65,8 @@
         private static bool SlotAllowed(S1ItemTemplate type,S1ItemSlot slot)
         {
-            if(type==S1ItemTemplate.Battery||type==S1ItemTemplate.Artifact||type==S1ItemTemplate.M700FixedMagazine)return false;
+            if(type==S1ItemTemplate.Battery||type==S1ItemTemplate.M700FixedMagazine)return false;
+            if(type==S1ItemTemplate.Artifact)return slot==S1ItemSlot.Storage;
             if(slot==S1ItemSlot.Storage||slot==S1ItemSlot.Hands)return true;
-            return type==S1ItemTemplate.ArmorVest&&slot==S1ItemSlot.Armor||type==S1ItemTemplate.Helmet&&slot==S1ItemSlot.Headgear||S3WeaponCatalog.IsFirearm(type)&&slot==S1ItemSlot.Weapon||type==S1ItemTemplate.Torso&&slot==S1ItemSlot.Torso||type==S1ItemTemplate.Pants&&slot==S1ItemSlot.Pants||type==S1ItemTemplate.Boots&&slot==S1ItemSlot.Boots||type==S1ItemTemplate.Backpack&&slot==S1ItemSlot.Backpack||type==S1ItemTemplate.Knife&&slot==S1ItemSlot.Sheath||type==S1ItemTemplate.ArtifactCase&&slot==S1ItemSlot.CaseMount;
+            return type==S4ZoneItems.Belt&&slot==S4ZoneItems.BeltSlot||type==S4ZoneItems.EmissionProtection&&slot==S1ItemSlot.Armor||type==S4ZoneItems.PsiProtection&&slot==S1ItemSlot.Headgear||type==S1ItemTemplate.ArmorVest&&slot==S1ItemSlot.Armor||type==S1ItemTemplate.Helmet&&slot==S1ItemSlot.Headgear||S3WeaponCatalog.IsFirearm(type)&&slot==S1ItemSlot.Weapon||type==S1ItemTemplate.Torso&&slot==S1ItemSlot.Torso||type==S1ItemTemplate.Pants&&slot==S1ItemSlot.Pants||type==S1ItemTemplate.Boots&&slot==S1ItemSlot.Boots||type==S1ItemTemplate.Backpack&&slot==S1ItemSlot.Backpack||type==S1ItemTemplate.Knife&&slot==S1ItemSlot.Sheath||type==S1ItemTemplate.ArtifactCase&&slot==S1ItemSlot.CaseMount;
         }
     }
