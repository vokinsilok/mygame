using System.Security.Cryptography;
using DevGame.S1;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
static class NourishAudit {
 const string R="/Users/vokinsilok/DevGame",P=R+"/work/s3-t3-stand/stands/t3-load-meshy-r1/private/";
 const string B=P+"retake-capture-0f7da127809745fb917475d891fd60f5/",A=P+"retake-capture-5c2bab46b67b48128cd52c9dbc42e051/";
 static string Sha(byte[] b)=>Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
 static void Need(bool v,string error){if(!v)throw new InvalidOperationException(error);}
 static JObject Read(string path,string hash){var raw=File.ReadAllBytes(path);Need(raw.Length<2*1024*1024&&Sha(raw)==hash,"PINNED_INPUT");return JObject.Parse(System.Text.Encoding.UTF8.GetString(raw));}
 static string Bits(float f)=>BitConverter.SingleToInt32Bits(f).ToString("x8");
 static JToken Items(ExpeditionState s)=>JToken.FromObject(s.Items.OrderBy(i=>i.Id).ToArray());
 static JToken ItemBits(ExpeditionState s)=>new JArray(s.Items.OrderBy(i=>i.Id).Select(i=>new JObject{["id"]=i.Id.ToString("D"),["H"]=Bits(i.H),["M"]=Bits(i.M),["charge"]=Bits(i.ChargeSeconds)}));
 static Dictionary<Guid,ExpeditionState> States(JObject j)=>((JArray)j["world_capture"]["characters"]).ToDictionary(x=>Guid.Parse((string)x["character_id"]),x=>ExpeditionState.Decode(Convert.FromHexString((string)x["state_hex"])));
 public static int Main(string[] args){try {
 Need(args.SequenceEqual(new[]{"--offline-replay-confirmed-consumption"}),"EXPLICIT_OFFLINE");
 Need(Sha(File.ReadAllBytes(typeof(ExpeditionState).Assembly.Location))=="debaf6f2753f4bd1b9ef03e52be45219b17182ea551624b88badc27e7cf32507"&&Sha(File.ReadAllBytes(typeof(JsonConvert).Assembly.Location))=="7292d3eb508652d14726749dd27094f2d481aeccf2db6427b62f68a71460897e","PINNED_PRODUCTION_ASSEMBLIES");
 var b=Read(B+"decoder-input.json","ad541b913b5f5ce193a37476712da9d615f4fee2d585986fd189b684eba5288a");
 var a=Read(A+"decoder-input.json","f46348da1c8092ef27a1a064e1ca4f1a8f2823b5ecb7e29b06793793edc54921");
 var summary=Read(R+"/work/s3-t3-load/t3-load-meshy-r1-20261107-230727-95082e5d/summary.json","44553dd3bf58f9a851cef9000bf0cbb585565788173a8ba74a566cd6d3781545");
 Need((string)a["run_id"]==(string)b["run_id"]&&(string)a["server_id"]==(string)b["server_id"]&&(string)a["run_id"]=="bc9ee4be9d0d45328050e01786dadb67"&&(string)a["server_id"]=="8c602664-a183-4e3e-8b49-37dc65132e67","SAME_FIXED_NAMESPACE");
 var before=States(b);var after=States(a);Need(before.Count==50&&after.Count==50&&before.Keys.ToHashSet().SetEquals(after.Keys),"EXACT50");
 var pop=JObject.Parse(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String((string)b["population_base64"])));
 var clients=(JArray)summary["clients"];Need(clients.Count==50,"CLIENT_ROWS50");int food=0,water=0,uses=0,handsOnly=0,depletedWater=0;var rows=new JArray();var seen=new HashSet<Guid>();
 foreach(var account in (JArray)pop["accounts"]){int o=(int)account["ordinal"];Guid id=Guid.Parse((string)account["account_id"]);Need(seen.Add(id),"UNIQUE_ACTOR");var original=before[id];var expected=original;var observed=after[id];original.Validate();observed.Validate();byte[] immutable=original.Encode();
  var client=(JObject)clients[o];Need((int)client["ordinal"]==o,"SEALED_ORDINAL");var acks=(JObject)client["supply_use_acks"];int actorFood=0,actorWater=0;
  // V13 nourish executes Water then Food; do not infer arbitrary inventory exceptions.
  foreach(var ack in acks.Properties().OrderBy(p=>(int)p.Value["Template"]==10?0:1)){
   Guid uid=Guid.Parse(ack.Name);var v=ack.Value;int t=(int)v["Template"];Need(t is 9 or 10&&(int)v["confirmedUseCount"]==1,"ONE_CONFIRMED_FOOD_OR_WATER");Need(client["owner_public_id"].Type==JTokenType.String&&Guid.TryParse((string)v["last_confirmed_operation"],out var op)&&op!=Guid.Empty,"ACTUAL_OWNER_AND_OPERATION");
   var item=expected.Items.Single(i=>i.Id==uid);Need((int)item.Template==t&&item.Quantity==(int)v["first_preQuantity"]&&!item.Contaminated,"EXACT_PRE_ITEM");
   Need((int)v["expected_food_units"]==(t==9?1:0)&&(int)v["expected_water_ml"]==(t==10?250:0),"EXACT_CONSUMPTION_ACK");
   if(t==10){Need(item.WaterMl==(int)v["first_preWaterMl"]&&item.WaterMl>=250,"EXACT_PRE_WATER");water+=250;actorWater+=250;if(item.WaterMl==250)depletedWater++;}else{Need(item.Quantity==1,"WHOLE_FOOD_UID");food++;actorFood++;}
   expected=S2Rules.ProposeHands(expected,uid);string message;expected=S2Rules.ProposeUse(expected,uid,S2BodyPart.Chest,out message);expected.Validate();uses++;
  }
  // Прогон остановлен после Hands ACK у7 при неподтверждённом Use; replay только settled Hands. Траты не угадываются.
  if(o==7){
   var n5=Read(P+"native-291df6f437ac411e93b537b3bf85496d/step-0010.json","26bb617d7ac518f6f967b5cef3a2af7ba1549850ecb8dea945202e35e1c2343c");
   var n6=Read(P+"native-291df6f437ac411e93b537b3bf85496d/step-0011.json","875dbbe0ff120a14aee2acc5bed6b83e88dc3ce4ab125b85fc82dd083aca13c5");
   Need((int)n6["sequence"]==11&&(string)n6["status"]=="item_action_confirmed"&&(int)n6["last_action_result"]==1&&(string)n6["last_action_operation"]=="42fcdf8c-b607-5181-a970-2ed803b86dfb","EXACT_HANDS_ACK7");
   Need((string)n5["owner_public_id"]==(string)n6["owner_public_id"]&&(string)n6["owner_public_id"]==(string)client["owner_public_id"]&&(bool)n6["response"]["ack_observed"]&&(string)n6["response"]["operation"]==(string)n6["last_action_operation"],"HAND_ACK_OWNER_OPERATION");
   Need((string)n6["actor_message"]=="Предмет выбран в руки"&&acks.Count==0,"HAND_ONLY_NO_CONFIRMED_USE");
   var held=((JArray)n6["inventory"]).Single(i=>(int)i["slot"]==9);Guid heldId=Guid.Parse((string)held["id"]);
   Need((int)held["template"]==10&&(int)held["quantity"]==1&&(int)held["charge"]==250,"EXACT_HANDS_WATER_ITEM");
   var pre=((JArray)n5["inventory"]).Single(i=>(string)i["id"]==(string)held["id"]);Need((int)pre["slot"]==0&&(int)pre["charge"]==250&&expected.Items.Single(i=>i.Id==heldId).WaterMl==250,"EXACT_HANDS_BEFORE");
   expected=S2Rules.ProposeHands(expected,heldId);expected.Validate();handsOnly++;
  }
  Need(JToken.DeepEquals(Items(expected),Items(observed)),"CANONICAL_ITEM_DTO_13_FIELDS_"+o);
  Need(JToken.DeepEquals(ItemBits(expected),ItemBits(observed)),"CANONICAL_ORIGIN_CHARGE_SINGLE_BITS_"+o);
  Need(expected.WeightGrams==observed.WeightGrams,"EXACT_DERIVED_WEIGHT_"+o);
  Need(immutable.SequenceEqual(original.Encode()),"SOURCE_IMMUTABLE");
  rows.Add(new JObject{["ordinal"]=o,["confirmed_food_units"]=actorFood,["confirmed_water_ml"]=actorWater,["expected_hunger_upper"]=expected.Vitals.Hunger,["expected_thirst_upper"]=expected.Vitals.Thirst,["items13_exact_canonical"]=true,["single_bits_exact_canonical"]=true,["weight_exact_canonical"]=true});
 }
 Need(food==0&&water==2000&&uses==8&&handsOnly==1&&depletedWater==3,"ACTUAL_TOTALS");Need(after.Values.Sum(s=>s.Items.Count)==2160,"REMAINING_UID2160");
 var output=new JObject{["purpose"]="ROOT51_FAILED_FULL35_OFFLINE_CANONICAL_CONSUMPTION_AUDIT",["status"]="CANONICAL_ITEMS_WEIGHT_SINGLE_BITS_EXACT",["production_fixture_sha256"]="debaf6f2753f4bd1b9ef03e52be45219b17182ea551624b88badc27e7cf32507",["before_input_sha256"]=Sha(File.ReadAllBytes(B+"decoder-input.json")),["after_input_sha256"]=Sha(File.ReadAllBytes(A+"decoder-input.json")),["actual_driver_summary_sha256"]=Sha(File.ReadAllBytes(R+"/work/s3-t3-load/t3-load-meshy-r1-20261107-230727-95082e5d/summary.json")),["hands_only_count"]=handsOnly,["depleted_water_uids"]=depletedWater,["hands_only_native7_operation"]="42fcdf8c-b607-5181-a970-2ed803b86dfb",["food_units"]=food,["water_ml"]=water,["uses"]=uses,["remaining_uids"]=2160,["rows"]=rows,["all50_inputs_immutable"]=true,["SQL_or_state_writes_or_refunds"]=false,["gameplay_capacity_PASS"]=false};
 using var file=new FileStream(A+"canonical-consumption-replay.json",FileMode.CreateNew,FileAccess.Write,FileShare.None);using var writer=new StreamWriter(file);writer.WriteLine(output.ToString(Formatting.Indented));Console.WriteLine("CANONICAL_ITEMS_WEIGHT_SINGLE_BITS_EXACT50 food0 water2000ml uses8 uid2160");return 0;
 }catch(Exception e){Console.Error.WriteLine(e.GetType().Name+": "+e.Message);return 1;}}
}
