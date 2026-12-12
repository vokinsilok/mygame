# RO50 двух fresh фаз — SOURCE-ONLY

`capture-fresh-ro50.py` — копия сохранённого Root reader с явной identity-привязкой. Разрешены только `t3-load-meshy-r1` и `t3-soak-meshy-r1`. Actual run/server/population/runtime пока неизвестны: `binding.pending.json` не разрешает запуск. Namespace не создаётся.

Root после fresh create/seed и отдельного quiescent preflight подставляет sealed значения; этот же reader пригоден после чистой остановки load/soak. Common/world должны быть остановлены, PG работает. Скрипт сам не проверяет состояние процессов: SQL доказывает отсутствие текущих live admissions по stopped/expired leases. Нет gen0/seedVersion1 equality.

Точная будущая команда (все угловые значения заменяет Root по проверенным actual файлам; не авто latest):

```sh
python3 /Users/vokinsilok/DevGame/work/s3-t3-load/fresh-ro50-staged/capture-fresh-ro50.py --execute-owned-readonly --run <t3-load-meshy-r1-ИЛИ-t3-soak-meshy-r1> --expected-run-id <32lowerhex> --expected-server <canonical-nonzero-UUID-D> --population-sha256 <64lowerhex>
```

До соединений CLI должен совпасть с `iso.load(run)`; population SHA и seeded50 проверяются до DB. Исходный isolation helper SHA308902… закреплён. SQL и nested `capture()` сохранены без изменений: startup RO + transaction RO/RR/ROLLBACK, exact role/database/isolation marker, current50 IDs/generations, stopped-or-expired leases, world50 и progress1; LIMIT51/2, statement5s, subprocess15s, whole60s. Нет writes/init/seed/reset/fixtureinvoke.

Output: только новый `<stand>/private/retake-capture-<uuid>/`0700; три JSON0600 CreateNew/O_NOFOLLOW, каждый≤2MiB. `current-common-readonly.json`, `decoder-input.json`, `capture-proof.json` private: не печатать payload. Stdout — прежняя компактная сводка counts/paths/SHA; ошибка — прежний safe code/type. Частичный output сохраняется.

Input purpose decoder сохранён: `devgame-s3-load-retake-decoder-input-v1`, run_id/server_id/population_base64/world_capture. Offline decode выполняет Root отдельно существующим reviewed cache, только с привязкой декодера к actual новой population/run/server; исторический smoke-specific decoder нельзя считать автоматически совместимым. Это не compile/decode/readback/gameplay PASS.

`inverse-proof.json`: обратные identity-замены восстанавливают родительский reader побайтно; `capture()` AST и все SQL-строки равны. `capture.patch` показывает весь delta. Здесь выполнены только AST/hash/inverse source checks, без импорта/CLI/SQL/подключений. Старый reader/стенды/данные не менялись.
