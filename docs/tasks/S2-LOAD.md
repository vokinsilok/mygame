# S2 — программные реальные клиенты T2

28.10.2026. Исполнитель load_s2. Инструментарий написан, native прогон **не выполнялся**. Полный T2 не заявлен. Unity Verification добавлен после GO координатора: `Assets/DevGame/S2/Verification/S2SyntheticDriver.cs`, отдельная autoReferenced asmdef, свежие .meta. Установка — автоматически через сохранённый `[RuntimeInitializeOnLoadMethod(AfterSceneLoad)]` и `[Preserve]`; авторскую сцену не меняет. Если конкретный Unity build не включает initializer отдельной сборки, координатор добавит компонент в сцену через Editor.

`tools/s2/load-clients.py` запускает 1–10 отдельных native executable процессов. Нужен фактический executable из уже проверенной подписанной TEST_ONLY установки профиля s2.0.1-dev; runner не заменяет launcher signature/install verification. Доступ разрешён только к loopback common и loopback игровому host. Descriptor и digest payload manifest сверяются, channel обязан быть TEST_ONLY. Старый r9 стенд не трогать.

Пример после выдачи координатором нового стенда и executable:

```sh
python3 tools/s2/load-clients.py --client /absolute/verified/Game.app/Contents/MacOS/DevGame --common http://127.0.0.1:NEW_PORT --count 10 --seconds 60 --private /absolute/private/s2-load-run --summary /absolute/evidence/s2-load-60s.json
```

Для программного прогона без окон добавить `--headless`. Сначала 60 секунд, затем 300; 7200 только после отдельного начала длительного прогона. Время замеряется монотонными часами, ограничение 1–7200 секунд. Процессы запускаются последовательно, после чего отсчитывается заданное окно наблюдения; общее elapsed включает создание аккаунтов и cleanup.

Каждый аккаунт имеет случайные login/email @invalid/password. Файлы credentials только в private каталоге 0700 с режимом 0600, аккаунты/сохранения не удаляются. Access token остаётся только в памяти runner. Bootstrap несёт nonce/common_url; каталог и admission идут через тот же JSON-lines протокол launcher bridge. Admission содержит ticket/tuple, access token туда не попадает. Ping/pong двусторонний. Необработанные stdout/stderr не сохраняются. SIGINT/SIGTERM ограничивают жизнь только собственных дочерних процессов; stop → 5с → SIGTERM → 5с → kill, revoke, ожидание stopped до 34с, logout.

Driver требует одновременно development/editor build, `--s2-synthetic-driver`, `--s1-client` и `DEVGAME_SYNTHETIC_TEST=1`; UNITY_SERVER исключён. Через normal selection hook выбирает cached каталог. Ищет настоящий spawned owner S1Player; перемещение только SetDiagnosticInput→обычный owner MoveRpc, действия только Request/SendText→серверные проверки. Движение к материалам и верстаку, паузы для gather/craft/hands/use, radio и local text. Дефицит материалов/занятый источник/серверный отказ не подменяется успехом. Микрофон автоматически не включается.

Метрики: реальное количество живых собственных native PID, online из каталога, уникальные выданные lease tuple, реальные Update frames, Position/vitals/Items replication callbacks и пройденное расстояние по серверной NetworkVariable Position. Попытки действий — именно попытки, не утверждение совершившейся транзакции. Отчёт не содержит токенов, паролей, сырых списков игроков/предметов. Минимальная online включает старт admission и может быть 0; пик не подтверждает длительное удержание 10 online. Проверка driver callbacks не доказывает все gameplay критерии T2.

Проверено: Python syntax compilation и `--help`. Не проверено: Unity compilation, встраивание runtime initializer из отдельной asmdef, native запуск, 10 active clients, 30 минут/2ч, реальные голосовые устройства. Общее Unity compilation и runtime запускает только координатор. Независимое review выполняет review_s2; собственная проверка не является приёмкой.

## Повторный вход теми же аккаунтами

Добавлен явный `--reuse-private`: передать тот же `--private` из предыдущего запуска и новое имя `--summary`. Runner читает только `client-00.json`…`client-09.json` в пределах count, не создаёт аккаунты и входит обычным `/login`; далее normal catalog/select/issue. Существующая active session не отзывается автоматически: отказ issue сохраняется. Без флага существующий credential file по-прежнему вызывает отказ, не перезаписывается.

Reuse предварительно проверяет все назначенные файлы: каталог 0700, файл 0600 текущего владельца, обычный файл без symlink/hardlink, размер не более 2048 байт, ровно login/email/password без duplicate JSON fields; login строго `s2_[20 lowercase hex]`, email точно login+`@invalid`, password в формате генератора harness. Credentials/token не выводятся. Не меняет запасы, персонажей, сохранения или старые отчёты. Проверено offline: корректное чтение, отказ на неверном режиме, symlink и несинтетическом login; Python compilation. Native повторный вход не запускался.

## Адресный survival-pair — подготовлен, native ещё не запускался

После разрешения root на запись добавлен `--scenario survival-pair` к существующему runner. Требует `--count 2 --reuse-private --seconds 360` (рекомендуемое окно480), прежний private `work/s1-local/s2-load/ten-5min-r2`; account CREATE/refill отсутствуют в этом режиме. До первого входа проверяется отсутствие постороннего online в S2. Runner управляет именованными фазами через отдельный JSON0600 в private; дополнительно он содержит только два ожидаемых публичных DG ID, полученных из owner sample самих двух strictsynthetic native процессов. HP/координат/внутренних ID/предметов/секретов в control нет; DG ID в summary не выводятся. Базовые TEST_ONLY descriptor/channel/loopback guards и native args/env guard сохранены.

Две роли driver: attacker/patient, движение обычным diagnostic input; точки(-8,-12)/(-8,-19), цель выбирается только когда виден ровно один другой player и его PublicId строго равен ожидаемому ID противоположной synthetic роли. Только Request Hands/Fire/Aid/Respawn. Один chest hit подтверждается owner BodyHealth↓/BodyBleeding>0 и actual Shots+1, помощь — BodyBleeding0 и расход ровно1бинта; дистанция≤2.5м, штатный BandageSeconds5 (15с — craft). Затем до8обычных выстрелов до LifeDead; reconnect через штатный stop/revoke/login/issue тем же пациентом, сохранение RespawnAt, ранний отказ «Возрождение недоступно», ожидание серверного RespawnAt180с, Request Respawn target1 и observed лагерь(0,.2,380). Дефицит ammo/bandage/здоровья не восполняется; незавершённая фаза идёт в not_verified, попытки отдельно от наблюдений. Микрофон/GUI/Unity не запускались.

Проверено: Python syntax и --help. C# compilation и actualnative сценарий пока не проверены; root пересобирает mac и отдельно разрешает запуск на изолированном мире без GUI-персонажа. Scope: два назначенных исходника и эта карточка.

Независимое review выявило P1 identity binding и P2 потерю метрик прежнего patient при reconnect; оба исправлены. Перед разрешением движения/боевых действий runner получает два owner PublicId из собственных native streams, валидирует формат/различие, передаёт ожидаемые публичные идентификаторы в0600control. Каждый Scenario tick сопоставляет remote.PublicId с противоположной ролью, включая reconnect; единственности online недостаточно. Reconnect дополнительно проверяет сохранение patient PublicId. Внутренние account/session IDs не передаются в control/summary. Все native попытки, включая исходный patient, остаются в `clients` summary с attempt index и всеми errors/transport/cleanup counters; exit учитывает каждую попытку. Python syntax повторно passed; native/Unity не запускались.

## gui-rescue — подготовлено для настоящего спасения GUI-персонажа

Добавлен отдельный `--scenario gui-rescue --count 1 --reuse-private --peer-public-id <точный разрешённый публичный ID>`; CLI допускает только конкретного назначенного root пациента. Используется client00 прежнего ten-5min-r2, без регистрации/пополнения. Перед входом catalog online должен быть ровно1 (GUI); каждый Medic tick требует ровно1remote и строгое совпадение PublicId с аргументом. Чужой peer блокирует любые действия.

Medic использует только owner input/Hands/Fire/Purchase/Aid/Revive и readonly server projection NPC. Сначала из(-8,-12) до8обычных выстрелов NPC с интервалом≥1с; aim учитывает штатную muzzleoffset, ждёт authoritativeyaw. При пациенте в консервативном горизонтальном коридоре любого продолжения выстрела стрельба блокируется: возможный not_verified, без обхода. Смерть NPC подтверждается только MutantProjectionReady+MutantProjectedHealth0; при ожившем NPC после этой фазы лечение останавливается.

У оператора штатно покупаются1бинт/3противошоковых/2меднабора за173₽; каждая покупка продолжается только после replicated inventory+1. В2м от пациента: бинт Aid LeftLeg, три Sedative Aid по5с, Medkit Revive15с, второйMedkit Aid LeftLeg. Каждое применение переходит дальше только после owner replicated item count−1; перед действием Hands штатно подтверждается. Успех report требует public LifeConscious; owner bleeding/shock/HP пациента остаются для независимого GUI root. Report содержит ограниченные observations/attempts/расход денег/actualShots/NPCprojection, без ID/секретов/rawstdout. Не кормит пациента, не включает микрофон.

Проверено Python syntax и --help. C# compilation/native rescue не проверены; Unity/бинарники/GUI не запускались. При невозможном безопасном NPCвыстреле, отказе применения, нехватке ресурсов — bounded timeout/not_verified, без reset/grant/прямогоdamage/heal.

Rootreview safeangle: если пациент перекрывает исходный ракурс(-8,-12), Medic выбирает одну из двух tangentточек NPC±Cross(up,patient−NPC)×8м. Для каждой рассчитывает будущий muzzleoffset и тот же консервативный горизонтальный коридор; допускает только clearance≥1.5м и точку вне trader safe12м. Выбирает больший clearance и идёт обычным input; ракурс сохраняется до движенияNPC>0.5м/новой блокировки. Перед каждым реальным Fire повторяет identity/изоляцию/исходный1.5м guard/replicatedyaw/ammo/8shotbudget. Невозможный безопасный ракурс остаётся not_verified. Sourceinspection, Unity/native не запускались.

## use-interruption — адресный native сценарий отмены Use внешним попаданием

30.10.2026. Подготовлен отдельный `--scenario use-interruption --count 2 --reuse-private --seconds 180 --headless`; разрешённое окно120–300с. Использует только два заранее назначенных прежних strict synthetic аккаунта из private aliases `client-00.json`/`client-01.json`: attacker/patient. Регистрации, покупок, пополнения, прямых damage/heal и изменений сохранений через БД в сценарии нет. Перед первым входом мир должен быть пуст, перед следующим — только собственный первый клиент; каждый driver tick требует единственного remote с точным ожидаемым PublicId и собственного owner binding. Идентификаторы остаются в private control и transient owner samples, в итоговый summary не попадают.

Пример для координатора после свежей проверенной сборки с owner Water projection:

```sh
python3 tools/s2/load-clients.py --client /absolute/verified/Game.app/Contents/MacOS/DevGameS2 --common http://127.0.0.1:5080 --scenario use-interruption --count 2 --reuse-private --private /absolute/private/use-interruption-pair --seconds 180 --headless --summary /absolute/evidence/use-interruption-r1.json
```

NPC должен быть `MutantProjectionReady && MutantProjectedHealth==0`. Живой NPC немедленно блокирует сценарий; driver его не атакует. Предусловия обоих: Conscious, chestHP≥90, Blood≥4500мл, bleeding по всем частям0. У attacker нужны заряженный патрон и бинт; у patient выбранная вода≥250мл. Дефицит/сон/отказ/смена identity/потеря изоляции не маскируются: bounded `not_verified`, без сброса состояния.

Обычным input клиенты занимают(-8,-12)/(-8,-19), затем Hands Rifle/Water. Patient запоминает точный Water UID только локально и посылает первый Use единожды. Runner видит реплицированные ActionDuration5 и ActionEnds с остатком≥3.25с, сохраняет originaldue и только затем разрешает один chestFire. Перед Fire driver повторно проверяет binding, deadNPC, позиции вне safe12м, руки, ammo, authoritativeyaw и остаток≥2.5с; повторного выстрела нет. Patient до завершения/отмены не посылает других intents.

Отмена подтверждается одновременно actual Shots+1/ammo−1, новой грудной травмой/bleeding, Conscious, ActionEnds0 минимум за0.2с до originaldue, неподвижностью≤0.15м и отсутствием эффекта Use: те же объём воды/масса, Thirst без прибавки. После originaldue+0.4с проверяется отсутствие отложенного расхода. Затем attacker обычным Hands/Aid5с останавливает bleeding с расходом одного бинта. Patient повторяет Use с тем же Water UID; успех требует ActionEnds0 после срока, вода−250мл, масса−250г, Thirst≈min(100,before+25) с допуском0.5 на обычные тики. Если после принятого попадания evidence отмены неполон, runner в пределах оставшегося окна пытается штатный Aid; исходная ошибка остаётся `not_verified`. Перед разрешением выстрела резервируется≥45с на помощь/окончание.

Owner samples идут каждые0.2с; итоговые observations ограничены128 строками, ключевые начала/окончания сохранены отдельно. Метрики содержат только необходимые owner числа/позиции и флаги; все native attempts и cleanup counters остаются в `clients`. Ping выполняется во всех ожиданиях. `done` останавливает input. WaterMl читается из `S2ItemView.Charge` только для Water: координатор меняет `S1Player.Project` на WaterMl вместо ChargeSeconds; единица Water — мл, остальных типов — секунды, wire schema прежняя. Старый executable без этой projection не подходит и завершится без refill.

Проверено: Python syntax через AST/compile без запуска клиентов. C# build, native сценарий и GUI не выполнялись этим исполнителем. Этот сценарий не проверяет Hunger0/Thirst0 physiological drift, craft+попадание и GUI/render; эти границы отдельно отмечены в summary и не становятся полной приёмкой T2. Оба существующих верстака расположены внутри safe12м, поэтому обычное внешнее попадание во время craft там недостижимо.
