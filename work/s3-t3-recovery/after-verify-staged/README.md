# Recovery r2: bounded after

Новый scoped checker сохраняет исходный `work/s3-t3-recovery/verify-r2.py` и его private capture без изменений. Он проверяет уже production-decoded frozen JSON после actual native `native-6f8e961aab624846859219f3c2fc3638`: 15 шагов, 7,705 с, exit0, lease cleanup, saved replay прежнего workshop Complete. Новый capture 50 персонажей не выполняется.

`verify.py` фиксирован на исходный `t3-r1`, восстановленный `t3-recovery-native-r2` и actor8. Все входы, включая configs без раскрытия содержимого, frozen before/after, исходный checker, actual native evidence и источники декодирования/commit, привязаны SHA256 в `manifest.json`. Изменившийся pin требует отдельного согласованного rebind, автоматического обновления нет.

Допуск progress ровно один: сохранённая операция `1d628c39-e281-42a0-aa5b-d75ae4444797`, добавленная в конец уникального ProcessedOperations; actor8 PlayedSeconds 211→216, положительный delta ≤ ceil(actual native elapsed); Version +1. После обратной нормализации только этих двух полей весь typed progress совпадает, а его envelope допускает только соответствующие Version/payload SHA. Все другие шесть документов совпадают целиком, включая persisted/version/payload hash. Никакие дополнительные операции не разрешаются общим whitelist.

Снимок actor8 сохраняет exact body/publicId/money/GeneralXP/skills и все поля 22 UID, включая slot/parent/quantity/charge. Другие 49 snapshots exact. Четыре явно наблюдённых отличия actor8 — position/hunger/thirst/fatigue — сохранены как исключения первоначального checker, они не являются утверждением exact physics/physiology или неизменности всего character blob. Frozen SHA исключает подмену этих значений. Таблицы characters после этого повторно не читаются: результат относится к моменту сохранённого after capture.

Обычный checkpoint описан [S3ClockServer.cs](../../../apps/unity/DevGame/Assets/DevGame/S1/Server/S3ClockServer.cs), [S3Progress.cs](../../../apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3Progress.cs), [S3WorldServer.cs](../../../apps/unity/DevGame/Assets/DevGame/S1/Server/S3WorldServer.cs). Clock требует ≥5 с, ReportPlayedSecondsBatch меняет PlayedSeconds, CommitS3Work сохраняет progress и JSON result `S3_INTENT_1` / `played-time:<operation>` / `Наигранное время сохранено` одной WorldTransaction. Exact остальных progress полей сохраняет C2/C3 no-event/no-cost/XP границу; отдельный replay или новый craft здесь не выполняется.

Из корня проекта безопасная offline проверка:

```sh
python3 work/s3-t3-recovery/after-verify-staged/verify.py --offline
```

Она даёт только `OFFLINE_TYPED_DELTA_EXACT_LEDGER_PENDING`. Без явного выбора режима CLI отказывает до импорта recovery helper и до подключения. `--help` также не импортирует helper.

После независимого review только root выполняет:

```sh
python3 work/s3-t3-recovery/after-verify-staged/verify.py --execute-owned-read-only
```

Этот режим читает canonical owned configs через существующий `load_recovery`, затем делает ровно два constant SELECT через PostgreSQL16 psql в loopback55432: source world и restored world. Пароль передаётся через private environment; stdout/stderr дочернего процесса захвачены и не печатаются. Startup `default_transaction_read_only=on`, statement timeout15 с, lock timeout2 с, connect timeout5 с; обе фактические readonly flags и current_database проверяются из того же SELECT. Per-process deadline≤30 с, общий deadline100 с с проверкой после вызовов. Никаких init, writes, services, Docker commands, native или fixture процессов в коде нет.

SELECT сверяет digest всей operations таблицы с digest соответственно frozen before и after, чтобы связать свежие строки с сохранёнными точками. Для всех исторических actor8 операций source→restored требуется exact SHA256 от `to_jsonb(row)::text`, включая старый Complete: это покрывает одновременно fingerprint/result/world_receipt и прочие столбцы. Для единственного added playedop проверяется отсутствие в source, наличие в restored, nonnull world_receipt и точный JSON result с тремя полями. JSON декодируется только у этой известной S3 операции; бинарные S2 receipts не разбираются произвольным codec. Разбор/rehash всех исторических WorldTransaction этим не доказан. Дополнительные runtime ledger rows связаны полным frozen table digest, но не объявляются отдельными проверенными gameplay сценариями.

Успех SQL режима — `SCOPED_RECOVERY_AFTER_PLAYTIME_AND_LEDGER_PASS`. Это scoped recovery boundary, не общий T3 GO, не свежий полный PG readback, не crash test и не Windows проверка. Live world liveness не требуется: source/target штатно остановлены; immutable native/runtime evidence сохраняется. Любая мутация operations после frozen capture приведёт к отказу digest, а не обновлению baseline.

Отчёты каждого запуска создаются в новом `runs/after-<random>/` (0700), файлы CreateNew0600; SQL hashes/known receipt остаются в private `ledger-private.json`, stdout содержит только status/count/path/hash. Пакет подготовлен AST/help/CLI reject и pure offline frozen-JSON validation; SQL/компиляция/продуктовые тесты при подготовке не запускались.
