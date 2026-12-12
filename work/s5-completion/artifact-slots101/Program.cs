using System;
using System.Linq;
using System.Collections.Generic;
using DevGame.S1;
using Newtonsoft.Json;

var checks=new List<object>();
void Check(string name,bool value){checks.Add(new{name,passed=value});if(!value)throw new Exception(name);}
void Refuses(string name,Action f){bool refused=false;try{f();}catch(InvalidOperationException){refused=true;}catch(System.IO.InvalidDataException){refused=true;}Check(name,refused);}
Guid Id()=>Guid.NewGuid();
try{
 var original=ExpeditionState.Create(Id(),0,0,0);var originalBytes=original.Encode();
 var c=original.Copy();c.ArtifactSearchXp=500000;
 var belt=S3ItemTree.Template(S1ItemTemplate.ArtifactBelt,1,Id(),"belt");c.S3ImportTree(belt);
 var artifacts=Enumerable.Range(0,7).Select(n=>S3ItemTree.Template(S1ItemTemplate.Artifact,1,Id(),"artifact"+n)).ToArray();
 foreach(var tree in artifacts)c.S3ImportTree(tree);
 byte[] before=c.Encode();int mass=c.WeightGrams;
 c=S4ZoneArtifactRules.EquipBelt(c,belt.RootId);
 Check("declared_belt_slot_equips",c.Items.Single(i=>i.Id==belt.RootId).Slot==S1ItemSlot.ArtifactBelt);
 Check("max_skill_exposes_six_fixed_places",S4ZoneArtifactRules.ActivePlaces(c)==6);
 for(int i=0;i<6;i++)c=S4ZoneArtifactRules.Mount(c,artifacts[i].RootId,belt.RootId,i);
 Check("six_unique_active_slots_and_parent_uids",Enumerable.Range(0,6).All(n=>c.Items.Single(i=>i.Id==artifacts[n].RootId).Slot==(S1ItemSlot)(14+n)&&c.Items.Single(i=>i.Id==artifacts[n].RootId).ParentId==belt.RootId));
 Check("mount_preserves_mass_and_all_item_uids",c.WeightGrams==mass&&ExpeditionState.Decode(before).Items.Select(i=>i.Id).OrderBy(i=>i).SequenceEqual(c.Items.Select(i=>i.Id).OrderBy(i=>i)));
 var saved=c.Encode();Check("format8_six_slots_roundtrip_exact",ExpeditionState.Decode(saved).Encode().SequenceEqual(saved));
 Refuses("seventh_active_place_rejected",()=>S4ZoneArtifactRules.Mount(c,artifacts[6].RootId,belt.RootId,6));
 Refuses("occupied_active_place_rejected",()=>S4ZoneArtifactRules.Mount(c,artifacts[6].RootId,belt.RootId,0));
 Check("rejected_mounts_do_not_mutate_source",saved.SequenceEqual(c.Encode()));
 var wrong=c.Copy();wrong.Items.Single(i=>i.Id==artifacts[0].RootId).Slot=(S1ItemSlot)20;Refuses("unknown_slot20_rejected",()=>wrong.Validate());
 wrong=c.Copy();wrong.Items.Single(i=>i.Id==artifacts[0].RootId).ParentId=wrong.RifleId;Refuses("active_artifact_wrong_parent_rejected",()=>wrong.Validate());
 wrong=c.Copy();wrong.Items.Single(i=>i.Id==belt.RootId).Template=S1ItemTemplate.Metal;Refuses("wrong_template_in_belt_slot_rejected",()=>wrong.Validate());
 wrong=c.Copy();wrong.Items.Single(i=>i.Id==artifacts[0].RootId).Slot=S1ItemSlot.Artifact2;Refuses("duplicate_fixed_active_slot_rejected",()=>wrong.Validate());
 var low=ExpeditionState.Decode(before);low.ArtifactSearchXp=0;low=S4ZoneArtifactRules.EquipBelt(low,belt.RootId);Check("new_skill_retains_two_places",S4ZoneArtifactRules.ActivePlaces(low)==2);Refuses("skill_gate_still_rejects_third_place",()=>S4ZoneArtifactRules.Mount(low,artifacts[0].RootId,belt.RootId,2));
 var removed=S4ZoneArtifactRules.EquipBelt(c,belt.RootId,false);
 Check("unequip_returns_all_six_artifacts_to_storage",removed.Items.Where(i=>i.Template==S1ItemTemplate.Artifact).All(i=>i.Slot==S1ItemSlot.Storage&&i.ParentId==Guid.Empty));
 Check("unequip_preserves_mass_metadata_and_uid",removed.WeightGrams==mass&&removed.Items.All(i=>{var old=c.Items.Single(x=>x.Id==i.Id);return old.H==i.H&&old.M==i.M&&old.Origin==i.Origin&&old.Quantity==i.Quantity&&old.ChargeSeconds==i.ChargeSeconds;}));
 Check("old_character_bytes_unchanged",originalBytes.SequenceEqual(original.Encode()));
 Console.WriteLine(JsonConvert.SerializeObject(new{status="DECLARED_ARTIFACT_SLOTS_ACTIVE_DOMAIN_PASS_NOT_NATIVE",checks,DBWritten=false,format=8}));
}catch(Exception e){Console.WriteLine(JsonConvert.SerializeObject(new{status="ARTIFACT_SLOT_REPRODUCTION_FAILED_RETAINED",checks,error=e.GetType().Name,reason=e.Message,DBWritten=false}));Environment.ExitCode=1;}
