--- Mac65
+++ S4-rebased65
@@ -237,4 +237,6 @@
         public static string Name(S1ItemTemplate type)
         {
+            if(S1InventoryCatalog.IsZoneEquipment(type))return S1InventoryCatalog.ZoneEquipmentName(type);
+            if(Zone.ZonePartCatalog.TryGet(type,out var zonePart))return zonePart.Name;
             switch(type){
                 case S1ItemTemplate.M700:case S1ItemTemplate.M700FixedMagazine:case S1ItemTemplate.Ammo308:return S3WeaponCatalog.Name(type);case S1ItemTemplate.Rifle:return "Карабин К-1";case S1ItemTemplate.Magazine:return "Магазин";case S1ItemTemplate.Ammo:return "Патроны5,45×39";
