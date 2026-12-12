using System.Security.Cryptography;
using DevGame.S1;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
static class NourishAudit {
 const string R="/Users/vokinsilok/DevGame",P=R+"/work/s3-t3-stand/stands/t3-load-meshy-r1/private/";
 const string B=P+"retake-capture-2d471ed312d54c3b8a5c8dfcd75bb5f6/",A=P+"retake-capture-075dd689486245bf8b3398b0a9360eba/";
 static string Sha(byte[] b)=>Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
 static void Need(bool v,string error){if(!v)throw new InvalidOperationException(error);}
 static JObject Read(string path,string hash){var raw=File.ReadAllBytes(path);Need(raw.Length<2*1024*1024&&Sha(raw)==hash,"PINNED_INPUT");return JObject.Parse(System.Text.Encoding.UTF8.GetString(raw));}
 static string Bits(float f)=>BitConverter.SingleToInt32Bits(f).ToString("x8");
 static JToken Items(ExpeditionState s)=>JToken.FromObject(s.Items.OrderBy(i=>i.Id).ToArray());
 static JToken ItemBits(ExpeditionState s)=>new JArray(s.Items.OrderBy(i=>i.Id).Select(i=>new JObject{["id"]=i.Id.ToString("D"),["H"]=Bits(i.H),["M"]=Bits(i.M),["charge"]=Bits(i.ChargeSeconds)}));
 static Dictionary<Guid,ExpeditionState> States(JObject j)=>((JArray)j["world_capture"]["characters"]).ToDictionary(x=>Guid.Parse((string)x["character_id"]),x=>ExpeditionState.Decode(Convert.FromHexString((string)x["state_hex"])));
 // Native Python dict хранит порядок первого settled ACK, last_supply_uid — последний settled ACK.
 // При Food<=1/Water<=2 эти два независимых факта однозначно восстанавливают до3 uses без чтения observed state.
 static JProperty[] OrderedUses(JObject acks,string last){
  var properties=acks.Properties().ToArray();Need(properties.Length<=2,"ACK_UID_COUNT_BOUND");
  if(properties.Length==0){Need(string.IsNullOrEmpty(last),"EMPTY_ACK_LAST_UID");return Array.Empty<JProperty>();}
  Need(properties.Select(p=>(int)p.Value["Template"]).Distinct().Count()==properties.Length,"ONE_UID_PER_SUPPLY_TYPE");
  var counts=properties.Select(p=>(int)p.Value["confirmedUseCount"]).ToArray();Need(counts.All(c=>c>=1&&c<=2)&&counts.Sum()<=3,"ACK_USE_COUNT_BOUND");
  var used=new int[counts.Length];var matches=new List<JProperty[]>();var path=new List<JProperty>();
  void Visit(int firstSeen){
   if(path.Count==counts.Sum()){if(path[^1].Name==last)matches.Add(path.ToArray());return;}
   for(int i=0;i<properties.Length;i++){
    if(used[i]==counts[i]||used[i]==0&&i!=firstSeen)continue;
    bool fresh=used[i]==0;used[i]++;path.Add(properties[i]);Visit(firstSeen+(fresh?1:0));path.RemoveAt(path.Count-1);used[i]--;
   }
  }
  Visit(0);Need(matches.Count==1,"UNIQUE_ACK_CHRONOLOGY_REQUIRED");return matches[0];
 }
 public static int Main(string[] args){try {
 Need(args.SequenceEqual(new[]{"--offline-replay-confirmed-consumption"}),"EXPLICIT_OFFLINE");
 Need(Sha(File.ReadAllBytes(typeof(ExpeditionState).Assembly.Location))=="debaf6f2753f4bd1b9ef03e52be45219b17182ea551624b88badc27e7cf32507"&&Sha(File.ReadAllBytes(typeof(JsonConvert).Assembly.Location))=="7292d3eb508652d14726749dd27094f2d481aeccf2db6427b62f68a71460897e","PINNED_PRODUCTION_ASSEMBLIES");
 var b=Read(B+"decoder-input.json","42820e75039f8edc2e0ec27ea62b05c62204c470024b3793cab550d72721e25b");
 var a=Read(A+"decoder-input.json","6e98aacda88fba77372b29d98989e8cd8e9a22f58e4a1d3cbfb67db0fca59926");
 var summary=Read(R+"/work/s3-t3-load/t3-load-meshy-r1-20261109-225349-8b779724/summary.json","2e059fc96744199766a7b569441d9a3fd32e162ffca097ae776ed82e54d14037");
 Need((string)a["run_id"]==(string)b["run_id"]&&(string)a["server_id"]==(string)b["server_id"]&&(string)a["run_id"]=="bc9ee4be9d0d45328050e01786dadb67"&&(string)a["server_id"]=="8c602664-a183-4e3e-8b49-37dc65132e67","SAME_FIXED_NAMESPACE");
 var before=States(b);var after=States(a);Need(before.Count==50&&after.Count==50&&before.Keys.ToHashSet().SetEquals(after.Keys),"EXACT50");
 var pop=JObject.Parse(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String((string)b["population_base64"])));
 var clients=(JArray)summary["clients"];Need(clients.Count==50,"CLIENT_ROWS50");int food=0,water=0,uses=0,handsOnly=0,depletedWater=0,waitProofs=0;var cancelledUseOps=new HashSet<Guid>();var controls=Read(A+"cancelled-use-controls/manifest.json","785cd24220af5f745704030ce563021b4d2b8c2127852a6fbfd5dfb0901c784f");Need(((JArray)controls["rows"]).Count==4,"EXACT_FOUR_SEALED_CONTROLS");var rows=new JArray();var seen=new HashSet<Guid>();
 foreach(var account in (JArray)pop["accounts"]){int o=(int)account["ordinal"];Guid id=Guid.Parse((string)account["account_id"]);Need(seen.Add(id),"UNIQUE_ACTOR");var original=before[id];var expected=original;var observed=after[id];original.Validate();observed.Validate();byte[] immutable=original.Encode();
  var client=(JObject)clients[o];Need((int)client["ordinal"]==o,"SEALED_ORDINAL");var acks=(JObject)client["supply_use_acks"];int actorFood=0,actorWater=0;
  // V13 nourish executes Water then Food; do not infer arbitrary inventory exceptions.
  var useIndex=new Dictionary<string,int>();foreach(var ack in OrderedUses(acks,(string)client["last_supply_uid"])){int cycle=useIndex.GetValueOrDefault(ack.Name);useIndex[ack.Name]=cycle+1;
   Guid uid=Guid.Parse(ack.Name);var v=ack.Value;int t=(int)v["Template"];int count=(int)v["confirmedUseCount"];Need((t is 9 or 10)&&count>=1&&count<=2&&(t!=9||count==1),"BOUNDED_CONFIRMED_FOOD_OR_WATER");Need(client["owner_public_id"].Type==JTokenType.String&&Guid.TryParse((string)v["last_confirmed_operation"],out var op)&&op!=Guid.Empty,"ACTUAL_OWNER_AND_OPERATION");
   var item=expected.Items.Single(i=>i.Id==uid);Need((int)item.Template==t&&item.Quantity==(int)v["first_preQuantity"]&&!item.Contaminated,"EXACT_PRE_ITEM");
   Need((int)v["expected_food_units"]==(t==9?count:0)&&(int)v["expected_water_ml"]==(t==10?250*count:0),"EXACT_CONSUMPTION_ACK");
   if(t==10){Need((cycle!=0||item.WaterMl==(int)v["first_preWaterMl"])&&item.WaterMl>=250,"EXACT_PRE_WATER");water+=250;actorWater+=250;if(item.WaterMl==250)depletedWater++;}else{Need(item.Quantity==1,"WHOLE_FOOD_UID");food++;actorFood++;}
   expected=S2Rules.ProposeHands(expected,uid);string message;expected=S2Rules.ProposeUse(expected,uid,S2BodyPart.Chest,out message);expected.Validate();uses++;
  }
  // Отменённый caller не получает credit; immutable terminal ACK всё равно учитывается в сохранённых эффектах.
  var proof=client["cancelled_terminal"] as JObject;
  if(proof!=null){
   Need((bool)proof["caller_cancelled"],"CANCELLED_CALLER_PROOF");
   var raw=Read((string)proof["path"],(string)proof["sha256"]);
   Need((int)raw["sequence"]==(int)proof["sequence"]&&(bool)raw["complete"]&&(bool)raw["ready"]&&string.IsNullOrEmpty((string)raw["failure"]),"EXACT_CANCELLED_COMPLETE");
   Need((string)raw["purpose"]=="devgame-s3-qa-v1"&&(string)raw["version"]=="s3.0.0-dev"&&(int)raw["protocol"]==204&&(string)raw["run_id"]==(string)a["run_id"]&&(string)raw["server_id"]==(string)a["server_id"]&&(string)raw["owner_public_id"]==(string)client["owner_public_id"],"CANCELLED_IDENTITY");
   if((string)proof["kind"]=="wait"){
    Need((string)proof["status"]==(string)raw["status"]&& (string)raw["status"]=="wait_complete","CANCELLED_WAIT_STATUS");waitProofs++;
   }else{
    Need(new[]{11,12,13,14}.Contains(o)&&(string)proof["kind"]=="item-action"&&(string)proof["status"]==(string)raw["status"]&&(string)raw["status"]=="item_action_confirmed","ONLY_EXACT_FOUR_CANCELLED_USES");
    var sealedRow=((JArray)controls["rows"]).Single(x=>(int)x["ordinal"]==o);
    Need(JToken.DeepEquals(sealedRow["cancelled_terminal"],proof),"SEALED_CONTROL_SAME_TERMINAL_REF");
    var ctrl=Read((string)sealedRow["sealed_control"]["path"],(string)sealedRow["sealed_control"]["sha256"]);
    Need((string)ctrl["purpose"]=="devgame-s3-qa-v1"&&(string)ctrl["run_id"]==(string)a["run_id"]&&(string)ctrl["server_id"]==(string)a["server_id"]&&(string)ctrl["expected_owner"]==(string)client["owner_public_id"],"SEALED_CONTROL_IDENTITY");
    string operation=(string)ctrl["operation"];
    Need((string)ctrl["kind"]=="item-action"&&(string)ctrl["action"]=="Use"&&(int)ctrl["sequence"]==(int)proof["sequence"]&&(int)ctrl["sequence"]==6&&Guid.TryParseExact(operation,"D",out var op)&&op!=Guid.Empty&&cancelledUseOps.Add(op),"SEALED_UNIQUE_USE_OPERATION");
    Need(operation==(string)proof["operation"]&&operation==(string)raw["last_action_operation"]&&(int)raw["last_action_result"]==1&&operation==(string)raw["response"]["operation"]&&(bool)raw["response"]["ack_observed"]&&(int)raw["response"]["result"]==1,"ACTUAL_CANCELLED_FRESH_USE_ACK");
    Need(!acks.Properties().Any()&&string.IsNullOrEmpty((string)client["last_supply_uid"]),"CANCELLED_USE_NOT_DOUBLECOUNTED_AS_SETTLED_SUPPLY");
    Guid uid=Guid.ParseExact((string)ctrl["item"],"D");var item=expected.Items.Single(i=>i.Id==uid);Need(item.Template==S1ItemTemplate.Food&&item.Quantity==1&&!item.Contaminated,"EXACT_ORIGINAL_CANCELLED_FOOD_UID");
    expected=S2Rules.ProposeHands(expected,uid);string message;expected=S2Rules.ProposeUse(expected,uid,S2BodyPart.Chest,out message);expected.Validate();food++;actorFood++;uses++;
   }
  }else Need(o==5||o==18||o>=20,"EXACT_NULL_TERMINAL_SCOPE");
  Need(JToken.DeepEquals(Items(expected),Items(observed)),"CANONICAL_ITEM_DTO_13_FIELDS_"+o);
  Need(JToken.DeepEquals(ItemBits(expected),ItemBits(observed)),"CANONICAL_ORIGIN_CHARGE_SINGLE_BITS_"+o);
  Need(expected.WeightGrams==observed.WeightGrams,"EXACT_DERIVED_WEIGHT_"+o);
  Need(immutable.SequenceEqual(original.Encode()),"SOURCE_IMMUTABLE");
  rows.Add(new JObject{["ordinal"]=o,["confirmed_food_units"]=actorFood,["confirmed_water_ml"]=actorWater,["expected_hunger_upper"]=expected.Vitals.Hunger,["expected_thirst_upper"]=expected.Vitals.Thirst,["items13_exact_canonical"]=true,["single_bits_exact_canonical"]=true,["weight_exact_canonical"]=true});
 }
 Need(food==4&&water==250&&uses==5&&handsOnly==0&&depletedWater==0&&waitProofs==14&&cancelledUseOps.Count==4,"ACTUAL_TOTALS");Need(after.Values.Sum(s=>s.Items.Count)==2104,"REMAINING_UID2104");
 var output=new JObject{["purpose"]="ROOT56_RAMP_FAILURE_OFFLINE_CANONICAL_ACK_AND_CANCELLED_USE_AUDIT",["status"]="CANONICAL_ITEMS_WEIGHT_SINGLE_BITS_EXACT",["production_fixture_sha256"]="debaf6f2753f4bd1b9ef03e52be45219b17182ea551624b88badc27e7cf32507",["before_input_sha256"]=Sha(File.ReadAllBytes(B+"decoder-input.json")),["after_input_sha256"]=Sha(File.ReadAllBytes(A+"decoder-input.json")),["actual_driver_summary_sha256"]=Sha(File.ReadAllBytes(R+"/work/s3-t3-load/t3-load-meshy-r1-20261109-225349-8b779724/summary.json")),["hands_only_count"]=handsOnly,["depleted_water_uids"]=depletedWater,["food_units"]=food,["water_ml"]=water,["uses"]=uses,["remaining_uids"]=2104,["cancelled_use_ACK_count_no_capacity_credit"]=cancelledUseOps.Count,["cancelled_wait_raw_count"]=waitProofs,["rows"]=rows,["all50_inputs_immutable"]=true,["SQL_or_state_writes_or_refunds"]=false,["gameplay_capacity_PASS"]=false};
 using var file=new FileStream(A+"canonical-consumption-replay.json",FileMode.CreateNew,FileAccess.Write,FileShare.None);using var writer=new StreamWriter(file);writer.WriteLine(output.ToString(Formatting.Indented));Console.WriteLine("CANONICAL_ITEMS_WEIGHT_SINGLE_BITS_EXACT50 food4 water250ml uses5 uid2104");return 0;
 }catch(Exception e){Console.Error.WriteLine(e.GetType().Name+": "+e.Message);return 1;}}
}
