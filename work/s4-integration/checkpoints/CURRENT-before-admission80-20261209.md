# DevGame — текущее состояние

09.12.2026, МСК. Цель владельца — довести С5 до работающей игры. Сейчас завершается текущий S4/78 → реальная игра/T4, затем С5 без новой команды. Приёмка владельца не присваивается автоматически. Старые переданные AGENTS.md отменены владельцем; независимые прямые решения о сохранности данных, числе клиентов и финальной нагрузке сохраняются.

## Сейчас

Владелец прямо разрешил принять условия Unity Hub и обновить CLI. Modal Terms больше не показывается; автоматический Agree не нажимался (CUA сообщил об изменении приложения пользователем). CLI1.3.0 установлен официальным self-update, license status: active=true/signedIn=true/Unity Personal. Лицензионный блокер снят: Editor6000.3.27f1 реально компилирует проект и выполняет методы. Приватные токены/серийные номера не выводились.

Docker Engine API29.5.2/Linux/aarch64 отвечает; PG55432 существующего стенда принимает соединения. Initdb/seed/миграции не выполнялись. Common5380/world8077/игровые клиенты09.12 ещё не запускались.

Candidate78/ARM61 фактически собран0/26395sources exact, но native boot не достиг READY: S4_INTEREST_PREPARE_UNSPAWNED. Common был READY, stop marker наблюдался. Результат server-boot78-attempt1/RESULT.json сохранён,78необъявляетсярабочим. Причина — NGO2.13.3 auto-spawn sweep для восстановленных registered prefabs до собственного interest publication. Source fix двухфайлов паркует активность восстановленных hulls только на синхронный StartServer turn после durable restore/seat exits, затем возвращает их до Bind/PrepareSpawn. Interest guard не менялся; actual fix пока требует boot.

79/ARM62 actual0/265.48с,26395sources exact,proofd01fe415…. Nativeboot79actual0:9restoredobjects staged, naturalREADY,gracefulSTOPPED,нетinterest/motorerrors (cold-vehicle-spawn79/BOOT-RESULT.json SHA-лог59bb01f4…). Mac79 actual0/5437files/sourceexact; Windows55собирается. ПослеREADY+stop readonly50snapshotsunchanged(proof6789697f…),9/71UID+allpartstatesexact(e707a05a…),позымашин/часыизмененыобычнойфизикой/сохранением. Labels всей следующей тройки: ARM62/Mac79/Windows55, QA22. Readiness sourceSHAeb87d14d4d7380ee7f75f05d3950512a631ced2d8c970df8139cc4c5e5919909. Коherent77/QA21 остаётся текущим; failed78metadata/logs/sourcepins сохраняются, unused binaries могут быть удалены штатным retention77+79. Не редактировать source-pins замороженных78/79 ради прохождения.

## Земля78: actual Editor

Clipped repair применён адресно, без изменения author/collision/Nav/старых visual scenes. Созданы4производные visual scenes и4mesh assets в Assets/DevGame/S4/OriginalWorld/original-002/Repairs/garage-ground-078-r2. Main изменил ровно bootstrap.OriginalManifest/ExpectedManifestSha256:
- Main SHA34070b824a244e4b415ca3190072e8b3b11c3797436a2bbe8cea266521c55ba0 (before85ea558b… сохранён).
- Runtime SHA30af5dff5f9b0f178f173af1288fec024761b441cf1e4af87b33e03b08c634e4.
- Full SHA8ae8284ea96b9abe7a7d870b8edb6f6274e1081fa72b3429c438d539f0d8edb0.
- Receipt SHAb8d82c6aaa8a71adcf852b7dd8163ce303d8b40a7a2658876bde1137b4a5654f; wrapper garage-ground78-clip-apply-run-r1 actual0/26.87с. Из327защищённых inputs изменён только main; .meta/authorf2e… unchanged. ValidateForBuild воспроизвёл mesh arrays, exactYAML/JSON whitelist.
-4meshes:5379/5235/1299/1446vertices,1793/1745/433/482triangles. Исходная геометрия/UV/нормали сохранены в4236м² недостающей проекции; maxseam1.564329м. Материал worldXZ прежний. Рендер/стыки/вертикальное растяжение/движение ещё требуют actual game.

Первый actual preflight execution-r1 сохранил FAIL PLAN_FILL_UP. У одного сверхузкого треугольника вычисление float cross теряло точность; циклический поворот индексов [1,2,0] решил проблему без изменения координат/формы/атрибутов, удаления треугольников или порогов. Plan SHA32f3010b93d89ce28872fd542da708fb58225e57556776b8215167d8e5601f42.

Execution-r2 измерил4тайла/9collision sources: нет coplanar/ground-vs-ground конфликтов, но initial review=true по неизвестным non-ground контактам. Execution-r3 добавил только наблюдаемость: все75объектов — трава40,корни20,кусты8,камни5,фундамент2; unknown=0. Точные GUID/goID/names/assetSHA/counts/depth закреплены contact-review.json SHAc65d3738055d2e8fe6d6369ee41c59ec040855148efd05a4d69e179fd08e6d16. Это reviewed intentional soil embedding, не отсутствие всех пересечений и не game pass. Равноплоскостные/ground-vs-ground/неизвестные/изменённые контакты продолжают блокировать; численные thresholds и raw counts прежние. Foundation contact включает5.1мм врезки у края; нужен визуальный осмотр.

Execution-r4/PREFLIGHT.json: actual0,4targets, requiresReview=false,75точно проверенных intentional-contact объектов,0unreviewed,525negative controls (identity/name/copla­narity/count/depth/ground classification). Source helper SHAe16cc4c820e4ee5c8e9e95eac7cee69bd5a4bec4f9e563ab863702a4126cfad7. Первый FAIL/raw censuses не переписаны. Readiness delta для Clip helper применён послеactualApply; currentSHA 86a00d878017f87c81b1202ba1a250893c356f29b67005cc417c2bf1635e03f9.

Ранние source receipts и f204 исходник сохранены в garage-ground-clip78; прежний helper исправляет только CS0136 outer guid, SHA744fdca4…. Старый helper77SHA24dca… неизменён. Подробный пакет — garage-ground-clip78/HANDOFF.md; его первоначальные source-only пункты исторические, actual продолжение — эта запись/ROOT-CHECKPOINT.

## Данные и recovery

Стенд t4-world-migration-r1, world627b1fae-7420-4177-9128-3ad5e7bab657. Исходный мир сохранён.09.12 readonly50character snapshots exact (money/body/character/itemUID/full items), changedSnapshotOrdinals=[]; evidence/runtime78-prerecovery-20261209-conservation50.json SHAe842e9a1…. Полный fleet envelope9VehicleUID/71PartUID exact; runtime78-prerecovery-fleet-20261209.json SHAf5a61e8e…. Это сохранностьPG, не runtime recovery.

Послеfailed78boot readonly:50полных snapshots unchanged, money/body/character/itemUID exact (proofd7e1885b…). Fleet9/71UID ивсесостояниядеталейexact (proofa7a29e6b…); только RuntimeEpoch/LastPoseSimulationMilliseconds изменились штатным BeginRuntime. Новыхfoundактиваций/сбросаданныхнебыло.

Found e7600f31-531e-8429-5ba6-ac1e5bbc701d уже COMMITTED (1character/4entities). Послеboot восстановить те же9/71 и replay той же операции/исходных args. Новая found activation/refund/reset запрещены смыслом сохранения данных. Actor0 money99393, actor1 100007; покупка Motorcycle не подтверждалась.

## Остальные исправления78

Motor281c2a…: nearestRigidbody всегда, для enabledwheel ещё attachedRigidbody; actual native R3 9models/159samples/negativecontrols был0. Garage-height848fca…:22cases/704placements actualEditor; clear count не гарантирует runtime placement. UI BeginRequest syncRender2c6164… и ammo H/M/Origin ff2a09ca… включены адресно, полноценный игровой retest впереди. Ammo не закрывает chamber/WPN005.

Новый TEST_ONLY CA/leaf: private вне репозитория DevGame-local-s4/transport-20261209; source publicCA aca1a55e… включён в freeze78 явно. TLS verify не отключается. CA08.01.2027/leaf16.12.2026. Старые QA13/21selected/installed/trust сохранены. Для фактического coherent78 подготовлена fresh trust/QA22 proposal в test-security-20261209, ещё не подписано/не установлено. run-server-boot78.py уже использует freshTLS; full run-s4-world.py ещё77доactualfull78.

## Следующие действия

Дождаться Windows55/full coherent witness. Boot79/9машин/71деталь уже проверен; Mac79 собран. Затем TEST_ONLY QA22/нормальная установка/игра. Bounded gameplay/replay/restart/гараж/ресурсы/территории/AI/Зона/комнаты/бой и реальные кадры земли. Max несколько клиентов; массовые ступени/soak остаются финальномуТ5. Windows runtime S4 не проверен.

## S5

Atomic NLR sanction3files patch30158e… и death-map6files patchb33ef7… получены, source/dependency hashes exact (S5-PACKET-INTAKE-20261209.json). Root просмотрел patches; изолированный source overlay compile S1/Server/S3.Presentation181files/9proposed exit0 (RESULT s5-overlay-compile-20261209). Active9files пока не интегрированы до coherent79. S1Dedicated source теперь6d02818c… из-за boot fix: при NLRинтеграции применить только Session-fields hunk, не копировать старый proposed целиком/не откатывать boot fix. Compile DLL/PDB удалены по exact receipt, logs/hashes сохранены. Это не Unity Editor/native/game.

OPEN: warning timer/detach/reentry/admin correction; fatigue/HP004 и одежда/климат; WG02 chamber7touchpoints с безопасной legacyFormat6/cap64 migration. Полная матрица/настоящая игра/Т5 должны завершиться, source-пакеты не являются приёмкой. Окно интеграции — S5-INTEGRATION-WINDOW-20261209.md; docs/tasks/S5.md содержит scope и финальные критерии, его ранняя запись о terms устарела после разрешения владельца.

Coherent77/QA21: source acf30ca…/full1bf061f3…; ARM60/Mac77/Windows53-r2 actual0. Native77 bounded entry/reentry принят ранее, полныйT4не закрыт. Launcher35actualinstaller/realverifiedhandle/5437files/codesign0 были проверены, GUI установки нет. Launcher selectedQA13сохранён. История — work/s4-integration/ROOT-CHECKPOINT.md.
