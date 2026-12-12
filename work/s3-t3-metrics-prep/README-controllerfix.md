Новый `dockerstats-observer-controllerfix.py` отличается от frozen observer d6ac0fc8… только controller pin `6ee6ccdb…` → `e1842fac…` после reviewed `import hashlib`. Старый observer и manifest eacbfcd6… не менялись. Связь и full SHA — `controllerfix-manifest.json`. Лимиты/пороги/source/runtime/container guards прежние; actual observer здесь не запускался. Исходное описание метрик и ограничений — `README.md`.

Root запускает после review на новом обычном owned load/soak controller, без trace/fault, с фактическим runtime и Linux13 GameAssembly SHA:

```sh
python3 work/s3-t3-metrics-prep/dockerstats-observer-controllerfix.py --execute-owned-qa \
  --runtime "${S3_METRICS_RUNTIME:?actual owned load/soak runtime}" \
  --runtime-sha256 "${S3_METRICS_RUNTIME_SHA256:?actual runtime SHA}" \
  --game-assembly-sha256 "${S3_METRICS_GAMEASSEMBLY_SHA256:?actual Linux13 GameAssembly SHA}" \
  --seconds "${S3_METRICS_SECONDS:?10..28800}"
```

Runtime не искать/rebind автоматически. `COLLECTED` означает только записанное измерение; per-game GPU, точные byte totals, отсутствие утечек и T3 PASS этим не заявляются. Новый launcher prep manifest — `../s3-t3-launcher/prep-25/manifest-after-controller-importfix.json`; он меняет ровно тот же один абсолютный controller pin. Для уже созданного QA4 использовать новый `README-gui-post-package-controllerfix.md`, а не доупаковочный QA3 guard/publisher.
