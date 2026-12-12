"""Source packaging only: pinned parent texts -> sequential diffs; no runtime/tests/imports."""
from pathlib import Path
import difflib
import hashlib
import json
import re

ROOT = Path(__file__).resolve().parents[3]
OUT = Path(__file__).resolve().parent
PREFIX = "apps/unity/DevGame/Assets/DevGame/S1/"

def sha(data):
    return hashlib.sha256(data).hexdigest()

def read(path):
    return (ROOT / path).read_text()

def replace(text, old, new):
    if text.count(old) != 1:
        raise ValueError("Source anchor must occur exactly once: " + old[:90])
    return text.replace(old, new, 1)

def parent_texts():
    # Reconstruct the frozen ZonePopulation proposal in memory; do not write old full files.
    patch = read("work/s4-staged/ZonePopulation/integration.patch").splitlines(keepends=True)
    result = {}
    index = 0
    while index < len(patch):
        if not patch[index].startswith("--- a/"):
            raise ValueError("Unexpected parent diff")
        path = patch[index][6:].strip()
        index += 2
        original = (ROOT / path).read_bytes()
        lines = original.decode().splitlines(keepends=True)
        proposal, cursor = [], 0
        while index < len(patch) and patch[index].startswith("@@"):
            match = re.match(r"@@ -(\d+)(?:,(\d+))? \+(\d+)(?:,(\d+))? @@", patch[index])
            start = int(match.group(1)) - 1
            proposal.extend(lines[cursor:start])
            cursor = start
            index += 1
            while index < len(patch) and not patch[index].startswith(("@@", "--- a/")):
                row = patch[index]
                if row[0] in " -":
                    if row[1:] != lines[cursor]:
                        raise ValueError("Parent context mismatch: " + path)
                    cursor += 1
                if row[0] in " +":
                    proposal.append(row[1:])
                index += 1
        proposal.extend(lines[cursor:])
        result[path] = (original.decode(), "".join(proposal))
    pins = json.loads(read("work/s4-staged/ZonePopulation/integration-targets.json"))["targets"]
    for pin in pins:
        original, proposed = result[pin["path"]]
        if sha(original.encode()) != pin["baseline_sha256"] or sha(proposed.encode()) != pin["proposed_sha256"]:
            raise ValueError("Parent SHA mismatch: " + pin["path"])
    return result

parents = parent_texts()
targets = {}
for suffix in ("Runtime/S1Inventory.cs", "Runtime/S2Hud.cs", "Server/S3ProjectionServer.cs", "Runtime/S1Player.cs", "Runtime/S3Economy.cs", "Runtime/S2CombatRules.cs", "Runtime/S3Spawn.cs", "Runtime/S3Progress.cs"):
    path = PREFIX + suffix
    targets[path] = parents[path][1] if path in parents else read(path)
proposed = dict(targets)

path = PREFIX + "Runtime/S1Inventory.cs"
s = proposed[path]
s = replace(s, "ZoneChimeraClaw=78, ZoneGiantTissue=79 }", "ZoneChimeraClaw=78, ZoneGiantTissue=79,\n        ArtifactBelt=80, RadiationMedicine=81, PsiMedicine=82, EmissionProtection=83, PsiProtection=84 }")
s = replace(s, "Headgear, Chamber }", "Headgear, Chamber, ArtifactBelt=13, Artifact1=14, Artifact2=15, Artifact3=16, Artifact4=17, Artifact5=18, Artifact6=19 }")
s = replace(s, "public const float BatteryCapacitySeconds=3600, ArtifactCapacitySeconds=36000;", """public const float BatteryCapacitySeconds=3600, ArtifactCapacitySeconds=36000, ZoneProtectionCapacitySeconds=180;
        // Только создание новой authored вещи; restore/transfer берут фактический ChargeSeconds.
        public static float InitialChargeSeconds(S1ItemTemplate type)=>type==S1ItemTemplate.EmissionProtection||type==S1ItemTemplate.PsiProtection?ZoneProtectionCapacitySeconds:type==S1ItemTemplate.Battery?BatteryCapacitySeconds:type==S1ItemTemplate.Artifact?ArtifactCapacitySeconds:0;
        public static bool IsZoneEquipment(S1ItemTemplate type)=>type==S1ItemTemplate.ArtifactBelt||type==S1ItemTemplate.RadiationMedicine||type==S1ItemTemplate.PsiMedicine||type==S1ItemTemplate.EmissionProtection||type==S1ItemTemplate.PsiProtection;
        public static string ZoneEquipmentName(S1ItemTemplate type)
        {
            switch(type)
            {
                case S1ItemTemplate.ArtifactBelt:return "Пояс артефактов";
                case S1ItemTemplate.RadiationMedicine:return "Противорадиационный препарат";
                case S1ItemTemplate.PsiMedicine:return "Пси-препарат";
                case S1ItemTemplate.EmissionProtection:return "Защитный костюм выброса";
                case S1ItemTemplate.PsiProtection:return "Пси-защитный шлем";
                default:throw new InvalidDataException("S4_ZONE_EQUIPMENT_TEMPLATE");
            }
        }""")
s = replace(s, "            switch(type)\n            {\n                case S1ItemTemplate.ArmorVest", """            switch(type)
            {
                case S1ItemTemplate.ArtifactBelt:return 450;
                case S1ItemTemplate.RadiationMedicine:case S1ItemTemplate.PsiMedicine:return 50;
                case S1ItemTemplate.EmissionProtection:return 6500;case S1ItemTemplate.PsiProtection:return 1500;
                case S1ItemTemplate.ArmorVest""")
s = replace(s, "            type==S1ItemTemplate.Saline||", "            type==S1ItemTemplate.RadiationMedicine||type==S1ItemTemplate.PsiMedicine||type==S1ItemTemplate.Saline||")
s = replace(s, "public int CarryLimitGrams => checked(S1InventoryCatalog.BaseCapacityGrams+(items.Any(i=>i.Template==S1ItemTemplate.Backpack && i.Slot==S1ItemSlot.Backpack)?S1InventoryCatalog.BackpackBonusGrams:0)+StrengthCarryBonusGrams);", "public int CarryLimitGrams => checked((int)Math.Floor((S1InventoryCatalog.BaseCapacityGrams+(items.Any(i=>i.Template==S1ItemTemplate.Backpack && i.Slot==S1ItemSlot.Backpack)?S1InventoryCatalog.BackpackBonusGrams:0)+StrengthCarryBonusGrams)*(1+S4ArtifactCarryFraction)));")
s = replace(s, "ChargeSeconds=template==S1ItemTemplate.Battery?S1InventoryCatalog.BatteryCapacitySeconds:template==S1ItemTemplate.Artifact?S1InventoryCatalog.ArtifactCapacitySeconds:0", "ChargeSeconds=S1InventoryCatalog.InitialChargeSeconds(template)")
proposed[path] = s

for suffix, old, new in (
    ("Runtime/S2Hud.cs", "            if(Zone.ZonePartCatalog.TryGet(type,out var zonePart))return zonePart.Name;", "            if(S1InventoryCatalog.IsZoneEquipment(type))return S1InventoryCatalog.ZoneEquipmentName(type);\n            if(Zone.ZonePartCatalog.TryGet(type,out var zonePart))return zonePart.Name;"),
    ("Server/S3ProjectionServer.cs", "            if(DevGame.S1.Zone.ZonePartCatalog.TryGet(template,out var zonePart))return zonePart.Name;", "            if(S1InventoryCatalog.IsZoneEquipment(template))return S1InventoryCatalog.ZoneEquipmentName(template);\n            if(DevGame.S1.Zone.ZonePartCatalog.TryGet(template,out var zonePart))return zonePart.Name;"),
    ("Runtime/S1Player.cs", "default: name = Zone.ZonePartCatalog.TryGet(item.Template,out var zonePart) ? zonePart.Name : \"Артефакт\"; break;", "default: name = S1InventoryCatalog.IsZoneEquipment(item.Template) ? S1InventoryCatalog.ZoneEquipmentName(item.Template) : Zone.ZonePartCatalog.TryGet(item.Template,out var zonePart) ? zonePart.Name : \"Артефакт\"; break;"),
):
    path = PREFIX + suffix
    proposed[path] = replace(proposed[path], old, new)

path = PREFIX + "Runtime/S3Economy.cs"
s = proposed[path]
s = replace(s, "Origin=\"npc\",H=100,M=100,WaterMl=template==S1ItemTemplate.Water?quantity*1000:0", "Origin=\"npc\",H=100,M=100,ChargeSeconds=S1InventoryCatalog.InitialChargeSeconds(template),WaterMl=template==S1ItemTemplate.Water?quantity*1000:0")
s = replace(s, "if(Zone.ZonePartCatalog.IsPart(template))continue; // Части S4 не получают дефолтную цену/stock.", "if(Zone.ZonePartCatalog.IsPart(template)||S1InventoryCatalog.IsZoneEquipment(template))continue; // Специализированные S4 не получают дефолтную цену/stock.")
s = replace(s, "            EnsureWeaponContent(state,serverNow);state.Validate();return state;", "            EnsureWeaponContent(state,serverNow);EnsureZoneContent(state,serverNow);state.Validate();return state;")
s = replace(s, "        public static void AddTrader(S3EconomyState state,Guid traderId,string name,long serverNow,Guid stockOwner=default)", """        // Additive S4 content: цены — authored начальный профиль, не новый BAL-1.
        // При restore Root сохраняет возвращённое changed тем же CAS economy; старые строки/stock не сбрасываются.
        public static bool EnsureZoneContent(S3EconomyState state,long now)
        {
            state.Validate();S3Money.Now(now);bool changed=false;
            foreach(var type in new[]{S1ItemTemplate.ArtifactBelt,S1ItemTemplate.RadiationMedicine,S1ItemTemplate.PsiMedicine,S1ItemTemplate.EmissionProtection,S1ItemTemplate.PsiProtection})
            {
                string id=type.ToString();var existing=state.Catalog.SingleOrDefault(r=>r.Template==type||r.Id==id);
                if(existing!=null){if(existing.Template!=type||existing.Id!=id)throw new InvalidOperationException("S4_ZONE_CATALOG_CONFLICT");continue;}
                decimal price=type==S1ItemTemplate.ArtifactBelt?600:type==S1ItemTemplate.EmissionProtection?5000:type==S1ItemTemplate.PsiProtection?2500:120;
                var row=new S3NpcCatalogRow{Id=id,Order=(int)type,Template=type,DynamicPricing=false,SellMinimum=price,SellMaximum=price,BuyMinimum=price*.2m,BuyMaximum=price*.4m};
                state.Catalog.Add(row);changed=true;
                foreach(var owner in state.Traders.Where(t=>t.StockOwnerId==Guid.Empty))owner.Stocks.Add(new S3NpcStock{CatalogId=row.Id,Quantity=row.Target,NextMaintenanceUnixSeconds=checked(now+state.Settings.MaintenanceSeconds)});
            }
            var artifact=state.Catalog.SingleOrDefault(r=>r.Template==S1ItemTemplate.Artifact);
            if(artifact!=null&&(!artifact.BuyFromPlayer||artifact.SellToPlayer||!artifact.AcceptDestroyed))
            {artifact.BuyFromPlayer=true;artifact.SellToPlayer=false;artifact.AcceptDestroyed=true;artifact.Revision=checked(artifact.Revision+1);changed=true;}
            state.Validate();return changed;
        }
        public static void AddTrader(S3EconomyState state,Guid traderId,string name,long serverNow,Guid stockOwner=default)""")
s = replace(s, "            var condition=S3Exact.From(.2m)+S3Exact.From(.8m)*S3Exact.From((decimal)item.H)/100;", "            var condition=S3Exact.From(.2m)+S3Exact.From(.8m)*S3Exact.From((decimal)item.H)/100;\n            if(item.Template==S1ItemTemplate.Artifact)condition=condition*S3Exact.From(S4ZoneArtifactRules.PriceFactor(item.ChargeSeconds));")
proposed[path] = s

path = PREFIX + "Runtime/S2CombatRules.cs"
s = proposed[path]
s = replace(s, "switch(type){case S1ItemTemplate.ArmorVest:return S1ItemSlot.Armor;", "switch(type){case S1ItemTemplate.ArtifactBelt:return S1ItemSlot.ArtifactBelt;case S1ItemTemplate.EmissionProtection:return S1ItemSlot.Armor;case S1ItemTemplate.PsiProtection:return S1ItemSlot.Headgear;case S1ItemTemplate.ArmorVest:return S1ItemSlot.Armor;")
s = replace(s, "            var n=Edit(current);var item=Item(n,uid);Free(n,uid);if(item.ParentId!=Guid.Empty)", """            current.Validate();var zoneItem=current.Items.SingleOrDefault(i=>i.Id==uid);
            if(zoneItem?.Template==S1ItemTemplate.ArtifactBelt)return S4ZoneArtifactRules.EquipBelt(current,uid,equip);
            if(zoneItem?.Template==S1ItemTemplate.EmissionProtection||zoneItem?.Template==S1ItemTemplate.PsiProtection)return S4ZoneArtifactRules.EquipProtection(current,uid,equip);
            var n=Edit(current);var item=Item(n,uid);Free(n,uid);if(item.ParentId!=Guid.Empty)""")
proposed[path] = s

path = PREFIX + "Runtime/S3Spawn.cs"
proposed[path] = replace(proposed[path], "ChargeSeconds=template==S1ItemTemplate.Battery?S1InventoryCatalog.BatteryCapacitySeconds:template==S1ItemTemplate.Artifact?S1InventoryCatalog.ArtifactCapacitySeconds:0", "ChargeSeconds=S1InventoryCatalog.InitialChargeSeconds(template)")

path = PREFIX + "Runtime/S3Progress.cs"
proposed[path] = replace(proposed[path], "                        WaterMl=reward.Template==S1ItemTemplate.Water?checked(count*1000):0};", "                        WaterMl=reward.Template==S1ItemTemplate.Water?checked(count*1000):0,ChargeSeconds=S1InventoryCatalog.InitialChargeSeconds(reward.Template)};")

def write_patch(name, before, after, parent):
    chunks, pins = [], []
    for path, base in before.items():
        text = after[path]
        if text == base:
            raise ValueError("Empty edit: " + path)
        chunks.extend(difflib.unified_diff(base.splitlines(keepends=True), text.splitlines(keepends=True), fromfile="a/"+path, tofile="b/"+path))
        original = read(path)
        pins.append({"path":path,"original_sha256":sha(original.encode()),"baseline_sha256":sha(base.encode()),"proposed_sha256":sha(text.encode()),"meta_sha256":sha((ROOT/(path+".meta")).read_bytes()),"baseline_source":parent if base!=original else "original_frozen"})
    (OUT/name).write_text("".join(chunks))
    return {"parent":parent,"patch":name,"targets":pins}

main = write_patch("integration.patch", targets, proposed, "ZonePopulation")
(OUT/"COMPOSE_BASELINES.json").write_text(json.dumps(main, ensure_ascii=False, indent=2)+"\n")

# Ownership остаётся ZoneMechanics. Это отдельный последующий hunk для единого интегратора.
path = PREFIX + "Runtime/S2Rules.cs"
base = read("work/s4-staged/ZoneMechanics/proposed/Assets/DevGame/S1/Runtime/S2Rules.cs")
next_text = replace(base, "Template=type,Quantity=count,Origin=origin,Slot=S1ItemSlot.Storage}", "Template=type,Quantity=count,Origin=origin,Slot=S1ItemSlot.Storage,ChargeSeconds=S1InventoryCatalog.InitialChargeSeconds(type)}")
additional = write_patch("zone-factory-followup.patch", {path:base}, {path:next_text}, "ZoneMechanics")
(OUT/"ZONE_FACTORY_BASELINES.json").write_text(json.dumps(additional, ensure_ascii=False, indent=2)+"\n")

# Разрушенную экипированную защиту/пояс можно снять без уничтожения вещи или её креплений.
path = PREFIX + "Runtime/S4ZoneArtifactRules.cs"
staged = "work/s4-staged/ZoneMechanics/source/Assets/DevGame/S1/Runtime/S4ZoneArtifactRules.cs"
base = read(staged)
next_text = replace(base, "if(belt.ParentId!=Guid.Empty||belt.H<=0)", "if(belt.ParentId!=Guid.Empty||(equip&&belt.H<=0)||c.Craft!=null)")
next_text = replace(next_text, "if(item.ParentId!=Guid.Empty||item.H<=0||c.Craft!=null)", "if(item.ParentId!=Guid.Empty||(equip&&item.H<=0)||c.Craft!=null)")
(OUT/"zone-equipment-followup.patch").write_text("".join(difflib.unified_diff(base.splitlines(keepends=True),next_text.splitlines(keepends=True),fromfile="a/"+path,tofile="b/"+path)))
equipment = {"parent":"ZoneMechanics","patch":"zone-equipment-followup.patch","targets":[{"path":path,"original_sha256":None,"baseline_sha256":sha(base.encode()),"proposed_sha256":sha(next_text.encode()),"meta_sha256":sha((ROOT/(staged+".meta")).read_bytes()),"baseline_source":"ZoneMechanics/source"}]}
(OUT/"ZONE_EQUIPMENT_BASELINES.json").write_text(json.dumps(equipment,ensure_ascii=False,indent=2)+"\n")

inputs = ["CURRENT.md", "docs/tasks/S4.md", "agents/game/AGENTS.md", "docs/spec/14-zone.md", "docs/spec/18-balance.md", "work/s4-staged/ZonePopulation/HANDOFF.md", "work/s4-staged/ZonePopulation/integration.patch", "work/s4-staged/ZonePopulation/integration-targets.json", "work/s4-staged/ZoneMechanics/HANDOFF.md", "work/s4-staged/ZoneMechanics/catalog-additions.json", "work/s4-staged/ZoneMechanics/integration.patch", "work/s4-staged/ZoneMechanics/source/Assets/DevGame/S1/Runtime/S4ZoneArtifactRules.cs", "work/s4-staged/ZoneMechanics/source/Assets/DevGame/S1/Runtime/S4ZoneSimulation.cs", "work/s4-staged/ZoneMechanics/source/Assets/DevGame/S1/Runtime/S4ZoneState.cs", "work/s4-staged/ZoneMechanics/source/Assets/DevGame/S1/Server/S4ZoneServerBridge.cs", "work/s4-staged/ZoneMechanics/source/Assets/DevGame/S1/Server/S4ZoneTransactions.cs", "work/s4-staged/ZoneMechanics/proposed/Assets/DevGame/S1/Runtime/S1InventoryValidation.cs", "work/s4-staged/ZoneMechanics/proposed/Assets/DevGame/S1/Runtime/S2Rules.cs", "apps/unity/DevGame/Assets/DevGame/S1/Server/S3EventsServer.cs", "apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3Character.cs", "apps/unity/DevGame/Assets/DevGame/S1/Runtime/S2Life.cs", "apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3Storage.cs"] + list(targets)
inputs.append("apps/unity/DevGame/Assets/DevGame/S1/Server/S3CommandsServer.cs")
manifest = {
    "schema":"devgame-s4-catalog-merge-v1", "date_moscow":"2026-11-07", "write_scope":"work/s4-staged/CatalogMerge",
    "status":{"written":True,"applied_to_active":False,"compiled":False,"tested":False,"game_verified":False,"independent_review":False},
    "parent_patch_sha256":sha((ROOT/"work/s4-staged/ZonePopulation/integration.patch").read_bytes()),
    "main":main,"zone_factory_followup":additional,"zone_equipment_followup":equipment,
    "preserved_abi":"byte template, byte slot, Guid UID; ExpeditionState format6/S2Corpse format3/S2ItemView unchanged",
    "input_sha256":[{"path":p,"sha256":sha((ROOT/p).read_bytes())} for p in inputs],
    "output_sha256":[{"path":str(p.relative_to(ROOT)),"sha256":sha(p.read_bytes())} for p in sorted(OUT.rglob("*")) if p.is_file() and p.name!="MANIFEST.json"],
}
(OUT/"MANIFEST.json").write_text(json.dumps(manifest, ensure_ascii=False, indent=2)+"\n")
print(json.dumps({"status":"source_authored_only","main_targets":len(main["targets"]),"factory_followup_targets":len(additional["targets"]),"patch_sha256":sha((OUT/"integration.patch").read_bytes())}))
