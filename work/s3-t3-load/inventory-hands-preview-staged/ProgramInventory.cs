using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using DevGame.S1;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

static class PreviewEquivalence
{
    const string Root="/Users/vokinsilok/DevGame";
    const string FixtureSha="debaf6f2753f4bd1b9ef03e52be45219b17182ea551624b88badc27e7cf32507";
    const string JsonSha="7292d3eb508652d14726749dd27094f2d481aeccf2db6427b62f68a71460897e";
    const string InputSha="2f03455629efd61eb42fe5949d7f04b1e1912c2e50c2374dfd91e37d87a057e4";
    static string Sha(byte[] b)=>Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
    static void Need(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    static readonly OldPreview Old=new();static readonly NewPreview New=new();
    static readonly Dictionary<string,int> Families=new();
    static readonly HashSet<S1ItemTemplate> Templates=new();
    static readonly HashSet<string> Allowed=new(),Denied=new();
    static int Cases,Items,Actions,Unchanged;
    static void Check(ExpeditionState state,string family,string blocked="")
    {
        state.Validate();byte[] before=state.Encode();
        var a=Old.Project(state,blocked);Need(before.SequenceEqual(state.Encode()),"OLD_INPUT_MUTATION");
        var b=New.Project(state,blocked);Need(before.SequenceEqual(state.Encode()),"NEW_INPUT_MUTATION");
        Need(JToken.DeepEquals(a,b),"DTO_DIFFERENCE_CASE_"+Cases+"_"+family);
        Unchanged+=2;Cases++;Items+=state.Items.Count;Actions+=state.Items.Count*5;
        Families[family]=Families.GetValueOrDefault(family)+1;
        foreach(var item in state.Items)Templates.Add(item.Template);
        foreach(var row in b)foreach(var action in (JArray)row["actions"])
            ((bool)action["can"]?Allowed:Denied).Add((string)action["kind"]);
    }
    static void CheckContexts(ExpeditionState state,string family)
    {
        Check(state,family);
        Check(state,family+"_blocked","Персонаж занят другим действием");
    }
    static void Derive(ExpeditionState source,string family)
    {
        byte[] before=source.Encode();
        foreach(var item in source.Items)
        {
            ExpeditionState next=null;
            try{next=S2Rules.ProposeHands(source,item.Id);}catch(InvalidOperationException){}
            if(next!=null){CheckContexts(next,family+"_hands");
                try{string message;var used=S2Rules.ProposeUse(next,item.Id,S2BodyPart.Chest,out message);CheckContexts(used,family+"_used");}catch(InvalidOperationException){}
            }
            foreach(bool equip in new[]{true,false})
            {
                next=null;try{next=S2Rules.ProposeEquip(source,item.Id,equip);}catch(InvalidOperationException){}
                if(next!=null)CheckContexts(next,family+(equip?"_equipped":"_unequipped"));
            }
        }
        CheckContexts(S2Rules.ProposeHands(source,Guid.Empty),family+"_stowed");
        Need(before.SequenceEqual(source.Encode()),"PROPOSAL_FIXTURE_MUTATED_SOURCE");
    }
    // Отдельные валидированные копии только в памяти; сохранения не изменяются.
    static void FixtureSet(S1InventoryItem item,string property,object value)
        =>typeof(S1InventoryItem).GetProperty(property).SetValue(item,value);
    static (double ms,long bytes) Measure(Func<JArray> action,int repetitions)
    {
        action();GC.Collect();long bytes=GC.GetAllocatedBytesForCurrentThread();var sw=Stopwatch.StartNew();
        for(int i=0;i<repetitions;i++)action();sw.Stop();return(sw.Elapsed.TotalMilliseconds,GC.GetAllocatedBytesForCurrentThread()-bytes);
    }
    static S3ItemTree FixtureTree(S1ItemTemplate type,int quantity=1)
    {
        var factory=typeof(S3ItemTree).GetMethod("Template",BindingFlags.Static|BindingFlags.NonPublic);
        Need(factory!=null,"CANONICAL_TREE_FACTORY");
        return (S3ItemTree)factory.Invoke(null,new object[]{type,quantity,Guid.NewGuid(),"hands-preview-edge"});
    }
    static void HandsEdges()
    {
        var dual=ExpeditionState.Create(Guid.NewGuid(),0,0,0);
        var tree=FixtureTree(S1ItemTemplate.M700);dual.S3ImportTree(tree);
        dual=S2Rules.ProposeHands(dual,tree.RootId);
        Need(dual.HandsId==tree.RootId&&dual.Items.Any(i=>i.Template==S1ItemTemplate.Rifle&&i.Slot==S1ItemSlot.Weapon),"DUAL_FIREARMS_FIXTURE");
        CheckContexts(dual,"m700_hands_existing_rifle_weapon");Derive(dual,"dual_firearm_root_and_attached");
        var rifle=dual.Items.Single(i=>i.Template==S1ItemTemplate.Rifle).Id;
        var swap=S2Rules.ProposeHands(dual,rifle);
        Need(swap.HandsId==rifle&&swap.Items.Single(i=>i.Id==tree.RootId).Slot==S1ItemSlot.Weapon,"WEAPON_HANDS_SWAP_NOT_EXERCISED");
        CheckContexts(swap,"weapon_hands_swap");
        var food=dual.Items.First(i=>i.Template==S1ItemTemplate.Food&&i.ParentId==Guid.Empty).Id;
        var storage=S2Rules.ProposeHands(dual,food);
        Need(storage.Items.Single(i=>i.Id==tree.RootId).Slot==S1ItemSlot.Storage,"OCCUPIED_WEAPON_FORCES_OLD_HANDS_STORAGE");
        CheckContexts(storage,"occupied_weapon_old_m700_to_storage");
        var broken=dual.Copy();foreach(var item in broken.Items.Where(i=>i.ParentId==Guid.Empty))FixtureSet(item,"H",0f);
        broken.Validate();CheckContexts(broken,"all_broken_roots_with_both_firearms");Derive(broken,"broken_dual_firearm");
        var live=dual.Copy();live.S3ImportTree(FixtureTree(S1ItemTemplate.Ammo308,3));
        live=S3WeaponRules.Propose(live,ExpeditionAction.OpenBolt,Guid.NewGuid());CheckContexts(live,"m700_open_tree");
        live=S3WeaponRules.Propose(live,ExpeditionAction.LoadFixedRound,Guid.NewGuid());
        live=S3WeaponRules.Propose(live,ExpeditionAction.CloseBolt,Guid.NewGuid());
        Need(live.Items.Single(i=>i.Id==tree.RootId).ChamberState==S3ChamberState.Live,"LIVE_M700_FIXTURE");
        CheckContexts(live,"m700_live_chamber_tree");Derive(live,"m700_live_derivative");
        var spent=S3WeaponRules.Propose(live,ExpeditionAction.Fire,Guid.NewGuid());
        Need(spent.Items.Single(i=>i.Id==tree.RootId).ChamberState==S3ChamberState.Spent,"SPENT_M700_FIXTURE");
        CheckContexts(spent,"m700_spent_chamber_tree");Derive(spent,"m700_spent_derivative");
        var full=dual.Copy();while(full.Items.Count<64)full=S2Rules.ProposeGather(full,S1ItemTemplate.Cloth,Guid.NewGuid(),1);
        Need(full.Items.Count==64,"FULL64_FIXTURE");CheckContexts(full,"full64_dual_firearms");
        foreach(var item in full.Items.Where(i=>i.Template==S1ItemTemplate.Cloth))FixtureSet(item,"Quantity",S1InventoryCatalog.StackLimit(item.Template));
        full.Validate();Need(full.Overweight&&full.Items.Count==64,"FULL64_OVERWEIGHT_FIXTURE");
        CheckContexts(full,"full64_overweight_dual_firearms");Derive(full,"full64_overweight_derivative");
        var health=dual.Copy();health.Health-=.0005f;health.Validate();CheckContexts(health,"valid_health_projection_rounding");
    }
    public static int Main(string[] args)
    {
        var report=new JObject{["purpose"]="S3_INVENTORY_PREVIEW_EXTRACTED_OLD_NEW_EQUIVALENCE",["status"]="FAIL"};
        string output=Path.Combine(Root,"work/s3-t3-load/inventory-hands-preview-staged/inventory-equivalence-result-v2.json");
        try
        {
            Need(args.SequenceEqual(new[]{"--execute-offline-equivalence"}),"EXPLICIT_OFFLINE_ONLY");
            Need(Sha(File.ReadAllBytes(typeof(ExpeditionState).Assembly.Location))==FixtureSha&&Sha(File.ReadAllBytes(typeof(JsonConvert).Assembly.Location))==JsonSha,"EXACT_PRODUCTION_RULES_ASSEMBLIES");
            byte[] raw=File.ReadAllBytes(Path.Combine(Root,"work/s3-t3-stand/stands/t3-load-meshy-r1/private/retake-capture-7ba65876a13e44d79ada4aa4670ed930/decoder-input.json"));
            Need(raw.Length<2*1024*1024&&Sha(raw)==InputSha,"EXACT_REAL50_READONLY_INPUT");
            var input=JObject.Parse(System.Text.Encoding.UTF8.GetString(raw));var rows=(JArray)input["world_capture"]["characters"];
            Need(rows.Count==50,"ACTUAL50");var states=new List<ExpeditionState>();
            foreach(var row in rows){var s=ExpeditionState.Decode(Convert.FromHexString((string)row["state_hex"]));s.Validate();states.Add(s);CheckContexts(s,"actual50");}
            // Ещё50 текущих сохранений после FAIL49; offline production decode, без SQL/gameplay.
            var actualRaw=File.ReadAllBytes(Path.Combine(Root,"work/s3-t3-stand/stands/t3-load-meshy-r1/private/retake-capture-787c1f05d8f741f8acab51a4ab43c6df/decoder-input.json"));
            Need(Sha(actualRaw)=="f81250211748d3a19f7a9259865b272946e46509b40ecc01d71047180ff77c05","CURRENT49_INPUT_PIN");
            var actualInput=JObject.Parse(System.Text.Encoding.UTF8.GetString(actualRaw));
            foreach(var row in (JArray)actualInput["world_capture"]["characters"]){var snapshot=ExpeditionState.Decode(Convert.FromHexString((string)row["state_hex"]));CheckContexts(snapshot,"actual49_current50");}
            // Все допустимые hands/equip/use переходы на трёх различных реальных снимках.
            foreach(int index in new[]{0,25,49})Derive(states[index],"actual_derivative");
            var richer=states[49].Copy();richer.Money=100000;
            foreach(var template in new[]{S1ItemTemplate.ArmorVest,S1ItemTemplate.Helmet,S1ItemTemplate.Saline,S1ItemTemplate.Sedative,S1ItemTemplate.Splint,S1ItemTemplate.Painkiller,S1ItemTemplate.Antiseptic,S1ItemTemplate.Enterosorbent,S1ItemTemplate.Antibiotic,S1ItemTemplate.Radio,S1ItemTemplate.RepairKit})
            {
                var separate=S2Rules.ProposeSupplyPurchase(richer,template,Guid.NewGuid());CheckContexts(separate,"canonical_purchase");Derive(separate,"purchase_derivative");
            }
            var cloth=S2Rules.ProposeGather(richer,S1ItemTemplate.Cloth,Guid.NewGuid(),2);
            var clothItem=cloth.Items.Last(i=>i.Template==S1ItemTemplate.Cloth);
            var craft=S2Rules.StartCraftBandage(cloth,Guid.NewGuid(),clothItem.Id,Guid.NewGuid());CheckContexts(craft,"craft_reserved");
            CheckContexts(S2Rules.ProposeHands(craft,craft.Items.First(i=>i.Template==S1ItemTemplate.Water).Id),"craft_other_hands");
            var asleep=richer.Copy();asleep.Vitals.Sleeping=true;asleep.Validate();CheckContexts(asleep,"sleeping");
            var unconscious=S2Rules.ProposeDamage(richer,S2BodyPart.LeftArm,250);CheckContexts(unconscious,"unconscious");
            Need(unconscious.Vitals.Life==S2LifeState.Unconscious,"UNCONSCIOUS_FIXTURE");
            var dead=S2Rules.ProposeDamage(richer,S2BodyPart.Head,500);CheckContexts(dead,"dead");Need(dead.Vitals.Life==S2LifeState.Dead,"DEAD_FIXTURE");
            foreach(var original in richer.Items.Where(i=>i.ParentId==Guid.Empty).ToArray())
            {
                var broken=richer.Copy();FixtureSet(broken.Items.Single(i=>i.Id==original.Id),"H",0f);broken.Validate();CheckContexts(broken,"broken");
            }
            var armor=S2Rules.ProposeSupplyPurchase(richer,S1ItemTemplate.ArmorVest,Guid.NewGuid());
            var armorId=armor.Items.Last(i=>i.Template==S1ItemTemplate.ArmorVest).Id;armor=S2Rules.ProposeEquip(armor,armorId,true);
            armor=S2Rules.ProposeSupplyPurchase(armor,S1ItemTemplate.ArmorVest,Guid.NewGuid());CheckContexts(armor,"occupied_equipment_slot");
            HandsEdges();
            Need(Allowed.SetEquals(new[]{"TakeInHands","StowHands","Equip","Unequip","Use"})&&Denied.SetEquals(Allowed),"ALL5_ALLOWED_AND_DENIED_EXERCISED");
            // Локальный диагностический benchmark; не Unity CPU и не capacity PASS.
            var old=Measure(()=>Old.Project(states[0],""),50);var current=Measure(()=>New.Project(states[0],""),50);
            report["status"]="PASS";report["compared_cases"]=Cases;report["compared_item_rows"]=Items;report["compared_action_dtos"]=Actions;report["exact_input_immutability_checks"]=Unchanged;
            report["families"]=JObject.FromObject(Families);report["templates"]=JArray.FromObject(Templates.OrderBy(t=>(byte)t).Select(t=>t.ToString()));
            report["input_sha256"]=InputSha;report["fixture_sha256"]=FixtureSha;report["newtonsoft_sha256"]=JsonSha;
            report["diagnostic_only_50_projections"]=new JObject{["old_elapsed_ms"]=old.ms,["new_elapsed_ms"]=current.ms,["old_allocated_bytes"]=old.bytes,["new_allocated_bytes"]=current.bytes,["unity_cpu_or_capacity_proof"]=false};
            report["live_game_or_SQL_or_saved_state_writes"]=false;
        }
        catch(Exception error){report["failure"]=error.GetType().Name+":"+error.Message;}
        File.WriteAllText(output,report.ToString(Formatting.Indented)+"\n");Console.WriteLine(report.ToString(Formatting.None));return (string)report["status"]=="PASS"?0:1;
    }
}
