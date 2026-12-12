# Точный framing FAIL — отдельная durable-проверка

Новый read-gear-scoped-v3.py разрешает **только** actual case `gear-two-c4f3b9d84f304c2abbc0ea5773a85692`, summary128db9…: FAILED/ACTUAL_FRAME_GEOMETRY_PENDING_FAIL, 49.658s, оба exit0/lease-clean. Никакого общего разрешения FAILED. Исходные labels, pending_views, summary и source неизменны; ART и whole T3 здесь не проверяются.

Authentic phase — gear-progress.json b58fdb…: IN_PROGRESS с тем же failure, uncertain_stage=null, restoration_pending=false. gear-evidence.json отсутствует; его нельзя создавать или подменять. Private index13eb4c… содержит108 completed steps. Все четыре фиксированных case refs pinned в новом manifest; любой иной case/файл/хеш — отказ.

Reader требует4 unique uGUI Equip/Unequip ACK, UID/target/Chest1 и flags28→29→31→29→28;10 исходных PNG/capture JSON с SHA, Metal/readback/owner metadata и теми же labels. PNG metadata не равна проверке мешей или переименованию углов. Отдельные final readonly native views/snapshots подтверждают20/17 UID, кошельки/health и два gear UID обратно Storage/flags28. Root typed before/after проверяют все поля items/Origin/body/money/XP/ammo; полный progress модуль допускает только source-backed played-time47/48. Receipt decoder, read-only SQL/5s statements/15s process/60s whole и строгая progress-проверка byte-exact прежние.

Inputs pending: runtime, summary/progress/index/binding, step_files,4 CPs/2 world captures остаются null, execution_ready=false. Root после review вручную создаёт отдельный actual inputs файл с exact SHA; step_files включает4 UI ACK +10 capture +4 final view/snapshot JSON из108-step index. Не брать latest. Native run не повторять, новых gear/purchase/state actions нет. После case никакого GUI/SQL исполнения этим prep.

Будущая Root-only команда (не выполнена здесь): `python3 /Users/vokinsilok/DevGame/work/s3-t3-visual-armor-staged/existing-gear/read-gear-scoped-v3.py --execute-owned-readonly --inputs ABSOLUTE_REVIEWED_INPUTS --inputs-sha256 EXACT_INPUTS_SHA --manifest-sha256 EXACT_READER_MANIFEST_SHA --output /Users/vokinsilok/DevGame/work/s3-t3-stand/stands/t3-r1/private/gear-durable-NEW32HEX`. До заполненного reviewed inputs — hard refusal.

Output: только scoped typed4receipt proof, explicit original_macro_failed_framing=true/original_failure/summaryref/IN_PROGRESS/pending_views и human_armor_fit_and_whole_T3_PASS=false. Direct replay/full Wtx fingerprint rehash не заявляются. Изображения/фронт-бок-тыл reviewer классифицирует отдельно по authentic кадрам; raw запросы/labels не переписываются.

Проверено офлайн: AST, SHA, обратная адресная delta возвращает e859 source целиком; SQL/decoder/full-progress блоки byte-exact. Никаких imports проекта, CLI reader/native, tests/apps/HTTP/SQL/services. Старые пакеты и FAIL сохранены.
