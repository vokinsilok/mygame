# STAGED — явный controller opt-in WrongWorld trace

**Написано только STAGED; active/controller/сервисы/SQL не запускались и не менялись.** Единственный target — `tools/s3/run-isolated.py`; before/after и `changes.patch`/`manifest.json` рядом. Нужен тот же review до применения. Frozen QA v1/v2, product documents/NAV v2 и R8 pins этим пакетом не переписываются.

Явный CLI opt-in — `--qa-wrong-world-trace`, default off. При flag=false новый helper сразу возвращает False: population дополнительно не читается, прежние world env/runtime metadata/prepare/fault пути сохраняются. При flag=true допускается только уже готовый private `t3-r1`, baseline без sustain/calendar, canonical nonzero run/world/foreign/owner IDs и seeded50 population с тем же owner0/49ordinary. Namespace/private ownership проверяет существующий `isolated.load`; новый guard до lock/Docker проверяет нужный профиль. CLI отвергает сочетания с prepare/supplies/calendar/common-only/weapon-fault. Ничего не seed/reset/heal/refill.

Только world env получает ровно `DEVGAME_SYNTHETIC_TEST=1` и `DEVGAME_S3_QA_WRONG_WORLD_TRACE=1`. Common и host env не меняются. Новые weapon fault/drop ACK/recording/mic flags не добавляются; opt-in несовместим с weapon fault plan. Debug/Development/dedicated/current admission/NGO204 и остальные guards остаются в frozen product `S3WorldServer` по exact [trace-contract](../../s3-documents-nav-fix/v2/trace-contract.json).

После настоящего `S1_SERVER_READY` fresh `runtime-SESSION-N.json` сохраняет прежний **фактический** `world_log` из `spawn`, world PID/run/profile/protocol и дополнительно `qa_wrong_world_trace:true`. Этот boolean подтверждает startup-конфигурацию, а не существование server trace row/ACK. Без flag поле отсутствует. При обычном `world-restart` opt-in остаётся в том же Route, профиль проверяется заново и требует прежние run/world/foreign/owner; новая world startup получает новый log/runtime по прежнему session/count механизму. Сам путь restart/stop/ownership/cleanup не переписывался.

После review, совпадения before SHA и штатного завершения **своего** прежнего controller root применяет единственный after/patch и запускает новый coherent Development dedicated:

```sh
cd /Users/vokinsilok/DevGame
python3 -B tools/s3/run-isolated.py up --run t3-r1 --qa-wrong-world-trace
```

Затем collector v2 получает **новый** фактический `runtime-SESSION-N.json` этого запуска через `--world-runtime`; Linux9 и старый runtime новых событий не подтверждают. Никаких `--prepare-population`, fault plan или reset в команде нет. Уже работающий чужой/прежний controller новая команда не вытесняет: существующие lock/ports/ownership guards сохранены.

Before SHA: `3d4f731eb1e1dabf01d928424656a2cb80cd0a7553f47e23171e76c5ef510c63`. After SHA и exact dependency SHA — в manifest. При active drift остановиться и сделать адресный merge/review, не перезаписывать чужой WIP. Source rebind R8 после build23 — отдельная адресная работа; здесь он не выполнялся.

Проверены Python AST, source diff/SHA и безопасный help parser на staged source с target `__file__` (нужен прежнему ROOT вычислению). Help завершился до Route/startup; процессов runtime/Docker, сети, сервисов, SQL, тестов и сборок не было. Source comparison: удалены только две заменённые строки (сигнатура constructor и его вызов), остальные изменения — добавления opt-in. Это не runtime PASS.
