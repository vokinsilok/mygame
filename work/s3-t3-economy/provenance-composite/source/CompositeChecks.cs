using DevGame.S1;
using Newtonsoft.Json.Linq;

internal sealed partial class Reader
{
    void VerifyComposite(JObject partial)
    {
        var composite=(JObject)Input["composite"]!;var thin=(JObject)composite["thin_summary"]!;var warm=(JObject)composite["warm_summary"]!;
        Check(Mode=="linked-native-continuation"&&(string?)composite["mode"]==Mode,"EXPLICIT_LINKED_CONTINUATION_NOT_SINGLE_RUN");
        Check((string?)partial["failure"]=="NATIVE_PROBE_FAILED"&&(string?)partial["failure_step"]=="8:C2-reservation-only-replay-reject"
            &&(bool?)partial["native_chain_complete"]==false&&(bool?)partial["all_own_leases_cleaned"]==true
            &&(int?)partial["native_sessions"]==2&&partial["cleanup_error"]!.Type==JTokenType.Null,"AUTHENTIC_FAILED_PARTIAL_PRESERVED");
        Check((bool?)thin["followup_complete"]==true&&thin["failure"]!.Type==JTokenType.Null&&thin["cleanup_error"]!.Type==JTokenType.Null
            &&(bool?)thin["all_own_leases_cleaned"]==true&&(bool?)thin["only_C2_and_workshop_continuation"]==true
            &&(bool?)thin["source_unchanged"]==true&&(int?)thin["money"]==10401,"ACTUAL_THIN8_CONTINUATION_AND_CLEANUP");
        Check((bool?)warm["warm8_native_window_complete"]==true&&warm["failure"]!.Type==JTokenType.Null&&warm["cleanup_error"]!.Type==JTokenType.Null
            &&(bool?)warm["all_two_own_leases_cleaned"]==true&&(int?)warm["native_sessions"]==2
            &&(bool?)warm["inputs_unchanged"]==true&&(bool?)warm["source_unchanged"]==true,"ACTUAL_WARM_C3_OUTCOME_AND_TWO_LEASE_CLEANUP");
        MatchCore(State,(JObject)composite["thin_final"]!["core"]!,"ACTUAL_THIN_FINAL_VS_TYPED");
        var final=(JObject)composite["final_wire"]!["response"]!;
        Check((string?)final["self"]?["publicId"]==State.PublicCharacterId&&(int?)final["self"]?["money"]==State.Money,"FINAL_ACTUAL_WIRE_OWNER_MONEY");
        var items=((JArray)final["inventory"]!["items"]!).ToDictionary(i=>Guid.Parse((string)i["id"]!));
        Check(items.Count==State.Items.Count,"FINAL_ACTUAL_WIRE_ITEM_COUNT");
        foreach(var item in State.Items)Check(items.ContainsKey(item.Id)&&(bool?)items[item.Id]["contaminated"]==item.Contaminated,"FINAL_ACTUAL_WIRE_CONTAMINATION");
    }
    async Task VerifyC3(ExpeditionState previous)
    {
        Guid c3=NativeOp("C3-real-pending"),cloth=NativeOp("C2-reservation-pending-observed");
        cloth=D(NativeOp("gather-interrupted-craft-cloth"),"result");
        Check(c3!=NativeOp("craft-bandage")&&c3!=NativeOp("C2-reservation-pending-observed"),"DISTINCT_NEW_C3_NOT_C1_OR_C2");
        var receipt=await Op(c3);SurvivalCodec.Read(receipt,Actor,7,cloth,ulong.MaxValue,(int)S2BodyPart.Chest);
        await Absent(D(c3,"complete"),"C3_COMPLETION_ABSENT_FROM_BOTH_PRODUCTION_STORES");
        Guid evt=D(D(c3,"complete"),"s3-result");
        Check(State.Craft==null&&!Events.ContainsKey(evt)&&!Progress.ProcessedEvents.Contains(evt)
            &&!State.Items.Any(i=>i.Id==D(c3,"result"))&&State.Items.Single(i=>i.Id==cloth).Quantity==2,"C3_CANCELLED_NO_RESULT_EVENT_MATERIAL_CONSUMPTION");
        var proof=Progress.Provenance.Single(p=>p.ItemId==cloth);
        Check(proof.Quantity==2&&proof.ProducerId==Actor&&proof.Template==S1ItemTemplate.Cloth
            &&proof.EventId==D(NativeOp("gather-interrupted-craft-cloth"),"s3-result"),"C3_SAME_G5_PROVENANCE_PRESERVED");
        var pending=NativeStep("C3-real-pending");var rejected=NativeStep("C3-reservation-replay-reject");
        Check((string?)pending["status"]=="production_pending_observed"&&(string?)pending["response"]?["operation"]==c3.ToString("D")
            &&(bool?)pending["response"]?["terminal"]==false&&(bool?)pending["response"]?["terminal_success_ack_observed"]==false
            &&(double?)pending["response"]?["remaining_seconds"]>=8,"C3_ACTUAL_NONTERMINAL_PENDING_EIGHT_SECONDS");
        Check(NativeOp("C3-reservation-replay-reject")==c3&&(string?)rejected["status"]=="item_action_rejected"
            &&(string?)rejected["response"]?["operation"]==c3.ToString("D")&&(int?)rejected["response"]?["result"]==2
            &&(bool?)rejected["response"]?["owner_nv_changed"]==true&&(bool?)rejected["response"]?["transport_transition_observed"]==true
            &&(bool?)rejected["response"]?["timer_cycle_observed"]==false,"C3_FRESH_NEGATIVE_ACK_WITHOUT_NEW_TIMER");
        var window=Input["composite"]!["warm_window"]!;
        Check((double?)window["after_server_time"]<(double?)window["old_due"]&&(double?)window["elapsed_after_stop_seconds"]<120
            &&(string?)window["before_client_context"]!=(string?)window["after_client_context"]
            &&(double?)window["after"]?["action_ends"]==0&&(string?)window["after"]?["owner_public_id"]==State.PublicCharacterId,"C3_BOUNDED_WARM_WINDOW_NEW_CONTEXT_TIMER_ZERO");
        var rights=Progress.RewardRights.Where(r=>r.CharacterId==Actor&&Progress.Runs.Any(q=>q.Id==r.RunId&&q.CharacterId==Actor
            &&q.Definition.Id is "zastava-supply" or "zastava-workshop")).ToArray();
        foreach(var skill in Enum.GetValues<S3Skill>().Where(k=>k!=S3Skill.None))
        {
            int earned=rights.Sum(r=>r.Reward.Skills.Where(s=>s.Skill==skill).Sum(s=>s.Xp))
                +(skill==S3Skill.Gathering?25:skill is S3Skill.Crafting or S3Skill.Trading?5:0);
            Check(State.GetSkillXp(skill)-previous.GetSkillXp(skill)==earned,"EXACT_ALL_TYPED_SKILLS_NO_C3_XP_"+skill);
        }
    }
}
