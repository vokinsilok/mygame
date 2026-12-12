# S2 — native граничные условия

Статус 30.10.2026: исходники подготовлены; runtime/сервисы/Unity/ScenarioFixture build этим исполнителем не запускались. Область: новый `tools/s2/boundary-probe.py`, новый `S2/Verification/S2BoundaryProbe.cs` с новым .meta, исходник `tests/s2/ScenarioFixture/Program.cs` и эта карточка. Существующие gameplay/load/fault helpers, текущий fixture DLL, пользовательские персонажи и default world не изменялись.

Назначение — закрыть связный пакет native T2 по INV-001/003, CRA-001, HP-004, BAL-036/037 через обычные `S1Player.Request`, owner replication и настоящий PostgreSQL readback. Канон: [жизнь персонажа](../spec/04-character-life.md), [предметы и производство](../spec/05-items-combat-crafting.md), [числа](../spec/18-balance.md). Начальные материалы/повреждение/elapsed явно synthetic и не считаются игровым прогрессом.

## Интеграция и запуск

Root добавляет только `"--s2-boundary-probe"` в существующий allowlist `S1Game.TrySelectSyntheticWorld`. Класс `DevGame.S2.Verification.S2BoundaryProbe` самостоятельно создаётся через `[RuntimeInitializeOnLoadMethod(AfterSceneLoad)] static Boot()`; дополнительный `AddComponent` не нужен. Новых server RPC, bypass gameplay или production архитектурного слоя нет. Обёртка выдаёт клиенту только штатные launcher login/catalog/ticket/admission IPC.

Нужны отдельная новая сборка ScenarioFixture DLL и новая Mac native сборка с этим probe/allowlist. Изменений gameplay dedicated нет: новый C# probe полностью под `(DEVELOPMENT_BUILD || UNITY_EDITOR) && !UNITY_SERVER`. Старый DLL и текущие native процессы не заменять во время уже идущего lifecycle прогона.

Перед запуском root поднимает собственный изолированный мир/common5180/UDP7877 с `s2.0.2-dev`/NGO202 и выбранным TEST_ONLY release. Между режимами root штатно перезапускает только собственный QA dedicated или ждёт полного120с удаления detached bodies; helper сам сервисами не управляет. Посторонние/старые QA клиенты не допускаются, peer guard не ослабляется.

```text
python3 tools/s2/boundary-probe.py --run completion-20261030-r1 --mode materials --client <absolute-native-executable> --fixture-dll <absolute-new-ScenarioFixture.dll>
python3 tools/s2/boundary-probe.py --run completion-20261030-r1 --mode overweight --client <absolute-native-executable> --fixture-dll <absolute-new-ScenarioFixture.dll>
python3 tools/s2/boundary-probe.py --run completion-20261030-r1 --mode stock-race --client <absolute-native-executable> --fixture-dll <absolute-new-ScenarioFixture.dll>
python3 tools/s2/boundary-probe.py --run completion-20261030-r1 --mode sleep-wake --client <absolute-native-executable> --fixture-dll <absolute-new-ScenarioFixture.dll>
python3 tools/s2/boundary-probe.py --run completion-20261030-r1 --mode process --client <absolute-native-executable> --fixture-dll <absolute-new-ScenarioFixture.dll>
```

Общий бюджет300с: активная часть≤240с, остаток на штатный stop/lease cleanup/readback. `--window` открывает настоящее native окно и не подтверждает человеческий ввод. Микрофон отсутствует. Собственные children при ошибке убираются ограниченно; любое fallback termination/неизвестный результат запрещает passed.

## Gate и фикстуры

До CREATE Python подтверждает exact own common key/serverId через существующий ошибочный heartbeat preflight; проверяет profile/release payload hash и TEST_ONLY. Только затем создаёт новые стандартные QA accounts, сохраняет credentials0600 в каталоге0700 и до первого admission вызывает production `CharacterCommit(ExpectedVersion=0)` через typed ScenarioFixture. Повторного seed/CREATE того же персонажа, heal/reset/refill и произвольного payload нет. Точные DB name/user/isolation markers проверяются fixture в обеих новых QA БД как прежде.

Новые allowlisted fixture kinds:

| kind | Объявленное начальное состояние только нового account |
| --- | --- |
| boundary-materials | Fresh + Cloth1 через публичный pure Gather; недостаточно для бинта из2 ткани. |
| boundary-overweight | Public pure Gather добавляет отдельные Metal20 stacks при надетом рюкзаке, пока масса>25кг, оставаясь ниже45кг; затем public ProposeEquip снимает рюкзак без уничтожения вещей. Money/ammo/UID сохраняются. |
| boundary-sleeper | Pure ticks3600 simulated seconds при20°C создают Fatigue60; затем Chest20/bleeding0. Это исходная усталость/травма, а не реальное ожидание или атака. |
| boundary-dirty-water | Один дополнительный distinct contaminated Water1000ml UID через pure GatherNutrition; обработка должна изменить именно этот UID. |

Старые fresh/H0/craft/aid/workshop branches не менялись. Readonly snapshot дополнен Sleeping/Fatigue/CarryLimit. Новый typed `inspect-stock` читает **только** известный production source3: `DeterministicId(serverId,"s2-source-3")`, kind=`harvest`, Format1/2 payload Count/Elapsed. При отсутствии entity возвращает явно помеченный production implicit default5; запись/создание/сброс stock отсутствуют. Старые wrapper CLI не расширяются: новый runner вызывает новый typed DLL напрямую со scrubbed QA environment и сохраняет его полный evidence приватно.

NEW camp fixture footY.09 учитывает настил сцены: центрY.03, размер8×.06×8, z376..384/topY.06. Existing failed chars не перемещаются. NEW source3 fixtures имеют footY.75 приx−5.7/−4.3,z28: существующий collider step занимает x[−6.5,−3.5],y[0,.7],z[27,29]; прежнийY.03 находится внутри него. Existing chars/DLL не меняются.

## Наблюдаемые маршруты

`materials`: один новый actor у верстака(-4,.03,6.1), штатный CraftBandage на своём Cloth1. Нужен именно native S2 ответ «Нужно две единицы ткани» при ActionEnds0. После ещё3с native digest/money/weight не меняются; durable inspect требует exact прежние UID/quantity/поля/массу/деньги/ammo/XP, Craft=null и отсутствие результата. Истёкший deadline без ответа не проходит.

`overweight`: один actor у лагерного торговца(0,.09,384), достаточный баланс500₽ и масса выше собственного лимита. Обычная Purchase(Saline) должна вернуть именно «Превышен допустимый вес», без списания денег/stock item выдачи/смены UID/массы. Материалы фикстуры и снятие рюкзака объявлены отдельно и не приписываются native действию. После3с подтверждается native digest и полный durable inventory/money/ammo/XP conservation. Ошибка дистанции/навигации не считается проверкой перевеса.

`stock-race`: два новых fresh actor у сырой воды(-5.7,.75,28)/(-4.3,.75,28). Typed readonly читает текущий stock; при0 либо близком пополнении (Elapsed≥1500с) сценарий честно не проходит без refill. Actor0 обычными завершёнными Gather5с доводит имеющийся stock до1; подготовительные реальные выдачи учитываются отдельно. Повторный actual readback должен показать1. Затем общий future server-time barrier отправляет два обычных Gather(target3), наблюдаются одновременно два ActionEnds окна длительностью5с и spread Request≤350мс. Требуются ровно один native winner(+1000ml), один S2 отказ source_busy/source_empty, финальный stock0. Durable inventories обоих accounts содержат суммарно ровно одну дополнительную race Water UID плюс явно учтённые подготовительные выдачи: каждый UID quantity1/Water1000ml/масса1100г/contaminated, оригинальные UID/поля/деньги/ammo/XP сохранны. Это конкуренция за последний общий stock; corpse race этим режимом не заявляется.

`sleep-wake`: два новых account у запасного лагеря(0,.09,384)/(0,.09,386). Пациент обычным Sleep входит в persistent Sleeping;15 реальных секунд сна уменьшают Fatigue минимум на2, Chest80/кровь/предметы не восстанавливаются. Второй actor вызывает обычный Wake с точным public InteractionClient пациента. Нужен native Sleeping=false пациента и последующий durable Sleeping=false/Fatigue ниже начального. Exact body HP/bleed/blood/UID/поля/money/ammo/XP обоих сохраняются: WakeOther не лечит и не расходует чужой предмет.

`process`: один actor у верстака с declared contaminated Water1000ml. Обёртка передаёт конкретный свой fixture UID; C# перед Request проверяет, что этот UID принадлежит owner и имеет Water template. Наблюдаются ordinary ProcessNutrition5с и ответ «Пища или вода обработана». Durable inspect требует того же UID/объёма/массы, только Contaminated=false и General/CraftingXP+5, без остальных item/vital изменений. Вода не пьётся; случайное20% отравление/его отсутствие не объявляется доказательством болезни.

## Строгость и пределы

Native gate требует development build, `!UNITY_SERVER`, explicit boundary CLI, synthetic env, exact QA purpose/server UUID≠default, loopback5180 и выставленный обёрткой после проверки `DEVGAME_S2_QA_TEST_ONLY=1`. Control0600 меняется атомарно с monotonic sequence и12с deadman. Ни один запрос не идёт до полной owner projection(AvatarReady/7 BodyHealth/7 BodyBleeding/Items/PublicId). После первого полного sample утрата projection/connection/identity — ошибка.

В solo режиме допустим0 других players; в pair — ровно один с точным public peer ID. Чужие owner-only vitals/items не читаются: состояние каждого подтверждает собственный клиент; чужая готовность использует только AvatarReady/PublicId/InteractionClient. Отсутствующий initial peer ждётся, потерянный уже связанный peer либо лишний peer прерывают действия.

Обёртка требует process/reader alive, heartbeat≤15с, fresh sample≤1.5с, errors0/отсутствие abort. Штатный native exit0 и lease cleanup обязательны у каждого actor. Новый Client.stop перехватывает попытки terminate/kill существующего base stop и сохраняет boundary_cleanup_fallback/счётчики. Любая такая попытка запрещает passed даже при последующем exit0/cleanuptrue; fallback внешней уборки учитывается так же. Полные IDs/credentials/raw readback/private paths остаются в `native-boundary-<random>/summary.json`/fixture JSON0600. `public-summary.json` создаётся по allowlist: только этапы, булевы conservation, числа и SHA набора UID, без raw identity/payload/паролей/ключей.

Injured-leg speed/arm modifiers, случайная болезнь от грязной воды, first-after-boot camp choice/no-repeat не подтверждаются этими режимами. Они требуют отдельных адресных native маршрутов; новый производственный API ради них не добавлен. Runtime passed, independent review, C# compilation и полная готовность T2 пока не заявлены.

Статическая проверка: Python AST и однократный `--help` завершились exit0; helper executable. Новый Unity .meta GUID найден только в своём файле. C#/fixture compilation ещё не выполнялась. Нативные/БД/сервисные прогоны этим writer запрещены и не выполнялись.
