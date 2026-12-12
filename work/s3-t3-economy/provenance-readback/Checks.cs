using System.Text;
using DevGame.S1;
using DevGame.World.Server;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

internal sealed partial class Reader
{
    internal void Before()
    {
        var seed=(JObject)Input["seed_declaration"]!;var initial=(JObject)seed["snapshot"]!;
        Check((string?)seed["account_id"]==Actor.ToString("D")&&(string?)seed["kind"]=="economy-basic"&&(bool?)seed["world_owner"]==false
            &&(bool?)seed["synthetic_skills"]==false&&(bool?)seed["synthetic_completed_intro_chain"]==false,"ORDINARY_SEED_DECLARATION");
        Check(State.Money==(int)initial["money"]!&&State.BodyId==Guid.Parse((string)initial["body_id"]!)
            &&State.PublicCharacterId==(string)initial["public_id"]!&&State.Skills.GeneralXp==(int)initial["general_xp"]!,"SEED_MONEY_IDENTITY_GENERAL_XP");
        foreach(var skill in Enum.GetValues<S3Skill>().Where(s=>s!=S3Skill.None))Check(State.GetSkillXp(skill)==(int)initial["skills"]![skill.ToString()]!,"SEED_SKILL_"+skill);
        var rows=((JArray)initial["items"]!).ToDictionary(i=>Guid.Parse((string)i["uid"]!));
        Check(rows.Count==State.Items.Count&&State.Items.All(i=>rows.ContainsKey(i.Id)),"SEED_ALL_UIDS");
        foreach(var item in State.Items)
        {
            var row=rows[item.Id];
            Check((string)row["template"]! ==item.Template.ToString()&&(string)row["slot"]! ==item.Slot.ToString()
                &&Guid.Parse((string)row["parent_uid"]!)==item.ParentId&&(int)row["quantity"]! ==item.Quantity
                &&(float)row["h"]! ==item.H&&(float)row["m"]! ==item.M&&(int)row["water_ml"]! ==item.WaterMl
                &&(float)row["charge_seconds"]! ==item.ChargeSeconds&&(bool)row["contaminated"]! ==item.Contaminated&&(string)row["origin"]! ==item.Origin,"SEED_ITEM_"+Checks.Count);
        }
        Check(State.Craft==null&&!Progress.Runs.Any(r=>r.CharacterId==Actor)&&!Progress.RewardRights.Any(r=>r.CharacterId==Actor)
            &&(!Progress.Characters.TryGetValue(Actor,out var cp)||cp.CompletedQuestIds.Count==0)
            &&!Progress.Provenance.Any(p=>p.ProducerId==Actor),"UNUSED_PERSONAL_PROGRESS_BASELINE");
    }
    async Task<WorldTransactionResult> S3(string label,string action,JObject args)
    {
        Guid op=NativeOp(label);var sample=NativeStep(label);var receipt=await Op(op);
        var body=JObject.Parse(Encoding.UTF8.GetString(receipt.Result));
        var request=new JObject{["server"]=Server.ToString("D"),["operation"]=op.ToString("D"),["action"]=action,["args"]=args};
        string intent=Hash(Encoding.UTF8.GetBytes(request.ToString(Formatting.None)));
        Check((string?)body["kind"]=="S3_INTENT_1"&&(string?)body["intent"]==intent
            &&(string?)sample["response"]?["operation"]==op.ToString("D")&&(string?)sample["status"]=="response_received","S3_PRODUCTION_INTENT_HASH_ACTION_ARGUMENTS");
        return receipt;
    }
    S3QuestRun RunFor(string label,string quest)
    {
        Guid id=D(NativeOp(label),"s3-quest");var run=Progress.Runs.Single(r=>r.Id==id);
        Check(run.CharacterId==Actor&&run.AcceptedBy==Actor&&run.GroupId==Guid.Empty&&run.Definition.Id==quest&&run.Status==S3QuestStatus.Completed,"PERSONAL_RUN_ID_OWNER_COMPLETED");
        return run;
    }
    internal async Task After()
    {
        var before=(JObject)Input["before"]!;var native=(JObject)Input["native_summary"]!;var plan=(JObject)Input["native_plan"]!;
        Check((string?)before["mode"]=="before"&&(string?)before["run"]=="t3-r1"&&(string?)before["run_id"]==Run&&(string?)before["server_id"]==Server.ToString("D")
            &&(string?)before["actor_id"]==Actor.ToString("D")&&(bool?)before["read_only_verified"]==true,"BEFORE_MATCHES_OWN_NAMESPACE");
        byte[] raw=Convert.FromBase64String((string)before["state_base64"]!);var previous=ExpeditionState.Decode(raw);
        Check(Hash(raw)==(string)before["state_sha256"]!&&previous.SourceFormat==(int)before["format"]!,"BEFORE_RAW_DECODER_HASH");
        Check((bool?)native["native_chain_complete"]==true&&native["failure"]?.Type==JTokenType.Null&&native["cleanup_error"]?.Type==JTokenType.Null
            &&(bool?)native["lease_cleanup_confirmed"]==true&&(bool?)native["all_own_leases_cleaned"]==true&&(int?)native["native_sessions"]==2
            &&(bool?)native["C2_interruption_observed"]==true&&(bool?)native["craft_replay_fresh_ack_gap"]==false,"NATIVE_FULL_ROUTE_AND_OWN_CLEANUP");
        Check(State.SourceFormat==6&&(int)Snapshot["format"]! ==6&&State.Craft==null&&State.BodyId==previous.BodyId
            &&State.PublicCharacterId==previous.PublicCharacterId,"AFTER_FORMAT6_NO_NEW_BODY_NO_CRAFT");
        MatchCore(previous,(JObject)plan["initial_core"]!,"NATIVE_INITIAL_VS_TYPED_BEFORE");
        MatchCore(State,(JObject)plan["expected_final_core"]!,"NATIVE_PLAN_FINAL_VS_TYPED");
        MatchCore(State,(JObject)Input["native_final"]!["core"]!,"ACTUAL_NATIVE_FINAL_VS_TYPED");
        foreach(var row in (JArray)before["ledger"]!)
        {var same=((JArray)Snapshot["ledger"]!).Single(r=>(string?)r["operation"]==(string?)row["operation"]);Check(JToken.DeepEquals(row,same),"BEFORE_LEDGER_FINGERPRINT_PREFIX_IMMUTABLE");}
        var versions=((JArray)Snapshot["ledger"]!).Select(r=>(long)r["version"]!).ToArray();
        Check(versions.Length>0&&versions.Distinct().Count()==versions.Length&&versions.Max()==(long)Snapshot["version"]!,"UNIQUE_LEDGER_VERSIONS_FINAL_CHARACTER_MATCH");
        var supply=RunFor("accept-supply","zastava-supply");var workshop=RunFor("accept-workshop","zastava-workshop");
        await S3("accept-supply","quest-accept",new JObject{["quest"]=supply.Definition.Id,["group"]=false});
        await S3("accept-workshop","quest-accept",new JObject{["quest"]=workshop.Definition.Id,["group"]=false});
        Check(workshop.AcceptedUnix>=supply.CompletedUnix&&supply.Progress["cloth"]==2&&workshop.Progress["metal"]==3
            &&workshop.Definition.Objectives.Single().PersonalAcquisitionOnly,"CHAIN_PERSONAL_OBJECTIVE_PROVENANCE_REQUIREMENT");
        var gatherLabels=new[]{"gather-supply-cloth","gather-workshop-metal-a","gather-workshop-metal-b","gather-craft-cloth","gather-interrupted-craft-cloth"};
        var acquired=new Dictionary<string,Guid>();var acceptedEvents=new HashSet<Guid>();
        for(int index=0;index<gatherLabels.Length;index++)
        {
            string label=gatherLabels[index];Guid op=NativeOp(label),item=D(op,"result"),eventId=D(op,"s3-result");
            int source=index is 1 or 2?1:0;var type=source==1?S1ItemTemplate.Metal:S1ItemTemplate.Cloth;
            var receipt=await Op(op);SurvivalCodec.Read(receipt,Actor,6,Guid.Empty,(ulong)source,(int)S2BodyPart.Chest);
            EventInReceipt(op,eventId,S3ProgressEventKind.Gather,type,2,item);
            Check(receipt.Entities.Count(e=>e.Id==D(Server,"s2-source-"+source))==1,"ONE_HARVEST_WRITE_IN_GATHER_RECEIPT");
            var run=index==0?supply:workshop;var evt=Events[eventId];
            Check(evt.Unix>=run.AcceptedUnix&&evt.Unix<=run.CompletedUnix,"ACQUISITION_WITHIN_PERSONAL_RUN");
            var sample=NativeStep(label);var replay=NativeStep(label+"-saved-replay");
            Check((string?)sample["status"]=="item_action_confirmed"&&(bool?)sample["response"]?["timer_cycle_observed"]==true
                &&(string?)replay["status"]=="item_action_confirmed"&&(bool?)replay["response"]?["timer_cycle_observed"]==true
                &&(bool?)replay["response"]?["owner_nv_changed"]==false,"GATHER_REAL_TIMER_REPLAY_EVIDENCE");
            acquired[label]=item;acceptedEvents.Add(eventId);
        }
        var submissions=new[]{("submit-supply-cloth",supply,"cloth",acquired[gatherLabels[0]],2),
            ("submit-workshop-metal-a",workshop,"metal",acquired[gatherLabels[1]],2),("submit-workshop-metal-b",workshop,"metal",acquired[gatherLabels[2]],1)};
        foreach(var (label,run,objective,item,count) in submissions)
            await S3(label,"quest-submit",new JObject{["run"]=run.Id.ToString("D"),["objective"]=objective,["item"]=item.ToString("D"),["quantity"]=count});
        foreach(var (label,run) in new[]{("complete-supply",supply),("complete-workshop",workshop)})
            await S3(label,"quest-complete",new JObject{["run"]=run.Id.ToString("D")});
        await Absent(NativeOp("reject-synthetic-metal"),"REJECTED_SYNTHETIC_SUBMIT_NO_RECEIPT");
        foreach(var original in previous.Items.Where(i=>i.Template is S1ItemTemplate.Cloth or S1ItemTemplate.Metal))
            Check(State.Items.Single(i=>i.Id==original.Id).Quantity==original.Quantity,"SYNTHETIC_MATERIAL_UID_QUANTITY_UNTOUCHED");
        var metal=State.Items.Single(i=>i.Id==acquired[gatherLabels[2]]);var metalProof=Progress.Provenance.Single(p=>p.ItemId==metal.Id);
        Check(metal.Quantity==1&&metalProof.Quantity==1&&metalProof.Template==S1ItemTemplate.Metal&&metalProof.ProducerId==Actor
            &&metalProof.EventId==D(NativeOp(gatherLabels[2]),"s3-result")&&metalProof.EligibleRunIds.Contains(workshop.Id),"PERSONAL_METAL_REMAINDER_PROVENANCE");
        Check(!State.Items.Any(i=>i.Id==acquired[gatherLabels[0]]||i.Id==acquired[gatherLabels[1]]||i.Id==acquired[gatherLabels[3]]),"SUBMITTED_AND_CRAFT_CONSUMED_EXACT_NEW_UIDS");
        Guid C1=NativeOp("craft-bandage"),C1star=D(C1,"complete"),crafted=D(C1,"result");
        var reservation=await Op(C1);var completed=await Op(C1star);
        SurvivalCodec.Read(reservation,Actor,7,acquired[gatherLabels[3]],ulong.MaxValue,(int)S2BodyPart.Chest);
        SurvivalCodec.Read(completed,Actor,7,acquired[gatherLabels[3]],ulong.MaxValue,(int)S2BodyPart.Chest);
        Guid craftEvent=D(C1star,"s3-result");EventInReceipt(C1star,craftEvent,S3ProgressEventKind.Craft,S1ItemTemplate.Bandage,1,crafted);acceptedEvents.Add(craftEvent);
        Check(!reservation.Entities.Any(e=>e.Id==D(craftEvent,"s3-event-receipt"))&&reservation.Characters.Single(v=>v.Id==Actor).Version<completed.Characters.Single(v=>v.Id==Actor).Version,"C1_RESERVATION_DISTINCT_FROM_TERMINAL");
        var c1First=NativeStep("craft-bandage");
        Check((string?)c1First["status"]=="item_action_confirmed"&&(string?)c1First["response"]?["operation"]==C1.ToString("D")
            &&(int?)c1First["response"]?["result"]==1&&(bool?)c1First["response"]?["timer_cycle_observed"]==true,"C1_FIRST_REAL_TIMER_TERMINAL_ACK");
        var quote=NativeStep("crafted-bandage-sale-quote")["response"]!["detail"]!["trade"]!;
        int price=(int)quote["Total"]!;Guid sale=NativeOp("crafted-bandage-sale");
        await S3("crafted-bandage-sale","shop-sell",new JObject{["trader"]=(string)quote["TraderId"]!,["item"]=crafted.ToString("D"),["token"]=(string)quote["Token"]!});
        Check(price>0&&Events.TryGetValue(sale,out var trade)&&trade.Actor==Actor&&trade.Kind==S3ProgressEventKind.Trade&&trade.Successful
            &&trade.TradeTurnover==price&&trade.NpcId==S3ProgressRules.TraderNpcId&&Receipts[sale].Entities.Any(e=>e.Id==D(sale,"s3-event-receipt")&&e.Version==1),"ACTUAL_NPC_SALE_PRICE_TRADE_EVENT");acceptedEvents.Add(sale);
        var archive=Histories.Single(h=>(string?)h["operation"]==sale.ToString("D")&&Guid.Parse((string)h["row"]!["ProofBefore"]!["ItemId"]!)==crafted)["row"]!;
        var proof=archive["ProofBefore"]!.ToObject<S3ItemProvenance>()!;
        Check((string?)archive["Reason"]=="npc-sale"&&proof.ProducerId==Actor&&proof.EventId==craftEvent&&proof.Quantity==1&&proof.EligibleRunIds.Contains(workshop.Id)
            &&(int?)archive["RetiredQuantity"]==1&&(long?)archive["PhysicalQuantityAfter"]==0&&(int?)archive["ProofQuantityAfter"]==0
            &&!State.Items.Any(i=>i.Id==crafted)&&!Progress.Provenance.Any(p=>p.ItemId==crafted),"SOLD_CRAFT_UID_ARCHIVED_PROVENANCE_NOT_ACTIVE");
        var c1Replay=NativeStep("craft-saved-replay-after-hands");
        Check((string?)c1Replay["status"]=="item_action_confirmed"&&(bool?)c1Replay["response"]?["transport_transition_observed"]==true
            &&(bool?)c1Replay["response"]?["timer_cycle_observed"]==false&&(string?)c1Replay["response"]?["operation"]==C1.ToString("D")
            &&(int?)c1Replay["response"]?["result"]==1,"C1_FRESH_REPLAY_ACK_NO_TIMER_RESULT_ALREADY_SOLD");
        Guid C2=NativeOp("C2-reservation-pending-observed");var c2=await Op(C2);
        SurvivalCodec.Read(c2,Actor,7,acquired[gatherLabels[4]],ulong.MaxValue,(int)S2BodyPart.Chest);
        await Absent(D(C2,"complete"),"C2_COMPLETION_ABSENT_AFTER_INTERRUPTION");
        Guid c2event=D(D(C2,"complete"),"s3-result");
        var c2Proof=Progress.Provenance.Single(p=>p.ItemId==acquired[gatherLabels[4]]);
        Check(!Events.ContainsKey(c2event)&&!State.Items.Any(i=>i.Id==D(C2,"result"))&&State.Items.Single(i=>i.Id==acquired[gatherLabels[4]]).Quantity==2
            &&c2Proof.Quantity==2&&c2Proof.ProducerId==Actor&&c2Proof.Template==S1ItemTemplate.Cloth
            &&c2Proof.EventId==D(NativeOp(gatherLabels[4]),"s3-result")&&c2Proof.EligibleRunIds.Contains(workshop.Id),"C2_CANCELLED_WITH_CLOTH2_NO_CRAFT_EVENT_RESULT");
        var pending=NativeStep("C2-reservation-pending-observed");var rejected=NativeStep("C2-reservation-only-replay-reject");
        Check((string?)pending["status"]=="production_pending_observed"&&(bool?)pending["response"]?["terminal"]==false
            &&(bool?)pending["response"]?["terminal_success_ack_observed"]==false&&(string?)rejected["status"]=="item_action_rejected"
            &&(string?)pending["response"]?["operation"]==C2.ToString("D")&&(string?)rejected["response"]?["operation"]==C2.ToString("D")
            &&(int?)rejected["response"]?["result"]==2&&(bool?)rejected["response"]?["timer_cycle_observed"]==false
            &&(bool?)rejected["response"]?["transport_transition_observed"]==true,"C2_NATIVE_NONTERMINAL_THEN_FRESH_REJECT");
        var rights=Progress.RewardRights.Where(r=>r.CharacterId==Actor&&(r.RunId==supply.Id||r.RunId==workshop.Id)).ToArray();
        Check(rights.Length==2&&rights.All(r=>r.GroupBonusPercent==0&&!r.ItemsPending),"TWO_IMMUTABLE_REWARD_RIGHTS_FULLY_CLAIMED");
        foreach(var right in rights)
        {var run=right.RunId==supply.Id?supply:workshop;Check(right.Id==D(run.Id,"reward:"+Actor.ToString("N"))&&JToken.DeepEquals(JToken.FromObject(right.Reward),JToken.FromObject(run.Definition.Reward)),"IMMUTABLE_REWARD_SNAPSHOT");}
        var supplyRight=rights.Single(r=>r.RunId==supply.Id);
        foreach(var (label,index) in new[]{("claim-supply-first",0),("claim-supply-second",1)})
        {
            await S3(label,"quest-claim",new JObject{["reward"]=supplyRight.Id.ToString("D"),["item"]="bandage",["quantity"]=1});
            Check(State.Items.Single(i=>i.Id==D(supplyRight.Id,"bandage:"+index)).Quantity==1,"CLAIMED_REWARD_DETERMINISTIC_UID");
        }
        Check(Events.Keys.Where(id=>!((JArray)before["entities"]!).Any(row=>(string?)row["decoded"]?["Event"]?["Id"]==id.ToString("D"))).ToHashSet().SetEquals(acceptedEvents),"EXACT_NEW_ACTOR_EVENTS_NO_REPLAY_DUPLICATES");
        int general=5*gatherLabels.Length+5+5+rights.Sum(r=>r.Reward.GeneralXp);
        int gathering=5*gatherLabels.Length+rights.Sum(r=>r.Reward.Skills.Where(s=>s.Skill==S3Skill.Gathering).Sum(s=>s.Xp));
        Check(State.Skills.GeneralXp-previous.Skills.GeneralXp==general&&State.GatheringXp-previous.GatheringXp==gathering
            &&State.Skills.CraftingXp-previous.Skills.CraftingXp==5&&State.TradingXp-previous.TradingXp==5,"EXACT_TYPED_EARNED_XP_DELTAS_FROM_BEFORE");
        Check(State.Money-previous.Money==rights.Sum(r=>r.Reward.Money)+price,"EXACT_TYPED_MONEY_QUEST_PLUS_ACTUAL_SALE");
        var previousProgress=JsonConvert.DeserializeObject<S3ProgressState>(Encoding.UTF8.GetString(Convert.FromBase64String((string)before["documents"]!["progress"]!["payload_base64"]!)),new JsonSerializerSettings{ObjectCreationHandling=ObjectCreationHandling.Replace})!;
        long previousRemainder=previousProgress.Characters.TryGetValue(Actor,out var previousCharacter)?previousCharacter.Reputation.FirstOrDefault(r=>r.NpcId==S3ProgressRules.TraderNpcId)?.TradeRemainder??0:0;
        foreach(string npc in new[]{S3ProgressRules.TraderNpcId,S3ProgressRules.RegistrarNpcId})
        {
            long expectedRep=rights.SelectMany(r=>r.Reward.Reputation).Where(r=>r.NpcId==npc&&r.GroupId==Guid.Empty).Sum(r=>(long)r.Amount);
            if(npc==S3ProgressRules.TraderNpcId)expectedRep+=(previousRemainder+price)/1000;
            Check(S3ProgressRules.Reputation(Progress,Actor,npc)-S3ProgressRules.Reputation(previousProgress,Actor,npc)==expectedRep,"EARNED_REPUTATION_FROM_RIGHTS_AND_TRADE");
        }
        Check(Progress.Characters[Actor].Reputation.Single(r=>r.NpcId==S3ProgressRules.TraderNpcId).TradeRemainder==(previousRemainder+price)%1000,"TRADE_REPUTATION_REMAINDER");
        Check(Progress.Characters[Actor].CompletedQuestIds.Contains("zastava-supply")&&Progress.Characters[Actor].CompletedQuestIds.Contains("zastava-workshop")
            &&Progress.Characters[Actor].Access.Any(a=>a.SourceRunId==workshop.Id&&a.Key=="zastava-supply-repeat"),"COMPLETED_CHAIN_EARNED_ACCESS");
        Save("verified-outcomes.json",new{checks=Checks,computed_earned_delta=new{GeneralXp=general,GatheringXp=gathering,CraftingXp=5,TradingXp=5,Money=rights.Sum(r=>r.Reward.Money)+price},native_plan_advisory=plan["expected_earned_delta"],event_count=acceptedEvents.Count,receipts=Receipts.Select(p=>new{operation=p.Key,actor=p.Value.ActorCharacterId,result_base64=Convert.ToBase64String(p.Value.Result),p.Value.Characters,p.Value.Entities})});
    }
}
