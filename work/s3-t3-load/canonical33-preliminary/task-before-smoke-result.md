# S3 — экономика и повседневное RP

Статус: gate/fixing T3, 02.11.2026. Основание: владелец принял S2 и поручил «делай третий». Принятая база s2.0.2-dev-macos-r6/sequence29, NGO202, сохранения Format4. Не сбрасывать персонажей, запасы, UID, развитие и прежние immutable releases.

## Цель и источники

Связный хозяйственный и групповой маршрут S3: NPC-торговля, переводы, аукцион, цепочки заданий/награды, развитие/репутация, личное хранение, жильё/бункер, проводник, карта/контакты, группы с правами/казной/складом/общими заданиями/точками появления и внутриигровые настройки с аудитом. Критерии полностью заданы S3/T3 в docs/DEVELOPMENT_PLAN.md и ECO/TRD/AUC/QST/PRO/REP/GRP/BUN/TRV/NAV/ADM в docs/spec; карточка их не сокращает. Бои территорий/транспорт относятся к S4.

## Владение

Координатор gameplay: CURRENT/карточка, общие контракты/WorldTransaction, dedicated/client/UI и T3. Генератор не перезаписывает авторскую сцену. Для VIS-v1 создана новая производная ZastavaRoleplay_VIS_v1; исходные S2 и S3 сохранены.

Доменные поставки интегрированы. Один writer на target; текущие процессы и ограничения — CURRENT. Один независимый reviewer продолжает единый T3 в docs/slices/S3/T3-REVIEW.md. Последующее прямое поручение владельца — заменить визуальные модели существующих предметов на Meshy и показать вместе с S3. Main готовит производную сцену/ассеты в изолированной Unity-копии; active promotion после реального просмотра и передачи окна, без изменения игровых ID/прав/сохранений/авторской сцены. Root сохраняет функциональную базу и ведёт launcher/load/soak после фиксации согласованного candidate.
## Транзакции и совместимость

Сервер принимает намерения; проверяет server_id, актуальные права/состояние/геометрию/вес/цену/сроки. Доменные предложения меняют копии состояний; деньги, владение UID, права и награды коммитятся совместно через существующий атомарный WorldTransaction с устойчивым operation receipt. Новый bounded multiaggregate контракт должен поддержать завершение аукциона с офлайн-участниками без промежуточной потери денег. Не менять источник физики на HTTP/БД по кадрам.

## Проверка и выход

До завершения интеграции — необходимая компиляция и адресное чтение. Значимые тесты, изолированные сценарии восстановления/конкуренции/offline и независимое review — единый T3. План требует 50 активных клиентов/30 в скоплении, backup restore на отдельном стенде, QA4ч/soak8ч и ключевой путь обеих ОС. Исключения S2 не объявляют проверки T3 пройденными; недоступное фиксировать отдельно.

Выход: реальная Unity-игра с версией S3, кадрами/видео и воспроизводимым маршрутом. S3 предварительно собран и частично проверен в игре, ещё не принят. По новому прямому приоритету владельца сначала довести и показать согласованный участок/руки/оружие/новые меню вместе; оставшиеся проверки того же T3 продолжаются после адресного показа.

## T3 — текущий факт

02.11.2026. **T3 HOLD; S3 ещё не принят.** Актуальные процессы, точные pins и следующий шаг — CURRENT.md; полный независимый review и сохранённые FAIL — docs/slices/S3/T3-REVIEW.md. Windows runtime исключён владельцем и для S3; compilation выполнена, runtime не PASS.

**Canonical Mac33/Windows11/LinuxARM64r18 собраны exit0**; все459 исходных файлов до/после сборок точны, полные наборы311/318/956. Immutable `work/s3-t3-integration/candidate-33-remote-equipment/FROZEN_BUILD_HASHES.json` 9cf524… /source41bb… /compilewitness e1a2…. NGO204/Character6/Corpse3. Производная сцена S3B65c133… сохраняет авторские сцены, meta/GUID,340colliders/6anchors. Source33 от32 отличается одной строкой получения контроллера экипировки у удалённого персонажа; остальные458 файлов прежние. Freeze13 Meshy сохраняется, новыеbody/FP/рюкзак не входят в него.

**Принято scoped в том же T3:** общий игровой показ Mac32 (49/49,6MetalPNG; sourcecarry33), clothing Mac31 (12UI/24PNG +12durableEquip; sourcecarry33), покупка Armor/Helmet по обычной цене280 и typedwallet/UID/XP, исправленное remoteequipment Mac33 (фактические front/side/rear/preview +4durableEquip/fullprogress). Последний gear macro сохранил FAILED из-за неверных запрошенных названий углов; реальные изображения и отдельный durable reader приняты с этой границей, whole uninterrupted PASS не приписан. Дополнительные Equip/покупки ради переименования кадров не нужны.

Clinical rescue49 закрыто scoped: linked V10/V12/V13, реальные Bandage1/Sedative3/Medkit1/15sRevive/отход+typedreceipts; персонаж49 жив, samebody/all18UID/10000, врач48 сохраняет17/9985/ammo53/Medicine25/General40. Исторические partialFAIL сохранены. У47 послеgearpurchase20UID/9720, купленные Armor/Helmet вStorage; старые18/10000guards не применять. Пациента49 радиart не запускать/убивать/reset.

Ранее принятые scoped ECON/charge1933, COM, R8 biography, R5/R6 fault44, R7 linkedtyped611, recovery graceful53, R9 warning/arrival, Calendar linked774, D1/A1 native+durable641 сохраняются в review. Не повторять без нового finding и не подменять fulluninterrupted/crash/fullhistoricalWtx.

**Corpse:** отдельный новый baseline namespace создан один раз, staticgeometry audit и BEFORE productiondecoder приняты (46checks,0corpses,2штатныхsociety-ready персонажа,2×18UID/100000money/60ammo). Native/выстрел/смерть/три игровых кадра/AFTER ещё не выполнены. Stand штатно остановлен, БД сохранены. Mac заблокирован, ручная разблокировка запрошена; не обходить securitylock.

**Launcher:** QA9 Mac33 offline package подписан и полностью проверен, publication/обычныйGUIinstall/login/verifiedinstalledchild/admission/cleanexit/logout/Metal20s ещё впереди. Sharedselected по-прежнему4, normalS2sequence29 и старыеQApackages сохранены. После фактической проверки установленной сборки нужны3кадра weapon/environment, counter, inventory и простой воспроизводимый маршрут запуска.

**Нагрузка/8h ещё не измерялись.** Независимо проверен source-only preliminary gate33: разрешение headlessизмерений отдельно отfinalcandidateacceptance; все3finalflagsfalse, pendingCorpse/ordinaryGUI/Metal сохранены. Первый setup `t3-load-meshy-smoke1` остановился доworld/native на старом имениVISscene вScenarioFixture. Тот жеnamespace и50неиспользованныхаккаунтов сохранены, populationseededfalse. Исправление готовится в отдельномcachehelper; active459/game33/старыйfixtureDLL не менять. Адресное продолжение только послеreview иactualROemptyproof, безsuffix/reseed/reset. Затем smoke5/240s →50awake/30cluster≥600s →отдельные50connectedmixedrest8h, исходныеcaps/FIFO/metrics/coverage без повышения. Во времяmeasure нетUI/Editor/import/пакетирования. Headless неGPUrendering, недоступныйcounter неPASS.

Выход остаётся прежним: закончить оставшиеся реальные ворота, показать игру/версию/кадры/маршрут, получить итоговый вердикт того же reviewer. Принятие владельцем — отдельный факт.
