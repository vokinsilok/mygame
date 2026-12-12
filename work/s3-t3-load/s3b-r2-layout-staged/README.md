Одно staged изменение: `S3NavigationDiagnostics.DumpLoadSites` пишет CreateNew `work/s3-t3-load/load-sites-s3b-r2.json`. Input остаётся S3_Meshy_S3B, все4hash/author-before-after/ground/capsule/corridor/order/count/threshold/seed guards сохранены. `isolated-world.py` уже динамически требует exact scene и SHA всех4текущих scene files: **его правка не нужна и не подготовлена**.

Root маршрут после V13 clinical close и того же review: guarded scene-only promotion `89a6749d…`→`23324a3577a9bd1f2b123e10dd0df1a7f6202aa36085d5e29abc250efe78ccf2` +точный Nav filename patch →actual Dump **до** Mac31/Windows9/Linux16 и полного source freeze. Protected3 author scenes/meta и derived meta остаются прежними; в новом report before/after4hash maps только derived scene value должен отличаться от old cbac. Полные expected maps/pins — manifest.json.

Будущая команда Root, здесь не выполнялась; UNITY_EDITOR — явно выбранный6000.3.27f1, S3B_R2_EDITOR_LOG — новый actual log:

```sh
"$UNITY_EDITOR" -batchmode -nographics -quit -projectPath /Users/vokinsilok/DevGame/apps/unity/DevGame \
  -executeMethod DevGame.S1.Editor.S3NavigationDiagnostics.DumpLoadSites -logFile "$S3B_R2_EDITOR_LOG"
```

После actual output `/Users/vokinsilok/DevGame/work/s3-t3-load/load-sites-s3b-r2.json`: readonly сравнить с immutable old `load-sites-s3b-r1.json` SHA`cbac2c1debabfa27c87c72cb8f687f463111e75f8f9766f9f8acce4b8bd59cf4` — **все ordered50 poses, passed51, rejected4, contract exact**; purpose/kind/scene/55candidates/flags прежние, runtime_verified=false. В before/after4hash tuple protected3 exactold, derivedSHA только новый23324…; оба новых maps равны. Unix timestamp/reportSHA ожидаемо новые, но значение SHA заранее неизвестно. Любое другое отличие — FAIL/addressed review, не ослабление критериев/перезапись отчёта.

Только после same-review actual report Root делает manual single-literal `load-clients.TRAFFIC_LAYOUT_SHA256` rebind на **actual r2 SHA**, затем full source freeze и3canonical builds. Сейчас driver281e6a43…/literalcbac не менялись, новый report/новый literal SHA=null/hardpending. Current load guard-v2 заморожен без правок; его old report/build pins также требуют отдельного reviewed sibling после actualr2/новых builds — эта Nav-правка не разрешает load.

Sourceprep: reverse-byte comparison подтверждает ровно один filename literal; old cbac/validator/driver/guard-v2/current active scene/source457 сохранены. No imports/Editor/CLI/tests/apps/HTTP/SQL/services/native; actual r2 report/physics/new runtime ещё не проверены. Никакого нового framework.
