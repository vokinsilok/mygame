# S2 — изолированный QA мир

Статус 30.10.2026: isolation helper, typed fixture и H0 native probe/runner написаны; actual CREATE, сборка, запуск и gameplay этим writer не выполнялись. Python AST parse двух helpers прошёл без исполнения их кода. Writer: s2_isolated_qa; область — новые helpers, ScenarioFixture, S2GameplayProbe.cs+.meta и эта карточка. Root владеет runtime/native и общим доказательством T2.

Назначение: воспроизводимые H0/Thirst0, craft, aid, restart/concurrency без изменения существующих аккаунтов, персонажей и defaultworld. Это отдельный synthetic QA мир с новым serverId и новыми UID. Его начальные материалы, ранение и simulated elapsed объявлены фикстурой; они не считаются игровым прогрессом.

## Изоляция

`tools/s2/isolated-world.py create --run <new-slug>` — явная запись только двух новых приватных БД `s2qa_<random32>_common/world` и двух новых одноимённых ограниченных login roles на уже работающем PostgreSQL16/55432. Helper читает существующий private config только при этом runtime действии, подтверждает точный cluster/data directory; start/stop/initdb существующего PostgreSQL отсутствуют. Старые роли/БД/сохранения не мигрируются и не меняются. Нет drop, reset, heal, refill, произвольного SQL или импорта старого payload. Незавершённое создание сохраняется для диагностики, повторное создание того же прогона отклоняется.

Новый `work/s2-isolated/<run>` имеет0700, secrets/manifest/evidence0600. Приватная конфигурация содержит только новые QA credentials/key и адрес PG; admin пароль не сохраняется повторно. Common слушает только loopback5180; QA world рекламируется как127.0.0.1:7877 с новым UUID. Native bundles используются root read-only, runtime ARM64 image сверяется root с `tools/s1/runtime-image.arm64.lock.json`. Helper не собирает Unity/native, не запускает сервисы/контейнеры и не посылает сигналов процессам.

Все fixture действия проверяют в обеих новых БД: prefix с точным random runId, database/user, loopbackPG, приватный `devgame_s2_qa.isolation` marker с purpose/run/server/kind и несовпадение с defaultserver. Существующий персонаж не обновляется: только `CharacterCommit(ExpectedVersion=0)` через production store; повторseed отклоняется. AccountId должен быть результатом штатного `/s1/v1/accounts` на новом QAcommon. До commit держится account row FOR UPDATE: generation0, ни lease, ни snapshot; штатный sessions/issue не может обогнать seed. Root выполняет seed до первого worldlogin.

## Контракт root route

1. Root отдельно собирает `tests/s2/ScenarioFixture/ScenarioFixture.csproj` и common/native. Этот writer сборку не выполнял.
2. Только после runtime GO вызвать `python3 tools/s2/isolated-world.py create --run <new-slug>`; PG уже должен работать. Старые процессы остаются у их владельца.
3. `python3 tools/s2/isolated-world.py exec --run <slug> -- <command>` убирает у child старые DEVGAME/PG/ASPNETCORE environment и передаёт только QA env. Например, root запускает готовый CommonServer.dll на5180 и штатно CREATE новых QA accounts. Credential values не выводить/не передавать в argv. Для native root может импортировать helper и использовать `load(slug)`/`environment(values, container=True)`, исключив у dedicated `DEVGAME_PLATFORM_DB` и `ASPNETCORE_URLS`; own Docker envfile0600, locked image, read-only mount, UDP127.0.0.1:7877→7777. TEST_ONLY DTLS leaf/key передаёт root своим прежним проверенным путём.
4. До первого sessions/issue/worldlogin: `python3 tools/s2/isolated-world.py seed --run <slug> --account-id <new-UUID> --kind <kind>`. Необязательные `--x/--y/--z` задают только начальное положение нового fixture; default(-4,.03,8) у сохранённого верстака. `--fixture-dll <path>` позволяет root использовать отдельный output сборки.
5. Root ведёт реальные native действия, bounded timing/restarts/concurrent commands и штатно завершает только собственные children/контейнер. PG не останавливать. После остановки/flush: `python3 tools/s2/isolated-world.py inspect --run <slug> --account-id <UUID> --label <after-route>`; фиксирует durable state и SHA256. Существующий evidence не перезаписывается.

`seed`/`inspect` автоматически сохраняют JSON в закрытом `work/s2-isolated/<run>/evidence`. Evidence содержит base/seeded state SHA256, proposal list и simulated seconds, до/после деньги/UID/quantity/WaterMl/массу/XP/состояние тела, seed operationId/version и readback. Для native before/after conservation root сопоставляет сохранённый seed.after с inspect.snapshot: поштучные UID и количества, деньги, water_ml, масса, ammo/XP; изменения объясняются реальными принятыми действиями, а не fixture elapsed.

## Фикстуры

| kind | Только новое synthetic начальное состояние |
| --- | --- |
| fresh | `ExpeditionState.Create`, штатный стартовый комплект |
| thirst-zero | Create + публичные `ProposeTick(<=10s, ambient20C)` до Thirst0 и ещё1 simulated second; деньги/все предметы неизменны |
| hunger-thirst-zero | То же до Hunger0 и Thirst0 (≈6000 simulated seconds), ещё1с гарантирует HP drift; жизнь остаётся Conscious, инвентарь/деньги неизменны |
| hunger-thirst-zero-craft | H0/T0 fixture выше + публичный ProposeGather(Cloth4); ткань и её новый UID объявлены synthetic initial material |
| craft | Create + публичный `ProposeGather(Cloth4)`; добавленный UID/4 ткани объявлен syntheticinitialmaterial, не игровая добыча |
| aid-patient | Create + публичный `ProposeDamage(Chest20, bleeding1)`; исходная травма объявлена synthetic, инвентарь/деньги неизменны |
| workshop-skilled | Только новый declared test character: RepairXp/CraftingXp80000 (level40), kits2 отдельных UID, Cloth6/Metal6, RifleH0/M100, ArmorVestH10/M100, Money500; initial XP/износ/броня не игровые достижения |
| workshop-unskilled | Тот же новый test комплект и износ, XP0; позволяет доказать отказ именно по навыку при наличии материалов |

H0/T0 fixture не ускоряет production tick и не редактирует existing state. Native use5s на фоне нового реального HP drift должен быть доказан отдельно после seed; compile или JSON fixture этого не доказывают. Concurrency/restart проверяют реальные production operations и durable readback; helper не подменяет их SQL. Общий онлайн10, GUI, Windows, голос и принятие владельцем остаются отдельными критериями T2.

## Native H0 маршрут

После нового QAcommon/dedicated на5180/7877: `python3 tools/s2/gameplay-probe.py --run <slug> --client <absolute-native-executable> --fixture-dll <absolute-built-fixture.dll>`. Сервисами управляет только root. Runner создаёт только один новый QA account; перед CREATE проверяет новый random serverId/key безопасным ошибочным heartbeat(capacity11):400/HEARTBEAT_INVALID до записи, чужой common отклоняется. Проверяет release TEST_ONLY и новый catalog UUID/loopback7877/online0. Создаёт отдельный0700 child directory, seedH0+Cloth4 выполняет до первого sessions/issue. Пароль/login остаются0600; stdout содержит только пути evidence.

`S2GameplayProbe` включается только development+synthetic env+QA purpose/serverId+loopback5180+`--s2-gameplay-probe`; оригинальный driver при этом не запускается. Probe использует owner `S1Player.Request` и `SetDiagnosticInput`; не пишет gameplay state, не телепортирует, не создаёт unsafeRPC и не включает микрофон. Новый arrival prompt выбирает штатным `ChooseArrival(target0)` после owner ArrivalSelectionAllowed. Наличие неожиданного второго игрока, изменение owner/life/bleeding, истечение command deadline прерывают новые действия. Item UID выбираются только из owner inventory и наружу в sample не передаются.

Фазы: native H0/T0 arrival → craft15s start → отмена обычным движением без расхода → zero input → retry craft15s на фоне реального HP drift → Water Use5s с250мл/250г → Food Use5s с1 ед./400г → штатный stop/lease cleanup → durable inspect. JSON0600 содержит наблюдённые action windows, owner projection, conservative quantities/mass и исходный stateSHA. Native durable conservation требует money/ammo/loadedAmmo0delta, вода−250мл, ткань−2, бинты+1, еда−1, масса−800г, XP general/crafting+5; по UID исчезает только съеденная еда, появляется только изготовленный бинт. Начальное fixture elapsed/XР не выдаётся за игровые достижения.

Бюджет default180с, active wait прекращается за35с до него для штатной уборки; отдельные внешние HTTP/fixture/cleanup deadlines ограничены. Ошибка и недоступное сохраняются как not_verified/failure, без попыток refill/reset. `--window` использует обычное native render окно; это не подтверждение человеческого ввода/GUI. Screenshot этим probe не заявлен.

Для root restart существуют private `signals/craft-active.json`, `signals/water-active.json` (новая запись на реальном наблюдённом action window). `--pause-at craft-start|water-start` дополнительно создаёт `restart-ready.json`, выдаёт phase=restart/zero input и держит ограниченное20с окно для lifecycle root; затем сохраняет partial result/exit1. Такой marker и остановка клиента не доказывают recovery: root отдельно перезапускает свой dedicated и проверяет новый native reconnect/durable state. Phase control JSON0600 меняется атомарно, содержит monotonically increasing sequence, точный owner publicId и12с deadman expiry. Старые command/evidence не используются повторно.

## Проверка этого шага

После отдельного GO root расширены существующие fixture/probe/runner, без нового production слоя. Литерал профиля root `s2.0.2-dev` сохранён. Новые сценарии запускаются тем же CLI: `--scenario workshop` (default300с) и `--scenario movement` (default180с). Они идут отдельно, в мире допускается ровно один native клиент; управляет common/dedicated только root route `tools/s2/run-isolated.py`. Этот writer runtime и Unity Editor не запускал.

Отдельный optional `--scenario skill-denial` (default120с) создаёт новый unskilled account и проверяет штатный отказ ProfessionalRepair/CraftMedkit по навыку при наличии kits/materials; durable readback допускает только перемещение Hands, не расход. Workshop создаёт один новый skilled account: Rifle repair52.8с start → pulse1/close0 через≈40мс (строго<120мс) → репликация ActionEnds0; close ACK latency измеряется отдельно. ACK>=120мс остаётся not_verified. Параллельно успешному Armor repair52.8с проходит original due отменённого Rifle: H0/M100 должен сохраниться без лишнего списания. Далее Rifle repair52.8с и Medkit52.8с. Успешная финальная консервация: Money465, Cloth1/Metal2/kits0, Medkit2, масса−2000г, RifleH82/M93.44 и ArmorH82/M94.24; RepairXp80010/CraftingXp80005/GeneralXp15. Сверяются exact UID/все исходные item fields/Ammo/Water после flush, исчезают только2 kit UID и появляется1 Medkit UID. Начальные XP и повреждения явно объявлены synthetic setup.

Между отдельными сценариями root штатно перезапускает свой dedicated с теми же новыми QA БД/serverId либо ждёт120с: обычный Close сохраняет detached player на120с. Peer guard не ослабляется ради следующего нового account. Сам probe lifecycle dedicated не контролирует. Поэтому XP0 проверка не встроена перед workshop в тот же300с маршрут.

Movement использует новый fresh fixture(-8,.03,10), обычный `SetDiagnosticInput` и нейтральный dev `SetDiagnosticLocomotion` с доставкой через обычный server LocomotionRpc/валидацию, обновляет intent20Гц. Проверяет по owner projection: run/sprint/walk/crouch/prone скорости, replicated Stance/Lean в обе стороны, jump height+stamina, vault с западного торца барьера(-10.5,15) вдоль его3м плоскости, ladder(12,13.2) вверх/вниз/отстёгивание, вход в воду через(-5,28)→(-5,34), Oxygen depletion→0→естественный chest damage→обычный vertical подъём/Oxygen recovery→выход. Никаких телепортов/forcedphysics/heal. Server-only swimming/ladder flags с клиента не выдаются за репликацию; доказательство — Position/7 частей тела/replicated Oxygen/Wetness/Stamina/Stance/Lean. NPC не объявляется мёртвым: посторонняя травма, bleeding/blood drop, другой игрок или жизнь≠Conscious дают честный fail. При утоплении разрешается только ожидаемое уменьшение груди, остальные6 частей и кровь сохраняются. Inventory/Money/XP остаются прежними в durable readback.

В расширенных сценариях `--window` в конце вызывает штатные dev Hud.PresentVerificationTab(1)/Game.CaptureVerificationFrame и фиксирует путь только нового PNG после запроса; это actual native UI frame и программный ввод, не человеческая GUI проверка. Микрофон не включается. Сценарии fail/timeout не меняют исходные fixtures ради passed; summary и промежуточные owner samples остаются0600.

ActualCREATE/run/build: этим writer не выполнялись по назначению. Независимое review, C#/Unity compilation и запуск нового маршрута нужны root до использования как evidence. Секреты и прежние private credentials/dumps при подготовке не читались.

30.10 root уточнил начальную точку новых workshop/H0 fixtures: (-4,.03,6.1), перед столом на1.9м, вне собственных твёрдых collider столешницы. Это initialpose только нового QAchar; существующие записи не перемещаются. Movement задаёт собственную исходную точку(-8,.03,10).
