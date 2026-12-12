from pathlib import Path
import hashlib,json
R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).resolve().parent;O=R/'work/s3-t3-load/post-diag55-consumption-audit';old=O/'Program.cs';sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();assert sha(old)=='23f68fa7325061f6d332dbd1fc1b3f73bac03aeec87a4519277ad15e277f2ae4';s=old.read_text()
start=s.index('  // Wait-копии');end=s.index('  Need(JToken.DeepEquals(Items(expected)',start);oldblock=s[start:end]
newblock='''  // Отменённый caller не получает credit; immutable terminal ACK всё равно учитывается в сохранённых эффектах.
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
'''
repl=[('retake-capture-e699712ea3664164b7b21120e406f2ca','retake-capture-2d471ed312d54c3b8a5c8dfcd75bb5f6'),('retake-capture-77cde72fc86a4e87a656624e8fcbd4b9','retake-capture-075dd689486245bf8b3398b0a9360eba'),('ad60ba95a9837af5b9f7ebedf38401e03f4364bc36718cd26a739ff072006635','42820e75039f8edc2e0ec27ea62b05c62204c470024b3793cab550d72721e25b'),('adc0fe64cc4bb600aa8c6851131363f945676cbfd39efc8b895a61aaab3f174d','6e98aacda88fba77372b29d98989e8cd8e9a22f58e4a1d3cbfb67db0fca59926'),('t3-load-meshy-r1-20261109-220302-27f46dc8','t3-load-meshy-r1-20261109-225349-8b779724'),('ad1a52139f1b24186eae5dc59a26c896125a767777b0332862aefaf742f9406f','2e059fc96744199766a7b569441d9a3fd32e162ffca097ae776ed82e54d14037'),('int food=0,water=0,uses=0,handsOnly=0,depletedWater=0;','int food=0,water=0,uses=0,handsOnly=0,depletedWater=0,waitProofs=0;var cancelledUseOps=new HashSet<Guid>();var controls=Read(A+"cancelled-use-controls/manifest.json","785cd24220af5f745704030ce563021b4d2b8c2127852a6fbfd5dfb0901c784f");Need(((JArray)controls["rows"]).Count==4,"EXACT_FOUR_SEALED_CONTROLS");'),(oldblock,newblock),('food==2&&water==5250&&uses==23&&handsOnly==0&&depletedWater==2','food==4&&water==250&&uses==5&&handsOnly==0&&depletedWater==0&&waitProofs==14&&cancelledUseOps.Count==4'),('==2108,"REMAINING_UID2108"','==2104,"REMAINING_UID2104"'),('ROOT55_DIAGNOSTIC90_OFFLINE_CANONICAL_CONSUMPTION_AUDIT','ROOT56_RAMP_FAILURE_OFFLINE_CANONICAL_ACK_AND_CANCELLED_USE_AUDIT'),('["remaining_uids"]=2108','["remaining_uids"]=2104,["cancelled_use_ACK_count_no_capacity_credit"]=cancelledUseOps.Count,["cancelled_wait_raw_count"]=waitProofs'),('food2 water5250ml uses23 uid2108','food4 water250ml uses5 uid2104')]
for a,b in repl:assert s.count(a)>=1,(a[:90],s.count(a));s=s.replace(a,b)
new=D/'Program.cs';assert not new.exists();new.write_text(s);back=s
for a,b in reversed(repl):assert b in back;back=back.replace(b,a)
assert back==old.read_text();(D/'source-inverse-proof.json').write_text(json.dumps({'old':{'path':str(old),'sha256':sha(old)},'new':{'path':str(new),'sha256':sha(new)},'ordered_replacements':repl,'full_inverse_exact':True,'summary_original_not_modified':True,'four_cancelled_terminal_effects_only_no_capacitycredit':True},ensure_ascii=False,indent=2)+'\n');(D/'ConsumptionAudit.csproj').write_bytes((O/'ConsumptionAudit.csproj').read_bytes());print('replay_source',sha(new))
