using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DevGame.World.Server;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        const int S3HistoryRecent = 200, S3HistoryCacheIds = 4096, S3HistoryMaximumWrites = 32;
        const int S3HistoryChunkBytes = 256 * 1024, S3HistoryDocumentBytes = 4 * 1024 * 1024;
        sealed class S3HistoryBudget
        {
            public int Remaining;
            public Dictionary<string,int> Chunks = new Dictionary<string,int>();
        }
        sealed class S3DestroyedProvenanceSource
        {
            public Guid SourceId;
            public string Reason;
            public S3StoredItem Item;
        }
        sealed class S3ProvenanceRetirement
        {
            public S3DestroyedProvenanceSource Source;
            public S3ItemProvenance Proof;
            public int Quantity;
            public long PhysicalRemaining;
        }
        Guid S3EventReceiptId(Guid eventId) => S1InventoryCatalog.DeterministicId(eventId,"s3-event-receipt");

        // Вызывать под s3Lane ДО ApplyEvent. ExpectedVersion0 дополнительно защищает от другого writer.
        async Task VerifyS3EventUnclaimedAsync(Guid eventId,S3Realm baseline=null,CancellationToken? preparationToken=null)
        {
            if(eventId==Guid.Empty)throw new InvalidOperationException("S3_EVENT_ID_REQUIRED");
            var claim=await store.ReadEntityAsync(worldId,S3EventReceiptId(eventId),preparationToken??lifetime.Token);
            if(claim!=null){ValidateS3EventClaim(claim);throw new InvalidOperationException("S3_EVENT_ALREADY_COMMITTED");}
            if((baseline??s3Realm).Progress.ProcessedEvents.Contains(eventId))throw new InvalidOperationException("S3_EVENT_ALREADY_PROCESSED");
        }
        static void ValidateS3EventClaim(WorldEntityRecord claim)
        {
            if(claim.Kind!="s3-event-receipt"||claim.Tombstone||claim.FormatVersion!=1)throw new InvalidOperationException("S3_EVENT_RECEIPT_CORRUPT");
        }
        void AddS3EventReceipt(S3Work work,S3AuthoritativeEvent e)
        {
            if(work==null||e==null||e.Id==Guid.Empty||e.Actor==Guid.Empty||e.Unix<=0||e.Unix>work.Now)throw new InvalidOperationException("S3_EVENT_RECEIPT_INPUT");
            var id=S3EventReceiptId(e.Id);if(work.AdditionalEntities.Any(x=>x.EntityId==id))throw new InvalidOperationException("S3_EVENT_RECEIPT_DUPLICATE");
            work.AdditionalEntities.Add(new EntityWrite(id,"s3-event-receipt",0,1,S3Bytes(new { ServerId=worldId,OperationId=work.Operation,EventId=e.Id,ActorId=e.Actor,Unix=e.Unix,Event=e })));
        }

        // Только внутри того же WorldTransaction, прежде сравнения/сериализации Realm.Documents.
        // reservedEntitySlots — исходные entity writes, ещё не включённые в AdditionalEntities.
        async Task PrepareS3History(S3Work work,int reservedEntitySlots=0,S3Realm baseline=null,
            CancellationToken? preparationToken=null,ISet<Guid> stagedEventClaims=null)
        {
            if(work==null||work.Realm==null||work.Operation==Guid.Empty||work.Now<=0||reservedEntitySlots<0)throw new InvalidOperationException("S3_HISTORY_INPUT");
            baseline=baseline??s3Realm;
            foreach(var id in work.Realm.Progress.ProcessedEvents.Except(baseline.Progress.ProcessedEvents))
                if(!work.AdditionalEntities.Any(x=>x.EntityId==S3EventReceiptId(id)&&x.Kind=="s3-event-receipt"))throw new InvalidOperationException("S3_EVENT_RECEIPT_REQUIRED");
            var budget=new S3HistoryBudget{Remaining=Math.Max(0,Math.Min(S3HistoryMaximumWrites,WorldTransaction.MaximumEntities-S3DocumentNames.Length-reservedEntitySlots-work.AdditionalEntities.Count))};
            var progress=work.Realm.Progress;

            // При выдаче/удалении lot.Item обнуляется. Сохраняем UID-дерево ДО потери его runtime-копии,
            // независимо от того, остаётся ли terminal lot в последних 200 записях интерфейса.
            var custody=work.Realm.Auction.Lots.Where(l=>(l.Status==S3AuctionStatus.Issued||l.Status==S3AuctionStatus.Deleted)&&
                baseline.Auction.Lots.Any(old=>old.Id==l.Id&&old.Item!=null)).OrderBy(l=>l.Id).ToArray();
            var savedCustody=StageS3History(work,"auction-custody",custody,l=>new { Lot=l,Item=baseline.Auction.Lots.Single(old=>old.Id==l.Id).Item },budget);
            if(savedCustody.Count!=custody.Length)throw new InvalidOperationException("S3_HISTORY_CUSTODY_BUDGET");
            ArchiveS3DestroyedProvenance(work,budget,baseline);

            var oldLots=work.Realm.Auction.Lots.Where(l=>l.Status==S3AuctionStatus.Issued||l.Status==S3AuctionStatus.Deleted)
                .OrderBy(l=>l.SettledUnixSeconds).ThenBy(l=>l.Id).ToArray();
            var archivedLots=StageS3History(work,"auction",oldLots.Take(Math.Max(0,oldLots.Length-S3HistoryRecent)),l=>l,budget);
            foreach(var lot in archivedLots)work.Realm.Auction.Lots.Remove(lot);

            var completed=progress.Runs.Where(r=>r.Status==S3QuestStatus.Completed&&progress.RewardRights.Where(right=>right.RunId==r.Id).All(right=>!right.ItemsPending))
                .OrderBy(r=>r.CompletedUnix).ThenBy(r=>r.Id).ToArray();
            var archivedRuns=StageS3History(work,"quests",completed.Take(Math.Max(0,completed.Length-S3HistoryRecent)),r=>new {
                Run=r,RewardRights=progress.RewardRights.Where(right=>right.RunId==r.Id).ToArray(),
                Provenance=progress.Provenance.Where(proof=>proof.EligibleRunIds.Contains(r.Id)).ToArray()
            },budget);
            if(archivedRuns.Count>0)S3ProgressRules.RemoveArchivedCompletedRuns(progress,archivedRuns.Select(r=>r.Id));

            var societyAudit=work.Realm.Society.Audit.OrderBy(a=>a.UnixSeconds).ThenBy(a=>a.OperationId).ToArray();
            foreach(var row in StageS3History(work,"society",societyAudit.Take(Math.Max(0,societyAudit.Length-S3HistoryRecent)),a=>a,budget))work.Realm.Society.Audit.Remove(row);
            var storageAudit=work.Realm.Storage.Audit.OrderBy(a=>a.UnixSeconds).ThenBy(a=>a.OperationId).ToArray();
            foreach(var row in StageS3History(work,"storage",storageAudit.Take(Math.Max(0,storageAudit.Length-S3HistoryRecent)),a=>a,budget))work.Realm.Storage.Audit.Remove(row);
            var reputation=progress.ReputationEvents.OrderBy(e=>e.Unix).ThenBy(e=>e.EventId).ThenBy(e=>e.GroupId).ThenBy(e=>e.NpcId,StringComparer.Ordinal).ToArray();
            foreach(var row in StageS3History(work,"reputation",reputation.Take(Math.Max(0,reputation.Length-S3HistoryRecent)),e=>e,budget))progress.ReputationEvents.Remove(row);

            // Операции дополнительно защищены корневым durable operation ledger. Их cache ID тоже архивируем.
            int removeOperations=Math.Max(0,progress.ProcessedOperations.Count-S3HistoryCacheIds);
            var oldOperations=progress.ProcessedOperations.OrderBy(id=>baseline.Progress.ProcessedOperations.Contains(id)?0:1).ThenBy(id=>id).Take(removeOperations);
            foreach(var id in StageS3History(work,"operations",oldOperations,id=>id,budget))progress.ProcessedOperations.Remove(id);

            var pins=S3ProgressRules.PinnedProcessedEvents(progress);
            int removeEvents=Math.Max(0,progress.ProcessedEvents.Count-Math.Max(S3HistoryCacheIds,pins.Count));
            var evictable=progress.ProcessedEvents.Where(id=>!pins.Contains(id)).OrderBy(id=>baseline.Progress.ProcessedEvents.Contains(id)?0:1).ThenBy(id=>id).Take(removeEvents).ToArray();
            var proved=new List<Guid>();
            // Ограниченный bootstrap прежних cache-only событий: не выкидываем ID без durable claim.
            foreach(var id in evictable.Take(128)){
                if(budget.Remaining<1)break;
                var receiptId=S3EventReceiptId(id);
                if(!work.AdditionalEntities.Any(x=>x.EntityId==receiptId)&&!(stagedEventClaims?.Contains(receiptId)??false)){
                    var claim=await store.ReadEntityAsync(worldId,receiptId,preparationToken??lifetime.Token);
                    if(claim!=null)ValidateS3EventClaim(claim);
                    else{
                        if(budget.Remaining<2)break; // Один слот оставляем записи самого списка архивированных ID.
                        work.AdditionalEntities.Add(new EntityWrite(receiptId,"s3-event-receipt",0,1,S3Bytes(new { ServerId=worldId,EventId=id,ArchiveOperationId=work.Operation,LegacyCache=true })));
                        budget.Remaining--;
                    }
                }
                proved.Add(id);
            }
            foreach(var id in StageS3History(work,"events",proved,id=>id,budget))progress.ProcessedEvents.Remove(id);
            S3ProgressRules.ValidateForPersistence(progress);
            foreach(var document in work.Realm.Documents())
                if(S3Bytes(document).Length>S3HistoryDocumentBytes)throw new InvalidOperationException("S3_HISTORY_PINNED_OR_ACTIVE_DOCUMENT_SIZE");
            if(work.AdditionalEntities.Count+reservedEntitySlots+S3DocumentNames.Length>WorldTransaction.MaximumEntities)throw new InvalidOperationException("S3_HISTORY_TRANSACTION_ENTITY_LIMIT");
        }

        // Отсутствие UID среди загруженных characters само по себе ничего не доказывает.
        // Источники ограничены успешной NPC-продажей и уничтожением истёкшего custody лота.
        // Перенос владельцу/storage/auction и Issued сохраняют исходное доказательство.
        void ArchiveS3DestroyedProvenance(S3Work work,S3HistoryBudget budget,S3Realm baseline)
        {
            var sources=new List<S3DestroyedProvenanceSource>();
            if((string)(work.Request?["action"])=="shop-sell"){
                if(!work.Before.TryGetValue(work.Actor,out var bytes)||!work.Characters.ContainsKey(work.Actor))
                    throw new InvalidOperationException("S3_HISTORY_SALE_BEFORE_REQUIRED");
                var before=ExpeditionState.Decode(bytes);
                Guid root=S3Id(S3Args(work.Request),"item");
                foreach(var item in before.S3ExportTree(root).Items)
                    sources.Add(new S3DestroyedProvenanceSource{SourceId=root,Reason="npc-sale",Item=item});
            }
            foreach(var lot in work.Realm.Auction.Lots.Where(l=>l.Status==S3AuctionStatus.Deleted)){
                var before=baseline.Auction.Lots.SingleOrDefault(old=>old.Id==lot.Id);
                if(before?.Item==null)continue;
                if(lot.Item!=null||before.Status!=S3AuctionStatus.Active&&before.Status!=S3AuctionStatus.Pending)
                    throw new InvalidOperationException("S3_HISTORY_DELETED_CUSTODY_STATE");
                foreach(var item in before.Item.Items)
                    sources.Add(new S3DestroyedProvenanceSource{SourceId=lot.Id,Reason="auction-storage-expired",Item=item});
            }
            if(sources.Count==0)return;
            if(sources.Select(s=>s.Item.Id).Distinct().Count()!=sources.Count)
                throw new InvalidOperationException("S3_HISTORY_DESTROYED_UID_DUPLICATE");
            var retirements=new List<S3ProvenanceRetirement>();
            foreach(var source in sources){
                var proofs=work.Realm.Progress.Provenance.Where(p=>p.ItemId==source.Item.Id).ToArray();
                if(proofs.Length==0)continue;
                long remaining=S3KnownPhysicalQuantity(work,source.Item);
                if(remaining>source.Item.Quantity||proofs.Any(p=>p.Template!=source.Item.Template)||proofs.Sum(p=>(long)p.Quantity)>source.Item.Quantity)
                    throw new InvalidOperationException("S3_HISTORY_PROVENANCE_QUANTITY");
                int destroyed=source.Item.Quantity-(int)remaining;
                foreach(var proof in proofs){
                    int quantity=Math.Min(destroyed,proof.Quantity);if(quantity==0)break;
                    retirements.Add(new S3ProvenanceRetirement{Source=source,Proof=proof,Quantity=quantity,PhysicalRemaining=remaining});
                    destroyed-=quantity;
                }
            }
            // Архив содержит полный proof до уменьшения, удалённую долю, физический остаток
            // и конкретный источник. При нехватке budget никакого частичного prune/commit.
            var archived=StageS3History(work,"provenance",retirements,r=>new {
                r.Source.Reason,r.Source.SourceId,ItemBefore=r.Source.Item,ProofBefore=r.Proof.Copy(),
                RetiredQuantity=r.Quantity,ProofQuantityAfter=r.Proof.Quantity-r.Quantity,PhysicalQuantityAfter=r.PhysicalRemaining
            },budget);
            if(archived.Count!=retirements.Count)throw new InvalidOperationException("S3_HISTORY_PROVENANCE_BUDGET");
            foreach(var row in archived)row.Proof.Quantity-=row.Quantity;
            work.Realm.Progress.Provenance.RemoveAll(p=>p.Quantity==0);
        }

        static long S3KnownPhysicalQuantity(S3Work work,S3StoredItem source)
        {
            long count=0;
            foreach(var item in work.Characters.Values.SelectMany(c=>c.Items).Where(i=>i.Id==source.Id)){
                if(item.Template!=source.Template)throw new InvalidOperationException("S3_HISTORY_UID_TEMPLATE");count=checked(count+item.Quantity);
            }
            foreach(var item in work.Realm.Storage.Containers.SelectMany(c=>c.Items).Where(i=>i.Id==source.Id)){
                if(item.Template!=source.Template)throw new InvalidOperationException("S3_HISTORY_UID_TEMPLATE");count=checked(count+item.Quantity);
            }
            foreach(var item in work.Realm.Auction.Lots.Where(l=>l.Item!=null).SelectMany(l=>l.Item.Items).Where(i=>i.Id==source.Id)){
                if(item.Template!=source.Template)throw new InvalidOperationException("S3_HISTORY_UID_TEMPLATE");count=checked(count+item.Quantity);
            }
            return count;
        }

        List<T> StageS3History<T>(S3Work work,string kind,IEnumerable<T> rows,Func<T,object> source,S3HistoryBudget budget)
        {
            var archived=new List<T>();if(budget.Remaining<=0)return archived;
            var pending=new List<T>();var data=new JArray();int bytes=1024;
            Action flush=()=>{
                if(pending.Count==0)return;
                budget.Chunks.TryGetValue(kind,out var index);
                var envelope=new JObject{["format"]=1,["server"]=worldId.ToString("D"),["operation"]=work.Operation.ToString("D"),["unix"]=work.Now,["kind"]=kind,["rows"]=data};
                var payload=S3Bytes(envelope);if(payload.Length>S3HistoryDocumentBytes||payload.Length>S3HistoryChunkBytes&&pending.Count>1)throw new InvalidOperationException("S3_HISTORY_CHUNK_SIZE");
                work.AdditionalEntities.Add(new EntityWrite(S1InventoryCatalog.DeterministicId(work.Operation,"s3-history:"+kind+":"+index),"s3-history-"+kind,0,1,payload));
                budget.Chunks[kind]=index+1;budget.Remaining--;archived.AddRange(pending);pending.Clear();data=new JArray();bytes=1024;
            };
            foreach(var row in rows){
                var token=JToken.FromObject(source(row));int length=Encoding.UTF8.GetByteCount(token.ToString(Formatting.None))+1;
                if(length+1024>S3HistoryDocumentBytes)throw new InvalidOperationException("S3_HISTORY_SINGLE_RECORD_SIZE");
                if(length+1024>S3HistoryChunkBytes){
                    flush();if(budget.Remaining<=0)break;
                    pending.Add(row);data.Add(token);bytes+=length;flush();if(budget.Remaining<=0)break;continue;
                }
                if(bytes+length>S3HistoryChunkBytes){flush();if(budget.Remaining<=0)break;}
                pending.Add(row);data.Add(token);bytes+=length;
            }
            if(budget.Remaining>0)flush();return archived;
        }
    }
}
