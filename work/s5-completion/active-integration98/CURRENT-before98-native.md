# DevGame — текущее состояние

Владелец поручил довести С5 до работающей игры. С5 ещё не завершён; приёмка владельца не присваивается автоматически. Старые переданные AGENTS отменены 09.12. Сохранность данных, несколько клиентов для адресных проверок, массовые и длительные проверки только в заключительном Т5, уборка неиспользуемых бинарников — действующие решения владельца.

## Последняя игровая проверка и новая установка

**Последний успешный игровой прогон —97 / QA38, лаунчер39.** ARM80, macOS97, Windows73 собраны exit0 из одинаковых26521 inputs, SHA c7b205c37effa105d570380102def80dc79975b29fbb264091fdcf68495462ff. Protocol208, characterFormat8, corpse6. Подписанная TEST_ONLY QA38 установлена настоящим installer core лаунчера39;5437 файлов exact и codesign deep/strict0. GUI этой установки не проверен; GUI лаунчера39 фактически проверен на QA37. Windows native runtime С4/С5 остаётся открытым.

**Исчезновение отсоединённого тела исправлено и проверено в игре.** S1 client projection сохраняет физическое тело независимо от Ready, который продолжает управлять authority/input. Owner/dead/despawn/zero-health guards сохранены. Actual isolated graphical Play:23 проверки. Два native клиента97 прошли25+18 команд;11 чтений показывают все3 Meshy предмета одежды,3 реальных PNG просмотрены. Второй клиент видит полное живое тело через15,5655с после фактического завершения первого; Ready=false, Life=Conscious. Новый доступ к управлению не выдавался. Выстрелов, покупок и предметных действий не было.

[Сверка50 после97](work/s3-t3-stand/stands/t4-world-migration-r1/evidence/s5-native97-connected-detached-physical-body-conservation50.json), SHA274c3d14ac264b818577747a71cbe24349b48e2cd7506dfd8a219e102fd3ccb9:48 остальных snapshot/state точны; все прежние UID сохранены и уникальны; у обоих владельцев body/health/деньги/XP/skills/боезапас/масса/items/H/M/Origin точны. Actor1 money22827, ammo57, health100/blood5000. У actor4 прежний несмертельный урон health88,61242 и обычное кровотечение; money100000. Admin6, ban-tombstone2 и dead actor2/85557 точны. Owned клиенты, мир и common штатно остановлены; Docker/PG доступны.

Первая попытка97 сохранена как FAILED: A получил S1_ADMISSION_REJECTED до появления персонажа, B прерван координатором; причина конкретного server guard не доказана. Отдельная readonly сверка подтверждает сохранность50,49 остальных state/snapshot exact. После обычного shutdown/restart повторный вход прошёл; gates не менялись. Первая capture попытка r2 остановилась на RECOVERY_PORT_BUSY до чтений; после освобождения портов тот же readonly capture прошёл. Failures не заменены успешным результатом.

Предыдущий96 / QA37 проверил один обычный выстрел в землю и exact replay: ровно один патрон11г, один износ gun/mag, без нового character impact/XP. [Core96 с явным visibility failure](work/s3-t3-stand/stands/t4-world-migration-r1/evidence/s5-native96-ground-shot-replay-conservation50-visibility-open.json). Именно97 закрывает этот visibility defect;96 не объявлен полным визуальным PASS.

**Новая98 / QA39 установлена через настоящий core изолированного лаунчера40;5437 файлов exact и codesign0.** ARM81/Mac98/Windows74 exit0,26536 inputs SHA6967aced… неизменны, manifest53c0ac0e…. Игровой прогон98 ещё не запускался. GUI40 r1 завершился до окна с Avalonia RenderTimer−6661/exit−6; первоначальный log/process/failure сохранены. CUA отдельно подтвердил блокировку Mac; причинная связь этой блокировки с ошибкой Avalonia пока не доказана. Одна просьба разблокировать Mac отправлена; ждём ответа для ordinary GUI r2 и двух native клиентов. Лаунчер40 ещё не интегрирован в active source, пока GUI не проверен. Новая установка98 сама по себе не является runtime PASS.

## Сохранённые результаты и действующие исходники

94 / QA35: bounded server lag compensation, один выстрел по движущейся цели, историческая поза102,8735мс, один несмертельный урон и exact replay;48 остальных и UID/деньги/тела сохранены. [Audit94](work/s3-t3-stand/stands/t4-world-migration-r1/evidence/s5-native94-moving-hit-replay-conservation50.json). Это не искусственно заданная транспортная задержка100мс.31 isolated PhysX/history/identity/restore checks сохранены; server sources97 не менялись относительно95.

95/96/97: резервирование места для projectile перед durable Fire commit; прежний общий предел64 заменён bounded memory capacity11000 по1000 игрокам, cadence0,22с и flight2с.13 pure lifecycle/interleaving checks и31 isolated lag checks прошли. Это предел памяти, не измеренная производительность1000 игроков. Unsupported сохраняет последнюю видимую позу;97 отдельно сохраняет физическое S1 тело без input Ready.

93: широкая белая полоса мастерской устранена удалением12,707973м² coplanar overdraw из10 производных сеток до static batching. Author scene/коллизия/материалы/свет сохранены; float32 max union difference1,576964e-6м², малый остаток overlap0,0004355м² указан отдельно. [Результат93](work/s5-completion/workshop-walls91/RESULT93.json). Прежний вывод91 о bias0,15 отозван, baseline bias восстановлен.

90 / QA32: WPN005 persistedJam/Clear2,5с, K1 closed/fed, M700 open/empty; отмена движением и exact replay проверены. Миграция всех50 Format7→8: bytes exact кроме header, все versions объяснены durable receipts, UID/деньги/тела/боезапас сохранены. M700+5.308 куплены обычным NPC за76800+380, без fixture/reset/refund. [Итог90](work/s5-completion/weapon-malfunction90/RESULT.json).

88/89: кулаки12 урона/промах/replay, обычная смерть/задержка181с/respawn, NLR warning10с через detach/reentry/restart, атомарные death+4h world-ban, реальный отказ admission, moderation correction exact replay без возврата тела/имущества; живые negative rights и actual fist frames. Доказательства в active-integration88/89. Прежняя ordinary corpse TTL не отменялась.

81: derived ground follows existing colliders,2144 PhysX ray pairs maxdelta1,1921e-7м, actual3 native frames. Author scene SHA f2e2aea7a6d90bffd0c0c5a016cf9e5bcc09bbe5b38ae9f1a9f347c6cd1c3bc4 сохранена.

## Следующая работа С5

Рабочие исходники98 добавляют публичное render-only оружие K1/M700 в руках другого игрока: два дополнительных бита существующего EquipmentFlags, без новых NV/RPC/UID/боезапаса/инвентаря/save fields. Геометрия и материалы прежние; source first-person scripts/arms/camera/colliders/network не копируются. Двуручная carry-поза не двигает server root. Неправильный K1 хват по bounds исправлен опорами существующего FP rig.31 actual isolated graphical checks r9 прошли,4 изображения просмотрены; полная матрица движения/прицеливания и native98 ещё не проверены. Дополнительно9 obsolete Rigidbody.velocity обращений в S4WorldPropReplica адресно заменены на linearVelocity: actual authored prop прошёл flight/freeze/resume/held. Это устраняет повторный API Updater dialog; r5 был прерван из-за этого диалога при заблокированном Mac. Все предварительные failures r1–r8 сохранены.

Preflight98 census77,759с и roots9,844с завершились exit0. Freeze98:26536 inputs SHA6967aced70d0f8d18007b27ed305ba538ba2425cef76a4f2afb173f25d11e066. Coherent triple98 завершён: ARM81 exit0/340,2555с, Mac98 exit0/277,3289с, Windows74 exit0/285,4534с; все inputs unchanged. Manifest53c0ac0e…/witness6a203b26…. Подписанная TEST_ONLY QA39 выбрана и фактически установлена; файлы/подпись проверены, native98 ещё впереди. Последняя игровая проверка остаётся97/QA38.

В просмотренных кадрах97 оба персонажа держат K1 у себя, но оружие в руках другого персонажа ещё не показано. Исходники подтверждают owner-only WeaponTemplate и отсутствие remote held firearm renderer; следующая адресная работа — публичное render-only представление уже имеющихся K1/M700, без раскрытия UID/боезапаса/инвентаря и без изменения damage/authority. Это не добавление остальных классов оружия.

У actor4 по игровому HUD осталось мало еды/воды; перед следующим долгим сеансом использовать его существующие расходники обычным игровым действием с учётом расхода. Не лечить/пополнять через fixture.

Открыты остальные WPN классы/боеприпасы/модули, полная матрица движения/физиологии/анимаций/контента/GUI/эксплуатации, Windows native С4/С5 и заключительный Т5. T5 включает1000active/200hotspot/full voice economy/72h/реальныеОС/FPS и отложенные нагрузкиС3/С4; не выполнен. Массовую нагрузку сейчас не запускать. Никакого production deploy/сайта/платежей/новых платных ресурсов.

## Данные, стенд и доставка

Стенд work/s3-t3-stand/stands/t4-world-migration-r1; world627b1fae-7420-4177-9128-3ad5e7bab657, run8c4c2a9ba40d4535a934201492d8239e, common5380/world8077/PG55432. Только characterFormat8/corpse6 writer; старый89 writer запрещён. Квалифицирован canonical readonly reader8 SHA2a039bf6…; fixture write/seed/self-check не квалифицированы. Исходный мир, backup, QA13 trust/install и приватный signer сохранены. Никаких reset/reseed/refund/new found activation; допускается только exact replay исходной e760 с исходными аргументами.

TESTTLS transport-20261209 проверяется штатно, без bypass; leaf до16.12, CA до08.01.2027. CLI1.3.0/Editor6000.3.27f1, разрешённые Unity terms приняты. Текущий QA38/97, предыдущие QA37/96 и QA32/90 сохранены. Неиспользуемый installedQA35/94 удалён после полной сверки5437 hash и lsof/process checks (6,393ГБ), metadata/evidence сохранены; receipt launcher-install94/RETIRED-RUNTIME.json. Freeze98 удалил runtime frozen96 после use/mount checks, сохранил metadata и frozen97/98; старые frozen/runtime/archive удалялись только после hash/use checks, metadata/failures/evidence сохраняются.

Полная карточка: docs/tasks/S5.md. Предыдущий CURRENT целиком сохранён в work/s5-completion/active-integration97/CURRENT-before97-native.md; исторические планы не являются текущей стадией. С5 не завершён и не принят автоматически.

Лаунчер40 отдельно собран и codesign проверен (76files), пока не интегрирован в active source: только generation guard queued install progress, чтобы запоздавшие сообщения не перекрывали итог completed/cancelled/new operation. Login/bridge/install trust/IPC и все другие C# источники прежние. GUI40 ещё не проверен. Installer98 prepared использует настоящий core этого изолированного40 bundle.

После установки98 старые архивы37 (12,634ГБ) удалены после hash/lsof checks; fallback архивы38 и current39 сохранены, installed97/98/96/90/QA13 сохранены. Начальная precondition retirement остановилась до удаления из-за унаследованного literalMAC97 в FILES.status: сам verifier фактически сравнивал Mac98/manifest53c0… и прошёл; label/source исправлены отдельно с сохранением старого proof и STATUS-LABEL-CORRECTION, без повторения проверок или смены результатов. Данные игры не затрагивались.

В ожидании ручной разблокировки owned common98 штатно остановлен exit0, мир98 ещё ни разу не запускался. GUI40r1 упал до окна и не выполнял вход; пищевые/оружейные шаги native98 ещё не выполнялись. Запуск после ответа: runner98 --defer-world → GUI40r2 → world-start →2 native клиента →readonly50audit.
