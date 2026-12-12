"""Static staged artifact assembly only. No imports/execution of game helpers or tests."""
from pathlib import Path
import ast
import difflib
import hashlib
import json
import re

BASE = Path(__file__).resolve().parent
ROOT = BASE.parents[2]
HELPER = 'apps/unity/DevGame/Assets/DevGame/S3/Verification/S3GameplayProbe.cs'


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def enum(path, name):
    body = re.search(r'\benum\s+' + name + r'(?:\s*:\s*\w+)?\s*\{([^}]+)\}', path.read_text())[1]
    values, next_value = {}, 0
    for member in body.split(','):
        match = re.fullmatch(r'\s*([A-Za-z_]\w*)\s*(?:=\s*(-?\d+))?\s*', member)
        assert match, 'Enum changed; inspect wire explicitly'
        next_value = int(match[2]) if match[2] is not None else next_value
        values[match[1]] = next_value
        next_value += 1
    return values


active = json.loads((BASE / 'active-before-sha256.json').read_text())
assert all(sha(ROOT / name) == value for name, value in active.items()), 'Active preimage changed; rebase staged sources before applying'
runner = BASE / 'after/tools/s3/provenance-route.py'
tree = ast.parse(runner.read_text(), filename=str(runner))
constants = {node.targets[0].id: node.value for node in tree.body
             if isinstance(node, ast.Assign) and len(node.targets) == 1 and isinstance(node.targets[0], ast.Name)}
wire = enum(ROOT / 'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S2ItemView.cs', 'S2Action')
assert ast.literal_eval(constants['S2_ACTION_WIRE']) == {name: wire[name] for name in ('Gather', 'CraftBandage')}
items = enum(ROOT / 'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Inventory.cs', 'S1ItemTemplate')
assert {name: items[name] for name in ('Cloth', 'Metal', 'Bandage', 'Food')} == {'Cloth': 17, 'Metal': 19, 'Bandage': 11, 'Food': 9}
game = (ROOT / 'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Game.cs').read_text()
assert ast.literal_eval(constants['NGO_PROTOCOL']) == 204 == int(re.search(r'ProtocolVersion\s*=\s*(\d+)', game)[1])
survival = (ROOT / 'apps/unity/DevGame/Assets/DevGame/S1/Server/S2SurvivalServer.cs').read_text()
ack_source = (ROOT / 'apps/unity/DevGame/Assets/DevGame/S1/Server/S3ActionAckServer.cs').read_text()
ack_filter = re.search(r'bool\s+S3UiItemAction\([^)]*\)\s*=>\s*([^;]+);', ack_source)
ack_available = ack_filter is not None and all('S2Action.' + name in ack_filter[1] for name in ('Gather','CraftBandage'))
positions = re.search(r'GatherPositions\s*=\s*\{([^}]+)\}', survival)[1]
vectors = [tuple(float(x.strip().removesuffix('f')) for x in xyz.split(','))
           for xyz in re.findall(r'new Vector3\(([^)]+)\)', positions)]
sources = ast.literal_eval(constants['SOURCES'])
assert len(vectors) == 5 and all(tuple(sources[i][k] for k in ('x','y','z')) == vectors[i] for i in (0,1))
assert 'new Vector3(-4,.03f,8)' in (ROOT / 'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S2WorldLayout.cs').read_text()
before, after = (BASE / 'before' / HELPER).read_text(), (BASE / 'after' / HELPER).read_text()
weapon = lambda text: text[text.index('            if(kind=="weapon-action")'):text.index('            if(kind=="item-action")')]
assert weapon(before) == weapon(after), 'Existing weapon/fire helper must stay unchanged'
assert '"Gather","CraftBandage"' in after and 'player.Request(itemAction,item,target:sourceTarget,operation:operation)' in after
assert 'PRODUCTION_FRESH_OWNER_TRANSITION_MISSING' in after and 'CRAFT_REPLAY_NO_FRESH_ACK_WITHIN_5S' in after

patch, manifest = [], {}
for path in sorted((BASE / 'after').rglob('*')):
    if not path.is_file():
        continue
    name = str(path.relative_to(BASE / 'after')); old = BASE / 'before' / name
    text = old.read_text() if old.exists() else ''
    patch.extend(difflib.unified_diff(text.splitlines(keepends=True), path.read_text().splitlines(keepends=True),
                  fromfile='a/' + name if old.exists() else '/dev/null', tofile='b/' + name))
    manifest[name] = {'before_sha256': sha(old) if old.exists() else None, 'after_sha256': sha(path)}
(BASE / 'staged.patch').write_text(''.join(patch))
(BASE / 'beforeSHA.txt').write_text(''.join(value + '  ' + name + '\n' for name, value in sorted(active.items())) +
                                  '# tools/s3/provenance-route.py must not exist.\n')
dependencies = [HELPER, 'tools/s3/economic-route.py', 'tools/s3/gameplay-probe.py', 'tools/s3/isolated-world.py',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3Progress.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3Character.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S2WorldLayout.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S2Rules.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S2Vitals.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S2ItemView.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Inventory.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Player.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Game.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Server/S2SurvivalServer.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Server/S3ActionAckServer.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Server/S3EventsServer.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Server/S3HistoryServer.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Server/S3CommandsServer.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Server/S3ProjectionServer.cs',
    'docs/spec/08-quests-progression.md', 'docs/tasks/S3.md']
(BASE / 'source-sha256.json').write_text(json.dumps({name: sha(ROOT / name) for name in dependencies}, indent=2) + '\n')
result = {'mode': 'STAGED ONLY, not applied or executed', 'patch_sha256': sha(BASE / 'staged.patch'), 'files': manifest,
    'python_ast': 'parsed runner without import', 'ngoprotocol': 204, 's2_action_wire': {name: wire[name] for name in ('Gather','CraftBandage')},
    'source_indices': sources, 'original_weapon_fire_helper_identical': True, 'active_preimage_matches': True,
    'server_progress_rule_changes': False, 'compile_runs': 0, 'runtime_runs': 0, 'test_runs': 0,
    'production_first_gather_craft_ack_ready': ack_available,
    'blocker_first_gather_craft': 'Current S3UiItemAction allows only Hands/Equip/Use; writer+reviewed production change required BEFORE any native/Gather stock consumption. Runner rejects setup before native until whitelist and reviewed source SHA match.',
    'blocker_for_complete_craft_replay': 'StartSurvivalCraft prior receipt may prove reservation only, not completion, and returns without fresh LastAction ACK. Completion semantics need writer/reviewer; explicit bounded gap, never old-NV PASS.',
    'typed_readback_pending': 'production receipts/events/provenance/XP after own native cleanup, root only', 't3_go': False}
(BASE / 'manifest.json').write_text(json.dumps(result, ensure_ascii=False, indent=2) + '\n')
print(json.dumps({'patch_sha256': result['patch_sha256'], 'files': len(manifest), 'AST': 'parsed',
                  'active_unchanged': True, 'runtime_compile_tests': 'NOT RUN'}, indent=2))
