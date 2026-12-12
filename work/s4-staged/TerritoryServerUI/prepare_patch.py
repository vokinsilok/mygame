#!/usr/bin/env python3
"""Формирование source-only sequential diff; не применяет его к active и не запускает проверки."""
from pathlib import Path
import difflib
import hashlib
import json
import re
import uuid

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
PARENT = ROOT / "work/s4-staged/WorldIntegration"
BASE = "apps/unity/DevGame/Assets/DevGame/S1/"


def sha(data):
    return hashlib.sha256(data).hexdigest()


def read(path):
    return (ROOT / path).read_bytes()


def replace_once(source, old, new):
    if source.count(old) != 1:
        raise ValueError("Неоднозначный source anchor: " + old[:96])
    return source.replace(old, new, 1)


def parent_outputs():
    """Восстанавливает предложенный parent текст только в памяти по pinned baseline."""
    manifest = json.loads((PARENT / "PATCH_BASELINES.json").read_text())
    patch = (PARENT / "integration.patch").read_text().splitlines(keepends=True)
    results = {}
    index = 0
    while index < len(patch):
        if not patch[index].startswith("--- a/"):
            index += 1
            continue
        name = patch[index][6:].strip()
        index += 2
        original = read(name)
        if sha(original) != manifest["targets"][name]["sha256"]:
            raise ValueError("Изменился immutable parent baseline: " + name)
        lines = original.decode().splitlines(keepends=True)
        output, cursor = [], 0
        while index < len(patch) and not patch[index].startswith("--- a/"):
            header = re.match(r"@@ -(\d+)(?:,(\d+))? \+(\d+)(?:,(\d+))? @@", patch[index])
            if not header:
                raise ValueError("Недопустимый parent hunk")
            start = int(header[1]) - 1
            output.extend(lines[cursor:start])
            cursor = start
            index += 1
            while index < len(patch) and not patch[index].startswith(("@@ ", "--- a/")):
                marker, text = patch[index][:1], patch[index][1:]
                if marker in (" ", "-"):
                    if cursor >= len(lines) or lines[cursor] != text:
                        raise ValueError("Parent source anchor изменился: " + name)
                    cursor += 1
                if marker in (" ", "+"):
                    output.append(text)
                elif marker not in ("-", "\\"):
                    raise ValueError("Недопустимая parent diff строка")
                index += 1
        output.extend(lines[cursor:])
        proposed = "".join(output).encode()
        if sha(proposed) != manifest["targets"][name]["proposed_sha256"]:
            raise ValueError("Parent proposed SHA не совпал: " + name)
        results[name] = proposed.decode()
    return results


def main():
    parents = parent_outputs()
    before, after = {}, {}
    for filename in ("Server/S1Dedicated.cs", "Server/S3WorldServer.cs", "Server/S3ProjectionServer.cs"):
        name = BASE + filename
        before[name] = parents[name]
    name = BASE + "Server/S4TerritoryServer.cs"
    before[name] = (PARENT / "source/Assets/DevGame/S1/Server/S4TerritoryServer.cs").read_text()
    after.update(before)

    name = BASE + "Server/S1Dedicated.cs"
    text = replace_once(after[name], "            public int S4HistoryOffset,S4ScheduleOffset,S4RewardsOffset;",
        "            public int S4HistoryOffset,S4ScheduleOffset,S4RewardsOffset,S4AllianceOffset;\n            public string S4SelectedBattle=\"\",S4AllianceQuery=\"\";")
    text = replace_once(text, "if(s.Closing)return;SampleS4TerritoryBoundary();var closingJob=", "if(s.Closing)return;ClearS4MenuSession(s);SampleS4TerritoryBoundary();var closingJob=")
    text = replace_once(text, "        void OnDestroy()\n        {\n            stopping = true;", "        void OnDestroy()\n        {\n            stopping = true;ClearS4MenuConfirmations();")
    after[name] = text

    name = BASE + "Server/S3ProjectionServer.cs"
    after[name] = replace_once(after[name], '                reply["territory"]=ProjectS4Territories(actor);\n', "")

    name = BASE + "Server/S4TerritoryServer.cs"
    text = replace_once(after[name], '            if(!action.StartsWith("territory-",StringComparison.Ordinal))return false;\n            var command=',
        '            if(!action.StartsWith("territory-",StringComparison.Ordinal))return false;\n            args=PrepareS4MenuArgs(work,action,args);\n            var command=')
    # Каждый existing Apply/boundary читает тот же профиль, что цена и readonly admission.
    text = text.replace("new S4TerritorySettings()", "S4MenuSettings(work.Realm)")
    start = text.index("        static void BindS4TerritoryView(Session actor,JObject args)\n")
    end = text.index("\n        }", start) + len("\n        }")
    text = text[:start] + "        static void BindS4TerritoryView(Session actor,JObject args)=>BindS4MenuView(actor,args);" + text[end:]
    after[name] = text

    name = BASE + "Server/S3WorldServer.cs"
    text = replace_once(after[name], "            public S4TerritoryContext S4Context;", "            public S4TerritoryContext S4Context;\n            public bool S4MenuDurableAcknowledged;\n            public WorldTransactionResult S4MenuDurableResult;")
    text = replace_once(text, '                try{reader.ReadValueSafe(out string json);if(json==null||json.Length>12000)return;var request=JObject.Parse(json);',
        '                JObject request=null;Guid operation=Guid.Empty;\n                try{reader.ReadValueSafe(out string json);if(json==null||json.Length>12000)return;request=JObject.Parse(json);')
    text = replace_once(text, '!Guid.TryParse((string)request["operation"],out var operation)', '!Guid.TryParse((string)request["operation"],out operation)')
    text = replace_once(text, 'if(s3Queued>=64){SendS3(session,new JObject{["operation"]=operation.ToString("D"),["error"]="Мир занят. Повторите действие"});return;}',
        'if(s3Queued>=64){SendS3(session,S4MenuQueueReply(session,operation,request,"Мир занят. Повторите действие"));return;}')
    text = replace_once(text, '                }catch(Exception){SendS3(session,new JObject{["error"]="Недопустимая команда"});}',
        '''                }catch(Exception){
                    if(operation!=Guid.Empty&&IsS4MenuCommand((string)request?["action"]))
                    {try{SendS3(session,S4MenuQueueReply(session,operation,request,"Операция не подтверждена. Повторите с тем же идентификатором"));}catch(Exception){}}
                    else SendS3(session,new JObject{["error"]="Недопустимая команда"});}''')
    text = replace_once(text, 'if(action=="territory-view"){BindS4TerritoryView(actor,S3Args(request));SendS3(actor,ProjectS3(actor,operation));return;}',
        'if(action=="territory-view"){BindS4TerritoryView(actor,S3Args(request));SendS3(actor,ProjectS4MenuPage(actor,operation));return;}\n                if(IsS4MenuCommand(action)){await RunS4MenuCommand(actor,operation,request);return;}')
    text = replace_once(text, '            var result=await CommitWorldDurableAsync(request,lifetime.Token);',
        '            var result=await CommitWorldDurableAsync(request,lifetime.Token);\n            work.S4MenuDurableAcknowledged=true; // До публикации/presentation/Complete: durable ACK уже получен.\n            work.S4MenuDurableResult=result;')
    text = replace_once(text, '''            SanitizeS3CommunicationReply(session,message);
            message["server"]=serverId;string json=message.ToString(Formatting.None);int size=Encoding.UTF8.GetByteCount(json)*2+32;
            if(size>512000){Debug.LogWarning("S3_PROJECTION_LIMIT");return;}''', '''            JObject s4Terminal=message["territoryCommand"] is JObject?S4MenuTerminalOnly(message):null;
            try{SanitizeS3CommunicationReply(session,message);}
            catch(Exception) when(s4Terminal!=null){message=s4Terminal;}
            message["server"]=serverId;string json;
            try{json=message.ToString(Formatting.None);}
            catch(Exception) when(s4Terminal!=null){message=s4Terminal;json=message.ToString(Formatting.None);}
            int size=Encoding.UTF8.GetByteCount(json)*2+32;
            if(size>512000){
                if(s4Terminal==null){Debug.LogWarning("S3_PROJECTION_LIMIT");return;}
                message=s4Terminal;json=message.ToString(Formatting.None);size=Encoding.UTF8.GetByteCount(json)*2+32;
            }''')
    after[name] = text

    diff = "".join("".join(difflib.unified_diff(before[name].splitlines(keepends=True), after[name].splitlines(keepends=True),
        fromfile="a/"+name, tofile="b/"+name)) for name in sorted(before))
    (HERE / "integration.patch").write_text(diff)
    targets = [{"path": name, "baseline_sha256": sha(before[name].encode()), "proposed_sha256": sha(after[name].encode())} for name in sorted(before)]
    compose = {"parent": "WorldIntegration", "targets": targets}
    (HERE / "COMPOSE_BASELINES.json").write_text(json.dumps(compose, ensure_ascii=False, indent=2)+"\n")
    (HERE / "PATCH_BASELINES.json").write_text(json.dumps({"format": "devgame-s4-territory-server-ui-sequential-v1", "applied": False,
        "parent": "WorldIntegration", "parent_patch_sha256": sha((PARENT / "integration.patch").read_bytes()),
        "targets": {row["path"]: {"sha256": row["baseline_sha256"], "proposed_sha256": row["proposed_sha256"]} for row in targets}}, ensure_ascii=False, indent=2)+"\n")

    for source in sorted((HERE / "source").rglob("*.cs")):
        metadata = source.with_name(source.name+".meta")
        if not metadata.exists():
            guid = uuid.uuid5(uuid.NAMESPACE_URL, "devgame-s4-territory-server-ui-v1:"+str(source.relative_to(HERE / "source"))).hex
            metadata.write_text("fileFormatVersion: 2\nguid: "+guid+"\n")

    input_names = ["work/s4-staged/TerritoryUI/PROJECTION_ADDITIONS.md", "work/s4-staged/TerritoryUI/HANDOFF.md",
        "work/s4-staged/WorldIntegration/HANDOFF.md", "work/s4-staged/WorldIntegration/integration.patch", "work/s4-staged/WorldIntegration/PATCH_BASELINES.json",
        "work/s4-staged/WorldIntegration/source/Assets/DevGame/S1/Server/S4TerritoryServer.cs",
        "work/s4-staged/WorldIntegration/source/Assets/DevGame/S1/Server/S4TerritoryServicesServer.cs",
        "work/s4-staged/Territories/source/Assets/DevGame/S1/Runtime/S4Territories.cs",
        "work/s4-staged/Territories/source/Assets/DevGame/S1/Runtime/S4TerritoryRules.cs",
        "work/s4-staged/Territories/source/Assets/DevGame/S1/Runtime/S4TerritoryRewards.cs",
        "work/s4-staged/Vehicles/source/Assets/DevGame/S1/Runtime/S4VehicleRules.cs"]
    output_files = sorted(p for p in HERE.rglob("*") if p.is_file() and p.name not in ("MANIFEST.json", "CHECKPOINT.md"))
    manifest = {"format": "devgame-s4-territory-server-ui-v1.1", "contract": "TERRITORY_UI_1 v1.1", "mode": "source-only",
        "written": True, "compiled": False, "tested": False, "game_verified": False, "independent_review": False, "applied": False,
        "parent": "WorldIntegration proposed output", "composition": "COMPOSE_BASELINES.json",
        "inputs": {name: sha(read(name)) for name in input_names},
        "immutable_admission_sha256": sha((HERE / "source/Assets/DevGame/S1/Runtime/S4TerritoryAdmission.cs").read_bytes()),
        "copy_mapping": {str(p.relative_to(HERE)): "apps/unity/DevGame/"+str(p.relative_to(HERE / "source")) for p in output_files if p.is_relative_to(HERE / "source")},
        "outputs": {str(p.relative_to(HERE)): sha(p.read_bytes()) for p in output_files}}
    (HERE / "MANIFEST.json").write_text(json.dumps(manifest, ensure_ascii=False, indent=2)+"\n")
    print(json.dumps({"prepared": True, "active_writes": False, "patch_sha256": sha(diff.encode()), "targets": len(targets), "source_files": len(list((HERE / "source").rglob("*.cs")))}, ensure_ascii=False))


if __name__ == "__main__":
    main()
