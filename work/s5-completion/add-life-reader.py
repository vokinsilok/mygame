from pathlib import Path
import hashlib,json
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/life-reader';D.mkdir(exist_ok=False);p=R/'tests/s3/ScenarioFixture/Program.cs';old=p.read_bytes();s=old.decode();s=s.replace('action is "seed-population" or "inspect" or "inspect-world"','action is "seed-population" or "inspect" or "inspect-life" or "inspect-world"').replace('if (action == "inspect")','if (action is "inspect" or "inspect-life")')
marker='''        Console.WriteLine(JsonConvert.SerializeObject(Envelope(new { account_id = account, version = saved.Version,'''
add='''        if (action == "inspect-life")
        {
            object Record(WorldEntityRecord? row,object? typed)=>row==null?null!:new {
                id=row.EntityId, version=row.Version, kind=row.Kind, format=row.FormatVersion,
                tombstone=row.Tombstone, expires_at=row.ExpiresAt, payload_sha256=Hash(row.Payload), payload=typed };
            var warning=await store.ReadEntityAsync(server,S1InventoryCatalog.DeterministicId(account,"s5-nlr-warning-v1"),token);
            if(warning!=null)Require(warning.Kind=="s5-nlr-warning"&&warning.FormatVersion==S5NlrWarning.Format,"WARNING_FORMAT");
            var ban=await store.ReadEntityAsync(server,S1InventoryCatalog.DeterministicId(account,"s2-nlr-ban"),token);
            if(ban!=null)Require(ban.Kind=="world-ban"&&ban.FormatVersion==1,"BAN_FORMAT");
            var bodies=new List<object>();
            foreach(var death in state.NlrZones.Select(z=>z.DeathOperationId).Concat(state.Death==null?Array.Empty<Guid>():new[]{state.Death.OperationId}).Distinct())
            {
                var body=await store.ReadEntityAsync(server,S1InventoryCatalog.DeterministicId(death,"corpse"),token);
                if(body==null){bodies.Add(new{death_operation=death,persisted=false});continue;}
                Require(body.Kind=="corpse"&&body.FormatVersion is >=1 and <=S2Corpse.Format,"CORPSE_FORMAT");
                var corpse=S2Corpse.Decode(body.Payload);
                Require(corpse.OwnerCharacterId==account&&corpse.Id==body.EntityId&&corpse.DeathOperationId==death,"CORPSE_OWNER");
                bodies.Add(Record(body,new{corpse.Id,corpse.OwnerCharacterId,corpse.BodyId,corpse.DeathOperationId,
                    corpse.DeathUnixSeconds,corpse.ExpiresUnixSeconds,corpse.Space,corpse.WorldId,corpse.RoomId,
                    position=new{x=corpse.X,y=corpse.Y,z=corpse.Z},items=corpse.Items.OrderBy(i=>i.Id).Select(i=>new{
                        uid=i.Id,template=i.Template.ToString(),quantity=i.Quantity,slot=i.Slot.ToString(),parent_uid=i.ParentId,
                        h=i.H,m=i.M,origin=i.Origin,bolt=i.BoltState,chamber=i.ChamberState,water_ml=i.WaterMl,
                        charge_seconds=i.ChargeSeconds,contaminated=i.Contaminated}).ToArray()}));
            }
            Console.WriteLine(JsonConvert.SerializeObject(Envelope(new{account_id=account,version=saved.Version,format=saved.FormatVersion,
                state_sha256=Hash(saved.State),snapshot=Snapshot(state),death=state.Death,nlr_zones=state.NlrZones,
                warning=Record(warning,warning==null?null:S5NlrWarning.Decode(warning.Payload,server,account)),
                ban=Record(ban,ban==null?null:JObject.Parse(Encoding.UTF8.GetString(ban.Payload))),corpses=bodies,
                readonly_inspection=true}),Formatting.Indented));return;
        }
'''
assert s.count(marker)==1;s=s.replace(marker,add+marker);(D/'Program.before.cs.txt').write_bytes(old);p.write_text(s)
p=R/'tests/s3/ScenarioFixture/ScenarioFixture.csproj';oldp=p.read_bytes();s=oldp.decode();mark='  <ItemGroup>';assert s.count(mark)==1;s=s.replace(mark,mark+'\n    <Compile Include="../../../apps/unity/DevGame/Assets/DevGame/S1/Runtime/S5NlrWarning.cs" />',1);(D/'ScenarioFixture.before.csproj.txt').write_bytes(oldp);p.write_text(s)
H=lambda b:hashlib.sha256(b).hexdigest();(D/'APPLIED.json').write_text(json.dumps({'status':'READONLY_INSPECT_LIFE_ADDED_NOT_COMPILED_OR_RUN','programBeforeSha256':H(old),'programAfterSha256':H((R/'tests/s3/ScenarioFixture/Program.cs').read_bytes()),'projectBeforeSha256':H(oldp),'projectAfterSha256':H(p.read_bytes()),'scope':'new inspect-life action only; old inspect/snapshot unchanged; reads current char, death/NLR/warning/ban/related corpses using same account/namespace/marker guards; no writes added; no live data accessed','sourceFrozen84Changed':False},indent=2)+'\n')
print('readonly life reader added; legacy inspect output unchanged')
