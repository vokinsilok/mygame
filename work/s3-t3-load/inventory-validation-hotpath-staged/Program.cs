using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DevGame.S1;
using Newtonsoft.Json.Linq;

static class ValidationEquivalence
{
    const string Root="/Users/vokinsilok/DevGame";
    static readonly Dictionary<string,int> Families=new();
    static readonly Dictionary<string,int> Denied=new();
    static int Cases,Allowed,Immutable;
    static string Sha(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    static void Need(bool value,string code){if(!value)throw new InvalidOperationException(code);}
    static string Bits(float value)=>BitConverter.SingleToInt32Bits(value).ToString("x8");
    static string Utf16(string text)=>text==null?"<null>":string.Join(",",text.Select(c=>((int)c).ToString("x4")));
    // Только raw getters, без Validate/Encode/Copy, Weight или Items.AsReadOnly для invalid fixtures.
    static string Snapshot(ExpeditionState state)
    {
        var list=InventoryValidationBridge.RawItems(state);
        var s=new StringBuilder().Append(state.CharacterId).Append('/').Append(state.BodyId).Append('/').Append(state.Money).Append('/').Append(Bits(state.Health)).Append('/').Append(Bits(state.X)).Append('/').Append(Bits(state.Y)).Append('/').Append(Bits(state.Z));
        if(list==null)return s.Append("/null-list").ToString();
        s.Append('/').Append(RuntimeHelpers.GetHashCode(list));
        foreach(var i in list)
        {
            if(i==null){s.Append("/null-item");continue;}
            s.Append('/').Append(RuntimeHelpers.GetHashCode(i)).Append(':').Append(i.Id).Append(':').Append(i.ParentId).Append(':').Append((byte)i.Template).Append(':').Append((byte)i.Slot).Append(':').Append(i.Quantity).Append(':').Append(Bits(i.H)).Append(':').Append(Bits(i.M)).Append(':').Append(Bits(i.ChargeSeconds)).Append(':').Append(i.WaterMl).Append(':').Append(i.Contaminated).Append(':').Append((byte)i.BoltState).Append(':').Append((byte)i.ChamberState).Append(':').Append(Utf16(i.Origin));
        }
        return s.ToString();
    }
    static string Error(Exception e)=>e.GetType().FullName+":"+e.Message+(e.InnerException==null?"":"|"+Error(e.InnerException));
    static string Outcome(Action run){try{run();return "OK";}catch(Exception e){return Error(e);}}
    static void Check(ExpeditionState state,string family)
    {
        string before=Snapshot(state);
        string old=Outcome(new OldInventoryValidator(state).Run);
        Need(before==Snapshot(state),"OLD_RAW_INVENTORY_MUTATED_"+family);
        string current=Outcome(new NewInventoryValidator(state).Run);
        Need(before==Snapshot(state),"NEW_RAW_INVENTORY_MUTATED_"+family);
        Need(old==current,"ERROR_TYPE_MESSAGE_INNER_PRECEDENCE_DIFFER_"+family+" OLD="+old+" NEW="+current);
        Cases++;Immutable+=2;Families[family]=Families.GetValueOrDefault(family)+1;
        if(old=="OK")Allowed++;else Denied[old]=Denied.GetValueOrDefault(old)+1;
    }
    static void Variant(ExpeditionState seed,string family,Action<ExpeditionState,List<S1InventoryItem>> mutate)
    {
        var state=seed.Copy(); // Seed valid; mutation happens AFTER this sole copy.
        var items=InventoryValidationBridge.RawItems(state);mutate(state,items);
        Check(state,family); // Invalid state is NOT validated/encoded/copied before either extracted Run.
    }
    static void Set(S1InventoryItem item,string name,object value)=>InventoryValidationBridge.Set(item,name,value);
    static void Edges(ExpeditionState seed)
    {
        Need(Enum.GetUnderlyingType(typeof(S1ItemSlot))==typeof(byte),"SLOT_UNDERLYING_TYPE_CHANGED");
        Need(Enum.GetValues<S1ItemSlot>().Select(v=>(int)v).SequenceEqual(Enumerable.Range(0,13)),"SLOT_ENUM_NOT_DENSE_0_12");
        for(int b=0;b<256;b++){int value=b;Variant(seed,"all256_slot_bytes",(_,items)=>Set(items[0],"Slot",(S1ItemSlot)(byte)value));}
        Variant(seed,"null_items_list",(s,_)=>InventoryValidationBridge.ReplaceRawItems(s,null));
        Variant(seed,"zero_items",(s,_)=>InventoryValidationBridge.ReplaceRawItems(s,new()));
        Variant(seed,"65_items_early_count",(s,items)=>InventoryValidationBridge.ReplaceRawItems(s,Enumerable.Repeat(items[0],65).ToList()));
        Variant(seed,"null_first_item",(_,items)=>items[0]=null);
        Variant(seed,"duplicate_uid",(_,items)=>Set(items[1],"Id",items[0].Id));
        Variant(seed,"empty_uid",(_,items)=>Set(items[0],"Id",Guid.Empty));
        Variant(seed,"self_parent",(_,items)=>Set(items[0],"ParentId",items[0].Id));
        Variant(seed,"missing_parent",(_,items)=>Set(items[0],"ParentId",Guid.NewGuid()));
        Variant(seed,"unknown_template",(_,items)=>Set(items[0],"Template",(S1ItemTemplate)255));
        foreach(float v in new[]{float.NaN,float.PositiveInfinity,float.NegativeInfinity,-1f,0f,101f})
            foreach(string property in new[]{"H","M","ChargeSeconds"})
                Variant(seed,"float_invariants_"+property,(_,items)=>Set(items[0],property,v));
        foreach(int q in new[]{-1,0,1,2,int.MaxValue})Variant(seed,"quantity_invariants",(_,items)=>Set(items[0],"Quantity",q));
        string[] origins={null,"",new string('a',64),new string('a',65),new string('Я',32),new string('Я',33),"\u0000","e\u0301","\u00e9","\uD800","\uDC00","\uD800\uDC00",new string('a',63)+"\uD800",string.Concat(Enumerable.Repeat("\uD83D\uDE00",16)),string.Concat(Enumerable.Repeat("\uD83D\uDE00",17))};
        foreach(string origin in origins)Variant(seed,"utf8_boundary_and_invalid_surrogate",(_,items)=>Set(items[0],"Origin",origin));
        Variant(seed,"separate_origin_strings_do_not_join_surrogates",(_,items)=>{Set(items[0],"Origin","end\uD800");Set(items[1],"Origin","\uDC00start");});
        Variant(seed,"precedence_slot_before_same_origin",(_,items)=>{Set(items[0],"Slot",(S1ItemSlot)255);Set(items[0],"Origin","\uD800");});
        Variant(seed,"precedence_earlier_origin_before_later_slot",(_,items)=>{Set(items[0],"Origin","\uD800");Set(items[1],"Slot",(S1ItemSlot)255);});
        Variant(seed,"precedence_uid_before_nan",(_,items)=>{Set(items[0],"Id",Guid.Empty);Set(items[0],"H",float.NaN);});
        foreach(int water in new[]{0,1,250,999,1000,1001,int.MaxValue})
            Variant(seed,"water_volume",(_,items)=>Set(items.First(i=>i.Template==S1ItemTemplate.Water),"WaterMl",water));
        Variant(seed,"water_qty_ceil_valid",(_,items)=>{var i=items.First(i=>i.Template==S1ItemTemplate.Water);Set(i,"Quantity",2);Set(i,"WaterMl",1001);});
        Variant(seed,"contamination_wrong_template",(_,items)=>Set(items[0],"Contaminated",true));
        var full=seed.Copy();while(full.Items.Count<64)full=S2Rules.ProposeGather(full,S1ItemTemplate.Cloth,Guid.NewGuid(),1);
        full.Validate();Check(full,"valid_full64");
        foreach(var i in full.Items.Where(i=>i.Template==S1ItemTemplate.Cloth))Set(i,"Quantity",20);
        full.Validate();Need(full.Overweight,"OVERWEIGHT_FIXTURE_NOT_EXERCISED");Check(full,"valid_full64_overweight");
        var tree=(S3ItemTree)typeof(S3ItemTree).GetMethod("Template",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{S1ItemTemplate.M700,1,Guid.NewGuid(),"validation-edge"});
        var gun=seed.Copy();gun.S3ImportTree(tree);gun=S2Rules.ProposeHands(gun,tree.RootId);gun.Validate();Check(gun,"actual_m700_tree");
        Variant(gun,"m700_chamber_quantity_mismatch",(_,items)=>Set(items.Single(i=>i.Slot==S1ItemSlot.Chamber),"Quantity",1));
        Variant(gun,"m700_fixedmag_root_invalid",(_,items)=>Set(items.Single(i=>i.Template==S1ItemTemplate.M700FixedMagazine),"ParentId",Guid.Empty));
        Variant(gun,"m700_invalid_bolt",(_,items)=>Set(items.Single(i=>i.Template==S1ItemTemplate.M700),"BoltState",S3BoltState.None));
    }
    static (double ms,long bytes) Measure(Action run,int count)
    {run();GC.Collect();long before=GC.GetAllocatedBytesForCurrentThread();var sw=Stopwatch.StartNew();for(int i=0;i<count;i++)run();sw.Stop();return(sw.Elapsed.TotalMilliseconds,GC.GetAllocatedBytesForCurrentThread()-before);}
    public static int Main()
    {
        try
        {
            Need(Sha(File.ReadAllBytes(typeof(ExpeditionState).Assembly.Location))=="debaf6f2753f4bd1b9ef03e52be45219b17182ea551624b88badc27e7cf32507","ACTUAL_FIXTURE_SHA");
            string input=Root+"/work/s3-t3-stand/stands/t3-load-meshy-r1/private/retake-capture-5c2bab46b67b48128cd52c9dbc42e051/decoder-input.json";
            byte[] raw=File.ReadAllBytes(input);Need(Sha(raw)=="f46348da1c8092ef27a1a064e1ca4f1a8f2823b5ecb7e29b06793793edc54921","ACTUAL50_INPUT_SHA");
            var rows=(JArray)JObject.Parse(Encoding.UTF8.GetString(raw))["world_capture"]["characters"];Need(rows.Count==50,"ACTUAL50_ROWS");
            var states=rows.Select(row=>ExpeditionState.Decode(Convert.FromHexString((string)row["state_hex"]))).ToArray();
            foreach(var s in states){s.Validate();Check(s,"actual50_valid");}
            var seed=ExpeditionState.Create(Guid.NewGuid(),0,0,0);seed.Validate();Edges(seed);
            Need(Allowed>50&&Denied.Count>10&&Families["all256_slot_bytes"]==256,"MEANINGFUL_VALID_INVALID_COVERAGE");
            var old=Measure(new OldInventoryValidator(states[0]).Run,5000);var current=Measure(new NewInventoryValidator(states[0]).Run,5000);
            var report=new{status="COMPLETE_VALIDATE_INVENTORY_RAW_IMMUTABILITY_ERROR_PRECEDENCE_EQUIVALENCE_PASS",cases=Cases,allowed=Allowed,deniedCases=Cases-Allowed,rawInventoryImmutabilityChecks=Immutable,families=Families,distinctErrorOutcomes=Denied.Count,inputSha256=Sha(raw),actualCanonicalWeaponsWeightCarryBridge=true,preValidateEncodeCopyBeforeInvalidRuns=false,slotAll256=true,localEncodingNoSharedState=true,diagnosticOnly5000Validations=new{oldMs=old.ms,newMs=current.ms,oldBytes=old.bytes,newBytes=current.bytes,notUnityCpuOrCapacity=true},liveSQLOrSavedStateWrites=false};
            string output=Root+"/work/s3-t3-load/inventory-validation-hotpath-staged/equivalence-result.json";using var file=new FileStream(output,FileMode.CreateNew,FileAccess.Write);JsonSerializer.Serialize(file,report,new JsonSerializerOptions{WriteIndented=true});Console.WriteLine(JsonSerializer.Serialize(report));return 0;
        }
        catch(Exception e){Console.Error.WriteLine(Error(e));return 1;}
    }
}
