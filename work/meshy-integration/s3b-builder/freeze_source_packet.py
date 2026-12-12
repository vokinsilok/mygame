from pathlib import Path
import datetime
import difflib
import hashlib
import json
import re
import shutil
import subprocess

ROOT = Path('/Users/vokinsilok/DevGame')
CLONE = ROOT / 'work/meshy-integration/PreviewProject'
WORK = ROOT / 'work/meshy-integration/s3b-builder'
OUT = ROOT / 'tools/art-sample/meshy-import/unity-s3b'
PREFIX = 'apps/unity/DevGame/'


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def read(path):
    return json.loads(path.read_text())


def write(path, value):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n')


def copy(source, target):
    target.parent.mkdir(parents=True, exist_ok=True)
    shutil.copy2(source, target)
    assert sha(source) == sha(target), target


now = datetime.datetime.now(datetime.timezone.utc).isoformat()
protected = read(WORK / 'PROTECTED_BEFORE_FINALIZE_SHA256.json')
player = 'Assets/DevGame/S1/Prefabs/S1Player.prefab'
assert [p for p, s in protected.items() if sha(CLONE / p) != s] == [player]
old = (WORK / 'S1Player-BEFORE.prefab').read_text()
new = (CLONE / player).read_text()
old_profile = '  profile: {fileID: 11400000, guid: 50a5c1f378e874d1bb94a236fc0544d0, type: 2}'
new_profile = '  profile: {fileID: 11400000, guid: 9c01f01c59a0d464dbd57c7832e32667, type: 2}'
assert old.count(old_profile) == 1 and old.replace(old_profile, new_profile) == new

# These fields are documentation, not a new execution or routing mechanism.
config = read(CLONE / 'MESHY_S3B_BUILD.json')
config['phase'] = 'S3B source frozen after actual isolated Unity import, fit and Editor previews; no client build/game acceptance'
for garment in config['garments']:
    garment['calibrationStatus'] = 'Actual bind-pose body and source anchors calibrated; FIT07 front/back/side bind/idle/run Editor contacts reviewed for further game viewing'
for equipment in config['equipment']:
    equipment['fitStatus'] = 'Actual existing attachment offsets retained; child GeometryPose calibrated and reviewed in Editor contacts; game verification pending'
write(CLONE / 'MESHY_S3B_BUILD.json', config)

helper_names = ['S3BMeshSkinTransfer', 'S3BPresentationBuilder', 'S3BSubsetCompactor', 'S3BContacts',
                'S3MeshyPreviewBuilder', 'S3MeshySceneContractAudit', 'S3MeshyMedkitHeldBuilder',
                'S3MeshyFpArmsBuilder', 'S3MeshyPoseFit', 'S3MeshyFpPosePreview']
for name in helper_names:
    copy(CLONE / f'Assets/DevGame/S1/Editor/{name}.cs', OUT / f'Editor/{name}.cs')
for name in ['MESHY_S3B_BUILD', 'MESHY_S3B_STATIC_IMPORT', 'MESHY_S3B_PMK4_STATIC',
             'MESHY_S3B_LATE_STATIC_IMPORT', 'MESHY_FP_POSE', 'MESHY_MEDKIT_HELD']:
    copy(CLONE / f'{name}.json', OUT / f'config/{name}.json')
for source, dest in [
    ('Assets/DevGame/S3/Content/Meshy/S3B/Shaders/S3BClearVisor.shader', 'Shaders/S3BClearVisor.shader'),
    ('Assets/DevGame/S3/Content/Meshy/Shaders/MeshyDoubleSidedStandard.shader', 'Shaders/MeshyDoubleSidedStandard.shader')]:
    copy(CLONE / source, OUT / dest)

inputs = read(OUT / 'SOURCE_INPUTS.json')
inputs.pop('lateFieldTrousers', None)
late_path = ROOT / 'work/meshy-import/s3b-late-field-trousers/UNITY-IMPORT-READY.json'
late = read(late_path)
inputs['sources'] = [s for s in inputs['sources'] if s['assetId'] != 'field_trousers-v4']
inputs['sources'].append({'assetId': 'field_trousers-v4', 'sourceRaw': late['source'],
                         'sourcePrepared': str(late_path.relative_to(ROOT)),
                         'fbxSHA256': late['fbxSHA256'], 'sourceTemplateMapping': [],
                         'purpose': 'Только display; не замена Pants5/ratnik_trousers'})
inputs['existingBodySources'] = []
for source in ['Assets/DevGame/VisualSlice/Content/ModelPorting/OwnerKolyaRunV1/RunSample.prefab',
               'Assets/DevGame/VisualSlice/Content/ModelPorting/OwnerKolyaRunV1/OwnerKolyaRun.fbx',
               'Assets/DevGame/V01/CharacterNetworkSlice/FirstServerMaleR3.asset']:
    path = CLONE / source
    if path.is_file():
        inputs['existingBodySources'].append({'path': source, 'sha256': sha(path)})
inputs['sourceFreeze'] = {'count': 13, 'previousR4Unchanged': ['ak74m-v1', 'crate-v1', 'medical_pouch-welded-v1'],
                         'newS3BCount': 10, 'additionalPendingSourcesExcluded': True}
inputs['createdUtc'] = now
write(OUT / 'SOURCE_INPUTS.json', inputs)

# Keep exact production provenance available after work-directory cleanup.
for source in inputs['sources']:
    record_path = source.get('sourcePrepared') or source.get('handoff')
    if record_path:
        source_file = ROOT / record_path
        copy(source_file, OUT / f'provenance/{source["assetId"]}-{source_file.name}')
for path in ['work/meshy-integration/s3b-routing/staged/MANIFEST.json',
             'work/meshy-integration/s3b-routing/face-forward-staged/MANIFEST.json',
             'work/meshy-integration/s3b-routing/corpse-default-staged/MANIFEST.json']:
    p = ROOT / path
    copy(p, OUT / f'provenance/runtime-{p.parent.name}-MANIFEST.json')

promotion = []
conflicts = []


def payload(source, target, before, group):
    after = sha(source)
    dest = OUT / 'payload' / target
    copy(source, dest)
    active = ROOT / target
    observed = sha(active) if active.is_file() else None
    conflict = observed != before
    if conflict:
        conflicts.append(target)
    promotion.append({'target': target, 'source': str(dest.relative_to(ROOT)),
                      'operation': 'add' if before is None else 'modify',
                      'beforeSHA256': before, 'afterSHA256': after,
                      'observedActiveSHA256': observed, 'requiresManualMerge': conflict,
                      'bytes': source.stat().st_size, 'group': group})


asset_root = CLONE / 'Assets/DevGame/S3/Content/Meshy/S3B'
for path in sorted([asset_root.with_suffix('.meta')] + [p for p in asset_root.rglob('*') if p.is_file()]):
    relative = path.relative_to(CLONE).as_posix()
    # Icon framing diagnostics stay in evidence, not imported runtime content.
    if '/Generated/Icons/' in relative or relative.endswith('/Generated/Icons.meta'):
        continue
    payload(path, PREFIX + relative, None, 'new-s3b-assets')
for relative in ['Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity', 'Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity.meta']:
    payload(CLONE / relative, PREFIX + relative, None, 'derived-scene')
payload(CLONE / player, PREFIX + player, sha(WORK / 'S1Player-BEFORE.prefab'), 'player-profile-only')
for template in ['Torso', 'Pants', 'Boots', 'ArmorVest', 'Helmet']:
    relative = f'Assets/Resources/DevGameItems/{template}.png'
    payload(CLONE / relative, PREFIX + relative, sha(ROOT / PREFIX / relative), 'resource-icon-preserve-meta')

runtime_manifests = ['work/meshy-integration/s3b-routing/staged/MANIFEST.json',
                     'work/meshy-integration/s3b-routing/face-forward-staged/MANIFEST.json',
                     'work/meshy-integration/s3b-routing/corpse-default-staged/MANIFEST.json']
for manifest in runtime_manifests:
    for entry in read(ROOT / manifest)['files']:
        target = entry['target']
        source = CLONE / target[len(PREFIX):] if target.startswith(PREFIX) else CLONE / 'LocalPackages' / target[len('packages/'):]
        assert sha(source) == entry['afterSHA256'], target
        payload(source, target, entry['beforeSHA256'], 'reviewed-runtime-overlay')

guid_targets = {}
for entry in promotion:
    if entry['target'].endswith('.meta'):
        match = re.search(r'^guid: ([a-f0-9]{32})$', (ROOT / entry['source']).read_text(), re.M)
        if match:
            assert match[1] not in guid_targets, (match[1], guid_targets.get(match[1]), entry['target'])
            guid_targets[match[1]] = entry['target']

evidence_names = ['CONTACTSHEET.png', 'NECK-FRONT.png', 'NECK-SIDE.png', 'DISPLAY_COUNTER.png',
                  'SHAPE.json', 'SCENE_CONTRACT.json', 'SUBSET_VERTEX_RETENTION.json',
                  'STATIC_IMPORT.json', 'LATE_FIELD_STATIC_IMPORT.json', 'PMK4_UNITY_AREA_DIAGNOSTIC.json',
                  'MeshyJacket-TRANSFER.json', 'MeshyTrousers-TRANSFER.json', 'MeshyBoots-TRANSFER.json']
for name in evidence_names:
    copy(CLONE / f'MeshyPreviewEvidence/S3B/{name}', OUT / f'evidence/{name}')
for name in ['PMK4_FBX_POLYGON_DIAGNOSTIC.json', 'PMK4_FBX_DEGENERATE_DIAGNOSTIC.json']:
    copy(WORK / name, OUT / f'evidence/{name}')
copy(WORK / 'UNITY-LATE-COMPACT-FINAL-CONTRACT.log', OUT / 'evidence/UNITY-LATE-COMPACT-FINAL-CONTRACT.log')
for template in ['Torso', 'Pants', 'Boots', 'ArmorVest', 'Helmet']:
    copy(CLONE / f'Assets/Resources/DevGameItems/{template}.png', OUT / f'evidence/icons/{template}.png')

ps = subprocess.run(['ps', '-axo', 'pid=,comm=,args='], capture_output=True, text=True, check=True).stdout
live = [line[:300] for line in ps.splitlines() if any(token in line for token in
        ['/Unity.app/Contents/MacOS/Unity', '/Blender.app/Contents/MacOS/Blender', '/DevGameS3.app/Contents/MacOS/'])]
assert not live, live
verification = {'createdUtc': now, 'originalScenesAndMetaUnchanged': True,
                'r4SourceSceneAndMetaUnchanged': True, 'playerOnlyProfileLineChanged': True,
                'playerPrefabGUID': 'e44795bf1f0894c8e84348d8ab007c20',
                'derivedProfileGUID': '9c01f01c59a0d464dbd57c7832e32667',
                'unchangedProtectedFiles': {path: value for path, value in protected.items() if path != player},
                'activeWrites': [], 'rootSharedPackageWrites': [], 'clonePackageIsolation': True,
                'liveUnityBlenderNativeProcesses': live, 'sourcePromotionConflicts': conflicts,
                'payloadUniqueMetaGUIDs': len(guid_targets)}
write(OUT / 'evidence/PROTECTION.json', verification)
manifest = {'id': 'MESHY-S3B-SOURCE-FREEZE-13', 'createdUtc': now,
            'sourceProject': str(CLONE), 'status': 'source-ready-not-game-verified' if not conflicts else 'source-ready-with-preimage-conflicts',
            'sceneForCanonicalClientAndServer': 'Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity',
            'files': promotion, 'fileCount': len(promotion), 'bytes': sum(e['bytes'] for e in promotion),
            'applyPolicy': 'Сначала проверить ВСЕ beforeSHA256/отсутствие new targets; при несовпадении остановиться. Затем копировать только files с сохранением bytes/meta. Никакого автоматического apply в этом пакете.',
            'preserveForeignChanges': True, 'activeWrites': [], 'requiresManualMerge': conflicts,
            'doNotOverlay': ['Packages', 'ProjectSettings', 'LocalPackages', 'Assets/DefaultNetworkPrefabs.asset',
                             'Assets/DevGame/S1/Editor', 'source/original scenes', 'R2/R3/R4 apps/reports',
                             'all existing PNG.meta', 'temporary S3ServerGeometryReadback/helper/receipts'],
            'inGameVerified': False, 'ownerAccepted': False, 'appBuilt': False}
write(OUT / 'PROMOTION.json', manifest)
print(json.dumps({'fileCount': len(promotion), 'bytes': manifest['bytes'], 'promotionSHA256': sha(OUT / 'PROMOTION.json'),
                  'conflicts': conflicts, 'processes': len(live)}, ensure_ascii=False))
