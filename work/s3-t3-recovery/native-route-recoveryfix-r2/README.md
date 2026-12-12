# T3 — native replay actor8 после backup/restore

**SOURCE-READY к review, runtime НЕ ВЫПОЛНЯЛСЯ.** Только15шаговый JSON и план сравнения, без нового runner/framework. Исполнитель не запускал native/apps/tests/SQL/PG/сервисы/dump/restore и не менял active source или старые данные.

Вход — authentic thin8 `followup8-37add8892e9f462faac0cd2aa8627e6d` и warm8 `warm8-89b3c35176bd4522b797d8e4d5355569`. PublicId `DG-73e5b8ea724d6440661fc04fab013932`, деньги10401,22 UID; прежняя Cloth UID `219fcc70-9da1-2290-f180-112e33aa38d0` quantity2. Workshop `3a460d1a-0674-867c-2e0e-256cd4b2c52d` уже завершён. Повторять Gather/Submit/новый Complete/craft/reward/выдачу вещей нельзя.

`route.template.json` намеренно не запускается напрямую: sentinel `run_id` требует привязки к настоящему **новому** recovery namespace. Прежний native guard не меняется: common5280/world7977, canonical stand. Default recovery5380/8077 сюда не подходит; нужен approved `restore --reuse-source-ports` и остановленный source.

## Что делает маршрут

Обычный continue сохранённого тела→bounded1с ожидания owner/avatar→закрытие меню→snapshot/view текущего состояния. Затем только уже пройденные actualthin service poses(0,2.4)→(0,5.2)→(−1.5,6), walking/tolerance.15, с меню close перед каждым move. Это нужно потому, что actual warmfinal view при pose(−.055,.03,2.065) помечает trader near=false. Новых предполагаемых путей/teleport нет. `nearServices` требует настоящего trader near=true.

Один `quest-complete` повторяет **исходную** operation `8f649b83-0524-519c-8096-7222f4b96f89` и args `{"run":"3a460d1a-0674-867c-2e0e-256cd4b2c52d"}`. Требуются response.replayed=true/error пустой/тот же publicId/10401/done quest/no rewards. Fresh view и snapshot после replay сверяют те же деньги/22 native UID поля/level/skills. BodyInstanceId и GeneralXP native не предоставляет; они не объявляются наблюдёнными.

`authentic-inputs.json` содержит SHA всех входов. Operation взята из настоящего response step0022; step0023 уже подтверждает тот же saved replay. **Raw outgoing IPC JSON отдельно не сохранился.** Exact action/args восстановлены из authentic linked workshop и runtime-pinned `tools/s3/provenance-route.py:252`: `request('quest-complete', {'run': run}, ..., operation=op)`. Actual thin source before/after имеют тот же SHA `f7812be1…`; `followup8.py:207` передал именно linked run. Это source-linked reconstruction, не выдуманный raw request capture. Если требуется исключительно raw outbound capture, это оставшийся evidence gap; менять operation нельзя.

## Команда root после фактического восстановления

До runtime root выполняет `backup-restore.py compare`: global equality с frozen source проверяется **до** heartbeat/login. Recovery `up` удерживает source lock; source одновременно не запускать. После READY выбрать фактическое имя нового recovery-run; пример ниже ожидает `t3-recovery-native-r2`. Все команды этого раздела **здесь не выполнялись**.

Привязка — только чтение новых private config/аутентичных SHA и запись нового private route0600, без запуска игрового кода:

```sh
export S3_RECOVERY_RUN=t3-recovery-native-r2
python3 -B - <<'PY'
import hashlib, json, os, re, stat
from pathlib import Path
root = Path('/Users/vokinsilok/DevGame')
packet = root / 'work/s3-t3-recovery/native-route-recoveryfix-r2'
name = os.environ['S3_RECOVERY_RUN']
assert re.fullmatch(r't3-recovery-[a-z0-9][a-z0-9-]{0,35}', name)
stand = root / 'work/s3-t3-stand/stands' / name
config = stand / 'private/config.json'
assert not any(p.is_symlink() for p in (config, *config.parents))
info = config.stat()
assert stat.S_ISREG(info.st_mode) and stat.S_IMODE(info.st_mode) == 0o600 and info.st_uid == os.getuid()
values = json.loads(config.read_text())
assert values['purpose'] == 'devgame-s3-qa-v1' and values['recovery_purpose'] == 'devgame-s3-recovery-v1'
assert values['root'] == str(root) and values['run'] == name and values['ready'] is True
assert values['source_run'] == 't3-r1' and values['source_run_id'] == 'a41a03de27c14e63abf94e4d750808a8'
assert values['reuse_source_ports'] is True and (values['common_port'], values['world_port']) == (5280, 7977)
assert re.fullmatch(r'[0-9a-f]{32}', values['run_id']) and values['run_id'] != values['source_run_id']
assert values['server'] == '157bec0d-ed45-49be-9d32-196f3fa8b555'
manifest = json.loads((packet / 'manifest.json').read_text())
for path, expected in manifest['packet_files'].items():
    assert hashlib.sha256((packet / path).read_bytes()).hexdigest() == expected
inputs = json.loads((packet / 'authentic-inputs.json').read_text())
for path, expected in inputs['files'].items():
    assert hashlib.sha256((root / path).read_bytes()).hexdigest() == expected
client = root / 'apps/unity/DevGame/Builds/S1/macos/DevGameS1.app/Contents/MacOS/DevGameS3'
assert hashlib.sha256(client.read_bytes()).hexdigest() == '6e6f59b2afc26e504aebee435e6c1251f21fc270ad7eba3f5c6ddab6cebee792'
route = json.loads((packet / 'route.template.json').read_text())
route['run_id'] = values['run_id']
path = stand / 'private/recovery-actor8-route.json'
fd = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
with os.fdopen(fd, 'w') as stream:
    json.dump(route, stream, ensure_ascii=False, indent=2)
    stream.write('\n')
print('Recovery actor8 route bound; no native launch')
PY
```

После привязки и в разрешённом runtime окне root:

```sh
python3 -B /Users/vokinsilok/DevGame/tools/s3/gameplay-probe.py \
  --run "$S3_RECOVERY_RUN" --ordinal 8 \
  --client /Users/vokinsilok/DevGame/apps/unity/DevGame/Builds/S1/macos/DevGameS1.app/Contents/MacOS/DevGameS3 \
  --route "/Users/vokinsilok/DevGame/work/s3-t3-stand/stands/$S3_RECOVERY_RUN/private/recovery-actor8-route.json" \
  --seconds 120 --headless \
  --expected-owner DG-73e5b8ea724d6440661fc04fab013932
```

Native должен завершиться route_complete=true/exit0/lease cleanup; ошибки не обходить сменой operation/ожиданий. Команда не содержит credentials. Replay old request не заменяется operation, автоматически вычисленной из нового run_id.

## Сравнение и непроверенное

`comparison-plan.json`: root использует actual reviewed typed R7 baseline перед frozen backup; после restore до boot — exact50/doc7/all digests; после native — bounded durable wallet10401,22 exact UID fields, persisted body/publicId, GeneralXP/skills, done workshop/no secondreward и прежние C2/C3 cancelled/no completion. Native IDs/level не заменяют эти поля. После ordinary movement pose законно меняется; физиология/heartbeat/lease таблицы не обязаны совпадать с frozen dump целиком, различия фиксируются, данные не стираются.

Нет actual restored run_id/нового capture/native результата на момент подготовки. Запуск/рестарт/recovery/DB equality/replay после восстановления/BodyInstanceId/XP/Windows/load/soak/T3 GO **не проверены**. Здесь только JSON provenance/schema review и файловые SHA, без выполнения тестов или приложений.

Адресная привязка r2: изменён только authentic source pin backup-restore.py5444…→reviewed e050… (marker-schema IF NOT EXISTS). Шаблон маршрута и остальные authentic inputs неизменны. Исходный r1 partial сохраняется. До activeapply нового helper этот пакет не запускается.
