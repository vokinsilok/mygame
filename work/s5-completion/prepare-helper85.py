from pathlib import Path
import hashlib,json
R=Path('/Users/vokinsilok/DevGame');p=R/'work/s5-completion/gameplay-probe84c.py';s=p.read_text();marker="        if step['kind'] in {'vehicle-input', 'vehicle-stop', 'stop'}:";i=s.index(marker);add="""        if 'delay_after' in step:
            delay = step['delay_after']
            if (step['kind'] != 'request' or step.get('action') != 'spawn-select' or not isinstance(delay, dict)
                    or set(delay) != {'step', 'seconds'} or delay['step'] not in identifiers
                    or type(delay['seconds']) not in (int, float) or not 180 <= delay['seconds'] <= 300):
                raise ValueError('RESPAWN_DELAY_FIELDS')
""";s=s[:i]+add+s[i:];a="    isolated.private_directory(directory)\n    started = time.monotonic()";b="    isolated.private_directory(directory)\n    print('S4 native evidence: ' + str(directory), flush=True)\n    started = time.monotonic()";assert s.count(a)==1;s=s.replace(a,b)
a="""        for number, raw in enumerate(steps, 1):
            step_started = time.monotonic()
            step = resolve(raw, results)
""";b="""        for number, raw in enumerate(steps, 1):
            step = resolve(raw, results)
            if 'delay_after' in step:
                delay = step['delay_after']
                observed = results.get(delay['step']) or {}
                stamp = observed.get('unix_seconds')
                if (observed.get('owner_public_id') != owner or observed.get('life') != 2
                        or type(stamp) not in (int, float) or not math.isfinite(stamp)
                        or not 0 <= time.time() - stamp <= 600):
                    raise ValueError('RESPAWN_DELAY_REQUIRES_OWN_OBSERVED_DEATH')
                eligible = stamp + delay['seconds']
                while time.time() < eligible:
                    remaining = eligible - time.time()
                    if remaining <= .05:
                        break
                    seconds = min(28, remaining)
                    if time.monotonic() + seconds + 2 >= deadline:
                        raise ValueError('RESPAWN_DELAY_EXCEEDS_SESSION')
                    wire_sequence += 1
                    held = await command(wire_sequence, {'kind': 'wait', 'seconds': seconds}, seconds + 2)
                    if held.get('status') != 'wait_complete' or held.get('owner_public_id') != owner:
                        raise ValueError('RESPAWN_WAIT_FAILED')
                    sealed_wait = directory / f'observed-{wire_sequence:04}.json'
                    if sealed_wait.exists():
                        raise ValueError('OBSERVED_WAIT_ALREADY_EXISTS')
                    write_private(sealed_wait, redact(held))
                    summary.setdefault('pre_step_waits', []).append({'before': step['id'], 'seconds': seconds,
                        'evidence': sealed_wait.name, 'observed_sha256': hashlib.sha256(sealed_wait.read_bytes()).hexdigest()})
            step_started = time.monotonic()
""";assert s.count(a)==1;s=s.replace(a,b).replace("'aim_target', 'aim_from'}}","'aim_target', 'aim_from', 'delay_after'}}")
a="            entry['passed'] = True\n    except Exception as error:";b="            entry['passed'] = True\n            print('S4 native step: ' + step['id'] + ' ' + entry['evidence'], flush=True)\n    except Exception as error:";assert s.count(a)==1;s=s.replace(a,b);n=R/'work/s5-completion/gameplay-probe85.py';assert not n.exists();compile(s,str(n),'exec');n.write_text(s);D=R/'work/s5-completion/active-integration85';(D/'QA-HELPER.json').write_text(json.dumps({'sourceBeforeSha256':hashlib.sha256(p.read_bytes()).hexdigest(),'sourceAfterSha256':hashlib.sha256(n.read_bytes()).hexdigest(),'scope':'sealed actual observations, progress path+step messages, calendar wait >=180sec only from same-owner observed dead snapshot before spawn-select; ordinary wait commands <=28sec maintain native session, no clock/state writes or server bypass','runtimeVerified':False},indent=2)+'\n');print('helper85 prepared with real observed-death delay and workflow progress')
