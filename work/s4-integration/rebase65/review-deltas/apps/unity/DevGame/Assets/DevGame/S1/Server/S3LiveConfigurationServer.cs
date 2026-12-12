--- Mac65
+++ S4-rebased65
@@ -35,4 +35,5 @@
             S3StorageRules.RefreshCalendar(work.Realm.Storage,work.Now,settings);
             S3StorageRules.Validate(work.Realm.Storage);
+            RefreshS4LiveConfiguration(work);
         }
     }
