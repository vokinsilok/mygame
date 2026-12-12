using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        // Только реальные фабрики. Перенос из тела/шкафа/аукциона не создаёт новый профиль.
        // Старому неизвестному UID metadata не восстанавливается по догадке.
        void StageS4FactoryArtifactMetadata(S3Work work)
        {
            if(!S4WorldEnabled)return;
            string action=(string)work.Request?["action"];
            if(action!="quest-claim"&&action!="shop-buy")return;
            foreach(var pair in work.Characters)
            {
                if(!work.Before.TryGetValue(pair.Key,out var encoded))throw new InvalidDataException("S4_ARTIFACT_FACTORY_BASELINE_REQUIRED");
                var previous=ExpeditionState.Decode(encoded);
                var existing=new HashSet<Guid>(previous.Items.Select(i=>i.Id));
                foreach(var item in pair.Value.Items.Where(i=>i.Template==S1ItemTemplate.Artifact&&!existing.Contains(i.Id)))
                {
                    if(item.Id==Guid.Empty||item.Quantity!=1||work.Operation==Guid.Empty||work.Realm.Zone.Artifacts.ContainsKey(item.Id))
                        throw new InvalidDataException("S4_ARTIFACT_FACTORY_UID_COLLISION");
                    work.Realm.Zone.Artifacts.Add(item.Id,S4ZoneArtifactRules.Profile(item.Id,work.Operation));
                }
            }
            work.Realm.Zone.Validate();
        }

        // Admission закрыт, s3Lane удерживается вызывающим RestoreS4WorldHost.
        // Полные durable страницы; неизвестный исход сканирования ничего не удаляет.
        // Здесь нет online-only census, второй копии charge или таблицы владельцев.
        async Task<S4ZoneState> PruneS4MetadataDuringRestore(S4ZoneState zone)
        {
            var artifacts=new HashSet<Guid>();var bodies=new HashSet<Guid>();Guid? cursor=null;
            for(;;)
            {
                var page=await store.ReadCharactersPageAsync(worldId,cursor,256,lifetime.Token);
                if(page.Count==0)break;
                foreach(var row in page)
                {
                    var state=ExpeditionState.Decode(row.Snapshot.State);
                    if(state.CharacterId!=row.CharacterId)throw new InvalidDataException("S4_CUSTODY_CHARACTER_IDENTITY");
                    bodies.Add(state.BodyId);
                    foreach(var item in state.Items.Where(i=>i.Template==S1ItemTemplate.Artifact))artifacts.Add(item.Id);
                }
                cursor=page[page.Count-1].CharacterId;
            }
            cursor=null;
            for(;;)
            {
                var page=await store.ReadEntitiesPageByKindAsync(worldId,new[]{"corpse"},cursor,256,lifetime.Token);
                if(page.Count==0)break;
                foreach(var row in page)
                {
                    if(row.Tombstone)continue;
                    foreach(var item in DecodeStoredCorpse(row).Items.Where(i=>i.Template==S1ItemTemplate.Artifact))artifacts.Add(item.Id);
                }
                cursor=page[page.Count-1].EntityId;
            }
            foreach(var item in s3Realm.Storage.Containers.SelectMany(c=>c.Items).Where(i=>i.Template==S1ItemTemplate.Artifact))artifacts.Add(item.Id);
            foreach(var item in s3Realm.Auction.Lots.Where(l=>l.Item!=null).SelectMany(l=>l.Item.Items).Where(i=>i.Template==S1ItemTemplate.Artifact))artifacts.Add(item.Id);
            foreach(var item in s3Realm.Vehicles.Vehicles.SelectMany(v=>v.Cargo).Where(i=>i.Template==S1ItemTemplate.Artifact))artifacts.Add(item.Id);
            foreach(var item in zone.Fields.SelectMany(f=>f.Items))artifacts.Add(item.Item.Id);
            return S4ZoneArtifactRules.PruneMetadata(zone,artifacts,bodies);
        }
    }
}
