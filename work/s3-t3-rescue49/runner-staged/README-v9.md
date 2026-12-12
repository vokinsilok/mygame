V9 — **NO-FIRE medical continuation** после actual V8. V8 сохранил один corrected shot/NPC0, затем FAILED на guard позы49; его summary `20655cf2…`, старые6shots FAILED и все markers остаются неизменными. В V9 нет fire/weapon-action/aim/shop команд, shot-loop, расчёта прицела, списания Ammo или fire CLI. Новых патронов/покупок0.

Fresh typed48 `7e6680…`: sameBody/19UID/9985/Ammo23+30. Fresh typed49 `0d1189…`: sameBody6c85…/18UID/10000/Unconscious/blood4887.783, P(9.6999035,.029999733,−23.344397). Root link `6eeb4073…` закрепляет полные item-fields49 как exact и только законные shot/wear/XP дельты48. Старый49 origin `4f27…` также pinned. **Target49 adapter не изменён, guard.5м не расширен**; ему передаётся новый checkpoint9.7. Sealed goal обновлён на x9.6999035/z−23.344397 с прежним допуском.5м; ordinary approach остаётся goal.x+1.7, затем прежний медицинский маршрут и отход.

Root readonly NPC-dead proof `mutant-after-v8-corrected-shot.json` SHA`a36ce6cc440a8cf6cbc3258b8f983261119e3b6ac79716128e580bddbdac85f7` закреплён: runUUID, combat-mutant/format1/version2/health0/exact LE-float0 payload SHA. Перед boot49 V9 обязан получить **три свежих owner snapshot с publicNPC0**. Receive-age отдельного NPC packet не наблюдается. Native не сообщает persistent BodyId; после actual всё ещё нужен root typed-after sameBody/fullUID/wallet/medical/XP/actual receipts.

600 total/480 work/120 cleanup, command≤30, full snapshots/headless2, fresh own action UUID/targetClient/publicID/bodyPart/result1 ACK, once medical UID consumption, Revive15с, safety/ground/blood guards и v2 bounded logout собственного preflight token сохранены. 9 medical/core функций AST-identical кV8; treatment→retreat tail совпадает, кроме wallet-expression без новых расходов. Дефицит owned supplies/blocked path/critical body/cleanup failure остаётся FAIL; reset/respawn/giveup/loot/teleport/HP/AI changes отсутствуют.

Сейчас `manifest-v9.json` — **SOURCE_PREPARED_RUNTIME_REBIND_PENDING**, `runtime_rebind_pending=true`, `execution_ready=false`: hard reject до imports/lock/HTTP. Старый runtime f136 pinned как исторический и не удаляется. После source review Root поднимает один owned default runtime и создаёт новый sibling `manifest-v9-runtime-reviewed.json`: меняет `runtime_path`, `runtime_sha256`, `actual_binding.runtime`, добавляет новый runtime path/SHA в `input_sha256` с сохранением старого f136; ставит `runtime_rebind_pending=false`, `execution_ready=true`, `npc_dead_evidence.same_reviewer_status="ACCEPTED"`. Source201/Mac28/helper31845/остальные pins не заменять. Все3 новых значения CLI ниже Root задаёт явно, без latest/glob/autorebind.

Будущая root-команда после reviewed rebind (здесь **не выполнялась**):

```sh
python3 /Users/vokinsilok/DevGame/work/s3-t3-rescue49/runner-staged/rescue49-v9.py \
  --execute-owned-qa --run t3-r1 \
  --driver-sha256 d8c717db192a31cfb308975e59ac78a575c01711e8353ac8c0ff4c2960af31d5 \
  --binding-manifest /Users/vokinsilok/DevGame/work/s3-t3-rescue49/runner-staged/manifest-v9-runtime-reviewed.json \
  --binding-manifest-sha256 "$S3_RESCUE_V9_BINDING_SHA" \
  --runtime "$S3_RESCUE_V9_RUNTIME_PATH" --runtime-sha256 "$S3_RESCUE_V9_RUNTIME_SHA" \
  --client /Users/vokinsilok/DevGame/work/s3-t3-integration/candidate-28-meshy-r4-aim-observer/FrozenBuilds/Mac28/DevGameS1.app/Contents/MacOS/DevGameS3 \
  --client-sha256 2f2403775f7e66ac7421eebf84b87f3b232c14b5812fc24fb0938f755ced0691 --build-key Mac28 \
  --client-build-manifest /Users/vokinsilok/DevGame/work/s3-t3-integration/candidate-28-meshy-r4-aim-observer/FROZEN_BUILD_HASHES.json \
  --client-build-manifest-sha256 70fe96b03a91bc98426562cc5085131e5702cd5bdfb606d0b5c6445e42c3a185 \
  --source-manifest /Users/vokinsilok/DevGame/work/s3-t3-integration/candidate-28-meshy-r4-aim-observer/source-pins.json \
  --source-manifest-sha256 63c91e73155d28c65911310ca52231470977a2cd01e0a7824bef2c31ec632044 \
  --helper-manifest /Users/vokinsilok/DevGame/work/s3-t3-rescue49/aim-projection-staged/manifest.json \
  --helper-manifest-sha256 00b7f2956af23654e8c84496f0d114eed20ee5faec247ef5cd2684368073bf42 \
  --helper-sha256 31845f2e0a704de14e489ba443c37013bbf8eaa3f368ceb2054306c79a68e58d
```

Prep сделал только offline AST/source/hash/typed-JSON comparison. Native/HTTP/SQL/apps/services/compile/тесты не запускались; actual medical/retreat и typed-after остаются непроверенными.
