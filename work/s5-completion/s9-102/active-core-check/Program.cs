using System;
using System.Linq;
using System.Collections.Generic;
using DevGame.S1;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
var checks=new List<object>();
void Check(string name,bool value){checks.Add(new{name,passed=value});if(!value)throw new Exception(name);}
void Refuses(string name,Action f){bool refused=false;try{f();}catch(InvalidOperationException){refused=true;}catch(System.IO.InvalidDataException){refused=true;}Check(name,refused);}
Guid Id()=>Guid.NewGuid();
int Ammo9(ExpeditionState s)=>s.Items.Where(i=>i.Template==S1ItemTemplate.Ammo9x19).Sum(i=>i.Quantity);
try{
 var original=ExpeditionState.Create(Id(),0,0,0);var bytes=original.Encode();int old545=original.Ammunition;
 Check("old_character_roundtrip_exact",ExpeditionState.Decode(bytes).Encode().SequenceEqual(bytes));
 var gun=S3ItemTree.Template(S1ItemTemplate.S9,1,Id(),"s9");var mag1=S3ItemTree.Template(S1ItemTemplate.S9Magazine,1,Id(),"mag1");var mag2=S3ItemTree.Template(S1ItemTemplate.S9Magazine,1,Id(),"mag2");var ammo=S3ItemTree.Template(S1ItemTemplate.Ammo9x19,32,Id(),"ammo");ammo.Items[0].H=61;ammo.Items[0].M=83;ammo.Items[0].Origin="owned-s9-rounds";
 Check("factory_gun_has_empty_independent_chamber_and_no_magazine",gun.Items.Count==2&&gun.Items.All(i=>i.Template!=S1ItemTemplate.S9Magazine)&&gun.Items.Single(i=>i.Id==gun.RootId).ChamberState==S3ChamberState.Empty);
 var c=original.Copy();foreach(var tree in new[]{gun,mag1,mag2,ammo})c.S3ImportTree(tree);c=S2Rules.ProposeHands(c,gun.RootId);int mass=c.WeightGrams;
 for(int i=0;i<30;i++)c.LoadSpareOneRound();
 Check("exactly_thirty_single_round_loads",c.Items.Single(i=>i.ParentId==mag1.RootId).Quantity==30&&c.ActiveLooseAmmo==2&&Ammo9(c)==32);
 var saved=c.Encode();Refuses("thirty_first_round_refused",()=>c.LoadSpareOneRound());Check("full_magazine_refusal_keeps_bytes",saved.SequenceEqual(c.Encode()));
 c.SwapMagazine();c=S3WeaponRules.Propose(c,ExpeditionAction.OpenBolt,Id());c=S3WeaponRules.Propose(c,ExpeditionAction.CloseBolt,Id());
 Check("one_round_separate_chamber_and_twenty_nine_magazine",c.ActiveLoadedAmmo==29&&c.HeldFirearm.ChamberState==S3ChamberState.Live&&Ammo9(c)==32&&c.WeightGrams==mass);
 Check("chamber_keeps_h_m_origin",c.Items.Single(i=>i.Slot==S1ItemSlot.Chamber&&i.ParentId==gun.RootId) is var chamber&&chamber.H==61&&chamber.M==83&&chamber.Origin=="owned-s9-rounds");
 var input=c.Encode();c=S3WeaponRules.ProposeFire(c,Id(),1,out bool projectile);c=S2Rules.ProposeWeaponWear(c,gun.RootId);
 Check("one_shot_one_cartridge_mass_and_only_actual_magazine_wear",projectile&&Ammo9(c)==31&&c.WeightGrams==mass-12&&Math.Abs(c.HeldFirearm.H-99.95)<.0001&&Math.Abs(c.Items.Single(i=>i.Id==mag1.RootId).H-99.98)<.0001&&c.Items.Single(i=>i.Id==mag2.RootId).H==100);
 c.LoadSpareOneRound();c.LoadSpareOneRound();var chamberUid=c.Items.Single(i=>i.Slot==S1ItemSlot.Chamber&&i.ParentId==gun.RootId).Id;c.SwapMagazine();
 Check("reload_retains_old_magazine_and_chamber_uid",c.Items.Single(i=>i.Id==mag1.RootId).Slot==S1ItemSlot.Storage&&c.Items.Single(i=>i.Id==mag1.RootId).ParentId==Guid.Empty&&c.Items.Single(i=>i.Id==chamberUid).Quantity==1&&c.ActiveLoadedAmmo==2);
 for(int i=0;i<3;i++)c=S3WeaponRules.Propose(c,ExpeditionAction.Fire,Id());
 Check("last_loaded_round_locks_empty_with_old_magazine_retained",c.HeldFirearm.BoltState==S3BoltState.Open&&c.HeldFirearm.ChamberState==S3ChamberState.Empty&&Ammo9(c)==28&&c.Items.Single(i=>i.ParentId==mag1.RootId).Quantity==28);
 Check("existing545_ammo_not_consumed",c.Ammunition==old545);
 saved=c.Encode();Check("format8_new_tree_roundtrip_exact",ExpeditionState.Decode(saved).Encode().SequenceEqual(saved));
 var wrong=c.Copy();var p9mag=S3ItemTree.Template(S1ItemTemplate.P9Magazine,1,Id(),"p9mag");wrong.S3ImportTree(p9mag);wrong.Items.Single(i=>i.Id==p9mag.RootId).ParentId=gun.RootId;wrong.Items.Single(i=>i.Id==p9mag.RootId).Slot=S1ItemSlot.Attachment;Refuses("same_calibre_wrong_magazine_not_compatible",()=>wrong.Validate());
 c.SwapMagazine();c=S3WeaponRules.Propose(c,ExpeditionAction.CloseBolt,Id());c.HeldFirearm.H=50;c.Items.Single(i=>i.Id==mag1.RootId).H=40;int total=Ammo9(c);saved=c.Encode();var jam=S3WeaponRules.ProposeFire(c,Id(),0,out projectile);
 Check("malfunction_keeps_cartridge_and_source_bytes",!projectile&&jam.HeldFirearm.BoltState==S3BoltState.Jammed&&Ammo9(jam)==total&&saved.SequenceEqual(c.Encode()));var clear=S3WeaponRules.Propose(jam,ExpeditionAction.ClearWeaponMalfunction,Id());Check("clear_preserves_ammunition",clear.HeldFirearm.BoltState==S3BoltState.Closed&&clear.HeldFirearm.ChamberState==S3ChamberState.Live&&Ammo9(clear)==total);
 Check("shared_ammunition_no_weapon_damage_multiplier",ReferenceEquals(S3WeaponCatalog.Profile(S1ItemTemplate.S9).AmmunitionProfile,S3WeaponCatalog.Profile(S1ItemTemplate.P9).AmmunitionProfile)&&S3WeaponCatalog.S9.MuzzleSpeed==400&&S3WeaponCatalog.S9.Damage==S3WeaponCatalog.P9.Damage&&S3WeaponCatalog.S9.Penetration==S3WeaponCatalog.P9.Penetration);
 long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();var economy=S3Economy.Create(Id().ToString(),now);economy.Catalog.RemoveAll(r=>r.Template==S1ItemTemplate.S9||r.Template==S1ItemTemplate.S9Magazine);economy.WeaponContentRevision=2;
 var trader=new S3NpcTrader{Id=Id(),Name="Existing trader"};foreach(var r in economy.Catalog)trader.Stocks.Add(new S3NpcStock{CatalogId=r.Id,Quantity=50,Revision=7,NextMaintenanceUnixSeconds=now+1234});economy.Traders.Add(trader);economy.Validate();var ids=economy.Catalog.Select(r=>r.Id).ToHashSet();string catalogBefore=JsonConvert.SerializeObject(economy.Catalog),stockBefore=JsonConvert.SerializeObject(trader.Stocks);
 Check("catalog2_to3_adds_only_two_rows",S3Economy.EnsureWeaponContent(economy,now)&&economy.WeaponContentRevision==3&&economy.Catalog.Count==ids.Count+2);
 Check("all_previous_catalog_and_stock_exact",JsonConvert.SerializeObject(economy.Catalog.Where(r=>ids.Contains(r.Id)))==catalogBefore&&JsonConvert.SerializeObject(trader.Stocks.Where(r=>ids.Contains(r.CatalogId)))==stockBefore);
 string upgraded=JsonConvert.SerializeObject(economy);Check("catalog3_upgrade_idempotent",!S3Economy.EnsureWeaponContent(economy,now)&&upgraded==JsonConvert.SerializeObject(economy));economy.WeaponContentRevision=2;upgraded=JsonConvert.SerializeObject(economy);Refuses("catalog_conflict_rejected",()=>S3Economy.EnsureWeaponContent(economy,now));Check("catalog_conflict_keeps_all_bytes",upgraded==JsonConvert.SerializeObject(economy));
 foreach(var template in new[]{S1ItemTemplate.P9,S1ItemTemplate.S9,S1ItemTemplate.P9Magazine,S1ItemTemplate.S9Magazine,S1ItemTemplate.M700FixedMagazine})Check("professional_repair_variant_"+template,S2RepairCatalog.Variant(template).Template==template);
 var repair=clear.Copy();repair.Skills.RepairXp=80000;repair.Money=1000;
 var kit=S3ItemTree.Template(S1ItemTemplate.RepairKit,1,Id(),"kit");var cloth=S3ItemTree.Template(S1ItemTemplate.Cloth,5,Id(),"cloth");var metal=S3ItemTree.Template(S1ItemTemplate.Metal,5,Id(),"metal");foreach(var tree in new[]{kit,cloth,metal})repair.S3ImportTree(tree);repair=S2Rules.ProposeHands(repair,kit.RootId);repair.Items.Single(i=>i.Id==gun.RootId).H=0;
 var repairInput=repair.Encode();Refuses("field_repair_still_rejects_destroyed_weapon",()=>S2Rules.ProposeFieldRepair(repair,gun.RootId,kit.RootId,metal.RootId));Check("destroyed_field_refusal_keeps_input_bytes",repairInput.SequenceEqual(repair.Encode()));
 var repairPlan=S2Rules.StartProfessionalRepair(repair,gun.RootId,kit.RootId,cloth.RootId,metal.RootId);var repaired=S2Rules.CompleteProfessionalRepair(repair,repairPlan);
 Check("professional_destroyed_weapon_repair_preserves_loaded_children",repaired.Items.Single(i=>i.Id==gun.RootId).H>0&&repaired.Items.Single(i=>i.Id==gun.RootId).H<=repaired.Items.Single(i=>i.Id==gun.RootId).M&&Ammo9(repaired)==Ammo9(repair)&&repair.Items.Where(i=>i.ParentId==gun.RootId||S3WeaponCatalog.IsAmmo(i.Template)).All(i=>{var after=repaired.Items.Single(x=>x.Id==i.Id);return i.Quantity==after.Quantity&&i.H==after.H&&i.M==after.M&&i.Origin==after.Origin&&i.ParentId==after.ParentId;}));
 Check("professional_repair_keeps_original_proposal_bytes",repairInput.SequenceEqual(repair.Encode()));
 var progress=new S3ProgressState{ServerId=Id(),Definitions=S3ProgressRules.PreparedQuests().Select(x=>x.Copy()).ToList()};S3ProgressRules.ValidateForPersistence(progress);
 foreach(var template in new[]{S1ItemTemplate.M700,S1ItemTemplate.P9,S1ItemTemplate.S9,S1ItemTemplate.M700FixedMagazine,S1ItemTemplate.P9Magazine,S1ItemTemplate.S9Magazine}){
  var invalid=progress.Copy();invalid.Definitions[0].Reward.Items=new List<S3RewardItem>{new S3RewardItem{Id="invalid-bare-composite",Template=template,Quantity=1}};Refuses("bare_composite_reward_definition_rejected_"+template,()=>S3ProgressRules.ValidateForPersistence(invalid));
 }
 Check("new_cadence_keeps_old_firearm_intervals",S3WeaponCatalog.FireIntervalSeconds(S1ItemTemplate.S9)==.12&&S3WeaponCatalog.FireIntervalSeconds(S1ItemTemplate.Rifle)==.22&&S3WeaponCatalog.FireIntervalSeconds(S1ItemTemplate.P9)==.22&&S3WeaponCatalog.FireIntervalSeconds(S1ItemTemplate.M700)==.22);
 var savedCatalogue=JObject.Parse(System.IO.File.ReadAllText("/Users/vokinsilok/DevGame/work/s5-completion/native101-restore-r5/AFTER-CAPTURE.json"))["world"]["documents"].Single(x=>(string)x["name"]=="economy")["typed_state"].ToObject<S3EconomyState>();
 var originalCatalogue=JsonConvert.SerializeObject(savedCatalogue);var oldIds=savedCatalogue.Catalog.Select(r=>r.Id).ToHashSet();var oldTraders=JsonConvert.SerializeObject(savedCatalogue.Traders);
 bool weaponUpgrade=S3Economy.EnsureWeaponContent(savedCatalogue,now);bool zoneUpgrade=S3Economy.EnsureZoneContent(savedCatalogue,now);
 Check("real_restored_catalog_both_upgrades_evaluated",weaponUpgrade&&zoneUpgrade&&savedCatalogue.Catalog.Count==oldIds.Count+7);
 var previous=JsonConvert.DeserializeObject<S3EconomyState>(originalCatalogue);
 Check("restored_old_trader_ownership_money_and_stocks_exact",JsonConvert.SerializeObject(savedCatalogue.Traders.Select(t=>{var copy=JsonConvert.DeserializeObject<S3NpcTrader>(JsonConvert.SerializeObject(t));copy.Stocks.RemoveAll(s=>!oldIds.Contains(s.CatalogId));return copy;}))==oldTraders);
 Check("only_old_artifact_sale_policy_updated",previous.Catalog.All(row=>{var after=savedCatalogue.Catalog.Single(r=>r.Id==row.Id);var expected=JsonConvert.DeserializeObject<S3NpcCatalogRow>(JsonConvert.SerializeObject(row));if(expected.Template==S1ItemTemplate.Artifact){expected.BuyFromPlayer=true;expected.SellToPlayer=false;expected.AcceptDestroyed=true;expected.Revision++;}return JsonConvert.SerializeObject(after)==JsonConvert.SerializeObject(expected);}));
 var adopted=JsonConvert.SerializeObject(savedCatalogue);Check("full_restored_catalog_upgrade_idempotent",!S3Economy.EnsureWeaponContent(savedCatalogue,now)&&!S3Economy.EnsureZoneContent(savedCatalogue,now)&&JsonConvert.SerializeObject(savedCatalogue)==adopted);
 var conflict=JsonConvert.DeserializeObject<S3EconomyState>(originalCatalogue);var invalidZone=JsonConvert.DeserializeObject<S3NpcCatalogRow>(JsonConvert.SerializeObject(conflict.Catalog.Single(r=>r.Template==S1ItemTemplate.P9)));invalidZone.Id="conflicting-psi";invalidZone.Template=S1ItemTemplate.PsiMedicine;conflict.Catalog.Add(invalidZone);conflict.Validate();var conflictBefore=JsonConvert.SerializeObject(conflict);Refuses("late_zone_conflict_rejected_before_any_append",()=>S3Economy.EnsureZoneContent(conflict,now));Check("late_zone_conflict_keeps_all_catalog_and_stock_bytes",conflictBefore==JsonConvert.SerializeObject(conflict));
 Check("old_input_character_unchanged",bytes.SequenceEqual(original.Encode()));
 Console.WriteLine(JsonConvert.SerializeObject(new{status="S9_STAGED_DOMAIN_CHECKS_PASS_NOT_ACTIVE_OR_NATIVE",checks,DBWritten=false,activeProductChanged=false,automaticFireOrMuzzleCoordinatesValidated=false}));
}catch(Exception e){Console.WriteLine(JsonConvert.SerializeObject(new{status="S9_STAGED_DOMAIN_FAILURE_RETAINED",checks,error=e.GetType().Name,reason=e.Message,DBWritten=false}));Environment.ExitCode=1;}
