V8 — **отдельная** addressed corrected-muzzle diagnostic, затем прежний rescue continuation. Исторические6 выстрелов/V7 остаются FAILED/cap exhausted. Новый scope: максимум2 свежих shot за20с; допускается обычный miss, но без actual NPC0 и3 стабильных reads Actor49 не входит. Причина промахов остаётся гипотезой. Ни shop, ни движение до диагностики не повторяются; wallet9985/19UID/Ammo24/3Sedative берутся из typed48 `e6a382…`/link `f6a867…`. Старый49 `4f27…` строгий, NPC `aef41…` и actual Mac28 no-fire `212ec45…` закреплены вместе с accepted6 receipts/единственным прежним impact.

Пакет **SOURCE_PREPARED_NOT_EXECUTABLE**: `two_scene_geometry_evidence=null`, `execution_ready=false`. Проверка отказывает до imports/lock/HTTP/native. Root после actual two-scene geometry report и того же reviewer создаёт новый sibling `manifest-v8-geometry-reviewed.json`, сохраняя все existing pins и добавляя `input_sha256[report-relative-path]=actualSHA`. Поле `two_scene_geometry_evidence` должно стать `{path: report-relative-path, sha256: actualSHA, same_reviewer_status: "ACCEPTED"}`, `execution_ready=true`. Новый explicit manifest SHA передаётся вручную; исходный `manifest-v8.json` сохраняется. Это не auto-rebind и не разрешение заменить client/source/runtime.

Перед каждым shot нужны3 новых full owner snapshot с согласованными stationary P/yaw и publicNPC ready/pose/HP: Standing/lean0/scale1/capsule1.8, eye=P+1.6 с допуском.005м. Aim=`normalize(C−base)`, C=publicNPC+.65up, base=observed client eye−.205up+Right(yaw)*.22. Existing corrected-ray должен быть ready/clear и совпадать с формулами до.005м; distance NPC>18.5м. Обычный `fire`/ownerNV lifecycle сохранён, higher-sequence snapshot и AmmoUID−1 обязательны. До submit отдельный private JSON содержит **только operation+aim**, без session/credentials. Raw network trace/ACK не заявляются.

Свежесть — inherited owner snapshot≤3с и3 последовательных согласованных public projections. **Receive-age отдельного серверного NPC packet не наблюдается.** Eye/capsule/ray — client-derived; static geometry report под заданным yaw не является actual server LOS. Ответ diagnostic не объявляет root cause. После shot publicHP наблюдается до2с; health increase/изменённый baseline/нет NPC0 к исчерпанию отдельного бюджета дают retained FAIL. `--stop-after-one-shot` позволяет root завершить FAIL после первого shot, если0 ещё нет.

600 total/480 work/120 cleanup, command≤30, v2 bounded own-token logout, normal native completion/lease cleanup и весь medical/dead-stability/retreat tail сохранены. Native не доказывает persistent BodyId: root typed-after sameBody/fullUID/wallet/medical/XP/actualreceipts остаётся обязательным. Старые markers/FAIL не удаляются. Prep выполнил AST/source/hash inspection, без runner import/CLI, тестов, native/HTTP/SQL/services/compile.

Точная будущая root-команда **только после reviewed geometry sibling**, с вручную полученным SHA в `S3_RESCUE_V8_BINDING_SHA`:

```sh
python3 /Users/vokinsilok/DevGame/work/s3-t3-rescue49/runner-staged/rescue49-v8.py \
  --execute-owned-qa --run t3-r1 \
  --driver-sha256 220ad51c30fc3dcc7750683bf75b2cf4b24d10640888dd4c956c69cab9e2dbd0 \
  --binding-manifest /Users/vokinsilok/DevGame/work/s3-t3-rescue49/runner-staged/manifest-v8-geometry-reviewed.json \
  --binding-manifest-sha256 "$S3_RESCUE_V8_BINDING_SHA" \
  --client /Users/vokinsilok/DevGame/work/s3-t3-integration/candidate-28-meshy-r4-aim-observer/FrozenBuilds/Mac28/DevGameS1.app/Contents/MacOS/DevGameS3 \
  --client-sha256 2f2403775f7e66ac7421eebf84b87f3b232c14b5812fc24fb0938f755ced0691 --build-key Mac28 \
  --client-build-manifest /Users/vokinsilok/DevGame/work/s3-t3-integration/candidate-28-meshy-r4-aim-observer/FROZEN_BUILD_HASHES.json \
  --client-build-manifest-sha256 70fe96b03a91bc98426562cc5085131e5702cd5bdfb606d0b5c6445e42c3a185 \
  --source-manifest /Users/vokinsilok/DevGame/work/s3-t3-integration/candidate-28-meshy-r4-aim-observer/source-pins.json \
  --source-manifest-sha256 63c91e73155d28c65911310ca52231470977a2cd01e0a7824bef2c31ec632044 \
  --helper-manifest /Users/vokinsilok/DevGame/work/s3-t3-rescue49/aim-projection-staged/manifest.json \
  --helper-manifest-sha256 00b7f2956af23654e8c84496f0d114eed20ee5faec247ef5cd2684368073bf42 \
  --helper-sha256 31845f2e0a704de14e489ba443c37013bbf8eaa3f368ceb2054306c79a68e58d \
  --runtime /Users/vokinsilok/DevGame/work/s3-t3-stand/stands/t3-r1/runtime-20261101-175421-4cfe75a1-2.json \
  --runtime-sha256 f136ddb62b3a5dd6b2d418e948e6a0d8e9d27d47029f70b57d9c8ccf331dc737
```

Для отдельного лимита1 добавить `--stop-after-one-shot`. Команда здесь не выполнялась; при NULL geometry binding она обязана отказать. Runtime/source drift требует нового addressed review и explicit sibling pins.
