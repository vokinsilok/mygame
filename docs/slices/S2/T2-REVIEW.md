# S2 / T2 — независимая проверка

**Актуальный итог 30.10.2026: T2 GO в согласованной владельцем области; S2 готов к приёмке.** Windows runtime и физический второй компьютер исключены владельцем и не считаются passed. Приёмка S2 владельцем отдельно не объявлена. Итоговая сборка — s2.0.2-dev-macos-r6/sequence29. Ниже сохранена хронология, включая ранние незавершённые и failed результаты.

## Хронология


28.10.2026. Режим QA. Проверяется чужой интегрированный S2, профиль s2.0.1-dev/NGO201. **Полный T2 не пройден. Приёмка владельцем не предполагается.** Продукт не исправлялся; Unity Editor, ownerstand r9, действующие миры и пользовательские сохранения не изменялись.

## Выполнено

Новые адресные probes: `tests/s2/DomainProbe` и `tests/s2/StoreProbe`. Команда: `dotnet run --project tests/s2/DomainProbe`; для StoreProbe требуется приватная DEVGAME_WORLD_DATABASE. .NET10 на macOS; это нейтральные C# проверки, не Unity gameplay/Windows.

DomainProbe — **39 passed**. Независимый handcrafted Format1 ровно97байт с18ammo/1500/quest2/stash, сохранение заданных rifle/detectorUID без наград; независимая запись Format2 и миграция3 с сохранением всех UID; truncated/invalidbool/trailing bytes. Только руки, порция250мл/+25жажды/−250г, отсутствие изменений входного снимка. Craft reserve/cancel/complete/replay, сохранение материалов при отказе overweight. Death−5% один раз, перенос всех UID/графов, respawn запрещён179с/разрешён180с, без повторной выдачи денег; loot дерева с UID и отказ expiredcorpse. Revive только другого медика/medkit, blood2999 отказ, shock40 отказ, bleeding отказ, blood3000/shock39 успех; saline+500/−15 без самопробуждения. Сон блокирует обычные действия; кислород расходуется лишь переданным временем simulation; publicID стабилен128бит.

StoreProbe — **16 passed на настоящем PostgreSQL16**, отдельная БД `devgame_s2_qa_20261028` в существующем локальном кластере55432. Миграции001–004 применены только к этой QA БД. Нет новых сервисов/фоновых процессов. Параллельные retries одного запроса дают durable replay; изменённый payload запрещён. Actor+patient+corpse реальные CAS/race/rollback, ровно один победитель и согласованные версии. Старый receipt сохраняет исходные версии после новых commit. Callsign case-insensitiveunique с rollback персонажа, immutablepublicID. Legacy/multiaggregate namespace общий, fingerprint различается. Corpse+receiver+resource ownership transfer сохраняет UID/generation; staleowner откатывает character/entity. Retirement сохраняет current Consumed без нового поколения; replay корректен.

До проверок записаны SHA256 критичных product/domain/store/schema файлов: `work/s2-t2-review/baseline.sha256`. После пакета product drift0: `work/s2-t2-review/source-drift.json`. Сводные выводы: `work/s2-t2-review/domain.log`, `work/s2-t2-review/store.log`; каталог0700, строки подключения/пароли/содержимое PM не записаны. QA БД сохранена, живые БД не удалялись.

## Review интеграции

Адресно просмотрены lifecycle/input/lease/detachedbody120с/freeze, NLR5Гц/ban, timedhands/aid/loot, neutralAvatar locomotion, PM ACK/communication bounds. Код отзывает authority/input до retainedbody; physiology допускает detachedbody, Freeze удаляет его после успешного SavePose. NLR проверяется0,2с, durableban4часа. LocomotionRPC принимает намерения/sequence/bounds с owner/authority guards; collision/position рассчитывает сервер. Инвентарь corpse/unconscious выдаётся отдельным адресным inspect после проверки состояния/дистанции; общий snapshot использует allowlist.

PM ACK callback связан с текущей session/получателем; сообщение удаляется из persisted inbox только после клиентского ACK; подтверждение клиенту следует после durablecommit. Неопределённый исход повторяет тот же request; известный CAS rollback перечитывает inbox. OfferedID/session guards и bounded pending queues присутствуют. Voice320samples/16кГц,55frames/s, boundedtext500символов/5за10с; клиент не выбирает trustedidentity/позицию. Это чтение кода, сетевые потери/реальные устройства таким review не доказаны.

В проверенном наборе воспроизводимых продуктовых дефектов не обнаружено. Тест purity подтверждает отсутствие domainэффекта до completion, но не воспроизводит настоящую Unity отмену действий.

## Не проверено / следующий шаг

Требуются реальные game/build evidence от координатора/driver: macOS migration/admission, hands+interrupt/crafting/medicine, death+alltrees+respawn180s, unconscious/offlinebody/reconnect/freeze120s, corpse expiry, NLR warning+ban/restart, movement/water/ladder/vault/collision и аудио/PM network fault injection. Нет runtime доказательства отзыва input/reconnect в NGO. Не проверены nativeWindows, два реальных голосовых устройства,10активных клиентов и mixed2ч; neutralprobes это не заменяют. Адресная проверка PM uncertainACK выполнялась чтением интеграции и общим actualstore replay; полный PM transportfaulttest ещё нужен. Климат/болезни/repair/все повреждённые codec поля и concurrent callsign rename race ещё не исчерпаны.

Статус: domain/store ограниченный пакет проверен; игровой результат и полные T2 окружения — не проверено. Известная потеря данных при дальнейшем прогоне требует исправления и адресного retest в этом же T2.

## Адресный retest Format4 / progression / combat

Повторный handoff после изменения pure domain. Явно подключены `S2Progression.cs` и `S2CombatRules.cs` в DomainProbe. До запуска новые SHA256: `work/s2-t2-review/format4-baseline.sha256`; все8 назначенных критичных файлов после прогона совпали. Product/root combat integration не изменялась. SQL/сервисы/Unity/БД повторно не запускались, прежние16storechecks без нового повода не повторялись.

`dotnet run --project tests/s2/DomainProbe` — **66 passed** (прежние39 адресно адаптированы к currentFormat4, ещё27 новых; evidence `work/s2-t2-review/domain-format4.log`). Format1/2 теперь reencode4; handcraftedFormat3 fixture (заголовок3 и отсутствие20байтprogressiontail) читается с SourceFormat3/NeedsMigration, нулевой новой progression и сохранёнными money/ammo/allUID/vitals, reencode4. Format4 сохраняет stage/exactMissionCraftedItem.

Progression: starter/доквестовый бинт не подходит; выполненное во время quest изготовление привязывает resultUID. Сдача удаляет только этотUID, оставляет другой изготовленный бинт и выдаёт ровно200₽/100XP; новое proposal повторной сдачи отвергается. Удалённый missionUID нельзя заменить genericbandage. Вторая миссия потребляет ровно2металла из выбранной стопки, переводит stage4 и повторно не награждается.

Corpse: handcraftedFormat1 без3байтappearance читает defaultappearance0 и весь прежний списокUID, reencode2; Format2 appearance7/skin6/hair15 roundtrip сохранён. Combat: покупкаvest250₽/Storage; Storage не защищает; equip/unequip, duplicateequip/разрушенное снаряжение запрещены. Penetration30 при resistance30 останавливается:20damage→2,4HP/без нового bleeding/openwound, armorH−4. Penetration60→10HP и bleeding; obliqueangle увеличивает защиту; руки vest не защищает. RifleH−0,05/loadedmagH−0,02, knifeH−1, knifehit30HP/bleeding; proposal не меняет вход.

В этом адресном pure наборе новых воспроизводимых дефектов не найдено. Это не доказательство Unity combat/equip presentation, gameplay/exactrewarddurability либо сетевой защиты. Полный T2 остаётся открыт по ранее указанным окружениям и игровым маршрутам.

## Inspect-only server combat integration

Независимое чтение текущих `S1Dedicated.cs`, `S2CombatServer.cs`, `S2SurvivalServer.cs`, `S2PersistenceServer.cs`, `S2CommunicationStore.cs`; product/tests/процессы не изменялись, сборки/Unity/БД не запускались. Это кодовый review, не native воспроизведение.

**[P2] Detachedbody теряет bulletdamage из-за сетевого ownership lookup.** `S2CombatServer.cs:44`: `sessions.TryGetValue(player.OwnerClientId,...)` используется после `S1Dedicated.cs:537`, где Close делает `NetworkObject.RemoveOwnership()`. Retainedsession остаётся под исходным clientkey, а OwnerClientId становится ServerClientId. Попадание в сохранённый collider возвращает true без enqueue/damage: тело на120с оказывается иммунным к пулям после disconnect. Knife сканирует sessions и этой конкретной ошибки не имеет. Найти session следует по server-owned ссылке Player/постоянному BodyId, независимо от ownership. Нужен адресный native retest: выйти атакуемым клиентом, до120с попасть в retainedbody, проверить persistentdamage/death/corpse и reconnect.

**[P2] Uncertain PM/auditcommit оставляет playable staleCASsession и блокирует следующую combatqueue.** `S2CommunicationStore.cs:26,41`: после `CommitWorldDurableAsync` исчерпание обоих ответов завершается `catch→false` без LoadOperation/reconcile/Close. Если DB успела commit, in-memory Version остаётся прежним. Следующий combat использует `S2CombatServer.cs:103,108` ожидаемые версии этих sessions, а общий catch `:119` не перечитывает известный CAS conflict; после5 повторов выставляет CombatPersistenceFailed и запускает stop. Это ограничено защитой CAS от overwrite, но сессия/мир теряют прогресс обработки принятых ударов. Нужен reconcile по operation либо карантин/закрытие сессии до чтения durablestate после неопределённого исхода. Адресный faulttest: store commit состоялся, оба ответа lost; затем combat участника должен продолжиться с актуальной версией. ACK callback использует отдельный same-request retryloop и этим finding не обвиняется.

Положительный результат чтения: knife actorwear+victimdamage+deathcorpse включены в один WorldTransaction; ballisticdeath victim+corpse также атомарны. Смерть оставляет прежнее resourceownership за ownercharacter, loot/expiry выполняют transfer/retire отдельной согласованной транзакцией. Combat receipt связывает body/actor/target/payload, replay перечитывает участников и corpse. Busy/HasQueuedCombat ограничивают большую часть конкурирующих действий; принятые hits упорядочены по общим участникам. Shutdown дренирует combatHits и отказывается от STOPPED при несохранённых hits. Эти свойства прочитаны, actual integration/fault/reconnect proof пока не предоставлен.

Root исправления по inspect: detached playerimpact теперь ищет retained session по ссылке Player, не OwnerClientId после RemoveOwnership. Неопределённые transient I/O outcomes общих Character/World commit удерживают Busy и повторяют тот же immutable request/operation до journal replay или definitive outcome; нет возврата playable со stale CAS после двух lostACK. PM sender дополнительно исключает queued combat. Эти правки ещё требуют native fault/reconnect retest; finding не помечен runtimepassed.

## Адресная проверка исправлений и live migration

Оба finding предыдущего inspect закрыты **по коду**: `HandlePlayerImpact` теперь находит session через ссылку `s.Player==player`, независимо от NGOownership. Общие `CommitWorldDurableAsync`/`CommitCharacterDurableAsync` повторяют тот же immutable request до известного результата на IOException/Timeout/TaskCanceled/transientNpgsql с ограниченной задержкой; caller остаётся Busy, поэтому PM/audit не возвращают playable staleversion после двух потерянных ответов. Cancellation завершения lifetime остаётся отдельной границей. Native reconnect/bullet и faultinjection не запускались, runtimepassed этим не заявлен.

По отдельному поручению выполнен **только read-only SELECT** текущей `s1_world` после S2boot, с `BEGIN READ ONLY`; product/liveDB/сервисы не изменялись. Текущий pure `ExpeditionState.Decode` использован отдельным приватным QAhelper `work/s2-t2-review/MigrationProbe`. Сопоставлены исключительно3 сохранённых baselineidentityhash из `r9-before-server-restart.json`/`r9-after-server-restart.json`; новый четвёртый synthchar проигнорирован. Вывод сырого state/UID/account/паролей отсутствует.

Результат: **3/3 baselinecharacter найдены,3/3 имеют Format4; stableidentity/rifle/detectorhash, money/ammo/quest/stash/artifact/loaded/loose сохранены3/3. Полный inventoryhash сохранён2/2 там, где существовал в baselineFormat2.** Третий baseline был Format1 с `items_hash:null`: полного старого UIDграфа там нет, его полная идентичность не сравнима и не объявлена доказанной. Старые before/after между собой сохраняли эти же сравнимые поля. Первое механическое сравнение null с новым hash ошибочно показало mismatch, это исправлено в сводке с явным признаком несравнимости; продуктовый дефект не установлен.

Приватная сводка `work/s2-t2-review/live-migration-summary.json`, SHA256 `727478d45f3033b2b56cf3af0a802db72b3cb7cf029d1dd73971a0dd8aa607ab`. SourceSHA256 before: `be28947f796ebd0a0f7cf935caab57daaf024162ef800797231bfcb4c3b593bd`, after: `ad97916c138d288725aeed52f305a78a79e5fae1c4151efbda07aeb1472ee661`. Это доказательство конкретной сохранности мигрированных baseline, а не игрового маршрута/полного T2.

## Native10 × 300с — сохранённые результаты первого прогона

После явного `loadfinished` выполнены readonlySELECT commonaccounts→10назначенныхworldcharacters, без измененияБД/продукта/процессов. Приватные login/password прочитаны только QAhelper; в evidence нет UID/login/персданных. Декодирование настоящих state текущим puredecoder. Персональные безопасные строки clientXX в `work/s2-t2-review/ten-load-persisted.json`, SHA256 `01adbd2f972b558a85bac6b129c2754a902933bff1a8eb19d445ad6c17df85e2`.

Факт сохранений: **10/10Format4, Conscious, HP100; Cloth0,Metal0; Bandage20 = по2стартовых, без доказательства изготовления.** У всех CraftReservation0/CraftingXP0/SurvivalQuest0; durableS2intentreceipts0, подтверждённых резервированийcraft0/завершенийcraft0; persistentharvest/npcstockentities0. Provenance стартовых бинтов ordinary совпадает с Create/Populate; её нельзя выдавать за произведённый продукт. **115actionattempts не означают115успехов: сохранённых S2действий в этом запуске не обнаружено.**

Независимо прочитана driverсводка `ten-5min-summary.json`: elapsed304,39с, steady294,37с, nativePIDmin10/driverconnectedmin10,10выданныхlease, allclientexit0, movementtotal546,62м, interruptedfalse/failurenull. При этом **steadycatalogonline min4**, поэтому «каталог постоянноonline10» не подтверждён. Это ограниченный proof nativeconnectivity/movement, не mixedS2нагрузка.

Координатор сообщил192serverRPCexceptions из-за `Enum.IsDefined(typeof(S2BodyPart),int)` при byteenum и готовит отдельный исправленный прогон. Эти exceptions QA не воспроизводил дополнительными запусками. Первый300сrun непригоден для доказательстваcraft/use/quest. Исправленный SnapshotVersion<=0guard написан после соответствующей серверной сборки и не объявляется активным в этом evidence. Следующий шаг — отдельная версия/новыйrun и повторныйreadonlypersistedinspection, без подмены предыдущего результата.

## Исправленный native10r2 — промежуточный снимок

По явному разрешению координатора во время `ten-5min-r2` выполнен **один промежуточный readonlyinspect10aggregates**, отдельный от итогового. Evidence `work/s2-t2-review/ten-r2-intermediate-persisted.json`, SHA256 `6665bd516dcb039f11545b10a9f6e3e4b2f4bbf82771ef3c138633c8d6118702`.

Факт на момент чтения:10Format4/Conscious/HP100,4durablecraftreservations и4durablecompletions, CraftingXP20;24бинта=20стартовых+4изготовленных. У client01/04/06/09 по3бинта и craftXP5; активных резервирований0. Cloth2/Metal8. Всего46persistedS2intentreceipts, включая9Gather и14Use. Это подтверждённые commit, а не attempts; состав/объём отдельных порций по этому снимку не выводится.

Материальный баланс согласован:5clothinggathers×2=10единиц,4изготовления×2=8потреблены,2остались;4metalgathers×2=8остались;4новыхбинта. Две persistentharvestстроки имеют остатки0/1 при capacity5. У исчезновения резервов evidence нет:4reserve завершены4completion с соответствующимиXP/выходами/расходом. Это промежуточное доказательство реальныхcraft/consumecommits, **не итог300с и не полныйT2**. ФинальныйSELECT ожидает отдельногоloadfinished.

## Исправленный native10r2 — финальный readonly результат

После отдельного `loadfinishedr2` финальныйSELECT завершён; evidence `work/s2-t2-review/ten-r2-final-persisted.json`, SHA256 `2acce621d9deabac8bde026ac7660b3e70d846eef22230cb0ca87f0d14305e14`. **10Format4/Conscious/HP100;4durablecraftreserve и4completion, CraftingXP20, Bandage24.** Cloth2/Metal10; активныхreserve0. Durableintentreceipts68: Gather10/Hands23/Use27/CraftBandage8 (4reserve+4completion, не8изготовлений). Обеharveststockстроки0. Материалы согласованы: Cloth10−8=2, Metal10сохранены,4новыхбинта; между промежуточным и финальным снимками reserve/output/XP не потеряны.

Driverсводка независимо прочитана: elapsed302,13с/steady292,46с; **steadycatalog/nativePID/driverconnected min10**,10clienterrors0,147actionattempts, allleasecleanuptrue/allclientexit0, interruptedfalse/failurenull. Это ограниченный подтверждённый native10progress: сохранённыеuse/craft/gathercommits и stockconservation.147attempts не равны68commit; отказы при истощённыхисточниках/длительности не считаются успехом. Полныйmixed2ч/T2/Windows/voice этим не закрыт; UIпоказ владельцу ещё заблокирован ручнойразблокировкойMac по сообщению координатора.

## Pending deadcapsule fix — codeinspect

Текущий `PrototypeAvatar.cs:252–257` выключаетCharacterController при Health<=0 и вызываетCompleteRestore для pendingrestore. Но исправление **пока недостаточно**: `S1Player.cs:104` проецирует `state.Health`, это суммаHPчастей/5; смертельнаяголова0 при остальныхполныхчастях оставляет92общихHP. DeadLife при Health92 доэтойветки не дойдёт, остаётся standingcapsule. Нужен явный serverdeadflag либо согласованная отдельная deadprojection без изменения persistedphysiology. Дополнительно `PrototypeAvatar.cs:128` запрещает health<=0 ещё в InitializeServerBeforeSpawn; `S1Dedicated.cs:194` передаёт тудаstate.Health. Поэтому реальнонулевойdeadreconnect бросит доFixedUpdate/CompleteRestore и не получитrespawnRPC. Требуется разрешённыйdeadrestoreпуть с сохранённымиleaseguards; затем nativeheaddeath/reconnect/respawn и health0legacyreconnect. Product не изменялся, runtimefixнепроверен; findings переданыкоординатору до остановкимаршрута.

## Полный deadfix — повторное адресное чтение

Текущие изменения устраняют оба предыдущих кодовых препятствия: `S1Player.Project` и `Connected.InitializeServerBeforeSpawn` проецируют LifeDead в AvatarHealth0 независимо от суммыHPчастей. PersistedaggregateHealth не меняется, Capture его не переписывает. CoreInitialize принимает только finitehealth0..100. FixedUpdate после spawned/server/lease/Streamingguards оставляет deadcontrollerdisabled, обнуляет moving/sprinting и завершает только pendingrestore, разрешая Ready/HasServerAuthority для авторизованного respawnRPC. Самmovement приhealth0 не выполняется, обычныеS2действия дополнительно проходят domainlifeguards. Respawn после durableперехода вызываетSetServerState: controllerdisabled/resetlocomotion/restorePending/Readyfalse и возвращается к supportrestore.

В этом адресном кодовом исправлении нового существенного flaw не найдено; два deadrestore/deadcapsulefinding закрыты **по коду**, не runtimepassed. Native lethalhead/health0legacy/reconnect/respawn/collision ещё впереди. Product/tests/процессы не изменялись, Editor/сервисы не запускались.

## Адресный purestock retest BAL036/BAL042

Новый самостоятельный `tests/s2/StockProbe` явно компилирует только product`S2StockRules.cs`;66domain/16SQLsuite безповода не повторялись. **30passed**: точнаяграница1800workingseconds, harvest+2до5 безreset, NPC+20до100, legacycount10 приdt0 остаётся10; remainder/multiperiod/cap, сохранениеclock приполномstock и последующейпокупке, инвариант разбиенияdt наcheckpointшаги, suppliedworkingtime0 не даётofflinegrant. DoubleMaxValue насыщаетcount безintegeroverflow/NaN/выходаremainderза[0,1800); отрицательные/неfinite и savedelapsed1800 отклоняются.

Evidence `work/s2-t2-review/stock.log`; hashдо/после совпал: `f62c56002ae537e411c5c5c54ffcf0a815a6ee1192827886b9272a2f92cbc8e0` (`work/s2-t2-review/stock-baseline.sha256`). В этом pureнаборе дефектов не найдено. Stockintegration/servercapacitychange и native workingclock/offline/restart даннымтестом не доказаны; rootвыполняетинтеграцию отдельно. Product/liveDB/сервисы/Editor не изменялись и не запускались.

## Detach/staticbody и последнее исправление deathprojection

Адресное чтение `DetachServerBody` подтверждает: Readyfalse/restorePendingfalse, staticCC включён только живомуprojectedhealth, velocity/movement остановлены; clientRPC поReadyfalse не получаютauthority. FixedUpdate shortcircuit сохраняет detachedCC послеlease revoke. Shutdown/Freeze сохраняют stop/despawnпуть. ReadStock использует проверенныйpureAdvance сNPCcapacity100/harvest5; прежнийcount10 не сбрасывается. Offlineclockactor защищёнstockActorLocks, Admit ждётэтотlock; heldAccounts исключаютсяприofflineвыборе. Native доказательства этимчтением не заменяются.

В первомварианте найдендополнительныйP2: смертьужедetachedbody проецировалаhealth0, ноCCоставалсявключён, посколькуFixedUpdateвозвращалсяпоReadyfalse раньшеветкиhealth0. Последняяправка `PrototypeAvatarLocomotion.cs:56` устраняетпуть **по коду**: ProjectServerHealth приhealth<=0 немедленновыключаетcontroller/обнуляетvelocity/moving/sprinting ещёдоусловияизмененияHealth. Ready не изменяется, поэтомуRPCправа не восстанавливаются и повторнаяпроекция0 также сохраняетCCoff. Новыхтестов/запусков/продуктовыхправокQA не выполнял; nativeofflinelethaldamage/коллизия/reconnect остаютсянепроверенными.

## Независимый review nativeDTLS proxy evidence

Read-only проверены `tools/s2/dtls-proxy.py`, publicfixturecertificates и8summaryфайлов последнегоproxyпакета. Новые сетевые запуски/сервисы/Editor не выполнялись. Parser читает DTLS1.2headers13байт, recordtype/epoch/length сграницами; epoch0alert читаеттолько2байта. Epoch0handshakeфрагменты проверяютсяпограницам; только publicCertificate собирается до16КБ×4 сseen/conflictguards и выводитсяDERleafSHA256. Прочийpayload не сохраняется; proxy ограниченloopback/однимклиентом/backend/120с. Ненулеваяtype23epoch1 — encryptedapplicationrecordmetadata, нераскрытоесодержимое.

Positivecontrol: actualnativeconnected,153replicationchanges, DTLSclientKeyExchange1, applicationepoch1client773/server636, безplaintextalerts. НаблюдаемыйdefaultleafSHA256 `cf0fadc12bd2e4b5dfbd76484bd7a7152b62e359532674e6cd55c49255724a85` совпалсфайломпубличногосертификата. OpenSSL3readonlyverify defaultCA+hostname+time успешен.

Все3negativecase имеютточныйнаблюдаемыйDERleafhash соответствующегоfixtureфайла: unknownCA `540f7878452d7bf574bb3063c76910d6741b0f9a229d4f8cb083ff213c4db64d`; wrongSAN `8689a2cab4bb56ae7d6329addfc8cff62cce76f6a5967795d2e578d097870837`; expiredleaf `03f5d5f79b868bd5febaea396bb9236d8332cba9ea035aacf3b8f7868b494132`. PublicCN/SAN/issuer/time независимо провереныOpenSSL3: unknownCA имеетверноеимя/время, отдельногоподписанта; wrongSAN — доверенногоподписанта/валидноевремя, ноинойCN/SAN; expired — доверенныйissuer/верноеимя, истёк27.10.2026. Defaultverifyдлявсех3отказал; еслиразрешитьтольконазначенноеотклонение (fixtureCA/убратьhostnamecheck/ignoretimeсоответственно), verifyуспешен.

В каждомnegativecase наблюдались **19client→server epoch0fatalalert level2/description49**,0ClientKeyExchange/0applicationrecords, driverconnectedfalse/replication0/catalogonlinepeak0. Это активныйотказклиентаприконкретномfixtureсположительнымконтролем, асамкод49 **не устанавливаетконкретнуюX509причину**. SDKauthenticationfailurecount0 иотсутствиеenum6 невыдаютсязадоказательствоSDKreason; ранниеtimeout-onlyпробыисключеныизpassed. Совокупностьmetadata+fixtureproperties+positivecontrol подтверждаетограниченнуюnativeпроверкуотказаэтих3сертификатов, неуниверсальнуюTLSсертификацию/всеattackcases/fullT2.

Нормализованнаянезависимаясводка `work/s2-t2-review/dtls-independent-summary.json`, SHA256 `5389766dd6a87a5c178ba192a1d8c704be2910038161b3284197703697c92006`. ПолныйT2остаётсяоткрыт, реальныйигровойпоказ/Windows/voice/mixed2ч не замененыэтимпакетом.

## Keyboarddesktopnavigation — независимое чтение UI delta

Read-only просмотрены `S2HudNavigation.cs`, callers`S2Hud.cs`/`S2SettingsPanel.cs`, nullablecallbacks`S2CommunicationOverlay.cs`. Product/tests/Editor/services не изменялись/не запускались. Nativekeyboard/mouse особенно CUAcenter/profile ещё не доказаны; compile Macr12/Winr10 по данным координатора не означает UIpassed.

Положительные свойства по коду: явныйKeyDown/KeyUpenterHeld, eventUse, одноразовоеactivate→конкретныйkey иегоочистка препятствуютповторномуRPCвобычныхIMGUIeventpasses/удержанииEnterнаобычнойкнопке. DrawButtonmouseвыходтакжеограниченenabled. Item/lootkeys используютUID, фокусограничен512entries, регионы/autoscroll/textcontrolnames присутствуют. TextFocused не запускаетmenuEnter; F1–F7 возвращаютmenucontext. OverlayзависитотSystemdelegates, неотS1Navigation, поэтомуобратнойasmdependencyпоэтойсхеменет. ProfileRequest требуетprofileConfirm иочищаетегопослеотправки; micUserEnabled остаётсяявнымtoggle.

ОткрытыеадресныеUIfindings:

- **[P2] Повторное deathconfirmation:** `S2Hud.cs:110` giveUpConfirmпослеRequestGiveUpнесбрасывается и несвязан сBodyId/Lifeepisode. Следующеебессознательноесостояниеиспользуетстароеtrue; новойотдельнойгалочкинепотребуется. Сбрасыватьпослеотправки/выходаизunconscious/сменытела; runtimeпроверитьдваэпизода.
- **[P2] HeldEnter приначалеrebind:** ожиданиеназначениявключаетсякнопкойнаEnter, но `CaptureEvent`/`CaptureKey` не ждутKeyUpинициатора. СледующийautorepeatKeyDownтогожеудерживаемогоEnterназначаетReturnкакновуюbinding. ОбычныйenterHeldнавигатораcaptureобходит. Нуженreleasearmпередзахватом; проверитьholdEnter→bindingостаётсявwaitingдореальногоновогоключа.
- **[P2] Capture не полностьюexclusiveдляrawcontrols:** `S2Hud.cs:57` toolbarобрабатываетсядопанельногоCaptureEvent, аrawTextField/HorizontalSliderнеdisabledприcapture. CommunicationPTTcaptureобрабатываеттолькоKeyDown; мышьювэтовремяможноизменятьslider/text/tab, хотяNavigationButtonsзаблокированы. Нужнацентральнаяблокировкаиrawcontrolscallersприcapture (ссохранениемсамогозахвата). Покаexclusivecaptureпоэтомупакетунедоказан.

Выше — адресныекодовыепути, неNativeвоспроизведение. ИсправленияиадресныйretestостаютсявтомжеT2; fullT2/мышьUIpassedнеобъявляются.

## Повторное чтение трёх keyboardUIисправлений

Три исходныхfinding закрыты **по коду**: giveUpConfirm очищаетсяпередRequest, приplayer/Lifeepisode, close/tab/disable; captureобрабатываетсядоToolbar, обычныеrawcontrolsdisabledтакжевсобытиизавершенияcapture, новаяcaptureотключаетоставшиесяcontrolsвтомжесобытии; rebindждётreleaseинициатора/нейтральныйследующийframe передназначением. ЭтоустраняетстандартныйheldEnterautorepeatbind имышиноедействиевcapture. NativeGUI/мышь/keyboardpassedнеобъявлены, product/tests/services/Editorнетронуты.

Осталасьнеблокирующая **[P3] firstEnteraftercapture**: S2HudpreprocessпоглощаетKeyUpReturnчерезEvent.Use раньшенавигатора, аS2HudNavigation.Begin очищаетenterHeldтолькоприe.type==KeyUp. ЕслиcaptureначатаEnter, latchможетостатьсяtrueпосленазначения/отмены; первыйследующийEnterбудетпропущен, егоKeyUpразблокируетследующее. ЭтоUXпропускаодногодействия, неповторRPC/неconfirmationbypass; переданокоординатору, возможнаочисткапосыромуKeyUp/resetпослеcapture.


## 30.10.2026 — адресный Use interruption / evidence

Независимый use_interrupt_review выполнил inspect-only review S1Player/S2ItemView owner projection и нового сценария S2SyntheticDriver + tools/s2/load-clients.py + S2-LOAD перед native. Блокирующих findings нет: точные owner/peer identities, изоляция/NPCdead/Life guards, normal input/RPC, одинFire после activeUse, отсутствие других patientintents доoriginaldue, Aid и sameWaterretry, boundeddeadline/heartbeat/cleanup, owner-only миллилитры/неизменнаясериализация проверены. Review сам не запускал сборки/тесты/сервисы и не читал private credentials/БД.

После native отдельный review [evidence](evidence/native-use-interruption-r1.json) также без findings: Chest100→45, ранняяcancel4.257с, noeffect приdue+0.601с, Aidбинт−1/bleed0, retryWater−250ml/mass−250г/Thirstclamped100; одинactualshot, обе153sample/33pong/exit0/errors0/cleanuptrue. Root readonlyafterstop согласуется с observations; независимого доступа reviewer к БД в этой проверке не было. Общие load-счётчики scenario0/null не выданы за измеренный онлайн/нагрузку. NativeH0/T0, GUI, Windowsruntime и полный T2 не подтверждены.

## 30.10.2026 — независимое review текущего завершения

Source GO после исправлений initial projection, fast-close/throttle, peer NPC допусков и freshness коммуникаций. Независимый reviewer согласовал evidence H0 r3, workshop r1 и кадр, ограниченное движение r6, skill-denial r1, craft/water restart r1, aid restart r2 и offline freeze r1. Версии и synthetic fixtures указаны честно; неуспешные попытки не засчитаны. Для freeze/aid отдельно добавлены безопасные численные readback без новых runtime запусков.

Source GO на новые boundary проверки получен после исправления начальных точек над существующими коллизиями и фиксации любого fallback terminate/kill как запрета passed. Source GO на 10×300 steady wrapper получен после независимых guards активности/ошибок/cleanup, привязки source-clock с отступами5с без сокращения300с, обнаружения неопределённых commit, раздельного представления rolling percentiles и агрегатного Docker traffic. Runtime нагрузка/голос этим review не подтверждены.

## Итог независимого review — 30.10.2026

**CONSOLIDATED T2 GO в согласованной владельцем области.** Проверены public software/load/readback/generated PCM/real microphone evidence, актуальный native PNG1600×900 и воспроизводимый маршрут. Реальный ввод:3×320samples=60мс PCM,3receiver updates, положительные входной/output RMS, microphone stopped/enabledfalse до cleanup, nativeexit0/errors0/cleanuptrue; synthetic Tone в real mode не выполнялся. Владелец отдельно подтвердил слышимость тестового тона. Capture observation3,016с не называется длиной записанной речи; файлов аудио нет.

Windows runtime/смешанный сеанс и owner snapshot с другого физического компьютера — два явных исключения владельца, excluded/not_verified. Остальных обязательных прогонов из DEVELOPMENT_PLAN.md S2/T2 не осталось. Нагрузка подтверждает10active/30Hz/ordinaryconsume/typedbalances, не производство под нагрузкой или renderFPS; положительные production/race проверены отдельными native сценариями.

Итоговый показ/README и docs согласованы. **Приёмка S2 владельцем остаётся отдельным фактом; этим review она не объявлена.**
