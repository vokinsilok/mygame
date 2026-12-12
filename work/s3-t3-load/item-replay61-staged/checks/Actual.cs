using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
public enum S2Action { Hands, Use, Aid, Revive, Sleep, Wake, Gather, CraftBandage, CancelCraft, Repair, GiveUp, Respawn, LootCorpse, LootUnconscious, Purchase, StationTreatment, Profile, Radio, Equip, Melee, AcceptMission, CompleteMission, ProfessionalRepair, CraftMedkit, ProcessNutrition, WorkbenchWindow, ChooseArrival }
public enum S2BodyPart:byte { Head, Chest, Abdomen, LeftArm, RightArm, LeftLeg, RightLeg }
partial class Harness {
        async Task ResolveItemSurvivalIntent(Session s,S2ActionJob job)
        {
            var player=s.Player;var authority=s.Authority;ulong client=player==null?ulong.MaxValue:player.OwnerClientId;
            var pending=s.Pending;var survival=s.SurvivalJob;var body=s.State.BodyId;bool begin=false;
            s.Busy=true;
            try{
                if(!IntentSessionActive(s,player,client,authority))return;
                TraceSurvivalQa("item-replay-lookup",player,job.Request.ToString("D"),(int)job.Action);
                var previous=await store.LoadWorldOperationAsync(worldId,job.Operation,lifetime.Token);
                if(!IntentSessionActive(s,player,client,authority))return;
                if(previous!=null){
                    string message=ValidateSurvivalReceipt(previous,s,job);
                    TraceSurvivalQa("item-replay-found",player,job.Request.ToString("D"),(int)job.Action);
                    Say(s,message);AckS3UiAction(s,job.Request,job.Action,false);return;
                }
                if(!ReferenceEquals(s.Pending,pending)||!ReferenceEquals(s.SurvivalJob,survival)||s.State.BodyId!=body)
                    throw new InvalidOperationException("Действие изменилось во время проверки");
                begin=true;
            }catch(InvalidOperationException error){if(IntentSessionActive(s,player,client,authority)){Say(s,error.Message);AckS3UiAction(s,job.Request,job.Action,true);}}
            catch(Exception){if(IntentSessionActive(s,player,client,authority))Close(client,s);}
            finally{s.Busy=false;}
            if(!begin||!IntentSessionActive(s,player,client,authority))return;
            // Для нового действия повторно проверяются гейты, которые могли измениться во время чтения.
            if(s.Busy||HasQueuedCombat(s)||player.S3ControlBlocked.Value||player.ArrivalSelectionAllowed.Value){TraceSurvivalQa("item-admission-changed",player,job.Request.ToString("D"),(int)job.Action);return;}
            BeginSurvivalJob(s,job);
        }
        bool IntentSessionActive(Session s,S1Player player,ulong client,AuthorityWindow authority)
        {
            return !stopping && player!=null && !s.Closing && s.State!=null &&
                sessions.TryGetValue(client,out var current) && ReferenceEquals(current,s) && ReferenceEquals(s.Player,player) &&
                player.OwnerClientId==client && ReferenceEquals(s.Authority,authority) && authority!=null && authority.IsActive(Time.realtimeSinceStartupAsDouble);
        }
        static byte[] SurvivalReceipt(S2ActionJob job,string message)
        {
            using(var memory=new MemoryStream())using(var w=new BinaryWriter(memory,Encoding.UTF8,true)){
                w.Write("S2_INTENT_1");w.Write((int)job.Action);w.Write(job.Item.ToByteArray());w.Write(job.Target);w.Write((int)job.Part);w.Write(message);w.Flush();return memory.ToArray();
            }
        }
        static string ValidateSurvivalReceipt(WorldTransactionResult old,Session s,S2ActionJob job)
        {
            if(old.ActorCharacterId!=s.Character)throw new InvalidOperationException("S2_OPERATION_OWNER");
            using(var memory=new MemoryStream(old.Result,false))using(var r=new BinaryReader(memory)){
                if(r.ReadString()!="S2_INTENT_1"||r.ReadInt32()!=(int)job.Action||new Guid(r.ReadBytes(16))!=job.Item||r.ReadUInt64()!=job.Target||r.ReadInt32()!=(int)job.Part)throw new InvalidOperationException("S2_OPERATION_PAYLOAD_CHANGED");
                string text=r.ReadString();if(memory.Position!=memory.Length)throw new InvalidOperationException("S2_OPERATION_FORMAT");return text;
            }
        }
}