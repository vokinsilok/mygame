Подготовлен отдельный no-fire viewer для временного shape20; canonical/performance/T3 PASS не заявляется. Исходник не импортировался и не запускался. Старые два MISS, receipts и once markers сохраняются. Протокол 204, frozen Mac33/311/source459; временный сервер shape20/955 привязан отдельно от canonical9cf.

Root после независимого source review создаёт НОВЫЙ `binding.ready.json` из `binding.pending.json`, подтверждает актуальность CP/online0/preflight/runtime/Start plan и ставит `execution_ready=true`. Все ссылки имеют абсолютный path и точный SHA; pending остаётся неизменным. Перед SDK/import/login проверяются все459 source bytes, полные311/955 inventories, restored active QA cc7b, helper ca806, runtime `qa_shape_query` и отсутствие иных truthy QA modes. Никаких latest/glob rebind. Новый once marker привязан к query UUID, не к weapon operation.

```sh
python3 /Users/vokinsilok/DevGame/work/s3-t3-corpse-visual-staged/physics-shape-query-staged/viewer/viewer.py --binding /Users/vokinsilok/DevGame/work/s3-t3-corpse-visual-staged/physics-shape-query-staged/viewer/binding.ready.json --binding-sha256 ROOT_REVIEWED_READY_BINDING_SHA256 --execute-owned-qa
```

Только ordinary Continue(choice0) → readonly view/snapshot → нейтральные ожидания10+10+10+5s. Recursive whitelist запрещает MOVE/UI/item/fire/respawn и скрытые intents. Actor2 проходит Continue первым; процесс3 должен быть запущен ≤1s после наблюдённого Continue2. Это **не** утверждение о ≤1s Unity admission3: отдельное фактическое Continue3 сохраняется. Оба SDK выполняют штатные own-lease cleanup/logout, heartbeat12/command≤30 неизменны. Work90/whole120, cleanup через существующий SDK≤28s, без retry запуска или fire. При early failure cleanup не объявляется успешным автоматически.

Результат: `viewer/runs/shape-viewers-<uuid>/{summary.json,shape-rows.json}`0600; первичные SDK step/summary остаются в stand/private/native-*. Offset/inode world log снимаются до viewer2. Из ≤1MiB appended window читаются только законченные строки `S3_QA_SHAPE_QUERY`, ≤3×16KiB, с query/run/world/actor/target source hashes. Частичная diagnostic_error строка явно помечается; все3 успешные строки не требуются. Ноль строк — observation_pending. Завершение viewer route не доказывает ray hit, причину MISS, renderer или T3.

После cleanup Root делает отдельные RO CP: same body/18UID/100000/ammo58/60/health5000 blood/fullhealth/XP, допустимы обычные часы и nutrition. Никаких новых accepted fire или WeaponOperation UUID нет. Headless не требует разблокировки Mac. При timeout/guard/error сохраняется FAIL; caps/physics не меняются.
