using System.Security.Cryptography;
using DevGame.S1;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
static class NourishAudit {
 const string R="/Users/vokinsilok/DevGame",P=R+"/work/s3-t3-stand/stands/t3-load-meshy-r1/private/";
 const string B=P+"retake-capture-cc581f9f19534aab8c72122d0aba5df8/",A=P+"retake-capture-190dcbfb828e479284e2d671a432d749/";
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
 var b=Read(B+"decoder-input.json","f4cf4d3fa99b64bcdf2abaa29510c3ac39391c7f756c7695c5571a442cda3f2c");
 var a=Read(A+"decoder-input.json","bb8b6f0c28deb2659cc9bf784facd24bbe9d516308d66f5f83a0629cb9e5db60");
 var summary=Read(R+"/work/s3-t3-load/t3-load-meshy-r1-20261108-005245-d7a4457b/summary.json","2c33a471f1a70746a04e20ca7091182312a0cec5fca82674416f939956bb853f");
 Need((string)a["run_id"]==(string)b["run_id"]&&(string)a["server_id"]==(string)b["server_id"]&&(string)a["run_id"]=="bc9ee4be9d0d45328050e01786dadb67"&&(string)a["server_id"]=="8c602664-a183-4e3e-8b49-37dc65132e67","SAME_FIXED_NAMESPACE");
 var before=States(b);var after=States(a);Need(before.Count==50&&after.Count==50&&before.Keys.ToHashSet().SetEquals(after.Keys),"EXACT50");
 var pop=JObject.Parse(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String((string)b["population_base64"])));
 var clients=(JArray)summary["clients"];Need(clients.Count==50,"CLIENT_ROWS50");int food=0,water=0,uses=0,handsOnly=0,depletedWater=0;var rows=new JArray();var seen=new HashSet<Guid>();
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
  // Actual53: unique first-ACK/last-ACK chronology, плюс один pinned native Use0; никаких исключений для observed DTO.
  // Последний Use0 подтверждён native97, но aggregate обновлялся только после wait98, прерванного cutoff.
  if(o==0){
   var pre=Read(P+"native-dac5fc481fe042519d3e9c6fb48ec5ad/step-0095.json","7d97f53a638cd12ef8ddba1782a7279129eab8684990f14620fbfed4e8e43d39");
   var hands=Read(P+"native-dac5fc481fe042519d3e9c6fb48ec5ad/step-0096.json","68e3f34afb2692a9422b8d9df1cda34bd8e8a320b14d7d1fdf0c60be23d6a79d");
   var used=Read(P+"native-dac5fc481fe042519d3e9c6fb48ec5ad/step-0097.json","6a161068efc2769e10c8b94ae2054fdb7c9b7073c8555d4151e9dd25f0decda3");
   Guid uid=Guid.Parse("133b6a12-3132-4ce8-8691-f4dfe2b4743d");
   foreach(var n in new[]{pre,hands,used})Need((string)n["run_id"]==(string)a["run_id"]&&(string)n["server_id"]==(string)a["server_id"]&&(string)n["owner_public_id"]==(string)client["owner_public_id"]&&(int)n["protocol"]==204,"EXTRA_USE0_NAMESPACE_OWNER");
   Need((int)hands["sequence"]==96&&(string)hands["status"]=="item_action_confirmed"&&(int)hands["last_action_result"]==1&&(string)hands["last_action_operation"]=="0765f207-33c6-5e45-9cb5-aead21ed82a8","EXACT_EXTRA_HANDS0_ACK");
   Need((int)used["sequence"]==97&&(string)used["status"]=="item_action_confirmed"&&(int)used["last_action_result"]==1&&(string)used["last_action_operation"]=="8cd28587-18c7-5ef3-a33f-5b3d870583af"&&(string)used["actor_message"]=="Вода выпита","EXACT_EXTRA_USE0_ACK");
   foreach(var pair in new[]{(pre,0,750),(hands,9,750),(used,9,500)}){
    var i=((JArray)pair.Item1["inventory"]).Single(i=>(string)i["id"]==uid.ToString("D"));Need((int)i["template"]==10&&(int)i["quantity"]==1&&(int)i["slot"]==pair.Item2&&(int)i["charge"]==pair.Item3,"EXACT_EXTRA_USE0_ITEM_DELTA");
   }
   Need(expected.Items.Single(i=>i.Id==uid).WaterMl==750,"EXTRA_USE0_CANONICAL_PRE");expected=S2Rules.ProposeHands(expected,uid);string message;expected=S2Rules.ProposeUse(expected,uid,S2BodyPart.Chest,out message);expected.Validate();water+=250;actorWater+=250;uses++;
  }
  Need(JToken.DeepEquals(Items(expected),Items(observed)),"CANONICAL_ITEM_DTO_13_FIELDS_"+o);
  Need(JToken.DeepEquals(ItemBits(expected),ItemBits(observed)),"CANONICAL_ORIGIN_CHARGE_SINGLE_BITS_"+o);
  Need(expected.WeightGrams==observed.WeightGrams,"EXACT_DERIVED_WEIGHT_"+o);
  Need(immutable.SequenceEqual(original.Encode()),"SOURCE_IMMUTABLE");
  rows.Add(new JObject{["ordinal"]=o,["confirmed_food_units"]=actorFood,["confirmed_water_ml"]=actorWater,["expected_hunger_upper"]=expected.Vitals.Hunger,["expected_thirst_upper"]=expected.Vitals.Thirst,["items13_exact_canonical"]=true,["single_bits_exact_canonical"]=true,["weight_exact_canonical"]=true});
 }
 Need(food==23&&water==8500&&uses==57&&handsOnly==0&&depletedWater==10,"ACTUAL_TOTALS");Need(after.Values.Sum(s=>s.Items.Count)==2121,"REMAINING_UID2121");
 var output=new JObject{["purpose"]="ROOT53_FAILED_FULL50_OFFLINE_CANONICAL_CONSUMPTION_AUDIT",["status"]="CANONICAL_ITEMS_WEIGHT_SINGLE_BITS_EXACT",["production_fixture_sha256"]="debaf6f2753f4bd1b9ef03e52be45219b17182ea551624b88badc27e7cf32507",["before_input_sha256"]=Sha(File.ReadAllBytes(B+"decoder-input.json")),["after_input_sha256"]=Sha(File.ReadAllBytes(A+"decoder-input.json")),["actual_driver_summary_sha256"]=Sha(File.ReadAllBytes(R+"/work/s3-t3-load/t3-load-meshy-r1-20261108-005245-d7a4457b/summary.json")),["hands_only_count"]=handsOnly,["depleted_water_uids"]=depletedWater,["food_units"]=food,["water_ml"]=water,["uses"]=uses,["remaining_uids"]=2121,["rows"]=rows,["all50_inputs_immutable"]=true,["SQL_or_state_writes_or_refunds"]=false,["gameplay_capacity_PASS"]=false};
 using var file=new FileStream(A+"canonical-consumption-replay.json",FileMode.CreateNew,FileAccess.Write,FileShare.None);using var writer=new StreamWriter(file);writer.WriteLine(output.ToString(Formatting.Indented));Console.WriteLine("CANONICAL_ITEMS_WEIGHT_SINGLE_BITS_EXACT50 food23 water8500ml uses57 uid2121");return 0;
 }catch(Exception e){Console.Error.WriteLine(e.GetType().Name+": "+e.Message);return 1;}}
}
