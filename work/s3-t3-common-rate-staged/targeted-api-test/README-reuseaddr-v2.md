# Targeted common API test — source-only v2: TIME_WAIT probe

Новый sibling `run_targeted_api_reuseaddr_v2.py` отличается от испытанного v1 `f91519e0…` **одной добавленной строкой** перед loopback `probe.bind`: `SO_REUSEADDR=1`. SO_REUSEPORT не используется. Source-only правка; агент не запускал SQL, процессы, API test, socket probes или компиляцию.

R1 FAIL и его once/result/source/manifest сохранены. В фактическом R1 успели пройти fresh RO guard и50POSTaccounts201; собственный CommonServer завершён, manual cleanup не требуется. Ошибка возникла перед вторым stage при повторном bind тестового port probe. Отдельный Root ephemeral TCP diagnostic воспроизвёл errno48 без reuse и успешный bind с reuse; listener не остался, DB/product не менялись. Это finding в test harness при TIME_WAIT, а не установленная ошибка product rate limiter. Оставшиеся API cases в R1 не были проверены.

Все прежние проверки, cap165s/~180s, HTTP/SQL timeouts, даты, window<55s, credentials/token/alias pools и positive/negative snapshots byte-for-byte прежние. Сохранены bind guard, exact own PID/lstart/argv, readiness400 с known world key и scoped cleanup. Новый source не создаёт/не сбрасывает DB. Полный contract и схема bindings остаются в неизменённом [README v1](/Users/vokinsilok/DevGame/work/s3-t3-common-rate-staged/targeted-api-test/README.md).

Root должен создать **новый** `t3-common-rate-r2` и actual config0600; R1 содержит50созданных accounts и не используется повторно. В config меняются refs `test_source` на новый sibling, `test_manifest` на `manifest-reuseaddr-v2.json`, `namespace_config` на actual R2 config. Остальные actual source/DLL/bundle/executable refs остаются explicit SHA; секреты не копируются в этот пакет. Схема `expected_rate_contract` опубликована в новом manifest и не изменена.

После продолжения того же независимого review Root запускает:

```text
python3 /Users/vokinsilok/DevGame/work/s3-t3-common-rate-staged/targeted-api-test/run_targeted_api_reuseaddr_v2.py ABSOLUTE_ACTUAL_R2_TEST_CONFIG_JSON ACTUAL_CONFIG_SHA256
```

Сейчас v2 — **SOURCE_READY_UNTESTED**. Наличие Root diagnostic не является исполнением v2 или API PASS. Root сохраняет будущий R2 failure/DB; старые результаты не редактируются. Native50capacity/8h/T3 этим пакетом не подтверждаются.
