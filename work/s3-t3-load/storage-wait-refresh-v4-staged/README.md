# Wait-refresh V4 — только source prep

`load-clients-storage-wait-refresh-v4.py` SHA256 `4bb4991a2158da614ee38d0eafb541f8ee01b66910e78aeddddab0104735ddbc` — отдельный successor V3 `77dbf10d…`. Runtime/phase/outer binding NULL, execution_ready=false. Старые V3/V2/active driver, SDK/Unity/source38, FAIL/once и сохранения не изменены.

Фактический V3 FAIL `9581d27f…`:100.106s measured,5awake/online,2returns,все5clean. По адресному Root source finding завершённый nourish wait сохранял timeout8/seconds5 control через idle до15s; Probe проверяет expiry прежде same-sequence return. После завершённого Use wait18 стал failure в1793718429.245; новый valid move19 был записан позже уже latched stop. Это отдельная причина, не результат FIFO.

Единственная новая строка поведения: после `for wait / break / else raise SUPPLY_EFFECT_NOT_OBSERVED` — `await self.command('snapshot')` (строка408), внутри outer hunger/thirst loop. Она выполняется только после наблюдённого роста метрики. При wait/Use failure или ненаблюдённом эффекте — исключение до строки; при metric≥60 continue её пропускает. По одному readonly snapshot после каждого успешного Use, без snapshot на каждом обычном cycle.

Snapshot — обычная NEW sequence с неизменным defaulttimeout25; completed seq/expiry не переписываются. Wait остаётся5s/timeout8, percommand≤30/heartbeat/15s cadence/240/600/28800/FIFO1/roles14/маршруты/anchor guards/actualreturn cutoff/latecredit0/resourcecaps полностью прежние. Профиль явно назван `perimeter14-fifo-storage-v4-head-wake-wait-refresh`.

`source-checks.json`: inverse только profile и одной snapshot строки восстанавливает V3 byte-exact. ROOT parents[3] сохраняется. Python AST/import/CLI/tests/runtime/SQL не выполнялись. Root: same-review узкого patch → новый outer exact BASE/path/SHA/profile/once + свежие actual boundaries/runtime/RO50/resource bindings → согласованный retest. Пакет сам не запускает, не обновляет timer и не возобновляет старый control; runtime/полный smoke/T3 PASS не заявлены.
