# S2 — факты игрового прогона T2

**Актуальный итог 30.10.2026: T2 GO в согласованной владельцем области; S2 готов к приёмке.** Windows runtime и физический второй компьютер исключены владельцем и не считаются passed. Приёмка S2 владельцем отдельно не объявлена. Итоговая сборка — s2.0.2-dev-macos-r6/sequence29. Ниже сохранена хронология, включая ранние незавершённые и failed результаты.

## Хронология


28.10.2026. Это промежуточные факты; S2 не принят и полный T2 не пройден.

## Первый native маршрут

Signed TEST_ONLY `s2.0.1-dev-macos-r1`, sequence8, universal2. Установка/проверка файлов через новый desktop launcher S2, вход новым синтетическим аккаунтом, запуск установленного клиента, выбор S2 — Зона, admission в native Linux ARM64 IL2CPP dedicated. В обоих концах UnityTransport encryption включён обязательно; клиент использовал embedded public CA и ожидаемое имя `devgame-world-s2.local`, dedicated — отдельный leaf/private key вне repo. Положительное подключение реально состоялось. Отрицательные CA/name/expiry probes пока не выполнены.

В игре: здоровье100, loaded30/30, всего60, старт500, вес10.6/45кг; hunger/thirst/stamina100, blood5000. I открыл текущие предметы и семь частей тела; кнопки ручного применения/помощи/изготовления/экипировки присутствуют. Само наличие кнопки не доказывает успешность действия. Кадр [first-native-inventory-r1.png](evidence/first-native-inventory-r1.png). Обнаружены просвечивающее окно и пересечение со старым HUD; исправляются до следующего игрового маршрута.

Первые сборки: macOSr3 successful, LinuxARM64r2/r3 successful/ELF verified, Windowsr1 successful. Это не Windows runtime. Приватный журнал native старта `work/s1-local/routes/20261028-192928-29535/dedicated.log`: `S1_SERVER_READY s2.0.1-dev` (старое имя маркера сохранено). Старый S1/r9 остановлен своим ownerroute, данные не стирались. Перед additive schema001–004 сделаны приватные0600 dumps обеих БД.

## Миграция

Независимый readonly retest: три прежних персонажа в Format4, money/ammo/quest/stash и сравнимые stableUIDhash сохранены3/3. Полный inventoryhash совпал2/2 там, где он был в baseline; третий Format1 такого графа не содержал. Нового синтетического персонажа не включали в сравнение. Источник/границы — [T2-REVIEW.md](T2-REVIEW.md).

## Следующий игровой маршрут

Следующая сборка включает читаемый HUD, lookup отключённого тела по Player вместо изменившегося OwnerClientId, удержание Busy при неопределённом transient commit outcome и same-request journal retry. Native reconnect/damage/fault ещё не доказаны. Проверить изготовление/лечение/смерть/лут, второй клиент и нагрузку до10, text/voice/radio, сохранность. Не выдавать первый smoke за весь срез.

## Исправления после первого программного smoke

Первый2×60s не засчитан: у старой common БД сохранился auto-named CHECK capacity<=2, а server/client HTTP делили120/min. Добавлена additive DROP старого CHECK (новый capacity1..10 уже проверяет online), аутентифицированный world control получил отдельный1024/min partition; public120/IP сохранён. CommonRelease0warnings/0errors. После этого2nativeclient держали lease/online без обрыва, но testdriver yaw<0 отклонялся MovementIntent, collector имелmissingmetric KeyError. Исправления driver/collector не меняли серверную проверку угла.

Повторный2×60s: steady52.11s, online/native/connectedmin2; movement30.78/28.89м; replication456/400; attempts7/8 (неуспех), errors0; обе сессииStopped подтверждены. [Метрики](evidence/native-two-60s.json). Тестировал прямой native executable изтого жеbuild, упакованного какsignedmacr3 sequence10; это программный маршрут, не повтор GUI installr3. LinuxARM64r4. Новыйmacr5/Windowsr3 successful; nativeWindows не запускался.

Текущий5min10client прогон ещё выполняется; отдельно проверяются savedresults. Mac повторно заблокирован, manualunlock запрошен; UIпоказ последнего HUD/hairfix пока невозможен. Servercode guard snapshot revision>0 и expiryownerqueuedcombat внесён послеLinuxr4, требует следующейserverсборки и адресного запуска.

## Повторный10×300s послеRPCfix

[Сводка](evidence/native-ten-300s-r2.json): elapsed302.13s, steady292.46s; steadycatalog/nativePID/driverconnected min10; allclienterrors0, все10Stoppedleasecleanup подтверждены. Это настоящий10process native macOSheadless→nativeARM64, а не дваокна. Программные клиенты прошли суммарно726.41м (сумму подтвердить поJSON, не округлятьпоattempts). КлиентmacOSr6/signedr4seq11, серверLinuxARM64r5.

Независимый финальныйreadonlyinspect:4reserve/4craftcompletion, CraftXP20, Bandage24 (20starter+4crafted), Cloth2/Metal10, Gather10/Use27/Hands23/CraftBandage8 durableintent receipts. Нетactivecraftreserve. Из10единицткани расход8→остаток2, металла10сохранилось10; finiteharveststocks0/0. Attempts147невыдавалисьза147успехов. ВserverlogнетновыхRPCexceptions/FAILED/PENDING. FullT2неpassed: death/reconnect/fault/negativeTLS/realvoice/Windows/gameplaypresentation ещёнепроверены.

## Native DTLS positive/negative

[Protocol metadata](evidence/native-dtls-fixtures.json), независимыйreview T2-REVIEW: positive подключился/replication153/10.24м, encryptedapplication type23 epoch1 773client/636server. LeafSHA matcheddefault. КаждыйunknownCA/wrongSAN/expiredfixture вызывал clientfatal epoch0Alertlevel2/description49×19, noClientKeyExchange/application/noadmission. PublicleafDERhashmatchedвсе4сертификата; reviewerOpenSSLпроверилчтоединственноназначенноеусловиевызываетfailure. Alert49необъявляетсяspecificX509reason. SDKenum6непечатался; ранниеtimeoutonlyпробы не засчитаны.

Наблюдательfixedloopback7777→7778, одинclient, boundedheaders/публичныйcertificatehash; неpacketdump/игровое содержимое. Temporaryfixtures остановлены; следующийобычныйrouteвосстанавливаетсяdefaultTLS/порт7777.

## GUI r8 / ввод и порции

Signedmacr8seq15, serverLinuxARM64r9: вошёл прежнийGUIcharacter без сброса500/60; видимый opaqueinventory и heldwater проверены. Порция250мл/5сек дала meter61→85, масса10.6→10.4кг; повторU был прерванWдвижением, mass10.4сохранена ивтораяпорцияневыдана. Frames water-use-r8/water-applied-r8/water-cancel-r8.png.

CUAautomouseклики приходят IMGUIвцентр: F12capture screen1600×900/HudOpen=true/presentationblocked=true/cursorLocked=false/mouse800,478; обычныйmouseProfile по ответувладельца открывается. Это не доказанная ошибкамышиигры. Добавляется нормальнаяdesktopkeyboardnavigation, UIgateпослереальногопрогона. CapturebuttonвS2поумолчаниюF12, неF8.

## Native GUI r10–r12: производство, задания, профиль и экипировка

Реальный launcher→signed mac→Linux ARM64 DTLS. I/F1–F7/↑↓/Enter проверены на получении задания, выборе материала, изготовлении, сдаче, покупке и экипировке. Собраны2ткани из конечного источника, изготовлен отдельный бинт; два стартовых сохранены. Сдан новый бинт, затем добыты/сданы2металла: оба задания завершены, суммарно+400₽/+200опыта,500→900₽. Вне радиуса оператор/верстак/источник отказывают. Кадры mission-accepted-r10, bandage-crafted-r10, mission-complete-r10, both-missions-r11.

Из заработанной валюты куплены жилет250₽ и шлем120₽, надеты штатными кнопками. Повторный входr12 сохранил530₽/60патронов/2стартовыхбинта/250млводы; независимое readonly Format4-чтение подтвердило survivalQuest4/ArmorSlot1/HeadgearSlot1, inventoryhash в [снимке](evidence/gui-progression-r12.json). Модели брони на другом игроке и фактическая защита пока не показаны; профиль редактирования внешности показывает лицо без экипировки.

Еда применена штатной порцией: сытость17→46, item съеден, массауменьшилась; вода250мл применилась, движение отменяет незавершённое применение. Кадр food-reconnect-r11. Никакого refill/wipe/DBmutation.

Native F6/F12 установил readiness/material mapping: mask23184/helmet8934tris действительно удаляются, но исходная маска содержит саму голову. Создана собственная процедурная человеческая голова/черты лица и матовые волосы с прежнимивариантами. Код независимо reviewed; r11ownHead1 виден в [кадре](evidence/profile-head-r11.png), пустота/каскоподобныйверх устранены. Profile1/skin1/hair1 сохранены у оператора при первомбесплатномоформлении, r12reconnect сохранилвсе3значения ([кадр](evidence/profile-reconnect-r12.png)). Это промежуточное визуальное качество; remote/corpsefit и rigquality ещё открыты.

Внутри S2menu теперь виден ответ сервера; recipe уточняет необходимость выбранной ткани. Исправлена гонка одного Escape между HUD-close и Corecursor-toggle: native r12 послеEscape+W показал hudOpen=false/presentationBlocked=false/cursorLocked=true, RTT30мс/p95кадра8.32мс (одинGUI, не serverCPU/10clientrender).

## Native очистка установочного кэша

При серии тестовыхupdates обнаружен INSTALL_BUDGET (версии15GB+полные .part15GB при свободных261GB). Доr11 для продолжения удалены3старыхполныхdownloadpairs, неcurrent/ready, освобождено4251289600байт; никакихверсий/сохранений вручнуюнеудалялось. Исправлен retention подrootlock с current/previous/pending/ready/busylease/identity/WIP и no-linkpreflight. Профильные10checks passed, rootcode-review выполнен. Новый actuallauncher установил signedr12/seq19, автоматически сократил12versiondirs/9archives до3/3; [сводка](evidence/launcher-retention-r12.json), [кадр](evidence/launcher-retention-r12.png). Из3копий одна — только что установленная, две удержаны до следующегоupdate; antirollbackidentityсохраняются. Signedentrypoint послеupdate вошёлвпрежниймир/персонажа, прогресс сохранён.

Полный T2 остаётся открытым: реальные Windows/voice/devices, fault/restart/PM и оставшиеся медицинские ветки не заменяются этим GUI-маршрутом. Результат отдельной пары с death/reconnect/respawn описан ниже.

## Native ранение → помощь → смерть → повторный вход → возрождение

[Сводка реальных наблюдений](evidence/native-survival-pair-r1.json). Macr20 headless → Linux ARM64r12,225с. Два ранее созданных synthetic account без CREATE/refill; обычные admission, движение, Hands, Fire, Aid и Respawn. Контрольные фазы лишь координируют клиентов, не изменяют HP/позицию/БД. Точный публичный ID peer проверяется перед каждым действием; все3подключения, включая пациента до/после reconnect, сохранены в метриках. Независимый review закрыл найденные P1identity/P2attempt-history до запуска.

Один выстрел: грудь100→45, bleeding1; помощь бинтом: bleeding1→0 и расход ровно1бинта. Второй подтверждённый выстрел: LifeDead и RespawnAt. Обычное закрытие/повторный вход сохранило Dead и тот же таймер. Ранний Respawn отклонён с явным ответом; через181.59с после наблюдения смерти персонаж штатно возродился в лагере(0,.09,380), LifeConscious. Errors0 во всех3attempts, каждый lease cleanup подтверждён, helper exit0. Это не проверка нанесения урона detachedbody во время120с, Windows, голоса или render quality; отдельный corpse-loot GUI продолжается.

## Выявленная индикация бессознательного / продолжение GUI

При подходе к месту гибели GUI-персонаж получил ранение ноги от NPC. Несколько попыток перемещения/самолечения не дали результата. F12 signedr13 показал focused/armed/Ready=true, native input, sent==accepted и rejections0; независимое readonly Format4-чтение установило Life1(Unconscious), Sleeping=false, LeftLeg0/80 и bleeding1. Следовательно, серверный запрет действий правилен; предположение о неисправности ввода не подтверждено. Самоперевязка не засчитана: бинты2 сохранились.

Исправлена явная обратная связь: вне меню непрозрачный banner «Без сознания»/«Персонаж погиб» с понятным следующим действием, внутри меню отдельная строка состояния; F12 включает own_life. Macr22 успешно собран, signedr14/seq21 установлен. Native кадр banner пока не получен: Mac снова заблокировался до запуска.

Подготовлена адресная проверка спасения тем же игровым путём: отдельный ранее созданный synthetic account подходит, убивает только NPC обычными пулями при безопасном ракурсе, покупает препараты, останавливает кровотечение, снижает шок и применяет Revive15с/меднабор к ноге. Exact peer PublicId и единственный remote, guard1.5м перед каждым Fire, max8shots, подтверждение расхода каждого препарата. Код независимо inspect-reviewed и скомпилирован в Macr22; native rescue ещё не запускался. Первый synthetic attacker после выхода сам стал бессознательным; его состояние не сбрасывали. Для медика выбран прежний account02, readonly LifeConscious/500₽/Blood5000/Shock0/LeftLeg80; его прежние credentials переиспользованы в отдельной private0700/0600 папке. Это не новый аккаунт и не refill. Пациент GUI сохраняет530₽/gear/ранения.

Следующая native проверка требует разблокировки Mac и входа GUI-пациентом. Микрофон не включался; перед фактическим включением нужно отдельное разрешение владельца.

## 29.10.2026: реальное спасение GUI и перенос с тела

[Сводка спасения](evidence/native-gui-rescue-r1.json), [GUI после лечения](evidence/rescue-body-r14.png). Signed GUIr14/seq21 + один native Macr22 medic→Linuxr13,109.32с. Прежний account02 переиспользован без CREATE/refill. Точная GUI-цель, безопасный боковой ракурс и обычные пули: NPC90→0 за2выстрела. Медик купил препараты за173₽ (500→327), выполнил6лечений с подтверждением расхода: бинт,3противошоковых, реанимация15с, обработка ноги меднабором. Public Life1→0; ownerGUI показал отсутствие кровотечения и ногу20/80. Независимое readonly состояние: Life0/bleed0/Shock10/Blood4580, нога18.79 после следующих тиков голода. Собственные530₽ и предметы пациента сохранены. Errors0/cleanuptrue; native process exit0. Helper exit1 намеренно требует ownerGUI-подтверждения; оно выполнено отдельно и не переписывало исходный отчёт. Независимый evidence-review подтверждает согласованность, без отдельного доступа к БД.

[Тело в мире](evidence/corpse-world-r14.png) и [его вещи](evidence/corpse-inventory-r14.png) показаны через обычный GUI. Карабин перенесён штатной LootCorpse: [readonly граф](evidence/native-corpse-transfer-r14.json) содержит weapon+loadedmag+ammo30,3UID. У владельца2карабина и90патронов вместо1/60, UIDпересечение с последним снимком тела0. [Повторная попытка](evidence/corpse-repeat-rejected-r14.png) отклонена. [HUD после переноса](evidence/corpse-loot-result-r14.png) подтверждает90патронов/20.2кг.

Metal2 НЕ перенесён: к моменту запроса истёк срок тела3600с, источник retired. Последний payload сохраняет2металла/30оставшихсяпатронов; это архивный snapshot после expiry, не текущие активные предметы. Никакого отката expiry/восстановления тела/довыдачи не было. Успешным переносом металла этот шаг не считается.

Выявлен новый native blocker: при Hunger0/Thirst0 естественное уменьшение aggregateHP каждые секунды отменяло питьё5с. NPC уже мёртв, персонаж Conscious, но Water250мл не применялась. Server исправление заменило HPsnapshot для прерывания на revision принятой внешней травмы, сохраняя отмену при движении/новом попадании/Life. Revision после durablecommit, retry/replay не повышает повторно; независимый source-review без findings. Macr23/Linuxr14/Windowsr16 собираются; native HungryDrink и внешнее попадание во время действия ещё не проверены. Также перенесён banner ниже левого HUD и в списке loot скрываются уже подтверждённые собственные UID.


## 30.10.2026: внешний удар прерывает питьё, повторное применение расходует порцию

[Native evidence](evidence/native-use-interruption-r1.json): два прежних synthetic account без CREATE/refill, Macr24 headless → Linux ARM64r15, обычные DTLS/admission/input/Hands/Use/Fire/Aid. Выбранный подписанный локальный выпуск s2.0.1-dev-macos-r16/seq23. Windowsr17 собран, запуск Windows этим не подтверждён. Перед запуском независимый source-review projection/driver/runner не нашёл блокирующих замечаний.

Сервер подтвердил начатое питьё5с при500мл/10110г. Единственный реальный выстрел уменьшил грудь100→45 и вызвал кровотечение; ActionEnds обнулился за4.257с до первоначального завершения. Вода500мл, масса10110г и неподвижная позиция сохранились. После первоначального due+0.601с расхода и подъёма жажды также не было — отложенное применение отменённого действия не произошло.

Обычная помощь5с израсходовала1бинт и остановила кровотечение. Повторное питьё из того же WaterUID завершилось: вода500→250мл, масса10110→9860г, жажда93.71→100 с штатным ограничением сверху. Расход первого отменённого Use отсутствует, расход второго — ровно250мл/250г. Суммарно33.46с, runnerexit0; оба nativeprocess exit0/errors0/leasecleanuptrue. Readonly состояние после остановки подтвердило patientLifeConscious/Chest45/bleed0/Water250ml, attackerAmmo59 вместо60/Bandage1 вместо2; состояние не сбрасывалось.

Для точной owner-проекции S2ItemView.Charge теперь передаёт WaterMl для Water и прежние ChargeSeconds для остальных шаблонов. Типы/порядок сетевой сериализации и saveformat не менялись; получатель остаётся только owner. Sample отделяет попытки Use/Fire от реплицированного эффекта. Общие load-счётчики native/online/leases в scenario не собираются (0/null); это не нагрузочная метрика, факты пары находятся в scenario observations и clients.

**Native HungryDrink при Hunger0/Thirst0 остаётся не проверен.** В новой сессии отсутствует CUA/cua_repl, прежняя Node RAM не сохранилась; новый lockerror не получен, повторная разблокировка не возвращает отсутствующий инструмент. На сохранённом GUI-персонаже вода250мл и истощение0/0 сохраняются для короткого оконного retest после восстановления управления окнами. Этот headless сценарий не заменяет GUI, render или физиологический HPdrift. Craft+externalhit обычным gameplay сейчас недостижим: оба верстака целиком внутри safe12м; защиту не ослабляли. Полный T2 остаётся открыт.


## 30.10.2026 — завершение механик s2.0.2-dev / NGO202

По прямому решению владельца Windows-ПК и связанный смешанный Windows/macOS прогон исключены из текущего T2; это исключение, а не подтверждение Windows runtime. Точный ответ хранится в карточке S2. Новые owner-only vitals/skills/выбор входа потребовали NGO202 и profile s2.0.2-dev; общий сервер/лаунчер/пакет/bridge согласованы. Изменение сохранений Format4 не потребовалось.

Независимый source-review выявил и закрыл три P2: мгновенная отмена профессионального ремонта при закрытии окна до общего throttle/Busy, недопустимый NPC-медицинский допуск к другому игроку и ложный communication pass на устаревшем sample/завершившемся процессе. Последующие compile ошибки client/server guards и initialprojection race проверочных компонентов устранены до новых native результатов. Предыдущие неуспешные запуски сохранены и не засчитаны.

[H0 native r3](evidence/native-hunger-zero-r3.json): Macr28 → Linux ARM64r18, signed s2.0.2-dev-macos-r2/seq25,34.714с. Начальное H0/T0 и ткань4 явно подготовлены только у нового аккаунта в отдельном QA-мире/двух новых БД; это synthetic initial fixture, не добытый игровой прогресс и не изменение прежнего персонажа. Во время настоящих15с изготовление завершилось при падении HP на0.151741, ткань4→2/бинты2→3. До этого ordinarymovement прервал первую попытку без расхода/позднего эффекта. Питьё5с при Hunger0: вода1000→750мл/масса−250г/Thirst0→25, HP−0.050529. Еда5с: Food1→0/масса−400г/Hunger30. Readonly durable after подтверждает деньги/ammo без изменений, точные UID/количества и craftnull; exit0/errors0/cleanuptrue. Независимый evidence-review согласован.

[Профессиональный ремонт native](evidence/native-workshop-r1.json), [кадр настоящего меню](evidence/workshop-native-r2.png): тот же клиент/сервер,166.826с. Отдельная declared fixture содержит навык40 и повреждённые вещи для граничного сценария; не выдаётся за заработанный XP. Быстрое закрытие окна после pulse отменило ремонт, после первоначального due списания/эффекта не было. Броня и разрушенный К-1 отремонтированы по52.8с, затем меднабор изготовлен за52.8с. Итоговые H/M, расход2наборов/ткани/металла/35₽/прирост XP совпали с типизированным PG readback; runnerexit0, nativeexit0/errors0/cleanuptrue. Наблюдаемый результат — Rifle82/93, Armor82/94; сырой evidence хранит точные float.

Авторская сцена дополнена ровно двумя объектами по отдельному явному разрешению владельца после автоматического отклонения сохранения: [проверка сохранности](evidence/scene-completion-preservation.json). Все564прежних YAMLdocuments и metaGUID сохранены, изменился только списокchildren общегоroot, добавлено8documents для двух объектов. Остальные активные проверки T2 ещё выполняются; эти два прогона не закрывают полный T2.

## 30.10.2026 — движение, прерывание действий и сообщения

[Движение](evidence/native-movement-r6.json), Macr28/LinuxARM64r18, выпуск r2/25: 94,419с, native exit0/errors0/cleanuptrue. Подтверждены пять скоростей поз, наклоны, прыжок, подъём/спуск по лестнице, кислород30→0, урон груди при утоплении и восстановление кислорода после всплытия. Предметы сохранены. Переход через низкий барьер наблюдался, но штатный vault с расходом20 выносливости и явный сход с середины лестницы этим отчётом не доказаны; для них идёт отдельная адресная проверка. Неуспешные подготовительные попытки сохранены отдельно.

[Навыковый отказ](evidence/native-skill-denial-r1.json), 3,292с: при навыках0 получены разные repair_skill_denied/crafting_skill_denied без запуска действия и расхода UID/материалов/денег. [Изготовление при restart](evidence/native-craft-restart-r1.json), 41,026с, и [питьё при restart](evidence/native-water-restart-r1.json), 48,423с: штатная остановка до due, тот же аккаунт после запуска, исходные материалы и1000мл воды сохранены; отложенного результата нет. Ранее завершённый бинт в water-маршруте сохранён с правильным расходом ткани и XP. Намеренно остановленный дочерний runner остался partial/exit1, успешен отдельный lifecycle wrapper.

[Помощь при restart](evidence/native-aid-restart-r2.json), 20,368с: два новых тестовых персонажа до и после штатного перезапуска. Пятисекундная помощь прервана с остатком4,3986с; у помогающего2бинта, у пациента грудь80/кровотечение1. После входа и дополнительного окна лечения/расхода нет. Первая попытка не засчитана: начальная тестовая точка была ниже лагерного настила; следующая новая пара получила обычную высоту.09, прежние записи не перемещались.

[Заморозка после выхода](evidence/native-offline-freeze-r1.json), 143,243с: естественное ухудшение H0/T0 в оставленном теле, затем одинаковые version/stateSHA при чтениях после125с и ещё15с; тот же персонаж вошёл без лечения. Мир не перезапускался. Numeric readback опубликован без идентификаторов. Это не тест попадания в оставленное тело.

[Личное сообщение](evidence/native-private-message-r1.json): офлайн-хранение, штатный restart, доставка до ACK, удержание ACK, потеря первого подтверждения и настоящий повтор, затем отсутствие дубликата при переподключении. [Одна сессия](evidence/native-session-r1.json), 7,173с: второй login сохранил управление первой сессии, второй issue отклонён SESSION_ACTIVE; после revoke и отключения вошёл тот же персонаж с новой generation.

Macr29 с дополнительными проверочными компонентами собран, выбран неизменяемый локальный выпуск s2.0.2-dev-macos-r3/sequence26. Product wire/Format4 не менялись. Отказ общего сервера r1 корректно отключил native за28,075с и сохранил имущество, но не подтвердил cleanup старой lease: dedicated терял единственный stopped-ACK во время недоступности common. Запуск оставлен failed; исправляется повтор подтверждения, затем требуется адресный retest. Полный T2 ещё открыт: впереди финальные отрицательные/конкурентные проверки, нагрузка с метриками и голосовые устройства. Windows — согласованное исключение по карточке S2.

## 30.10.2026 — подтверждённые10 активных клиентов

[Нагрузка r3](evidence/native-ten-active-r3.json), Macr31/r5 sequence28 → LinuxARM64r20:345,286с всего,334,456с непрерывного native steady; отдельное окно source-метрик323,401с после отступов5с с обеих сторон. Минимум10 активных подключений, все10 native exit0/errors0/leasecleanuptrue, без fallback. Actual9702 network ticks дают29,999916Гц;18491Update дают57,1767Гц. Максимумы сообщённых rolling p95/p99 синхронного WorldUpdate —1,748/5,269мс, frame interval p99 —26,335мс. Это не полная async DB latency и не общие percentiles всех300с.

Контейнер:169 samples/344,207с, CPU p95=23,9%, max31,45%; память до422,786МБ. Агрегат Docker RX27,518МБ/TX44,796МБ включает HTTP/PostgreSQL/DTLS, не является per-client UDP. WorkingSet из Unity вернул0 и не трактуется как нулевая память; используется измерение Docker.

[Итоговые сохранения](evidence/native-ten-active-readback-r3.json): SELECT-only/RepeatableRead в двух QA БД после завершения native.10Format4/Conscious, по500₽/60патронов/30заряженных; общий остаток5000₽/600патронов/300заряженных.124Hands,10FoodUses и40WaterUses по250мл; Food0/Water0,20стартовых бинтов, активного Craft нет. Подтверждены typed UID/поля, отсутствие active UID дубликатов между актёрами и полный version/receipt баланс. Дозы выведены из фиксированного каталога и финальных состояний, не объявлены записанными amount в receipts.

В этом нагрузочном маршруте Gather/Craft=0: производство проверено отдельно H0/workshop и конкуренцией двух актёров. Два предыдущих нагрузочных запуска остановились честным fail из-за заторов программных клиентов у источника. Их не засчитали и запасы не пополняли. Успешный маршрут использует обычный ввод на10 отдельных дорожных полосах, штатные предметные действия и текст. Метрики/сохранения получили независимый evidence GO.

## Передача голоса — найденное исправление

Первый настоящий PCM прошёл всю клиентскую отправку, но отбрасывался: NGO передаёт обработчику reader после уже прочитанного8-байтного хеша, а Length включает этот заголовок. Исправлены две проверки на точный остаток Length−Position:646байт uplink и669downlink. Размеры/поля payload, authority/peer/life/range/frequency/budget guards сохранены; wire/profile/Format4 не менялись. Проверено по адресованному исходнику установленного NGO, source review GO. Linuxr20/Macr31/Windowsr20 собраны успешно; Windows runtime остаётся согласованным исключением.

На этих артефактах native уже подтвердил open whisper/normal, недоставку whisper10м и доставку normal10м с реальным Unity playback/RMS. Дальнейший QA маршрут остановился у поста; следующий клиентский пакет проводит wall/radio у заставы до дальних30/65м, без обратного подъёма через terrain edge. Полный голосовой прогон и настоящий микрофон пока не засчитаны; микрофон не включался.

## 30.10.2026 — оконный голос и показ r6

[Generated voice](evidence/native-voice-generated-r5.json), Macr32/s2.0.2-dev-macos-r6 sequence29 → LinuxARM64r20,121,749с.11 stream stages плюс отдельная проверка выключенного радио: whisper/normal3м, whisper10м не доставлен/normal доставлен, wall3м, совпадение/различие/восстановление частоты рации, normal30м не доставлен/shout доставлен, shout65м не доставлен. Положительные этапы подтверждены новыми delivery и Unity AudioSource.GetOutputData RMS; отрицательные — отсутствием новых delivery, не нулём старого RMS. Локальный канал3D, радио2D.

Отношение wall/direct0,125256 даёт−18,044dB при разнице дистанций0,111м. РадиоTX потеряло8,2773с заряда, RX3,5371с; выключенные рации сохраняют заряд. Использованы прежние штатно купленные Radio1; повторных покупок/выдачи нет, деньги и количество сохранены. Оба native exit0/errors0/cleanuptrue. Source/evidence получили независимое GO. Это тестовый PCM, microphoneEnabled=false/permissionRequested=false; физическая слышимость и настоящий capture отдельно.

[Текущий кадр](evidence/workshop-native-r6.png) снят из игры r6 на прежнем workshop QA персонаже без повторного seed. [Readback показа](evidence/native-showcase-r6.json) подтверждает неизменность UID/предметов/денег/патронов/XP, native exit0/errors0/cleanuptrue, без fallback. Маршрут запуска и короткий игровой маршрут — [README S2](README.md).

[Devices-only](evidence/native-microphone-devices-r1.json): найдены2микрофона, захват/permission prompt не включались. Для настоящего15с capture запрошено отдельное разрешение владельца; также ожидается решение по физическому второму компьютеру для просмотра снимка. Программный API этого снимка уже пройден. Полный T2 до этих решений не объявлен.

## Итог T2 — 30.10.2026

После явного разрешения владельца выполнен [настоящий микрофон](evidence/native-real-microphone-r1.json): Macr32/r6 sequence29 → LinuxARM64r20.3фрейма по320samples/16кГц (60мс отправленного PCM),3receiver updates; micRMS0,027999/outputRMS0,026854. Окно наблюдения с остановкой3,016с, весь helper15,544с; это не длительность записанной фразы. REAL_DONE подтвердил stopped=true/enabled=false до cleanup, оба nativeexit0/errors0/leasecleanuptrue. Synthetic Tone в real mode исключён, аудиофайл не создавался.

Владелец подтвердил слышимость тестового тона и отдельно исключил физический второй компьютер из текущего S2. [Решения](evidence/owner-device-decisions.json) не превращают Windows/mixedOS или второй физический компьютер в passed. Слышимость новой реальной фразы владельцу не приписывается: подтверждены реальный вход, доставка и playback RMS; физический выход подтверждён отдельным тоном.

Независимое consolidated review дало **T2 GO в согласованной области**. Все прямо перечисленные software-критерии S2/T2, реальный ввод и показ актуальной игры закрыты; остаются два согласованных исключения. Старые failed записи сохранены. QAcommon/world штатно завершены; обычный лаунчер и игровой мир восстановлены, предсуществующий PostgreSQL/Docker сохранены. S2 готов к приёмке владельцем, приёмка не объявлена, S3 не начат.
