using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DevGame.S2.Communication;
using DevGame.World.Server;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        S2Communication communication;
        public void CommunicationReady(S2Communication module)
        {
            communication=module;module.StoreOffline=StoreOfflineMessage;module.AuditAnonymous=StoreAnonymousAudit;module.AcknowledgeDelivery=AcknowledgeOfflineDelivery;
        }
        async Task<bool> StoreAnonymousAudit(Guid operation,ulong sender,string textHash)
        {
            if(operation==Guid.Empty||textHash==null||textHash.Length!=44||!IsAllowed(sender)||!sessions.TryGetValue(sender,out var s)||s.Busy||HasQueuedCombat(s))return false;s.Busy=true;
            try{
                if(Convert.FromBase64String(textHash).Length!=32)return false;
                var now=DateTimeOffset.UtcNow;
                var payload=new JObject{["sender"]=s.Character.ToString("D"),["public_id"]=s.State.PublicCharacterId,["callsign"]=s.State.Identity.Callsign,["hash"]=textHash,["at"]=now.ToUnixTimeSeconds()};
                var result=await CommitWorldDurableAsync(new WorldTransaction(worldId,s.Character,operation,new[]{new CharacterWrite(s.Character,s.Version,ExpeditionState.Format,s.State.Encode())},new[]{new EntityWrite(operation,"anonymous-audit",0,1,Encoding.UTF8.GetBytes(payload.ToString(Newtonsoft.Json.Formatting.None)),false,now.AddDays(90))},Encoding.UTF8.GetBytes("S2_ANONYMOUS_AUDITED")),lifetime.Token);
                s.Version=result.Characters[0].Version;s.NextSnapshot=0;return true;
            }catch(Exception){return false;}finally{s.Busy=false;}
        }
        async Task<bool> StoreOfflineMessage(S2OfflineMessage message)
        {
            var sender=sessions.Values.FirstOrDefault(s=>!s.Closing&&s.State!=null&&s.State.PublicCharacterId==message.SenderPublicId);
            if(sender==null||sender.Busy||HasQueuedCombat(sender)||!Guid.TryParse(message.MessageId,out var operation)||operation==Guid.Empty||message.Text==null||message.Text.Length>500)return false;
            var recipient=await store.ReadIdentityByPublicIdAsync(worldId,message.RecipientPublicId,lifetime.Token);if(recipient==null)return false;
            Guid inbox=S1InventoryCatalog.DeterministicId(recipient.CharacterId,"s2-offline-inbox");if(sender.Busy||HasQueuedCombat(sender)||sender.Closing||!busyEntities.Add(inbox))return false;sender.Busy=true;
            try{
                var existing=await store.ReadEntityAsync(worldId,inbox,lifetime.Token);var array=existing==null?new JArray():JArray.Parse(Encoding.UTF8.GetString(existing.Payload));
                long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();foreach(var old in array.Where(v=>(long)v["at"]<=now-30*86400L).ToArray())old.Remove();
                if(array.Any(v=>(string)v["id"]==message.MessageId))return true;if(array.Count>=1000)return false;
                array.Add(new JObject{["id"]=message.MessageId,["from"]=message.SenderPublicId,["callsign"]=message.SenderCallsign,["text"]=message.Text,["at"]=now});
                var result=await CommitWorldDurableAsync(new WorldTransaction(worldId,sender.Character,operation,new[]{new CharacterWrite(sender.Character,sender.Version,ExpeditionState.Format,sender.State.Encode())},new[]{new EntityWrite(inbox,"offline-inbox",existing?.Version??0,1,Encoding.UTF8.GetBytes(array.ToString(Newtonsoft.Json.Formatting.None)))},Encoding.UTF8.GetBytes("S2_PM_STORED")),lifetime.Token);
                sender.Version=result.Characters[0].Version;sender.NextSnapshot=0;return true;
            }catch(Exception){return false;}finally{sender.Busy=false;busyEntities.Remove(inbox);}
        }
        sealed class OfflineAcknowledgements
        {
            public readonly Queue<Guid> Pending=new Queue<Guid>();
            public readonly Dictionary<Guid,TaskCompletionSource<bool>> Completions=new Dictionary<Guid,TaskCompletionSource<bool>>();
            public bool Running;
        }
        readonly Dictionary<Session,OfflineAcknowledgements> offlineAcknowledgements=new Dictionary<Session,OfflineAcknowledgements>();
        Task AcknowledgeOfflineDelivery(ulong client,string messageId)
        {
            if(!Guid.TryParseExact(messageId,"N",out var id)||id==Guid.Empty||!IsAllowed(client)||!sessions.TryGetValue(client,out var s))return Task.FromException(new InvalidOperationException("S2_PM_ACK_SESSION"));
            if(!offlineAcknowledgements.TryGetValue(s,out var queue)){queue=new OfflineAcknowledgements();offlineAcknowledgements.Add(s,queue);}
            if(queue.Completions.TryGetValue(id,out var existing))return existing.Task;
            if(queue.Pending.Count>=1000)return Task.FromException(new InvalidOperationException("S2_PM_ACK_LIMIT"));
            var completion=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            queue.Pending.Enqueue(id);queue.Completions.Add(id,completion);
            if(!queue.Running){queue.Running=true;_=DrainOfflineAcknowledgements(client,s,queue);}
            return completion.Task;
        }
        bool CurrentRecipient(ulong client,Session s)=>IsAllowed(client)&&sessions.TryGetValue(client,out var current)&&ReferenceEquals(s,current);
        static bool MessageHasId(JToken message,Guid id)=>Guid.TryParse((string)message["id"],out var stored)&&stored==id;
        async Task DrainOfflineAcknowledgements(ulong client,Session s,OfflineAcknowledgements queue)
        {
            Guid inbox=S1InventoryCatalog.DeterministicId(s.Character,"s2-offline-inbox");
            try{
                while(queue.Pending.Count>0&&!lifetime.IsCancellationRequested){
                    if(!CurrentRecipient(client,s))break;
                    if(s.Busy||HasQueuedCombat(s)||!busyEntities.Add(inbox)){await Task.Delay(25,lifetime.Token);continue;}
                    s.Busy=true;bool done=false;Guid id=queue.Pending.Peek();
                    try{
                        var existing=await store.ReadEntityAsync(worldId,inbox,lifetime.Token);
                        if(existing==null){done=true;}
                        else{
                            var messages=JArray.Parse(Encoding.UTF8.GetString(existing.Payload));
                            var accepted=messages.Where(v=>MessageHasId(v,id)).ToArray();
                            if(accepted.Length==0){done=true;}
                            else{
                                if(!CurrentRecipient(client,s))break;
                                foreach(var message in accepted)message.Remove();
                                Guid operation=S1InventoryCatalog.DeterministicId(s.Character,"s2-offline-ack:"+id.ToString("N"));
                                var request=new WorldTransaction(worldId,s.Character,operation,new[]{new CharacterWrite(s.Character,s.Version,ExpeditionState.Format,s.State.Encode())},new[]{new EntityWrite(inbox,"offline-inbox",existing.Version,1,Encoding.UTF8.GetBytes(messages.ToString(Newtonsoft.Json.Formatting.None)))},Encoding.UTF8.GetBytes("S2_PM_ACK:"+id.ToString("N")));
                                WorldTransactionResult result=null;
                                // После начала записи receipt разрешает неопределённый исход тем же request.
                                while(result==null&&!lifetime.IsCancellationRequested){
                                    try{result=await CommitWorldDurableAsync(request,lifetime.Token);}
                                    catch(System.Data.DBConcurrencyException){throw;}
                                    catch(ArgumentException){throw;}
                                    catch(OperationCanceledException)when(lifetime.IsCancellationRequested){throw;}
                                    catch(Exception){await Task.Delay(250,lifetime.Token);}
                                }
                                if(result==null)throw new OperationCanceledException();
                                if(result.ActorCharacterId!=s.Character)throw new InvalidOperationException("S2_PM_ACK_OWNER");
                                s.Version=result.Characters.First(v=>v.Id==s.Character).Version;s.NextSnapshot=0;done=true;
                            }
                        }
                    }catch(System.Data.DBConcurrencyException){
                        // Известный rollback: перечитать CAS при следующей попытке, не теряя ACK.
                        await Task.Delay(100,lifetime.Token);
                    }catch(OperationCanceledException)when(lifetime.IsCancellationRequested){break;}
                    catch(Exception){if(!CurrentRecipient(client,s))break;await Task.Delay(250,lifetime.Token);}
                    finally{s.Busy=false;busyEntities.Remove(inbox);}
                    if(done){queue.Pending.Dequeue();var completed=queue.Completions[id];queue.Completions.Remove(id);completed.TrySetResult(true);}
                }
            }catch(OperationCanceledException)when(lifetime.IsCancellationRequested){}
            finally{
                foreach(var pending in queue.Completions.Values)pending.TrySetException(new InvalidOperationException("S2_PM_ACK_RECONNECT"));
                queue.Completions.Clear();queue.Pending.Clear();queue.Running=false;offlineAcknowledgements.Remove(s);
            }
        }
        async Task DeliverOffline(Session s)
        {
            if(communication==null||s.Player==null)return;
            var entry=sessions.FirstOrDefault(pair=>ReferenceEquals(pair.Value,s));if(entry.Value==null)return;
            ulong recipient=entry.Key;
            while(CurrentRecipient(recipient,s)&&(s.Busy||HasQueuedCombat(s)||busyEntities.Contains(S1InventoryCatalog.DeterministicId(s.Character,"s2-offline-inbox"))))await Task.Delay(25,lifetime.Token);
            if(!CurrentRecipient(recipient,s))return;
            Guid inbox=S1InventoryCatalog.DeterministicId(s.Character,"s2-offline-inbox");if(!busyEntities.Add(inbox))return;s.Busy=true;
            try{
                var existing=await store.ReadEntityAsync(worldId,inbox,lifetime.Token);if(existing==null||!CurrentRecipient(recipient,s))return;
                var array=JArray.Parse(Encoding.UTF8.GetString(existing.Payload));long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                foreach(var message in array.Where(v=>(long)v["at"]>now-30*86400L)){
                    if(!Guid.TryParse((string)message["id"],out var id)||id==Guid.Empty)throw new InvalidOperationException("S2_PM_STORED_ID");
                    communication.Deliver(recipient,S2TextChannel.Private,(string)message["from"],(string)message["callsign"],(string)message["text"],id.ToString("N"));
                }
            }catch(OperationCanceledException)when(lifetime.IsCancellationRequested){}
            catch(Exception){Debug.LogWarning("S2_PM_DELIVERY_PENDING");}finally{s.Busy=false;busyEntities.Remove(inbox);}
        }
    }
}
