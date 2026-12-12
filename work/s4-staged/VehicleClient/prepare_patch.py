"""Подготовка source-only предложения из неизменного source03; active не меняется."""
from pathlib import Path
import difflib
import hashlib
import json
import uuid

ROOT = Path(__file__).resolve().parents[3]
HERE = Path(__file__).resolve().parent
BASE = ROOT / "work/s4-staged/composed/source-03/source-overlay"

def sha(data):
    return hashlib.sha256(data).hexdigest()

def replace_once(source, before, after):
    if source.count(before) != 1:
        raise RuntimeError("Контекст интеграции Source03 не уникален")
    return source.replace(before, after, 1)

changes = []
def proposal(path, replacements):
    source = BASE / path
    # Отсутствующие в source03 overlay файлы наследуют неизменную базу репозитория.
    if not source.exists():
        source = ROOT / path
    raw = source.read_bytes()
    if path.endswith("/S3Hud.cs") and sha(raw) != "82111810f73bbde1ef823d5b32b0b8a7eeee02270260288bcf13ebde0b8b9f4a":
        raise RuntimeError("Унаследованная база source03 S3Hud изменилась; требуется явная композиция")
    text = raw.decode("utf-8")
    for before, after in replacements:
        text = replace_once(text, before, after)
    proposed = text.encode("utf-8")
    changes.append((path, raw, proposed))

proposal("apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Game.cs", [
    ("        string s3ServerId,s3AdmissionScope;", "        string s3ServerId,s3AdmissionScope;\n        // Только чтение выданного admission: клиент не выбирает world/session/body.\n        public string S3ClientServerId => s3ServerId ?? \"\";\n        public string S3ClientAdmissionScope => s3AdmissionScope ?? \"\";"),
    ("            if (local == null || !local.Avatar.Ready.Value) return;\n            Vector3 p = local.transform.position;", "            if (local == null || !local.Avatar.Ready.Value) return;\n            if (GetComponent<DevGame.S3.Presentation.S4VehicleClientBridge>()?.TryInteract() == true) return;\n            Vector3 p = local.transform.position;")
])
proposal("apps/unity/DevGame/Assets/DevGame/S1/Runtime/S4VehicleReplica.cs", [
    ("        public bool ReplicaStale { get; private set; }", "        public bool ReplicaStale { get; private set; }\n        // Только число мест авторского rig; без private bindings и прав.\n        public int ClientSeatCount => seats.Length;")
])
proposal("apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3Hud.cs", [
    ("        public void Request(string action,JObject args,Guid? operation=null)",
     "        // Отмена только своего local retry; уже принятая миром операция не откатывается.\n        // Mandatory warning deliveries и pending другого экрана сохраняются.\n        public void CancelRequest(Guid exactOperation)\n        {\n            if (exactOperation != Guid.Empty && pending != null && pending.Operation == exactOperation) pending = null;\n        }\n        public void Request(string action,JObject args,Guid? operation=null)")
])
proposal("apps/unity/DevGame/Assets/DevGame/S3/Presentation/S3GameplayPresentationAdapter.cs", [
    ("        S4TerritoryPresentationBridge territoryBridge;", "        S4TerritoryPresentationBridge territoryBridge;\n        S4VehicleClientBridge vehicleBridge;"),
    ("bool HasModal => initialized && (gameplay.HasModal || commerce.IsOpen || (territoryBridge?.IsOpen ?? false));", "bool HasModal => initialized && (gameplay.HasModal || commerce.IsOpen || (territoryBridge?.IsOpen ?? false) || (vehicleBridge?.IsOpen ?? false));"),
    ("                territoryBridge.Initialize(game, territoryView);", "                territoryBridge.Initialize(game, territoryView);\n                vehicleBridge = gameObject.AddComponent<S4VehicleClientBridge>();\n                vehicleBridge.Initialize(game, (RectTransform)canvasRoot.transform, font);\n                vehicleBridge.ModalChanged += ModalChanged;"),
    ("            territoryBridge?.Close();", "            territoryBridge?.Close();\n            vehicleBridge?.Close();"),
    ("            if (transport != null) transport.ResponseReceived -= ResponseReceived;\n            if (canvasRoot != null) Destroy(canvasRoot);", "            if (transport != null) transport.ResponseReceived -= ResponseReceived;\n            if (vehicleBridge != null) { vehicleBridge.ModalChanged -= ModalChanged; vehicleBridge.enabled = false; Destroy(vehicleBridge); }\n            if (canvasRoot != null) Destroy(canvasRoot);")
])

patch = "".join("".join(difflib.unified_diff(before.decode().splitlines(True), after.decode().splitlines(True),
              fromfile="a/" + path, tofile="b/" + path)) for path, before, after in changes)
(HERE / "integration.patch").write_text(patch, encoding="utf-8")
(HERE / "COMPOSE_BASELINES.json").write_text(json.dumps({"parent": "S4_SOURCE_03", "applied": False,
    "targets": [{"path": p, "baseline_sha256": sha(a), "proposed_sha256": sha(b)} for p, a, b in changes]}, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

mapping = {}
for source in sorted((HERE / "source").rglob("*.cs")):
    relative = source.relative_to(HERE).as_posix()
    target = "apps/unity/DevGame/" + source.relative_to(HERE / "source").as_posix()
    meta = source.with_suffix(source.suffix + ".meta")
    if not meta.exists():
        guid = uuid.uuid5(uuid.NAMESPACE_URL, "devgame-s4-vehicle-client/" + target).hex
        meta.write_text("fileFormatVersion: 2\nguid: " + guid + "\nMonoImporter:\n  externalObjects: {}\n  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n", encoding="utf-8")
    mapping[relative] = target
    mapping[relative + ".meta"] = target + ".meta"

manifest = {"format": "devgame-s4-vehicle-client-v1", "parent": "S4_SOURCE_03", "contract": "VCS1",
    "mode": "source-only", "active_applied": False, "written": True, "compiled": False, "tested": False,
    "unity_imported": False, "game_verified": False, "independent_review": False,
    "copy_mapping": mapping,
    "inputs": {(BASE / p if (BASE / p).exists() else ROOT / p).relative_to(ROOT).as_posix(): sha(a) for p, a, _ in changes},
    "server_contract_sha256": sha((HERE / "SERVER_ADDITIONS.md").read_bytes()),
    "outputs": {p.relative_to(HERE).as_posix(): sha(p.read_bytes()) for p in sorted(HERE.rglob("*"))
                if p.is_file() and p.name != "MANIFEST.json"}}
(HERE / "MANIFEST.json").write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
print("Подготовлен source-only VehicleClient: 2 новых C#, 4 адресных patch targets; active не менялся.")
