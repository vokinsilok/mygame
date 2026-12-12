--- Mac65
+++ S4-rebased65
@@ -23,5 +23,5 @@
                 settings.Points.Add(new S3SpawnPoint{Id="bunker-"+room.Id.ToString("N"),Name=room.Kind==S3StorageBunkerKind.Personal?"Личная комната":"Комната объединения",BunkerId=room.Id,X=inside.X,Y=inside.Y,Z=inside.Z,OutsideX=entrance.Outside.X,OutsideY=entrance.Outside.Y,OutsideZ=entrance.Outside.Z});
             }
-            settings=ApplyS3SpawnConfiguration(realm,settings);settings.Validate();return settings;
+            settings=ApplyS3SpawnConfiguration(realm,settings);AddS4TerritorySpawnDefinitions(realm,settings);settings.Validate();return settings;
         }
         S3SpawnAccess SpawnAccess(S3Realm realm,Guid actor,ExpeditionState state)
@@ -31,5 +31,5 @@
             if(realm.Progress.Characters.TryGetValue(actor,out var progress)){access.CompletedQuests=new List<string>(progress.CompletedQuestIds);foreach(var rep in progress.Reputation.Where(r=>!string.IsNullOrEmpty(r.NpcId)))access.Reputation[rep.NpcId]=rep.Value;}
             foreach(var room in realm.Storage.Bunkers.Where(b=>S3StorageRules.CanEnter(realm.Society,realm.Storage,b,actor,DateTimeOffset.UtcNow.ToUnixTimeSeconds())))access.AccessibleBunkers.Add(room.Id);
-            return access;
+            AddS4TerritorySpawnAccess(realm,actor,access);return access;
         }
         void ApplyS3SpawnPurchase(S3Work work,JObject args)
@@ -47,6 +47,7 @@
             string requested=(string)args["point"]??"camp",kit=(string)args["kit"]??"base";
             if(!dead&&requested=="continue"){
-                var safe=ReserveS3Point(work,work.Actor,new S3StoragePoint{X=original.X,Y=original.Y,Z=original.Z},false);
+                var safe=ReserveS3Point(work,work.Actor,new S3StoragePoint{X=original.X,Y=original.Y,Z=original.Z},false,CurrentBunkerId(work.Realm,work.Actor));
                 if(safe!=null){original.X=safe.X;original.Y=safe.Y;original.Z=safe.Z;work.Message="Продолжение с сохранённым телом и имуществом";return;}
+                if(S4WorldEnabled)throw new InvalidOperationException("Сохранённая точка пока не готова. Координаты сохранены; повторите позже");
                 requested="camp";
             }
@@ -56,5 +57,5 @@
             foreach(var point in new[]{selection.Point}.Concat(selection.BaseAlternatives).GroupBy(p=>p.Id).Select(g=>g.First())){
                 var candidate=dead?S2LifeRules.ProposeRespawn(original,body,DateTimeOffset.FromUnixTimeSeconds(work.Now),point.X,point.Y,point.Z):original.Copy();work.Characters[work.Actor]=candidate;
-                var safe=ReserveS3Point(work,work.Actor,new S3StoragePoint{X=point.X,Y=point.Y,Z=point.Z});if(safe==null)continue;
+                var safe=ReserveS3Point(work,work.Actor,new S3StoragePoint{X=point.X,Y=point.Y,Z=point.Z},true,point.BunkerId);if(safe==null)continue;
                 candidate.X=safe.X;candidate.Y=safe.Y;candidate.Z=safe.Z;next=candidate;chosen=point;break;
             }
