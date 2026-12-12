#!/usr/bin/env python3
"""Один принадлежащий Root Play Mode probe; normal UPM, без login/DB/gameplay."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import time

ROOT = Path('/Users/vokinsilok/DevGame')
HERE = ROOT / 'work/s4-integration/navigation-play72'
PROJECT = ROOT / 'apps/unity/DevGame'
UNITY = Path('/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app/Contents/MacOS/Unity')
METHOD = 'DevGame.S4.Editor.S4StartupNavigationProbe72.Run'
SETTINGS = ('ProjectSettings/EditorBuildSettings.asset', 'ProjectSettings/EditorSettings.asset')


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def create_json(path, value):
    with path.open('x') as output:
        json.dump(value, output, indent=2, ensure_ascii=False)
        output.write('\n')


def command_for(pid):
    read = subprocess.run(['ps', '-p', str(pid), '-o', 'command='], capture_output=True, text=True, timeout=5)
    return read.stdout.strip() if read.returncode == 0 else ''


def own_command(command):
    return command.startswith(str(UNITY) + ' ') and ('-projectPath ' + str(PROJECT)) in command and ('-executeMethod ' + METHOD) in command


def stop_owned(child):
    """Только ещё живой дочерний PID с точной командой этого probe."""
    if child.poll() is not None:
        return
    if not own_command(command_for(child.pid)):
        raise RuntimeError('OWNED_PID_COMMAND_CHANGED_REFUSE_SIGNAL')
    child.terminate()
    try:
        child.wait(timeout=15)
    except subprocess.TimeoutExpired:
        if not own_command(command_for(child.pid)):
            raise RuntimeError('OWNED_PID_COMMAND_CHANGED_REFUSE_KILL')
        child.kill()
        child.wait(timeout=15)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('mode', choices=('negative', 'positive'))
    parser.add_argument('run_name', help='Новый каталог результата, например actual-001; прежний результат не заменяется')
    parser.add_argument('--deadline', type=int, default=600)
    args = parser.parse_args()
    if not re.fullmatch(r'[a-zA-Z0-9][a-zA-Z0-9_-]{0,63}', args.run_name) or not 60 <= args.deadline <= 600:
        parser.error('run_name должен быть простым именем, deadline — 60..600 секунд')
    output = HERE / args.run_name
    output.mkdir()  # create-only; даже прежний FAIL не перезаписывается.
    baseline = json.loads((HERE / 'preimages/INPUTS.json').read_text())
    pins = {row['path']: row['sha256'] for row in baseline['inputs']}
    pins.update(json.loads((ROOT / 'work/s4-integration/protected-before-first-import.json').read_text()))
    released = json.loads((HERE / 'PINS.json').read_text())
    for row in released['targets']:
        pins[row['target']] = row['afterSHA256']
    # Frozen inputs/meta/package declarations are exact pins, never refreshed to make a run pass.
    pins.update(released['guardedInputs'])

    def changes():
        return [path for path, sha in pins.items() if not (ROOT / path).is_file() or digest(ROOT / path) != sha]

    child = None
    settings = {}
    started = time.monotonic()
    result = {'scope': 'FOCUSED_PLAY_NAVIGATION_ONLY_NOT_GAME_PASS', 'run': args.run_name, 'mode': args.mode, 'command': [], 'pid': None,
              'normal_upm': True, 'timed_out': False, 'exit_code': None, 'error': None, 'settings_restore': [], 'input_changes': []}
    try:
        if not UNITY.is_file():
            raise RuntimeError('UNITY6000_3_27F1_NOT_FOUND')
        changed = changes()
        if changed:
            raise RuntimeError('INPUT_BEFORE_CHANGED:' + ','.join(changed))
        # Refuse a second Editor on this exact project. Never stop somebody else's process.
        process_list = subprocess.run(['ps', '-axo', 'pid=,command='], check=True, capture_output=True, text=True, timeout=5).stdout
        busy = [line.strip() for line in process_list.splitlines() if str(UNITY) in line and '-projectPath ' + str(PROJECT) in line]
        if busy:
            raise RuntimeError('PROJECT_EDITOR_ALREADY_RUNNING')
        for path in SETTINGS:
            content = (PROJECT / path).read_bytes()
            settings[path] = content
            with (output / (Path(path).name + '.driver.before.bytes')).open('xb') as saved:
                saved.write(content)
        create_json(output / 'INPUTS.json', {'pins': pins, 'settings': {path: hashlib.sha256(value).hexdigest() for path, value in settings.items()}})
        command = [str(UNITY), '-batchmode', '-nographics', '-projectPath', str(PROJECT), '-buildTarget', 'osxuniversal',
                   '-executeMethod', METHOD, '--s4-world', '-logFile', str(output / 'editor.log')]
        result['command'] = command
        environment = {key: value for key, value in os.environ.items() if not key.startswith(('DEVGAME_', 'UNITY_'))}
        environment['DEVGAME_S4_NAVIGATION_PROBE72_OUTPUT'] = str(output)
        environment['DEVGAME_S4_NAVIGATION_PROBE72_MODE'] = args.mode
        # Normal UPM remains enabled; package files and dependency pins are checked after exit.
        with (output / 'console.log').open('xb') as console:
            child = subprocess.Popen(command, stdout=console, stderr=subprocess.STDOUT, env=environment)
            result['pid'] = child.pid
            create_json(output / 'OWNED.json', {'pid': child.pid, 'command': command, 'started_unix': time.time(), 'deadline_seconds': args.deadline})
            print(json.dumps({'state': 'RUNNING', 'pid': child.pid, 'output': str(output)}, ensure_ascii=False), flush=True)
            try:
                result['exit_code'] = child.wait(timeout=max(1, args.deadline - 45 - (time.monotonic() - started)))
            except subprocess.TimeoutExpired:
                result['timed_out'] = True
                stop_owned(child)
                result['exit_code'] = child.returncode
                raise RuntimeError('OWNED_EDITOR_DEADLINE')
        if result['exit_code'] != 0:
            raise RuntimeError('EDITOR_NONZERO_EXIT:' + str(result['exit_code']))
        if not (output / 'PROOF.json').is_file() or (output / 'FAIL.json').exists():
            raise RuntimeError('FOCUSED_PROOF_MISSING_OR_FAILED')
        proof = json.loads((output / 'PROOF.json').read_text())
        checks = ('RuntimeStart', 'NetworkNotListening', 'Initialized', 'PropsInitiallyInactive', 'LeasesReleased',
                  'ShutdownComplete', 'SettingsRestored', 'InputsExact')
        outcome = (proof.get('ExpectedNegative') is True and proof.get('PropsRead') is False
                   and proof.get('NavigationSucceeded') is False and proof.get('ExpectedGuardLogCount') == 1
                   and proof.get('SurfaceFailure') == 'S4_WORLD_PROP_STATIC_COLLISION_DUPLICATE' and bool(proof.get('FailureScenePath'))) if args.mode == 'negative' else (
                   proof.get('NavigationSucceeded') is True and proof.get('DensValidated') is True and proof.get('PropsRead') is True
                   and proof.get('DenCount') == 16 and proof.get('ProfileCount') == 16 and proof.get('PathCount', 0) > 0
                   and not proof.get('SurfaceFailure') and not proof.get('FailureScenePath'))
        if (proof.get('Phase') != 'FOCUSED_PLAY_NAVIGATION_PROOF_NOT_GAME_PASS' or proof.get('Mode') != args.mode
                or proof.get('Error') or not outcome or proof.get('ResidentAtShutdown') != 0 or proof.get('PinsAtTaskEnd') != 0 or proof.get('PinsAtShutdown') != 0
                or any(proof.get(key) is not True for key in checks)):
            raise RuntimeError('INCOMPLETE_FOCUSED_NAVIGATION_PROOF')
    except BaseException as error:
        result['error'] = type(error).__name__ + ':' + str(error)
    finally:
        if child is not None and child.poll() is None:
            try:
                stop_owned(child)
                result['exit_code'] = child.returncode
            except Exception as error:
                result['error'] = (result['error'] or '') + '; STOP:' + str(error)
        # An alive Editor may still own settings: fail and leave preimages for explicit recovery.
        safe_restore = child is None or child.poll() is not None
        if safe_restore:
            for path, content in settings.items():
                target = PROJECT / path
                before = digest(target) if target.is_file() else None
                expected = hashlib.sha256(content).hexdigest()
                try:
                    if before != expected:
                        target.write_bytes(content)
                    if digest(target) != expected:
                        raise RuntimeError('RAW_SETTINGS_RESTORE_HASH')
                    result['settings_restore'].append({'path': path, 'before_restore': before, 'after': expected, 'rewritten': before != expected})
                except Exception as error:
                    result['error'] = (result['error'] or '') + '; RESTORE:' + path + ':' + str(error)
        else:
            result['error'] = (result['error'] or '') + '; SETTINGS_RECOVERY_REQUIRED_OWN_EDITOR_STILL_ALIVE'
        try:
            result['input_changes'] = changes()
            if result['input_changes']:
                result['error'] = (result['error'] or '') + '; INPUT_AFTER_CHANGED'
        except Exception as error:
            result['error'] = (result['error'] or '') + '; INPUT_RECHECK:' + str(error)
        result['elapsed_seconds'] = time.monotonic() - started
        result['protected_inputs_exact'] = not result['input_changes']
        result['settings_restored_exact'] = safe_restore and len(result['settings_restore']) == len(settings)
        ok = result['error'] is None and not result['timed_out'] and result['exit_code'] == 0 and result['protected_inputs_exact'] and result['settings_restored_exact']
        result['result'] = 'FOCUSED_PLAY_PROOF' if ok else 'FAIL'
        create_json(output / ('DRIVER-PROOF.json' if ok else 'DRIVER-FAIL.json'), result)
        print(json.dumps(result, ensure_ascii=False), flush=True)
    return 0 if ok else 1


if __name__ == '__main__':
    sys.exit(main())
