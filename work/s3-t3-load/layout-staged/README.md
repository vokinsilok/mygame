# S3/T3 — initial load sites и локальные циклы

**Только STAGED, написано; actual Editor physics/native/fixture build не выполнялись.** Прочитан профиль `agents/verification/AGENTS.md`. Source/static арифметика не означает load PASS. Active source, controller, core/runtime/scenes, docs/CURRENT, БД, сеть, приложения и Unity этим исполнителем не менялись/не запускались. t3-r1 и before8 не затронуты.

Ровно четыре proposed after: `S3NavigationDiagnostics.cs` (Editor-only), `tools/s3/isolated-world.py`, `tools/s3/load-clients.py`, `tests/s3/ScenarioFixture/Program.cs`. Полные before/after, SHA manifest и `changes.patch` здесь. Новых framework, пакетов, runtime mechanics/NV/protocol/save formats нет.

## Actual Editor report до первого prepare

Новый явный `DevGame.S1.Editor.S3NavigationDiagnostics.DumpLoadSites` открывает только VIS derivative, без Save. Сохраняет existing exact-project/не-Play/dirty-scene/hash/CreateNew guards. Все три scene SHA проверяются до/после и finally. Существующие `Dump/DumpSouth/DumpTo` не менялись.

Кандидаты:11 X `[-7.5,-6,-4.5,-3,-1.5,0,1.5,3,4.5,6,7.5]` ×5 Z `[-3,-1.5,0,1.5,3]`, всего55. Каждый кандидат проверяется в центре и X±0.3 при неизменном Z:

- Настоящий downward raycast; support — static MeshCollider/TerrainCollider своего scene, без Rigidbody/CharacterController/S1Player. Box support не принимается, чтобы не размещать тело на ящике/ступеньке. Высота ground в[-0.1,0.4], нормаль валидна, slope≤45°; нижняя граница консервативна относительно имеющегося south bounds (forest около−0.045).
- Pose Y берётся **из actual hit.point.y**, плюс skin0.03 и1см clearance. Нет guessed/старого1.12. Capsule height1.8/radius0.35, query radius0.38 с skin; любой overlap отвергает точку, включая dynamic/avatar/чужие объекты. Это консервативная проверка: дополнительный capsule guard может отвергнуть часть формально пологих поверхностей.
- Между тремя pose Y перепад≤0.35; оба отрезка проверяются CapsuleCast в обоих направлениях. Поэтому endpoints не подменяют проверку самого локального коридора. Все точки в3D distance≤12 от trader(0,0,6).
- Порядок фиксирован Z→X. Выбираются первые50 полностью принятых кандидатов; skipped не заменяются копиями/произвольными offset.

CreateNew output: **`work/s3-t3-load/load-sites.json`** с `purpose=devgame-s3-qa-v1`, `kind=editor-load-sites-v1`, Unity version/UTC, scene before/after SHA, contract,50 `poses`, всеми passed/failed candidates и причинами/ground Y/slope/support/blockers. Если доступно<50, записывается `status=insufficient_sites`, `poses=[]`, затем метод бросает `S3_LOAD_SITES_FEWER_THAN_50`. Такой отчёт не принимается при prepare. Root решает геометрию; пакет сам её не меняет.

Root запускает это отдельно в чистом разрешённом Editor окне после review/apply, со своим существующим Editor executable и private log, например:

```sh
umask 077
"$S3_LAYOUT_EDITOR" -batchmode -nographics \
  -projectPath /Users/vokinsilok/DevGame/apps/unity/DevGame \
  -executeMethod DevGame.S1.Editor.S3NavigationDiagnostics.DumpLoadSites \
  -logFile /Users/vokinsilok/DevGame/work/s3-t3-load/load-sites-editor.log -quit
```

`S3_LAYOUT_EDITOR` должен быть точным уже используемым Unity Editor; здесь команда не выполнялась. Не считать exit0 достаточным: проверить supported50, actual log, SHA/dirty invariants и отсутствие `S3_LOAD_SITES_FEWER_THAN_50`. Существующий output не перезаписывается. `offline-geometry.json` этого пакета **не является** actual report и не может использоваться для seed.

## Новый sustain stand, не существующие данные

Новый optional API: `isolated.population(values, sustain_supplies, prepare_population, initial_profile, load_sites=Path(actual_report))`; CLI добавляет `population --load-sites PATH`. Sustain разрешён только при первом `--prepare-population` нового `t3-load-*`/`t3-soak-*`, baseline profile, без owner/прошлого sustain/population. Existing namespace/empty-world/account/lease/snapshot/CREATE-only guards сохранены.

`load_sites_report` сначала проверяет owned regular file/no symlink/bounds, exact actual header/contract/55 candidate accounting/50 poses, current SHA **всех трёх** сцен, finite coordinates/actual-ground-derived Y, capsule result, grid, spacing, camp/cluster radii. Это происходит **до** prove_common/account creation. Insufficient/stale/другой scene report отказывает до подготовки персонажей. Старые baseline/calendar50 outputs `initial_position(...,False)` сохранены буквально по значениям; существующий t3-r1 не пересаживается.

При новом sustain prepare immutable byte copy сохраняется `private/load-sites.json`0600, SHA и VIS scene SHA — в private config и population plan. `initial_position(...,True,layout)` берёт ровно фактический `poses[ordinal].center` с его Y; первые30 имеют placement `cluster-30`, остальные20 — `load-local`. Дополнительной раздачи/переезда существующим персонажам нет. Initial supplies20 Food/8 Water остаются прежним bounded synthetic-only кодом, не runtime refill/heal и не earned progress.

Environment добавляет только sustain metadata `DEVGAME_S3_QA_LOAD_SITES_SHA256` и `DEVGAME_S3_QA_LOAD_SCENE_SHA256`. Fixture получает `--load-sites <sameprivatecopy>`, сверяет path0600/raw hash/env/plan/header/50 poses, exact rowXYZ из отчёта и bounded camp grid/Y. Прежний hardcoded y1.12 guard заменён этой адресной проверкой. Все остальные fixture bodies, Initial/ValidateSupplies и DB/new-stand guards побайтно сохранены. Повтор/partial failure не превращается в reset/resume-обход: данные остаются для диагностики.

**Controller — другой writer.** Его будущий opt-in prepare должен явно принять путь actual report и передать новый optional `load_sites` аргумент. Текущий controller без этого должен получить безопасный отказ, не guessed poses. До его namespace/firstprepare действий root должен уже иметь actual accepted report; этот пакет controller не меняет.

## Локальное движение и честная cluster метрика

`Actor.move`: только X±0.3 от своего certified center, Z constant, tolerance0.08, walking. Центры минимум1.5м; worst phased gap0.9м; даже с двумя tolerance запаса остаётся0.74м > body diameter0.7м. Это арифметика целей, не доказательство actual native separation/arrival.

Load runner теперь отказывает старому/неподтверждённому namespace: нужен новый sustained load/soak stand и exact private report/row/hash/current scene proof. Старые t3-r1 данные не используются для нагрузки. Center задаётся `--cluster-x/--cluster-z` (default0/0), radius фиксирован10. До native boot все endpoints designated first N проверяются внутри этого круга. Для smoke5 использовать явно `--count 5 --cluster 5`;50 по умолчанию имеют30 designated.

Прежние `cluster`, `cluster_connected`, `cluster_awake_active` — designated first N, их activity/role/health выражения сохранены. Добавлены реальные counts **всех** наблюдаемых native positions: `cluster_actual_near_connected`, `cluster_others_near_connected`, `cluster_actual_near_awake_active`. Public summary явно говорит `at_least_designated_count`, `exact_total_claimed=false`. Если все50 физически останутся в этом дворе, actual-near может быть50 и others20; это не ложное «ровно30». Sleeping/awake роли, rates/input/frame/movement requirements, sleep bounds, deadlines и resource caps не ослаблены.

## Две обязательные нерешённые runtime зависимости

1. **Текущий QA helper отвергает tolerance0.08:** в `S3GameplayProbe.cs` minimum0.15. Root принял отдельную будущую QA-only правку minimum0.05 после functional freeze; core/authority не меняются. Runner имеет source preflight и до network/native выдаёт `QA_HELPER_MOVE_TOLERANCE_008_REQUIRED`, пока helper не допускает0.08. Helper здесь не правится. Нужен следующий coherent client build; текущий Mac23 **не load-ready**. Проверка source minimum не доказывает поддержку бинарника — нужны build/source pins и реальный smoke.
2. **Существующие business excursions не сертифицированы этим layout.** В `cycle` остаётся настоящий storage подход к(4,6), где известна Barrel collision; auto-shop strict-awake идёт к trader при исчерпании supplies. Они не вырезаны/не облегчены ради load PASS. Root отдельно добавит настоящий маршрут и ограничение конкурентных подходов с сохранением banking/storage/UID/rate инвариантов. До этого даже native smoke всего business runner не объявлять готовым. Layout/capsules проверяют только собственные local corridors.

После actual Editor report и разрешения этих зависимостей root отдельно проверит native5 smoke, затем ramp/50 и load/soak. Два окна/50 seeded accounts не доказывают50 active; Editor/query/static arithmetic не доказывают server movement. Mixed-rest8h не переименовывается в50 awake.

## Проверка пакета и применение

Здесь разрешены и выполняются только AST/source и offlinegeometry:

```sh
python3 -B work/s3-t3-load/layout-staged/freeze.py
python3 -B work/s3-t3-load/layout-staged/apply-staged.py
```

`source-integrity.json`: Python AST без импорта runner'ов; сравнение50 прежних baseline initial_position outputs; неизменные Actor activity/command/banking/nourish/rest/cycle bodies и health expressions/CLI limits; existing Editor dump body; весь fixture source вне двух layout guards. `offline-geometry.json` использует предложенную XZ-сетку и source200 south bounds/3 scene SHA: расстояния/радиусы проверены, **actual Y и supported count=null**.

После того же независимого review и освобождения active окна только root добавляет `--apply`. Все четыре preimage проверяются до первой записи; drift требует merge/review. Нужны actual Editor запуск, новая fixture compilation и будущий coherent load candidate. Здесь **не выполнялись** Unity/apps/C# build/tests/SQL/сеть/services/seed/reset/native. Никаких source/static PASS за runtime; процессов исполнителя не оставлено, T3 GO нет.
