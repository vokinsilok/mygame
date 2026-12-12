using System.Security.Cryptography;
using DevGame.S1;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
static class NourishAudit {
 const string R="/Users/vokinsilok/DevGame",P=R+"/work/s3-t3-stand/stands/t3-load-meshy-r1/private/";
 const string B=P+"retake-capture-796f225ab1934eb2b84c8da03b34e6bd/",A=P+"retake-capture-44adccd491594e82bdec94538f320fde/";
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
 var b=Read(B+"decoder-input.json","34a79d8883a4341c8b72bfcc02528db7a15231f6dac674c43818ae90f53bfcd8");
 var a=Read(A+"decoder-input.json","b7b4ddf1c9bdc2c389e37f473f4a8ab5ed6cd2f71834ce5ed312a638a1f400a0");
 var summary=Read("/Users/vokinsilok/DevGame/work/s3-t3-load/t3-load-meshy-r1-20261110-013101-0121cd35/summary.json","7191c1bb3735bbfcc4a17e928a625437be2b9f79efb0f53bdb52cc8971620039");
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
  // Cancelled terminal effects do not receive capacity credit. No cancelled item actions in this run.
  var proof=client["cancelled_terminal"] as JObject;
  if(proof!=null){
   var raw=Read((string)proof["path"],(string)proof["sha256"]);Need((bool)proof["caller_cancelled"]&&(int)raw["sequence"]==(int)proof["sequence"]&&(bool)raw["complete"]&&string.IsNullOrEmpty((string)raw["failure"]),"EXACT_CANCELLED_TERMINAL");
   Need((string)raw["purpose"]=="devgame-s3-qa-v1"&&(int)raw["protocol"]==204&&(string)raw["run_id"]==(string)a["run_id"]&&(string)raw["server_id"]==(string)a["server_id"]&&(string)raw["owner_public_id"]==original.PublicCharacterId,"CANCELLED_IDENTITY");
   var manifest=JArray.Parse(File.ReadAllText(R+"/work/s3-t3-load/post-full60-use-replay-failure-audit/cancelled-control-manifest.json"));var row=manifest.Single(x=>(int)x["ordinal"]==o);var control=Read((string)row["path"],(string)row["sha256"]);
   Need((int)control["sequence"]==(int)proof["sequence"]&&(string)control["expected_owner"]==(string)client["owner_public_id"],"EXACT_CONTROL_OWNER_SEQUENCE");
   if((string)proof["kind"]=="wait")Need((string)raw["status"]=="wait_complete"&&(string)control["kind"]=="wait","CANCELLED_WAIT");
   else if((string)proof["kind"]=="snapshot")Need(o>=35&&o<=39&&string.IsNullOrEmpty((string)client["owner_public_id"])&&(int)proof["sequence"]==0&&(string)control["kind"]=="snapshot"&&(string)raw["status"]=="snapshot_ready","ONLY_CANCELLED_INITIAL_SNAPSHOT_35_39");
   else {Need((string)proof["kind"]=="request"&&(string)control["kind"]=="request"&&new[]{"view","spawn-select"}.Contains((string)control["action"]),"ONLY_CANCELLED_READ_OR_OWN_ARRIVAL");Need((string)control["operation"]==(string)proof["operation"]&&(string)raw["server_packet"]["operation"]==(string)proof["operation"]&&new[]{"response_received","response_error"}.Contains((string)raw["status"]),"MATCHED_CANCELLED_REQUEST");}
  }
  if(o==28){
   var ctrl=Read(R+"/work/s3-t3-load/post-full60-use-replay-failure-audit/actor28-control.json","3012a1c3a95733b6857a38e4f2dba1e25752f41c83f0490aef4909b1b49dc4c1");var raw=Read(R+"/work/s3-t3-load/post-full60-use-replay-failure-audit/actor28-step-0006.json","438eeecf2f8532045a13c5e4e32880c39c003ea620ebceecedb173c81b4bfcd0");var durable=Read(A+"failed-use-committed-receipt.json","641b1e7881d6bdc3209f035ff1e22898920ca1c6ffe6a814cfc12f72fd036d85");
   string op="b844af38-36f0-5278-8bb0-7c4c9a47a3a7";Guid uid=Guid.Parse("30c2bfa0-7934-4423-93b4-87be93b21d5b");
   Need((string)ctrl["kind"]=="item-action"&&(string)ctrl["action"]=="Use"&&(string)ctrl["operation"]==op&&(string)ctrl["item"]==uid.ToString("D")&&(int)ctrl["sequence"]==6,"EXACT_FAILED_USE_CONTROL");
   Need((string)raw["last_action_operation"]==op&&(int)raw["last_action_result"]==2&&(string)raw["actor_message"]=="Выберите предмет","FINAL_SAME_OPERATION_ACK_REJECTION");
   Need((string)durable["status"]=="DURABLE_USE_COMMITTED_BUT_FINAL_SAME_OPERATION_ACK2"&&(string)durable["operation"]==op&&(string)durable["character"]==id.ToString("D")&&(int)durable["action"]==1 /* S2ItemView.cs: Hands=0, Use=1; сеть не входит в offline fixture */&&(string)durable["item"]==uid.ToString("D")&&(ulong)durable["target"]==ulong.MaxValue&&(int)durable["body_part"]==(int)S2BodyPart.Chest,"EXACT_DURABLE_USE_RECEIPT_PAYLOAD");
   Need(!acks.Properties().Any()&&string.IsNullOrEmpty((string)client["last_supply_uid"])&&(int)client["actions"]["Hands"]==1&&client["actions"]["Use"]==null,"FAILED_USE_NOT_DOUBLECOUNTED");
   Need(expected.Items.Single(x=>x.Id==uid).Template==S1ItemTemplate.Food,"EXACT_BEFORE_FOOD_UID");expected=S2Rules.ProposeHands(expected,uid);string message;expected=S2Rules.ProposeUse(expected,uid,S2BodyPart.Chest,out message);expected.Validate();food++;actorFood++;uses++;
  }
  Need(JToken.DeepEquals(Items(expected),Items(observed)),"CANONICAL_ITEM_DTO_13_FIELDS_"+o);
  Need(JToken.DeepEquals(ItemBits(expected),ItemBits(observed)),"CANONICAL_ORIGIN_CHARGE_SINGLE_BITS_"+o);
  Need(expected.WeightGrams==observed.WeightGrams,"EXACT_DERIVED_WEIGHT_"+o);
  Need(immutable.SequenceEqual(original.Encode()),"SOURCE_IMMUTABLE");
  rows.Add(new JObject{["ordinal"]=o,["confirmed_food_units"]=actorFood,["confirmed_water_ml"]=actorWater,["expected_hunger_upper"]=expected.Vitals.Hunger,["expected_thirst_upper"]=expected.Vitals.Thirst,["items13_exact_canonical"]=true,["single_bits_exact_canonical"]=true,["weight_exact_canonical"]=true});
 }
 Need(food==11&&water==3750&&uses==26&&handsOnly==0&&depletedWater==1,"ACTUAL_TOTALS");Need(after.Values.Sum(s=>s.Items.Count)==2076,"REMAINING_UID2076");
 var output=new JObject{["purpose"]="ROOT60_COMMITTED_USE_ACK_REJECTION_OFFLINE_CANONICAL_CONSUMPTION_AUDIT",["status"]="CANONICAL_ITEMS_WEIGHT_SINGLE_BITS_EXACT",["production_fixture_sha256"]="debaf6f2753f4bd1b9ef03e52be45219b17182ea551624b88badc27e7cf32507",["before_input_sha256"]=Sha(File.ReadAllBytes(B+"decoder-input.json")),["after_input_sha256"]=Sha(File.ReadAllBytes(A+"decoder-input.json")),["actual_driver_summary_sha256"]=Sha(File.ReadAllBytes(R+"/work/s3-t3-load/t3-load-meshy-r1-20261110-013101-0121cd35/summary.json")),["hands_only_count"]=handsOnly,["depleted_water_uids"]=depletedWater,["food_units"]=food,["water_ml"]=water,["uses"]=uses,["remaining_uids"]=2076,["rows"]=rows,["committed_use28_after_caller_failure_no_capacity_credit"]=true,["all50_inputs_immutable"]=true,["SQL_or_state_writes_or_refunds"]=false,["gameplay_capacity_PASS"]=false};
 using var file=new FileStream(A+"canonical-consumption-replay.json",FileMode.CreateNew,FileAccess.Write,FileShare.None);using var writer=new StreamWriter(file);writer.WriteLine(output.ToString(Formatting.Indented));Console.WriteLine("CANONICAL_ITEMS_WEIGHT_SINGLE_BITS_EXACT50 food11 water3750ml uses26 uid2076");return 0;
 }catch(Exception e){Console.Error.WriteLine(e.GetType().Name+": "+e.Message);return 1;}}
}
