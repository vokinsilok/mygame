"""Assemble staged sources and inspect AST only; never import/run game helpers."""
from pathlib import Path
import ast
import datetime
import difflib
import hashlib
import json
import re

BASE = Path(__file__).resolve().parent
ROOT = BASE.parents[2]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def save(name, value):
    (BASE / name).write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n')


active = json.loads((BASE / 'active-before-sha256.json').read_text())
integration = json.loads((BASE / 'integration-base-sha256.json').read_text())
product = ROOT / 'work/s3-m700/review-fixes/staged.patch'
assert sha(product) == '44a42776d5d8bd4988c31ecfac0a8c32c1c8761251fcf8540a26d569a08ca929'
unchanged = {name: sha(ROOT / name) == value for name, value in active.items()}
assert all(unchanged.values()), 'Active preimage changed; inspect and rebase staged sources before assembly'

# Inspect the real NGO204 wire contract without importing the runner or any game code.
enum_path = ROOT / 'apps/unity/DevGame/Assets/DevGame/S1/Runtime/ZoneExpedition.cs'
enum_body = re.search(r'\benum\s+ExpeditionAction\s*\{([^}]+)\}', enum_path.read_text()).group(1)
wire, next_value = {}, 0
for member in enum_body.split(','):
    match = re.fullmatch(r'\s*([A-Za-z_]\w*)\s*(?:=\s*(-?\d+))?\s*', member)
    assert match, 'ExpeditionAction layout changed; inspect wire mapping explicitly'
    next_value = int(match[2]) if match[2] is not None else next_value
    wire[match[1]] = next_value
    next_value += 1
runner_tree = ast.parse((BASE / 'after/tools/s3/weapon-fault-route.py').read_text())
constants = {node.targets[0].id: node.value for node in runner_tree.body
             if isinstance(node, ast.Assign) and len(node.targets) == 1 and isinstance(node.targets[0], ast.Name)}
named_wire = ast.literal_eval(constants['WEAPON_ACTION_WIRE'])
assert named_wire == {name: wire[name] for name in ('Fire', 'OpenBolt', 'CloseBolt', 'LoadFixedRound')}
assert wire['AimWeapon'] == 11 and 11 not in named_wire.values()
protocol = ast.literal_eval(constants['NGO_PROTOCOL'])
game_path = ROOT / 'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Game.cs'
assert protocol == 204 == int(re.search(r'\bProtocolVersion\s*=\s*(\d+)', game_path.read_text())[1])
wire_contract = {'protocol': protocol, 'weapon_action_wire': named_wire, 'AimWeapon11_excluded': True,
                 'enum_source_sha256': sha(enum_path), 'protocol_source_sha256': sha(game_path)}

files, patch = {}, []
for after in sorted((BASE / 'after').rglob('*')):
    if not after.is_file():
        continue
    relative = after.relative_to(BASE / 'after')
    before, name = BASE / 'before' / relative, str(relative)
    assert not before.exists() or sha(before) == integration[name]
    text = before.read_text() if before.exists() else ''
    files[name] = {'before_sha256': sha(before) if before.exists() else None,
                   'after_sha256': sha(after), 'new': not before.exists()}
    patch.extend(difflib.unified_diff(text.splitlines(keepends=True), after.read_text().splitlines(keepends=True),
                  fromfile='a/' + name if before.exists() else '/dev/null', tofile='b/' + name))
(BASE / 'staged.patch').write_text(''.join(patch))
(BASE / 'beforeSHA.txt').write_text('# Preconditions AFTER M700 product v2; new files must be absent.\n' +
                                  ''.join(value + '  ' + name + '\n' for name, value in sorted(integration.items())))

asts = {}
for path in sorted((BASE / 'after/tools/s3').glob('*.py')):
    tree = ast.parse(path.read_text(), filename=str(path))
    asts[str(path.relative_to(BASE / 'after'))] = {'parsed': True, 'ast_sha256':
        hashlib.sha256(ast.dump(tree, include_attributes=False).encode()).hexdigest()}

dependencies = [
    'CURRENT.md', 'docs/tasks/S3.md', 'agents/README.md', 'agents/verification/AGENTS.md',
    'docs/slices/S3/T3-REVIEW.md', 'tools/s3/economic-route.py', 'tools/s3/isolated-world.py',
    'packages/com.devgame.world/Runtime/Server/WorldTransaction.cs',
    'packages/com.devgame.world/Runtime/Server/PostgreSqlWorldTransactions.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1InventoryWeapons.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S2CombatRules.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/ZoneExpedition.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Game.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Server/S3HistoryServer.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Server/S3InventoryProjectionServer.cs',
    'tests/s3/ScenarioFixture/Program.cs',
]
save('source-dependencies-sha256.json', {name: sha(ROOT / name) for name in dependencies})
save('manifest.json', {
    'mode': 'staged-only-not-applied', 'created_utc': datetime.datetime.now(datetime.timezone.utc).isoformat(),
    'task': 'S3 T3 targeted R5/R6 native fault preparation',
    'product_dependency': {'patch': str(product.relative_to(ROOT)), 'sha256': sha(product), 'apply_first': True},
    'patch_sha256': sha(BASE / 'staged.patch'), 'files': files,
    'wire_contract': wire_contract,
    'ack_evidence': 'fresh server trace / owner NV match / observed owner NV change recorded separately; same F does not claim new owner transport',
    'active_preimages_unchanged': unchanged, 'compilation': 'NOT RUN', 'runtime': 'NOT RUN',
    'tests': 'NOT RUN', 't3_go': False,
})
save('staged-inspection.json', {
    'mode': 'AST and source inspection only; no helper imports, compilation, tests, Unity, services, network or game execution',
    'python_ast': asts, 'active_five_preimages_unchanged': all(unchanged.values()),
    'product_patch_hash_matches': True,
    'wire_contract': wire_contract,
    'dedicated_qa_base_is_product_v2_after': sha(BASE / 'before/apps/unity/DevGame/Assets/DevGame/S1/Server/S1Dedicated.cs') ==
        'b75b6fb044939444f74d00a46868fd948bfb173d798c6c79e6cc4bd125abbd33',
    'source_inspection': {
        'fault_placement': 'After real awaited CommitWorldAsync success, inside original uncertainty retry; immutable request/store API unchanged',
        'fire_guard': 'actor4 launcher plan; world/run/purpose/local CLI+env Development SYNTHETIC; typed Fire receipt + M700 Closed/Spent + fire event; !Replayed; once',
        'ack_guard': 'target L LoadFixedRound, actual first commit, success, once; fresh exact trace plus matching NV on replay; before/after NV distinguish actual owner transition',
        'ack_precision': 'same F: fresh_server_ack_trace=true, owner_nv_matches=true, owner_nv_changed=false, transport_transition_observed=false; L after suppression must observe owner transition',
        'launch': 'immediately after real rounds.Add; source_operation exact operation',
        'existing_fire_helper': 'original fire block unchanged',
        'normal_world': 'default off, no remote switch, default server excluded',
        'transport': 'existing private stdout capture; no Docker bind/user changes; only trace rows forwarded into own private native IPC',
        'limits': '4096 rows,512 intents,8192bytes/trace,32MiB incremental scan,128MiB initial log,1200s overall/30s command/35s cleanup reserve',
        'data_path': 'normal intents only; no seed/reset/reseed/DB writes; cleanup own ordinal4 native+lease only',
    },
    'world_log_inspection': {
        'observed_log_modes': ['0600', '0600'], 'observed_parent_modes': ['0700', '0700'],
        'observed_regular_current_uid_single_link': True, 'observed_sizes_bytes': [4267609, 587496],
        'read_transport': 'EOF incremental; nontrace lines discarded, never printed/stored by collector',
    },
    'not_verified': [
        'C# compilation', 'native/helper/controller coherence', 'real store uncertainty/replay',
        'projectile launch/ammo/NV/ACK outcomes', 'typed persistent readback after cleanup',
        'disconnect-before-preDispatchGuard barrier', 'disconnect-after-accepted-commit barrier',
        'delayed lookup pending cancellation race', 'process crash/in-flight projectile',
        'actual target impact', 'load/recovery/soak/Windows',
    ],
    'commands_executed': [
        'python3 work/s3-t3-economy/fault-probe-staged/assemble.py: ast.parse only, no source imports',
        'hashlib: five current active preimages, integration base, product v2 patch',
        'narrow source reading and staged diff inspection; patch not applied',
    ],
    'test_runs': 0, 'compile_runs': 0, 'native_runs': 0, 't3_go': False,
})
print(json.dumps({'patch_sha256': sha(BASE / 'staged.patch'), 'files': len(files),
                  'python_asts': len(asts), 'active_preimages_unchanged': all(unchanged.values()),
                  'compilation_runtime': 'NOT RUN'}, indent=2))
