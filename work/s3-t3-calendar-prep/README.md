# Календарный T3: staged preparation, runtime не запускался

30.10.2026. Только `work/s3-t3-calendar-prep/`; активные исходники/сцены/helper, существующие run и сохранения не изменены. `t3-calendar-r1` при подготовке не существует. Никакие приложения, Unity/C#, сервисы, сеть, БД, игровые или доменные тесты не запускались. Проверены только Python AST и безопасная справка materializer/native wrapper. **STAGED ONLY, C# не скомпилирован, native PASS/T3 GO нет.**

Пакет: `calendar.patch`, полные aftercopies `after/`, исходные копии `before/`, `beforeSHA.json`, `manifest.json`, `verification.json`, `runtime-plan.json`. Команды ниже предназначены root после освобождения общего native/source окна; исполнителем не выполнялись.

## Что делает opt-in initial profile

`baseline` остаётся значением по умолчанию. Только явные `create --run t3-calendar-r1 --initial-profile calendar-offline-v1` и первый `up --prepare-population --initial-profile calendar-offline-v1` создают новую synthetic population этого профиля. Не существует reset/reseed/migration-пути. Повтор create, повтор/частичный prepare, иной run/profile, sustain supplies, owner/population, ненулевые generation, любые leases/snapshots, characters/entities/operations/resource_generations/identities приводят к отказу. При ошибке сохраняются частичные namespace/evidence, восстановление ради passed не выполняется.

Существующий `t3-r1` не подходит. Нельзя удалить его, подставить его config/population или менять сохранённые даты. UUID сервера и двух БД, QA credentials и аккаунты генерируются заново существующим stand механизмом. Все 50 initial states имеют Format6, 7 документов — Format1. `inspect` старых строк по-прежнему читает production decoder, сообщает реальный stored Format/SourceFormat1–6 и ничего не мигрирует/не пишет. Новый guard self-check изменён5→6; readback новых записей проверяет `ExpeditionState.Format`.

Пусть `N` — единственный захваченный реальный Unix time при firstprepare, `D=N+180`. Каждый контракт создаётся обычными production constructors/rules с явно synthetic прошлым:

| Исходное состояние | Реальные production вызовы | Настоящий будущий срок |
| --- | --- | --- |
| Seller1, Cloth6; bidder2 удержано100, bidder3 удержано150 | `List(Bidding, initial100, duration86400, created=D−86400)`, `Bid100`, `Bid150`; сохранены5% commission/step | D |
| Seller1, Metal6; без ставок | `List(Bidding, initial100, duration86400, created=D+150−86400)` | D+150: отдельное окно shutdown catch-up |
| Seller1 Food1 → winner7; основное хранение заканчивается офлайн | Исторические `List`, `Bid200`, `SettleDue` при окончании торгов; полный default storage604800 | D; `NeedsLoginWarning=false`, delivery0 до реального срока |
| Faction4+member5, Personal6 | `Create/Invite/Accept/Deposit/RenewRent`; `BuyPersonalBunker/RenewRent`. Первый период включён созданием/покупкой, второй оплачен production правилом заранее; период604800 | D |
| Два шкафа, владельцы4/6, slot0, Cloth6 с конкретным UID в каждом | `BuyEquipment(leased)`, `PlaceEquipment`, `DepositCupboard`; период604800 | D |

Faction создана с12200:10000 создание,2000 в казну→renew,200 шкаф. Treasury и кошелёк4 равны0; member5 также0. Personal6 начинает5700:5000 покупка,500 renew,200 шкаф→0. Это **исходная synthetic экономика**, не реальные заработанные деньги/XP/задания. Остальная история, все50 starter UID и развитие тоже synthetic. Визиты4/5 в faction и6 в personal созданы `EnterBunker`, сохранены наружные входы. Позиции при подготовке — объявленные initial placements, не runtime телепорты. Владельческие UID/деньги/сохранения сюда не импортируются.

Даты существующих объектов не переписываются, настройки длительности не сокращаются, host/server clock override и системное время не меняются. Отказ `PREPARE_TOO_SLOW` до commit сохраняет минимум120с доD. Seed report содержит реальные D/все ID/UID/версии/балансы/историю. После commit readback сверяет сохранённые bytes. UID uniqueness проверяется между50 персонажами, шкафами и лотами; обычные product Validate вызываются перед commit. Ошибки production правил не скрываются под synthetic успешным результатом.

## Setup после согласованного source merge

1. Сверить три `beforeSHA.json` с текущими файлами. **`run-isolated.py` пересекается с `work/s3-t3-economy/fault-probe-staged`; root обязан согласованно объединить оба изменения, не накладывать один aftercopy поверх другого.** Этот пакет тот staged fault patch не меняет. `ScenarioFixture.csproj` не правится; root уже добавил `S3LiveConfiguration.cs` отдельно. Новая `CalendarFixture.cs` входит стандартным Compile glob.
2. Применить patch только в выделенном окне; собрать `ScenarioFixture` один раз и согласованные NGO204/Format6/corpse3 dedicated/native. Запустить адресные fixture guard/profile проверки после компиляции. Они пока **не выполнены**. Проверить binary SHA по фактическому coherent candidate; TEST_ONLY и normal selected release не переключать.
3. На уже готовом принадлежащем проекту PG55432 выполнить явное создание **нового** namespace:

```sh
python3 /Users/vokinsilok/DevGame/tools/s3/isolated-world.py create --run t3-calendar-r1 --initial-profile calendar-offline-v1
python3 /Users/vokinsilok/DevGame/tools/s3/run-isolated.py up --run t3-calendar-r1 --prepare-population --initial-profile calendar-offline-v1
```

Контроллер занимает common5280/world7977. Запускать лишь после освобождения root текущего controller. Namespace создаётся отдельно; normal S2/S3 данные и предсуществующие PG/Docker не останавливать. Не запускать параллельные controller/load/Editor. После firstprepare у контроллера доступны `status`, `world-stop`, `world-start`, `world-restart`, `quit` через его stdin. Полный restart controller при необходимости — `up --run t3-calendar-r1` **без** prepare/profile флагов; это старт существующего мира, не новый seed.

4. Локально материализовать приватные маршруты без запуска игры/БД:

```sh
python3 /Users/vokinsilok/DevGame/tools/s3/calendar-materialize.py --run t3-calendar-r1 --phase live --label live-r1
```

В `.../stands/t3-calendar-r1/private/calendar-live-r1/` появятся `index.json`, `timing.json`, `05-room-live.json`0600. Открывать эти данные только приватно, не печатать весь seed/world с account IDs. Материализатор не является runtime runner, не вызывает сеть/БД/дочерние программы и не зачисляет PASS. Каждый output label новый, старые результаты не перезаписываются. Его staged copy требует установки по указанному пути перед использованием.

## Bounded native маршрут — максимум900с, не soak

Root использует фактический `DevGameS3` executable из согласованного candidate; записывает его SHA и source manifest рядом с evidence. Все native операции идут через существующий `gameplay-probe.py`/owner IPC/production request/receipt, движение через настоящий сетевой ввод. Один ordinal не запускается параллельно сам с собой; перед каждым стартом root проверяет отсутствующую/expired/stopped собственную lease. `calendar-native.py` повторно использует существующий `economic-route.py.GuardedNative` для lease preflight и весь `gameplay-probe.py` для IPC/cleanup. Проверяет SHA executable и source snapshot, private index/owner/run, не допускает параллельный calendar native-wrapper. Один route≤180с; общий реальный cutoff берётся из seed N+900 с35с резервом cleanup, в отличие от ручного применения одного gameplay-probe. Helper этим пакетом не расширяется.

В реальное время `D−60` запустить **рендерящийся**, сфокусированный ordinal5; без `--headless`:

```sh
python3 /Users/vokinsilok/DevGame/tools/s3/calendar-native.py --run t3-calendar-r1 --client /absolute/verified/DevGameS3 --client-sha256 <64hex проверенного binary> --index /Users/vokinsilok/DevGame/work/s3-t3-stand/stands/t3-calendar-r1/private/calendar-live-r1/index.json --route 05-room-live.json
```

В маршруте arrival/close/view и10 интервалов по10с, snapshot+framebuffer; каждая команда≤25с, весь route≤180. Он не устанавливает absolute UTC wait: root записывает настоящий launch UTC. Если startup/падение FPS пропустили нужное окно, соответствующий checkpoint **не проверен**, run не пересоздавать. Seller1, bidders2/3 и warning recipient7 пока ни разу не входят, поэтому settlement и возврат будут действительно offline.

| Время/этап | Реальное действие и evidence | Необходимая проверка |
| --- | --- | --- |
| ДоD | Render5 в уже созданном faction visit, capture+snapshot; `inspect-world --label before-deadline` | Lot Active, escrow100/150; оба paid endsD, debt0, шкафы Cloth UID6, visits outside/invalid0; initial деньги синтетические |
| D..D+30 | Render5 получает реальное предупреждение комнаты; root сверяет фактический framebuffer, server persisted InvalidSince и timestamps | Вещи не исчезли; доступ/операции закрыты сразу; предупреждение около30с, безопасная позиция только после InvalidSince+30. Кадр после eviction не доказывает предупреждение до него |
| D+35..D+120 | После завершения render5/cleanup дать controller `world-stop`; подтверждение `S3_QA_WORLD_STOPPED`. Сохранить readonly `inspect-world --label stopped-before-outage` | Primary lot Pending/Sold, seller balance+142(150−round7.5), loser2+100, winner3 без второго списания; unbid lot всё ещё Active; debt faction2000/personal500; оба шкафа сохранены, leases истекли; visits безопасно закрыты либо конкретный gap safe exit |
| Не раньшеD+160 | `world-start`, ждать реального READY до новых клиентских ставок | Unbid lot Pending/Expired, listing fee не возвращена. Primary settlement operation/credits/UID не изменились повторно; долг не вырос/не перезаписался, contents сохранены |
| После READY | `inspect-world --label after-restart`; inspect персонажей1/2/3/4/5/6 по private account IDs из seed | Durable версии/bytes, точные деньги относительно initial report; сравнение primary SettlementOperationId между stopped/after-restart |

Пример readonly команды:

```sh
python3 /Users/vokinsilok/DevGame/tools/s3/isolated-world.py inspect-world --run t3-calendar-r1 --label after-restart
```

Для персональной inspection используется тот же CLI `inspect --run t3-calendar-r1 --account-id <ID из приватного seed> --label after-restart`. Аккаунт не придумывать, не копировать в публичный отчёт. Проверить реальные `format` и `snapshot`, readonly не переписывает формат. Для snapshot isolation при критичном сравнении остановить только world; common и PG сохраняются.

Если требуются phase files вместо stdin, существующий controller принимает `--phases <существующий0700каталог>` и приватный `request.json`0600 ровно `{purpose,run_id,nonce(32hex),number(int≥1),phase:"world-stop"|"world-start"}`. Следующий request атомарно заменить через existing `isolated.replace_private`; дождаться `response.json` с теми же purpose/run_id/nonce/number/phase и completed=true. **Не писать в phase-каталог чужого/t3-r1 controller.** ACK доказывает lifecycle, timestamps и durable readback проверяются отдельно.

## Collect/refund, отказ renew и выдача сохранённых вещей

После fresh `inspect-world after-restart` материализовать `--phase collect --world <полный путь evidence/inspect-world-after-restart.json> --label collect-r1`. По `index.json` последовательно выполнить generated routes3/1/2 через `calendar-native.py --index <phase index> --route <точное имя из index> --run t3-calendar-r1 --client <binary> --client-sha256 <SHA>`. Для этих денежных/UID шагов wrapper автоматически использует headless,≤180с и общий N+900 cutoff. Все конкретные lot ID/version берутся из durable world; receipt операции UUID5 стабильны. Выдача3 передаёт Cloth UID,1 — Metal UID; повтор *того же* operation должен вернуть `replayed=true`, новая операция с прежней версией должна отказать. Заключительные view+inspect подтверждают ровно один UID в инвентаре, Item=null/Issued в lot, тот же денежный результат. Ни headless, ни RTT не доказывают видимость arrival warning.

Материализовать `--phase rent-recovery --world <тот же private world> --label rent-r1`. Из `index.json` выполнять **в порядке**:4 insufficient-rent,6 insufficient-rent,0 fund-rents,4 renew-faction,6 renew-personal. Первые две quote должны отказать по средствам/казне; сверить сообщение причины и неизменённые деньги/debt/конец, а не только response_error. Owner0 обычным bank quote/transfer даёт4 сумму4000 и6 сумму1000 из его synthetic баланса с реальными fee. Leader4 кладёт4000 в treasury и платит долг2000+новый период2000;6 платит500+500. Это новые реальные runtime операции с receipt, не DB refill/admin-money/reset. Проверить exact UTC ends=подтверждение+604800, debt0 и нулевые treasury/кошельки4/6; просроченные шкафы **не продлевать**.

Сохранить новый `inspect-world --label rooms-renewed`, материализовать `--phase withdraw --world <evidence/inspect-world-rooms-renewed.json> --label withdraw-r1`. Запустить4/6 routes последовательно: настоящий подход к наружному входу, `EnterBunker`, подход к точному шкафу, отказ DepositMetal из-за истёкшей аренды оснащения, успешный Withdraw прежнего Cloth UID6. Не обойти закрытую комнату удалённым меню. Заключительные `inspect-world` и character readback проверяют оба пустых шкафа/те же equipment ID/lease, тот же Cloth UID единожды в инвентарях, Metal не списан. Это доказывает сохранность до восстановления доступа и withdrawal-only истёкшего шкафа.

Все generated routes содержат `expected_owner` в index; wrapper передаёт значение в existing helper как `expected_owner` и проверяет его при повторных входах. `allow_error` дополнен строгим ожиданием `status=response_error`; конкретную серверную причину root оценивает по private шагу. Не менять known-failed ожидания/права/позиции/деньги ради зелёного результата.

## Mandatory warning7: точный оставшийся transport gap

ПослеD offline7 должен иметь Pending lot, NeedsLoginWarning=true и OfflineWarningDeliveredUnixSeconds=0; удалять вещь пока нельзя. Перед его первым входом root должен иметь **рендерящийся и сфокусированный клиент**, capture/repaint окно и исходный snapshot.s3_control_blocked. Текущий `S3GameplayProbe.Snapshot` экспортирует block/frame/actual_screen_readback, но **не экспортирует actualRepaint конкретного warning key, время source OnGUI repaint либо room Say delivery**. `economic.Actor.boot()` ждёт снятия block, поэтому тоже пропускает нужную границу и не годится для доказательства mandatory warning. Специальный mocking/fake `warning-delivered` здесь не делается.

Точные root checkpoints после согласованного helper/UI окна:

1. До допуска к движению наблюсти mandatory warnings[lot/kind/token] и snapshot.s3_control_blocked=true. Прервать до first **actualRepaint** и проверить durable delivery0; при повторном входе warning обязан остаться. Если гарантировать capture до repaint текущим helper нельзя — этот пункт не проверен.
2. В renderer `S3Hud.OnGUI` (mandatory/notice branch) реальный `EventType.Repaint && Application.isFocused` добавляет WarningKey в paintedWarnings. Нужен диагностический **actualRepaint** этого точного key/frame/UTC, framebuffer того же окна и последующий production `warning-delivered` receipt/ACK. Не вызывать `warning-delivered` напрямую из QA route: это заменило бы доставку требованием самого теста.
3. После durable delivery timestamp>0 control разблокируется без кнопки «прочитано». Stop/reconnect/restart и новый private readback должны сохранить ровно тот же timestamp, token/deadline и отсутствие нового срока. Screenshot или исчезнувший баннер поодиночке не дают PASS. Runtime extra deletion через default86400 после реальной доставки этим≤900с маршрутом **не проверяется**; ждать сутки либо отдельный явно synthetic historical-delivery fixture, не уменьшать время/менять текущий lot.
4. Для комнаты5 нужен аналогичный семантический event реального `Say`/render30с и SafeExit+persisted InvalidSince. Сейчас видимость может подтвердить root кадрами/видео и адресным просмотром, автоматического actualRepaint свидетельства нет. Server ledger/snapshot без renderer не доказывает текст на экране.

Root отдельно согласует эти диагностические точки с текущими native/UI и fault-helper patch. Этот пакет active/staged helper не расширяет. Без них материальные calendar/UID шаги можно выполнить с отдельным результатом, а полную warning delivery проверку оставить **не проверено**.

## Cleanup и итог

После каждого route существующий helper штатно закрывает **свой** native process, отзывает свою lease и делает logout. Сверить native summary `lease_cleanup_confirmed`, реальный exit и отсутствующий активный ordinal. После последнего readback дать **своему** calendar controller `quit`, дождаться world/common STOPPED, проверить освобождённые5280/7977 и отсутствие собственных native процессов. PG55432/Docker Desktop не останавливать. БД, credentials и private failed evidence сохранить0700/0600; удаление/reset/restore/money rollback не нужны. Отчёт должен разделять скомпилировано, выполненные runtime checkpoints, непроверенную видимость и T3 verdict. Нельзя объявлять весь runtime PASS по завершению materializer/gameplay-probe.
