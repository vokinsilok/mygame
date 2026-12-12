Source-only temporary Editor query для MAIN isolated `work/meshy-integration/PreviewProject`, Unity6000.3.27f1. ActiveRoot не менялся; Editor/compile/native/SQL/services здесь не запускались. Main выполняет только в согласованное следующее clone resource window, не параллельно своему fit/batch.

После review Main копирует только два новых файла из after/Assets/DevGame/S1/Editor в такой же путь clone (before absence в manifest), сверяет source/meta SHA. Никаких других Editor/Settings/Packages/scene/assets из clone в activeRoot не переносить.

Запуск Main/root с его фактическим matching Unity binary:

```sh
umask 077
S3_GEOMETRY_RUN="geometry-$(python3 -c 'import uuid; print(uuid.uuid4().hex)')"
S3_GEOMETRY_OUTPUT="/Users/vokinsilok/DevGame/work/s3-t3-rescue49/server-geometry-staged/runs/$S3_GEOMETRY_RUN"
mkdir -p "$S3_GEOMETRY_OUTPUT"
"${S3_GEOMETRY_UNITY_EDITOR:?Main Unity6000.3.27f1 executable}" -batchmode -nographics -quit \
  -projectPath /Users/vokinsilok/DevGame/work/meshy-integration/PreviewProject \
  -executeMethod DevGame.S1.Editor.S3ServerGeometryReadback.Run --s3-geometry-read-only \
  --s3-geometry-receipts /Users/vokinsilok/DevGame/work/s3-t3-rescue49/aim-observation/accepted-six-fire-receipts.json \
  --s3-geometry-output "$S3_GEOMETRY_OUTPUT/result.json" -logFile "$S3_GEOMETRY_OUTPUT/editor.log"
```

Query открывает только pinned VIS_v1(68cef…) и S3_Meshy(bf832…), Single, без Save/SaveAssets/import/generator/Instantiate/playmode. Записывает mutantSpawn/visual pose, mutantVisual collider bounds/type/layer/enabled/trigger и count всех scene colliders.6 accepted rows SHAa2a499… связывают первые2 с old supplied pose, следующие4 с V7 pose; yaw180.24 rays=2scenes×6receipts×legacy accepted/corrected baseMuzzle, first8 hits each, fullDefaultRaycastLayers/IgnoreTriggers. C=(2,.67,-32) уже центр(.02+.65), длина луча продлена за центр на.65м, высота второй раз не добавляется. Counterfactual yaws/gravity не моделируются.

Source scene/query/receipts SHA before/after explicit; author3scene+meta hashes и aggregate всех source dependencies before/after exact. Dirty scene/source drift — отказ. Output≤65536 bytes, fresh FileMode.CreateNew, directories0700/file0600; overwrite запрещён. Обычный лог Unity остаётся private и не публикуется целиком.

Это Editor static geometry под предоставленными историческими pose/eye=P+1.6/yaw assumptions, не измерение runtime capsule/AI/других игроков и не dedicated-server physics или projectile gravity/drag/hit PASS. Аналитический cross-track — только геометрическое число. Никаких новых выстрелов, V7six-shot cap/FAIL не изменены. Root оценивает actual query JSON/log после исполнения; source readiness не заменяет фактический Editor результат.
