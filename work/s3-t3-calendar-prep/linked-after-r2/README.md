# Linked calendar typed-after r2 — bounded offline verifier

**SOURCE-READY к тому же review.** Pure verifier149строк, frozen JSON и2constant readonly SQL. Агент не вызывал SQL/PG/native/apps и не менял active source/старые captures. Frozen after `4b0746d4ef904766977ab4d1bd0f33e556af866d47580aaab2090eb977280357` не переснимался/не перезаписывался.

Фактически выполнен pure offline `offline-state-final/summary.json`: **739 checks**, `SCOPED_LINKED_TYPED_PASS_LEDGER_PENDING`. Все50/7docs/914929₽;42 untouched snapshot+stateSHA exact;900 unique custody UID и тот же initial900 set;17baseitems4/6+вернувшиесястарыеUID6; samebody/publicId/Health/blood/generalXP/skills. Только actor5 Rifle Hands→Weapon разрешён по actual UGUI prime ACK; pose/hunger/thirst/fatigue и PlayedSeconds изменения показаны явно. Никакого native BodyID/XP claim.

Связаны отдельные authentic сегменты: r1prefix7e46… с настоящимUTC/offline/outage/grace; r2focusfail350def…; R9summary9fb…/frame24/durable1793528428; independentpartial5d40… с completed Collect/rent; withdraw summaries7c2764…/2f903d… . Они **не** превращаются в uninterrupted900/600 PASS. Оба macro failure остаются. Raw README/старые summaries не редактировались.

Переиспользован `CalendarRun.check_rent_storage(final,false,true)`; finalwallet/custody/lease/replay/отрицательные причины проверяются по тем же правилам, all50capture усиливает прежний touched8 census. Rent audits выбираются по **настоящим новым native Rent operationID**, а не историческим synthetic RenewRent: PaidUntil1794134840/843 точно равно auditUTC+604800,Debt0/treasury0/containers empty. Owner0=seed0−actual two quoteTotals; остальные requestedwallet formulas exact.

`manifest.json`:137 inputSHA,source25 pins,10 authenticnativecases,17 exactknownoperations (11positive/6negative). Requests реконструируются из authentic executed private routes через frozen `native.resolve` и ordered `S3Hud.Make` wire; old operation/args+actual quote refs сохраняются. **Raw outbound IPC отдельно не retained**; это source-bound reconstruction. ConstantSQL далее проверит exact persisted S3intent hash этого wire, не выдуманный capture.

Collect replay реально наблюдён; оба Withdraw были once,response.replayed=false, отдельных replay steps нет. Поэтому `withdraw_explicit_replay_verified=false` — не закрывается этим packet. OnePK/once receipt/negative absence отдельно проверяет SQL. Полный WorldTransaction receipt decode/fingerprint rehash/crashproof здесь не заявляется.

## Root до sourcewave

Сначала source verdict reviewer. Все89+source bindings остаются frozen; после sourceapply verifier откажет, автоперепривязки нет. Pure root повтор (новая output directory, существующее не заменяется):

```sh
python3 -B /Users/vokinsilok/DevGame/work/s3-t3-calendar-prep/linked-after-r2/verify.py \
  --out /Users/vokinsilok/DevGame/work/s3-t3-calendar-prep/linked-after-r2/root-state-first
```

Затем **root** исполняет2constant SELECT adapter после review. Startup `default_transaction_read_only=on`, explicit BEGIN READ ONLY/ROLLBACK,session statement15s/process30s. Privateconfig fixedr2/run/server/database иQA marker проверяются; rawcredentials/payload/receipt не выводятся. World/common всёещё остановлены; allcurrentapptable names/counts/hashes должны exact совпасть с frozen after до принятия ledger proof.

```sh
python3 -B - <<'PY'
import hashlib, importlib.util, json, os, subprocess
from pathlib import Path
root=Path('/Users/vokinsilok/DevGame')
p=root/'work/s3-t3-calendar-prep/linked-after-r2'
m=json.loads((p/'manifest.json').read_text())
for name,h in m['source_pins'].items():
    assert hashlib.sha256((root/name).read_bytes()).hexdigest()==h,'Source changed; no rebind'
for name,h in m['adapter_files'].items():
    assert hashlib.sha256((p/name).read_bytes()).hexdigest()==h,'SQL adapter changed'
assert hashlib.sha256((root/m['inputs']['after']['path']).read_bytes()).hexdigest()==m['inputs']['after']['sha256']
frozen=json.loads((root/m['inputs']['after']['path']).read_text())
spec=importlib.util.spec_from_file_location('linked_readonly_isolation',root/'tools/s3/isolated-world.py')
iso=importlib.util.module_from_spec(spec); spec.loader.exec_module(iso)
v=iso.load('t3-calendar-r2')
assert v['run_id']==m['run_id']=='f78798d1c86f419b9a4d4fa711a9a2b3'
assert v['server']==m['server_id']=='9ad97ba5-b67b-4e9a-894f-e84f73a7c063'
for which in ('common','world'):
    db='s3qa_'+m['run_id']+'_'+which
    assert v[which+'_database']==db
    env=iso.pg_environment(55432,db,db,v[which])
    env['PGOPTIONS']='-c default_transaction_read_only=on -c statement_timeout=15000'
    result=subprocess.run([str(iso.PG_BIN/'psql'),'-X','-v','ON_ERROR_STOP=1','-Atq','-f',str(p/f'ledger-{which}.sql')],env=env,capture_output=True,text=True,timeout=30)
    assert result.returncode==0,'Readonly metadata capture rejected; do not print secrets/stderr'
    report=json.loads(result.stdout)
    assert report['startup_readonly']==report['transaction_readonly']=='on'
    assert report['purpose']==iso.PURPOSE and report['kind']==which
    assert report['run_id']==m['run_id'] and report['server_id']==m['server_id'] and report['database']==db
    assert report['tables']==frozen['tables'][which] and set(report['table_names'])==set(frozen['tables'][which]),'Current DB differs from frozen after'
    report['query_sha256']=m['adapter_files'][f'ledger-{which}.sql']
    destination=p/f'ledger-{which}-after.json'
    fd=os.open(destination,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
    with os.fdopen(fd,'w') as stream: json.dump(report,stream,ensure_ascii=False,indent=2); stream.write('\n')
    print('Readonly metadata saved: '+str(destination))
PY
```

После actual readonly captures root запускает тот же pure verifier:

```sh
python3 -B /Users/vokinsilok/DevGame/work/s3-t3-calendar-prep/linked-after-r2/verify.py \
  --ledger-world /Users/vokinsilok/DevGame/work/s3-t3-calendar-prep/linked-after-r2/ledger-world-after.json \
  --ledger-common /Users/vokinsilok/DevGame/work/s3-t3-calendar-prep/linked-after-r2/ledger-common-after.json \
  --out /Users/vokinsilok/DevGame/work/s3-t3-calendar-prep/linked-after-r2/root-linked-final
```

Ledger gate: fixedworld/server/actors, fullfrozen table metadata, receiptcount105,11positive PKcount1/kindS3_INTENT_1/exact source-boundintent/fingerprint32/result+worldreceiptbytes>0/receiptSHA/positivecommittedUTC;6negative rows absent. Storageaudit once, selected nonprogressbusiness IDs absent from progresscache (это не questProcessedOperations); Collecttwo request/replay имеют один PK. No rawresult/receipt/SQLblobrecurse. Выход может быть только scoped linked typed+ledger PASS, original900/600/fullT3 flags остаютсяfalse.

SQL синтаксис/actualmetadata adapter до root исполнения не проверены PostgreSQL. Linux13/Windows/load/soak/новый r2 outage/roomfocus/explicitwithdrawreplay остаются вне этого evidence. Старыеданные не стирать ради passed.
