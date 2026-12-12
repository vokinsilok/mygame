using DevGame.S1;
using System.Text.Json;
int checks=0;
void Need(bool v,string label){if(!v)throw new Exception(label);checks++;}
void Reject(Action f,string label){try{f();}catch(InvalidOperationException){checks++;return;}throw new Exception("accepted "+label);}
ExpeditionState Fresh()=>ExpeditionState.Create(Guid.NewGuid(),1,2,3);
foreach(S2BodyPart part in Enum.GetValues<S2BodyPart>()){
 var before=Fresh();var wire=before.Encode();var after=S2Rules.ProposeFistHit(before,part,out _);
 Need(before.Encode().SequenceEqual(wire),"victim input immutable");
 Need(after.Vitals.Parts[(int)part]<before.Vitals.Parts[(int)part],"selected limb damaged");
 Need(after.Vitals.Parts.Where((x,i)=>i!=(int)part).SequenceEqual(before.Vitals.Parts.Where((x,i)=>i!=(int)part)),"other limbs unchanged");
 Need(after.Vitals.OpenWounds==before.Vitals.OpenWounds&&after.Vitals.Bleeding.SequenceEqual(before.Vitals.Bleeding),"blunt blow no new wound or bleeding");
 Need(after.Vitals.BloodMl==before.Vitals.BloodMl,"blunt blow no direct blood removal");
 Need(after.Money==before.Money&&after.BodyId==before.BodyId&&after.Ammunition==before.Ammunition&&after.WeightGrams==before.WeightGrams,"money body ammo mass unchanged");
 Need(after.Items.Select(x=>x.Id).SequenceEqual(before.Items.Select(x=>x.Id)),"all item UIDs unchanged");
 Need(ExpeditionState.Decode(after.Encode()).Encode().SequenceEqual(after.Encode()),"damage persists exactly in existing codec");
}
var actor=S2Rules.ProposeHands(Fresh(),Guid.Empty);var old=actor.Encode();float stamina=actor.Vitals.Stamina;
var spent=S2Rules.ProposeFistCost(actor);Need(spent.Vitals.Stamina==stamina-S2CombatCatalog.FistStamina,"cost applied once in proposal");Need(actor.Encode().SequenceEqual(old),"actor input immutable");
Reject(()=>S2Rules.ProposeFistCost(Fresh()),"occupied hands");
var tired=actor.Copy();tired.Vitals.Stamina=0;Reject(()=>S2Rules.ProposeFistCost(tired),"no stamina");
var asleep=actor.Copy();asleep.Vitals.Sleeping=true;Reject(()=>S2Rules.ProposeFistCost(asleep),"sleeping");
var wounded=S2Rules.ProposeDamage(Fresh(),S2BodyPart.LeftArm,10,1);wounded.Vitals.WoundExposureSeconds[(int)S2BodyPart.LeftArm]=19.25f;
var woundedAfter=S2Rules.ProposeFistHit(wounded,S2BodyPart.LeftArm,out _);Need(woundedAfter.Vitals.OpenWounds==wounded.Vitals.OpenWounds&&woundedAfter.Vitals.WoundExposureSeconds.SequenceEqual(wounded.Vitals.WoundExposureSeconds)&&woundedAfter.Vitals.Bleeding.SequenceEqual(wounded.Vitals.Bleeding),"existing wound exposure and bleeding preserved");
var naked=Fresh();var armored=S2Rules.ProposeArmorPurchase(naked,S1ItemTemplate.ArmorVest,Guid.NewGuid());armored=S2Rules.ProposeEquip(armored,armored.Items.First(i=>i.Template==S1ItemTemplate.ArmorVest).Id,true);
var plainHit=S2Rules.ProposeFistHit(naked,S2BodyPart.Chest,out _);var armorHit=S2Rules.ProposeFistHit(armored,S2BodyPart.Chest,out _);Need(armorHit.Vitals.Parts[(int)S2BodyPart.Chest]>plainHit.Vitals.Parts[(int)S2BodyPart.Chest],"worn torso armor softens blow");
var critical=Fresh();critical.Vitals.Parts[(int)S2BodyPart.Head]=8;critical.SyncHealth();var lethal=S2Rules.ProposeFistHit(critical,S2BodyPart.Head,out _);Need(lethal.Vitals.Life==S2LifeState.Dead,"critical head blow enters ordinary death pipeline");
// Legacy receipt must remain byte-exact for bullets, knife and population variants.
for(int variant=0;variant<8;variant++){
 var h=new ReceiptFixtures.CombatHit{SourceOperation=Guid.NewGuid(),Shooter=Guid.NewGuid(),VictimBody=Guid.NewGuid(),ActorBody=Guid.NewGuid(),Knife=(variant&1)!=0?Guid.NewGuid():Guid.Empty,
  PopulationAgent=(variant&2)!=0?Guid.NewGuid():Guid.Empty,Victim=(variant&4)!=0?new ReceiptFixtures.Actor{Character=Guid.NewGuid()}:null,
  Part=S2BodyPart.Chest,Damage=30,Penetration=0,Cos=1,Mutant=(variant&4)==0};
 byte[] legacy=ReceiptFixtures.Before(h),current=ReceiptFixtures.After(h);
 Need(legacy.SequenceEqual(current),"all existing receipt bytes unchanged "+variant);
 h.BareHands=true;byte[] fist=ReceiptFixtures.After(h);
 Need(!fist.SequenceEqual(legacy)&&fist.Take(legacy.Length).SequenceEqual(legacy),"fist appends distinct style binding "+variant);
 h.ActorBody=Guid.NewGuid();Need(!ReceiptFixtures.After(h).SequenceEqual(fist),"fist binds actor body "+variant);
 h.BareHands=false;Need(ReceiptFixtures.Before(h).SequenceEqual(ReceiptFixtures.After(h)),"old semantics preserved after mutation "+variant);
}
Console.WriteLine(JsonSerializer.Serialize(new{checks,status="PURE_FIST_DAMAGE_AND_COST_INVARIANTS_PASS_NOT_NATIVE_OR_GAME"}));
