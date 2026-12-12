# S2 — native lifecycle QA

Статус 30.10.2026: `tools/s2/lifecycle-probe.py` написан; native runtime этим исполнителем не запускался. Область — этот helper/карточка; по отдельному exclusive GO координатора уточнены только `signal_active`/`pause_if_requested` в существующем `gameplay-probe.py`. Production C#, Unity, сцены, сервисы и сохранения не изменялись.

Назначение: оставшиеся lifecycle проверки T2 через настоящий native client и production PostgreSQL store в уже созданном isolated QA мире. Вход — [S2](S2.md), [изоляция и typed fixture](S2-ISOLATED-QA.md), LIF-001 в [каноне жизни персонажа](../spec/04-character-life.md). Фикстуры и начальные ресурсы явно synthetic; создание/изготовление/лечение ими не выдаются за игровой прогресс.

## Запуск координатором

Использовать текущий собранный `s2.0.2-dev`/NGO202 с owner projection readiness. Координатор заранее поднимает свой `run-isolated.py --run <slug> --phases <absolute-private-phase-directory>` на common5180/world7877. Ключи, UUID мира/аккаунта и логины остаются в закрытом QA каталоге. Должен быть ровно один клиент; между отдельными сценариями нужен обычный restart собственного QA world, чтобы старое detached тело не пересекалось со следующим account. Peer guard не ослаблять.

```text
python3 tools/s2/lifecycle-probe.py --run <slug> --mode craft-restart --client <absolute-native-executable> --fixture-dll <absolute-ScenarioFixture.dll> --phases <absolute-private-phase-directory>
python3 tools/s2/lifecycle-probe.py --run <slug> --mode water-restart --client <absolute-native-executable> --fixture-dll <absolute-ScenarioFixture.dll> --phases <absolute-private-phase-directory>
python3 tools/s2/lifecycle-probe.py --run <slug> --mode aid-restart --client <absolute-native-executable> --fixture-dll <absolute-ScenarioFixture.dll> --phases <absolute-private-phase-directory>
python3 tools/s2/lifecycle-probe.py --run <slug> --mode freeze --client <absolute-native-executable> --fixture-dll <absolute-ScenarioFixture.dll> --phases <absolute-private-phase-directory>
```

Бюджет каждого сценария300с, последние35с зарезервированы на уборку; неполный маршрут/ошибка/stale sample не дают passed. `--window` открывает native render окно, но не подтверждает человеческий ввод. Микрофон не включается. Helper не собирает native/fixture, не создаёт БД и не управляет default world/common/PG.

## Craft / Water restart

1. Дочерний существующий `gameplay-probe.py --pause-at craft-start|water-start` проходит own-key common preflight, создаёт ровно один новый QA account и один H0/T0+Cloth4 typed fixture до первого worldlogin. Новый account не совпадает с ранее существующим персонажем. Все дальнейшие подключения используют тот же account без повторного CREATE/seed/reset/heal.
2. Обычные `S1Player.Request` начинают Craft15с либо Water Use5с. Water маршрут доходит до полностью завершённого бинта: Cloth2/Bandage3/Water1000мл/Food1. Craft маршрут начинается с Cloth4/Bandage2. Смена control на `restart` оставляет zero input и не отменяет действие отдельным RPC.
3. Private `signals/restart-ready.json` появляется только после свежего actual `restart_stage_ready`. Он содержит исходный action snapshot, ready snapshot и timestamps одного monotonic clock. Обёртка проверяет точные owner/server/control/stage, неизменный исходный due, duration15/5, sample age≤1.5с и `due−server_time−sample_age>0.5с` непосредственно перед запросом остановки. Просроченный marker отклоняется без повторной выдачи ресурсов.
4. Обёртка атомарно пишет только root phase request: `phase/nonce/number`. `world-stop` ACK принимается лишь с тем же nonce после фактической остановки собственного контейнера контроллером; затем запрашивается `world-start` и ожидается ACK готового мира. Это **штатный graceful restart**. Аварийный crash/kill процесса этим маршрутом не подтверждается. Начало stop до due не означает, что сама остановка завершилась до due: durable no-result проверяется отдельно.
5. Paused runner намеренно заканчивает `exit1/not_verified=restart_requested...`. Он никогда не объявляется passed. Отдельно обязательны его native exit0, errors0, точный partial result и подтверждённый lease cleanup; иная ошибка/неизвестный commit/readback прекращают маршрут.
6. Новый `ProbeClient` subclass из существующего gameplay helper проходит обычный login/ticket/admission тем же account. Control=`hold`; допускается только штатный first-after-boot `ChooseArrival(0)`. Требуются свежая полная owner projection, тот же owner, Conscious/bleeding0 и отсутствие ActionEnds. После достаточного нового окна (15/5с+2с) не должно появиться отложенного результата/relief/расхода.
7. После штатного stop/lease cleanup выполняется typed readonly inspect. Persistent Craft должен быть null после `PrepareCharacter`. Exact UID/item fields сравниваются с seed и pre-reconnect readback: в craft route новых UID и расхода нет; в water route остаётся ровно один ранее изготовленный Bandage UID, Cloth−2, Bandage+1, mass−150г и General/CraftingXP+5. Объявленное перемещение Water в Hands и предыдущего предмета из Hands разрешается; прочие поля неизменны. Water1000мл, Food1, money/ammo/loadedAmmo неизменны. После reconnect не меняется ни один item field/UID. H0/T0 остаются0, тело естественно теряет HP, healing/bleed/injury не допускаются.

## Aid restart

Для пары используется существующий `S2SyntheticDriver.Scenario`/`load.Client`, без нового C# API. После own-key/TEST_ONLY preflight создаются ровно два новых account/typed fixture: actor=`fresh` в(0,.03,382), patient=`aid-patient` в(0,.03,380), у запасного лагеря вдали от NPC. Chest20/bleeding1 пациента явно начальная травма, не результат выстрела. До связывания точных двух owner PublicId control=`done` с пустыми IDs; rendezvous/wound/kill не включаются.

Полная свежая проекция требует двух живых native process/reader, errors0, avatar/streaming ready, actorChest100/bleed0, patientChest80/bleed1, Bandage2 у обоих. Затем control=`aid` вызывает у actor штатные Hands(Bandage)/AidChest5с. Existing C# каждый tick требует ровно одного другого player с точным ожидаемым peer; actor подходит к `peerPosition+forward2`, patient стоит. Обёртка принимает только наблюдённый `scenario_step1`, ActionDuration5 и original ActionEnds с консервативным остатком>0.7с перед root world-stop request. Existing driver выдаёт sample раз в2с; его допустимая свежесть≤2.5с, фактический возраст вычитается из due. Устаревшее/слишком позднее окно даёт fail без ослабления проверки.

После actual stop ACK оба старых клиента штатно закрываются с lease cleanup; typed readonly inspect проверяет отмену до запуска нового мира. Затем world-start ACK, оба тех же account подключаются в `done`, наблюдаются ещё≥7с и штатно закрываются. Финальный typed inspect требует Chest80/bleed1 пациента без лечения, actorBandage2 без расхода, точные прежние UID/quantity/поля всех предметов и money/ammo/water/mass/XP. У actor разрешён только объявленный Hands(Bandage) slot transition; после reconnect нет новых изменений предметов. Patient blood естественно уменьшается от исходной травмы и не пополняется; actor не получает травму/bleeding. Это реальная прерванная помощь другого игрока и PostgreSQL readback, без self-use/мока. Слишком медленный graceful stop может честно дать лечение/расход и fail.

## LIF-001 / freeze

Создаётся отдельный новый `hunger-thirst-zero` fixture и обычный native hold. После обычного Close и обязательного lease cleanup выполняются actual readonly inspect: примерно через2с после наблюдённого выхода native, не раньше125с, затем ещё15с после завершения предыдущего readback. Если уборка пропустила раннее окно, маршрут завершается ошибкой. Мир на этом маршруте не останавливается и phase requests не отправляются.

За период early→125с нужны естественное падение HP, H0/T0 и сохранные exact inventory UID/поля/money/ammo. Между125с и ещё15с должны полностью совпасть durable `state_sha256`, version и snapshot. После этих readback штатный reconnect того же account подтверждает живой native world и отсутствие healing; затем опять обязательны native exit0/errors0/lease cleanup. Helper фиксирует отсутствие своих restart requests; внешнее управление миром во время прогона не разрешено и непрерывный uptime отдельной метрикой этим маршрутом не заявлен. Начальная фикстура и ускоренные pure ticks не считаются этим120с наблюдением.

## Защиты и evidence

Новый каталог `native-lifecycle-<random>` имеет0700, JSON0600. `summary.json` содержит private ссылки и identity для координатора. `public-summary.json` построен по allowlist: итог, этапы/метрики, conservation, хеши наборов UID/state; без raw UUID/publicId/login/password/ticket/key, payload и private путей. Raw native stdout/HTTP ошибки не публикуются.

Свежесть gameplay sample≤1.5с (existing pair driver≤2.5с при sample interval2с), heartbeat≤15с, живой native process/reader, errors0, точный owner и abort guards обязательны для принятия наблюдения. Typed inspect проверяет isolated marker/DB identity через существующий fixture. Unknown seed/commit, неподтверждённый дочерний cleanup, nonzero native exit и fallback termination запрещают passed. На ошибке разрешена ограниченная уборка только собственных native children/своей выделенной process group; world/common/PG сигналы не посылаются. В cleanup не применяется reset/reseed/удаление сохранений.

Статическая проверка этого шага: Python AST lifecycle/marker helper и однократный `--help` завершились exit0; после расширения новым aid mode адресный AST recheck также прошёл. Новый helper имеет executable bit. Native/PG/сервисные прогоны, независимое review и full T2 этим документом не подтверждаются.
