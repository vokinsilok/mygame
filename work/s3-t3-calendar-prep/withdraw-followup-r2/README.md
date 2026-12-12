# R2 — только оставшиеся withdraw4/6

**SOURCE-READY к адресному review; НЕ ЗАПУСКАЛОСЬ.** Первым шагом склонированы alreadygenerated04/06+index; `original/` сохраняет их исходные bytes. Старые failed artifacts/data/active source не менялись. Collect/replay/новыйop-deny и полностью выполненные rent/funding/quotes/fees **не повторяются**. Исходные900 macro и independent600 остаются FAIL; это только отдельные remaining withdrawal cases.

Actor4 failed seq4 ещё до Enter/Deposit/Withdraw: actual(-9.300001,3.02187,6),481accepted/0rejected, затемcontrol expiry; beforeview/core прошёл. При этой roof pose server `enter.can=false/S3_DISTANCE`. **Entrance productionRadius=3**, неauction3.5:3Ddistance≈3.102>3. DirectEnter из старого view не разрешён.

Изменён только обычный entrance target: faction(−8.5,6), personal(−4.5,6),walking/tolerance.15/прежний25с deadline. Добавлены bounded origin snapshots,2с landing wait, actualY≤.6/life0/bloodsame, затем **свежий** readonly `entry-permission` view с реальным `enter.can=true` перед прежним Enter. Неизвестный origin/нет permission — fail-closed. Ни fake proximity/HP reset/QA teleport, ни обхода проверки Enter нет. Authoritative Enter сам выполняет обычный игровой переход в интерьер.

Source origin actor4 стоит на S2partition top3; короткий выход к−8.5 уводит от края на пол≈.32 (drop≈2.70м). В проверенном production `PrototypeAvatar.MoveExtended` только gravity+CC.Move; формулы/порога landing damage в этом path нет, `IPrototypeVitals.Advance` получает delta/moving/sprint, не высоту. Это не объявлено actual fall PASS: перед Enter обязательны фактические landing/life/blood/permission guards; typedafter Health проверяет root. Actor6 actualпослеrent(−5.3,.32,6), новый stance — существующий обычный подход. Cupboard walk/все business UUID/args/timeouts/expectations оставлены прежними.

Fresh root postpartial exports уже подтверждают: обаwallet0/17базовых UID, обе комнатыDebt0 иPaidUntil1794134840/1794134843, оба cupboardUID quantity6 ещё в containers и отсутствуют в actor inventories. Они упакованы в `preflight-04/06.json`; existing generic GuardedNative adapter сохраняет exact12UID fields, включая Water wirecharge=water_ml и отдельныйwater_ml. Два новые item UID после выдачи — ожидаемое добавление, не новый seed. `source-evidence.json` содержит exact authSHA/полные stable storage requests/границы source proof.

## Root — после source verdict

Установить только новый private пакет (CreateNew; существующее не перезаписывается), сверив SHA:

```sh
python3 -B - <<'PY'
import hashlib, json, shutil
from pathlib import Path
root = Path('/Users/vokinsilok/DevGame')
src = root / 'work/s3-t3-calendar-prep/withdraw-followup-r2'
manifest = json.loads((src/'manifest.json').read_text())
for name, expected in manifest['files'].items():
    assert hashlib.sha256((src/name).read_bytes()).hexdigest() == expected
for name, expected in manifest['source_bindings'].items():
    assert hashlib.sha256((root/name).read_bytes()).hexdigest() == expected
out = root / 'work/s3-t3-stand/stands/t3-calendar-r2/private/calendar-withdraw-followup-r2-v1'
out.mkdir(mode=0o700)
for name in ('04-expired-cupboard-withdraw.json','06-expired-cupboard-withdraw.json','index.json','preflight-04.json','preflight-06.json'):
    shutil.copy2(src/name, out/name)
print('Private withdraw-only packet installed; no native/SQL invoked')
PY
```

Затем только2 original withdraw routes через уже reviewed generic child API existing newmode. Wrapper повторяет прежние150с work+≤30с cleanup≤180с на клиента; no original900guard bypass/claim. При отказе4 actor6 автоматически не запускается:

```sh
python3 -B - <<'PY'
import json, os, re, signal, subprocess, sys
from pathlib import Path
root = Path('/Users/vokinsilok/DevGame')
packet = root/'work/s3-t3-calendar-prep/withdraw-followup-r2'
m = json.loads((packet/'manifest.json').read_text())
private = root/'work/s3-t3-stand/stands/t3-calendar-r2/private/calendar-withdraw-followup-r2-v1'
helper = root/'work/s3-t3-calendar-prep/independent-business-r2/independent-business.py'
client = root/'apps/unity/DevGame/Builds/S1/macos/DevGameS1.app/Contents/MacOS/DevGameS3'
env = {k:v for k,v in os.environ.items() if not k.startswith(('DEVGAME_','PG','ASPNETCORE_'))}
for ordinal in (4,6):
    command = [sys.executable,str(helper),'--execute','--native-child','--run','t3-calendar-r2',
        '--client',str(client),'--client-sha256',m['client_sha256'],
        '--runtime',str(root/m['runtime']),'--runtime-sha256',m['runtime_sha256'],
        '--index',str(private/'index.json'),'--route',f'{ordinal:02}-expired-cupboard-withdraw.json',
        '--preflight',str(private/f'preflight-{ordinal:02}.json')]
    with (private/f'child-{ordinal:02}.log').open('x') as log:
        os.chmod(log.name,0o600)
        child = subprocess.Popen(command,cwd=root,env=env,stdout=log,stderr=subprocess.STDOUT,start_new_session=True)
        try:
            child.wait(timeout=150)
        except subprocess.TimeoutExpired:
            child.send_signal(signal.SIGTERM)
            try: child.wait(timeout=30)
            except subprocess.TimeoutExpired:
                os.killpg(child.pid,signal.SIGKILL); child.wait()
                raise SystemExit('WITHDRAW_CHILD_CLEANUP_DEADLINE; evidence retained')
    assert child.returncode == 0, f'WITHDRAW_{ordinal}_FAILED; stop, do not rerun completed cases'
    matches = re.findall(r'/Users/vokinsilok/DevGame/work/s3-t3-stand/stands/t3-calendar-r2/private/native-[0-9a-f]{32}/summary.json',(private/f'child-{ordinal:02}.log').read_text())
    assert len(matches) == 1
    result = json.loads(Path(matches[0]).read_text())
    assert result['ordinal'] == ordinal and result['route_complete'] is True and not result['failure']
    assert result['client']['lease_cleanup_confirmed'] is True and result['client']['native_exit_code'] == 0
    assert not result.get('cleanup_incomplete') and not result['client'].get('cleanup_error') and not result['client'].get('logout_error')
    print(f'Withdraw actor{ordinal} native complete; typedafter still required: '+matches[0])
PY
```

Runtime/client/source bindings взяты из current frozen manifest. При новом controller/runtime или state drift отказывает; не подменять старые snapshots/UUID для passed. Native stage blood/state checks не заменяют typed durable Health/body/UID checks.

## Typedafter root

Снять fresh readonly inspect-world и touched actor0..7 captures после clean native; использовать существующие `CalendarRun.check_rent_storage(final,expired=False,empty=True)` и его final wallet/UID census assertions, не исполнять execute/generated повторно. Проверить:

- Оба cupboard container пусты; old Withdraw operationIDs763958bf…/23bd5e72… выдали **те же** UID2c13ec2f…/04777fc8… quantity6 ровно раз; expired-deposit ошибка содержит «только для изъятия», исходный Metal UID/quantity не ушёл.
- RoomsDebt0/PaidUntil exact1794134840/843, treasury0, funds/quotes/fee owner уже подтверждённого segment неизменны. Wallet4/6 остаётся0, остальные final wallets — исходные CalendarRun assertions по seed/actual fundingTotal.
- Same persisted body/publicId/Health,17baseUID fullfields + ровно1withdrawUID на каждого; native/wire Water charge сверять сwater_ml, typed charge_seconds отдельно. Origin/skills/XP не меняются этими storage actions; подтвердить actual typedafter, не native claim.
- Custody union touched8 + allstoragecontainers + pendingauctiontrees уникален; other42 не объявляются прочитанными. Stable receipts/fingerprints/operation counts иno duplicate custody root читает readonly adapter.

Source-only AST/JSON provenance подготовлена; новый fall/stance/Enter/withdraw/typedafter не проверялись агентом. Никакого fullcalendar/T3GO из этого пакета.
