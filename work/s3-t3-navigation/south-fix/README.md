# S3/T3 — южные подходы Gather/Craft

**Только STAGED.** Запись ограничена этой папкой; active runner/planner, core, сцены, AI/HP/save, native, Unity, SQL/сеть/сервисы не менялись/не запускались этим исполнителем. Root отдельно уже выполнил Native9 movement-only: этот факт включён как ограниченное evidence, не как Gather/Craft/quest PASS. Полный T3 GO не заявлен.

`after/tools/s3/provenance-route.py` — единственный файл для будущего active apply. `after/work/s3-t3-navigation/plan-path.py` — **копия только для offline планирования**, active planner не переписывается. Полные before/after, отдельные `provenance.patch`/`planner.patch`, manifest/SHA и планы здесь.

## Серверный node и физическая стойка

Production `S2SurvivalServer.GatherPositions` сохраняет source0 `(-8,.03,-12)`→Cloth2 и source1 `(8,.03,-15)`→Metal2. И begin, и finish проверяют именно 3D distance≤**2.5м** до этого source index. Пакет не меняет node, index, template, quantity, source namespace/UID/event rules/stock/серверный код.

Source0 попадает в сплошной front fence Z≈[-12.05,-11.95]; exact move к(-8,-12) — неправильная QA цель. Она сохранена в `plans/front-node0-rejected.json` как `endpoint_blocked` по actual200 collider bounds (Fence_Front_03/04). Разделены `SOURCES` (настоящие nodes) и `GATHER_STANDS`: Cloth `(-8,-10)`, Metal `(8,-13.5)`. Номинальная horizontal node distance2/1.5м; Y не задаётся движением, берётся из actual native position.

Перед настоящим Gather runner получает свежий readonly snapshot и проверяет: schema/status, точность **≤0.8м XZ до стойки** и **≤2.5м XYZ до настоящего node**. В текущем preimage отдельного0.8 source-distance assert не было; все прежние business/UID/provenance/asserts сохраняются, добавлены эти проверки. Даже если положение визуально близко к стойке, из production range оно не принимается. Сам запрос остаётся реальным `S2Action.Gather` с тем же stable operation и source index0/1; таймер/semantic replay/owner NV/event/UID proof не заменяются движением.

## Выбранные цели и actual Native9

Root evidence: `work/s3-t3-stand/stands/t3-r1/private/native-0b7c4bd507b940f99c1888a046b8faf0/summary.json`, SHA `b172c181b02263c1b37cf0e0e879bdd4610da52adbba360cf4e69e2c8c5d2a50`. Прочитан и проверен сохранённый summary+step evidence:11 шагов,24.71с, COMPLETE, final accepted397/rejected0, native exit0/lease cleanup true. Blood5000/life0 наблюдались в шагах. Это не проверка mutant HP, stock, полного player HP/damage matrix, Gather или новых quest receipts.

| Направление фиксированных goals | Статус именно направления |
| --- | --- |
| Front(.5,3.25) → Cloth(-8,-10) | Native9 steps0005→0006 выполнены |
| Cloth → GateNorth(8,-10) → Metal(8,-13.5) | Native9 steps0006→0007→0008 выполнены |
| Metal → GateNorth → Front | Native9 steps0008→0009→0010 выполнены |
| Cloth → Front | Обратное направление native leg; ещё не выполнялось |
| Front → GateNorth → Metal | Обратное направление native return; целиком ещё не выполнялось |
| Metal → GateNorth → Cloth | Первый отрезок native; GateNorth→Cloth ещё не выполнялся |

Фактические стойки root: Cloth≈`(-7.96015072,.02999976,-9.940687)`, Metal≈`(8.010955,.02999982,-13.3927813)`. Обе внутри настоящего2.5м лимита. Выбранные goals/направления и SHA proof — `plans/selected-*.json`, безопасная выборка — `native9-movement-evidence.json`. Реальное движение с accepted input и `movement_arrived` не переименовывается в идеально прямую траекторию/отсутствие контактов со всеми коллизиями.

Runner хранит только локальный `_south_source` для выбора следующего **движения**. Повторный Gather на том же node остаётся у той же стойки. Между Cloth/Metal используется gateNorth, без пересечения fence. `services()` сначала возвращает из южной стойки к Front, затем сохраняет прежние северные шаги `(0,2.4)→(0,5.2)→trader(-1.5,6)`. Bench/trader/registrar северные paths не переписываются: от Front используются уже согласованные `economic-route.py` paths; существующий trader→bench stance(-2.5,6.5) остаётся прежним. Обратные ещё не выполненные legs фактически проверит provenance8, а не этот source-пакет.

## Static планы — вспомогательные, не native PASS

Копия `plan-path.py` добавляет `--min-z -20` с проверкой coverage south dump, сохраняет native_verified=false. Expanded radius0.65 и top2.2; ignored low threshold консервативно снижен с0.55 до0.35. A* raw plans и fixed alternates с exact segment/AABB intersection сохранены в `plans/`. Некоторые более консервативные expanded Bounds предлагают лишние обходы; после actual Native9 в runner выбраны подтверждённые goals. Offline alternate не выдаётся за выполненный путь и не переопределяет настоящую physics.

Пример воспроизведения **только static** в новый output (существующий не перезаписывается):

```sh
python3 -B work/s3-t3-navigation/south-fix/after/work/s3-t3-navigation/plan-path.py \
  --dump work/s3-t3-navigation/scene-colliders-south.json \
  --start=0.5,3.25 --goal=-8,-10 --min-z -20 --radius .65 \
  --out work/s3-t3-navigation/south-fix/plans/front-cloth-another-static.json
```

Ground/steps/mesh shape и текущие динамические объекты не доказываются AABB. Helper tolerance остаётся0.15 по существующему `Actor.walk`; command≤30с, total≤900с, command budget360 и cleanup guards сохранены. Новых generic nav/RPC frameworks нет.

## Mutant: точный источник и отдельная runtime граница

Адресно разрешена цепочка без чтения/вывода всей сцены: VIS `S1Game.mutantSpawn` reference1014019176 → stripped Transform → PrefabInstance1014019172 → prefab GUID `4f78c75798f5a43dd9b051e057161a50`, `S1/Content/Generated/ZastavaPump.prefab` → marker Transform7247228044231227332. Local marker `(2,.02,-32)`; parent Anchors7172133607927193992 и root2681514024174305913 имеют identity translation/rotation/scale. Scene instance parent0, root position/rotation overrides identity, marker/Anchors overrides отсутствуют. Поэтому **source world spawn=(2,.02,-32)**. `S1Dedicated` непосредственно инициализирует `mutantPosition=game.mutantSpawn.position`.

Полная узкая transform/SHA запись — `mutant-source.json`. `StepMutant` source использует18м aggro и traderSafe12м. До **этого source origin** стойки имеют XZ distance≈24.166/19.449м; exact metal node лишь≈18.028м, поэтому выбран запас по северной стойке. Эти расстояния не доказывают текущую безопасность: **runtime mutant position/HP/aggro и source stock не читались**, AI мог изменить положение. Ничего не отключается/лечится/засевается ради passed; реальная угроза/нехватка stock остаются игровым исходом/root решением.

## Проверка пакета и передача

```sh
python3 -B work/s3-t3-navigation/south-fix/freeze.py
python3 -B work/s3-t3-navigation/south-fix/apply-staged.py
```

Только AST/source/существующий evidence: все прежние assertions и business-call AST сохраняются; `core/operation/intent/main/run` bodies exact; `SOURCES` exact; новые проверки только navigation; 3 protected scene SHA совпали с dump. Нет новых таймеров, fixture/data reset, undo Gather, stock/HP changes. Own native/Unity/SQL/services/apps/tests runs0. Native9 выполнил root, не этот исполнитель.

После адресного review root может добавить `--apply`: проверяются оба preimage и after, **пишется только active tools/s3/provenance-route.py**, planner остаётся staged. Не запускать staged runner напрямую из вложенной after папки — его ROOT рассчитан на active место. Drift требует merge/review. Root затем выполняет настоящий provenance8 accept→Gather/Craft→submit/reward→typed readback. Этот пакет не закрывает эти business/runtime проверки, reverse legs или полный T3.
