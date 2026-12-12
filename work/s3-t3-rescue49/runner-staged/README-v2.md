V2 исправляет только P2 owned preflight access-token cleanup. Offline login/current обёрнуты try/finally; полученный только этим GuardedNative token logout через тот же existing HTTP API, timeout5с. После success, guard rejection, account mismatch, HTTP error/cancel token сбрасывается вNone; значение не сохраняется и не печатается. Outcome пишется в private offline-access-cleanup.json и proof/summary. Если logout не подтверждён или preflight отказал, native не запускаются, summaryFAILED/complete_clean_claimed=false; чужие sessions/revoke/force не вызываются. Failed login до получения token не является доказательством отсутствия server-side access row: failure остаётся FAIL. Native/body flow после preflight, clock600/480/120, source171/runtimef136/roof/aim/ops неизменны. Frozen v1 сохранён, ручное истечение старого orphan token не заменяет этот fix.

Готов один source-only rescue driver на Economic Actor/GuardedNative/Route heartbeat и неизменённом Target49 adapter. Helper V2 SOURCE-READY не был compilePASS: root исправил NetworkList enumeration, actual Mac26 compile0 с helper add847aa… . Этот пакет не выполнял apps/native/HTTP/SQL/services/compile. Source-ready не означает rescuePASS; требуется тот же reviewer и root actual. Адресная v2: фактически329 строк, без нового transport/framework.

Привязки actual root: Mac26 frozen311 app files/exe c733e5ce… +external s3-build marker; FROZEN manifestff7c6249…/source flat171 a50cb1cf…/compile witness70686adb…/r2buildlogd4b31b6a… . Exact schema appdir+relative executable+files map, выдуманных compile_pass/count нет. Новый default runtime f136ddb6…/controller23227 root передал явно; historical313/64722 остановлен и сохранён. Manifest не утверждает, что prep проверил живой runtime. Перед действием driver повторяет owned common/catalog+private world log freshness/identity/extra-session guard, ordinary account ownership и inactive/expired49 lease (как existing GuardedNative), без force/revoke чужой сессии.

Порядок: healthy48/full7medical/UID-money→sameXZ bootstrap ground или source-reviewed roofY3.85..4.1→первый(-5.8,5.5) ещё может roof→(-5.8,2.3) обязан actualground≤.45/noinjury→известный trader approach→недостающие≤3Sedative только actual S3shop quote/buy/token/price/UID→открытый safe yard→обычные Fire≤6/30с с fresh public projection и actual HPdrop→0/stable,49 ещё offline→Target49 Unconscious boot с прежними publicId/money/18UID/pose→owned Bandage по фактическим7bleeds, SedativeAidChest≤3 до shock<40→Revive ownedMedkitChest с observed pending/timer≥14.5с вокруг production15s/fresh ACK1→обоим по разнесённым ordinary путям в trader≤8м, stable conscious/blood/bleeds/mutant0. Нет reset/respawn/giveup/kit/HP/позиционных записей/noAI/loot. Любой blocked/roof/health/projection/UID/deadline failure сохраняется, не лечится расширением лимитов.

Aim помечается sourceDerivedEye=true: root разрешил actualposition+(0,1.6,0) при fresh defaultStanding/Lean0 и capsulecenter.9/height1.8/foot0 к actual public mutant+.65; PrototypeAvatar+Locomotion+prefab daff863e… pinned. Это не direct server-eye/yaw/muzzle accuracy proof; успех требует настоящего HPdrop. 48 обязан оставаться без новых повреждений/all7max/blood5000/bleeds0/shock0/pain0/stationary при выстреле. Full snapshots включены (probe_metrics_only=false), иначе medical/clientID/projection отсутствуют. Headless text-only не вызывает PTT/Vox/microphone actions.

Deadline600с с work≤480с и reserve120с на cleanup; inherited command≤30с/probe interval.2/≤600commands perclient. Finally пытается штатно остановить обе **собственные** leases/native; для успешного cleanup нужны native exit0+fresh revoke proof даже при case FAIL. Driver возвращает1 при FAIL, не маскирует его exit0. Evidence0700/0600, compact summary/index≤64KiB; immutable native full steps/weapon traces сохраняются отдельно и не выдаются за64KiB суммарно. One-attempt CreateNew marker не допускает blind retry после partial mutations. Не удалять marker/FAIL/evidence ради новогоPASS.

Root после source review ещё раз проверяет source171/main no active changes и этот bindingSHA; ни47, ни49 параллельно не входят. Ниже готовая команда, **здесь не исполненная**. S3_RESCUE_BINDING_SHA задаёт root по reviewed manifest SHA из handoff, автоматического пересчёта/rebind нет:

```sh
python3 work/s3-t3-rescue49/runner-staged/rescue49-v2.py --execute-owned-qa --run t3-r1 \
  --binding-manifest /Users/vokinsilok/DevGame/work/s3-t3-rescue49/runner-staged/manifest-v2.json \
  --binding-manifest-sha256 "${S3_RESCUE_BINDING_SHA:?reviewed exact binding manifest SHA}" \
  --driver-sha256 dc8653a5a4dc1d7ad45a68cb2b89769f537160e879cda8f44c9d55ef6c4f878f \
  --client /Users/vokinsilok/DevGame/work/s3-t3-integration/candidate-26-meshy-r2-rescue/FrozenBuilds/Mac26/DevGameS1.app/Contents/MacOS/DevGameS3 \
  --client-sha256 c733e5ce3efdc3a3c59e4525a214733a409f756ebb20cf6c36070c69ef93fe2c --build-key Mac26 \
  --client-build-manifest /Users/vokinsilok/DevGame/work/s3-t3-integration/candidate-26-meshy-r2-rescue/FROZEN_BUILD_HASHES.json \
  --client-build-manifest-sha256 ff7c624960e8ba5c71436b8076285517d883ce8c04d5ceeb7fa0ba2c3abc1e52 \
  --source-manifest /Users/vokinsilok/DevGame/work/s3-t3-integration/candidate-26-meshy-r2-rescue/source-pins-v3.json \
  --source-manifest-sha256 a50cb1cfa2b592a49f5ead7487bfa7320e66445d6482f22fbbb16c3e8d6a41c9 \
  --helper-manifest /Users/vokinsilok/DevGame/work/s3-t3-integration/candidate-26-meshy-r2-rescue/compilefix-v3/manifest.json \
  --helper-manifest-sha256 323eb1ebcff571edf84b117677d6df74ce34b8321469a2488dd04a0a219d8122 \
  --helper-sha256 add847aa5de97ad986428150df3a7c12a2a3e9e43e2e7c10b7b4325cb82b0393 \
  --runtime /Users/vokinsilok/DevGame/work/s3-t3-stand/stands/t3-r1/runtime-20261101-175421-4cfe75a1-2.json \
  --runtime-sha256 f136ddb62b3a5dd6b2d418e948e6a0d8e9d27d47029f70b57d9c8ccf331dc737
```

При новом runtime/билде root делает reviewed sibling binding manifest в этой папке с exact новыми role/path/SHA pins и явными CLI аргументами. Frozen original не перезаписывать, latest-glob/авторебинд отсутствуют. Source/binary drift или незнакомый schema — отказ до native. Main PROMOTION-r4 не применять до окончания этого actual и typedafter.

Критические непроверенные границы: новый two-client transit/roof descent/line of fire доactual неPASS; server Sedative stock/near/quote наблюдаются реально;2Bandage может не хватить на несколько fresh bleed parts — stop, без подстановки новых предметов; стойка и Lean0 derived из default source, не прямой snapshot. Кровь<3000/мертвыйhead/chest/неустранимыйshock требуют отдельного обычного treatment плана. Native не наблюдает persistent BodyId и не доказывает полные typed item floats/charge/XP; после cleanup root делает readonly48/49:49 sameBodyId/publicId/money/full18UID,48 actual receipt-backed ammo/medical/purchase/XP changes. Whole T3/GUI/арт-acceptance и ballistic accuracy этим не заявляются. Final Meshy GUI отдельно.
