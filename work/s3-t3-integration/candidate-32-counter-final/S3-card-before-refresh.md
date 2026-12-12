# S3 — экономика и повседневное RP

Статус: gate/fixing T3, 01.11.2026. Основание: владелец принял S2 и поручил «делай третий». Принятая база s2.0.2-dev-macos-r6/sequence29, NGO202, сохранения Format4. Не сбрасывать персонажей, запасы, UID, развитие и прежние immutable releases.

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

01.11.2026. **T3 HOLD; S3 ещё не принят.** Действующие pins/процессы/следующий шаг — CURRENT.md, полное scoped evidence и сохранённые FAIL — единый docs/slices/S3/T3-REVIEW.md. Windows runtime прямо исключён владельцем и для S3; Windows compilation выполнена, runtime не объявляется PASS.

**Coherent Mac30/Windows8/LinuxARM64r15 собраны exit0**, source457exact до/после всех3targets; immutable candidate-30-medical-preview/FROZEN_BUILD_HASHES.json663027…/source27327…/witness0e07… . Mac universal2/311files, Windows318/runtimeexcluded, Linux956/GameAssembly379c…; NGO204/Character6/Corpse3 прежние. Source3reviewedfixes: ownCCreservation + V10coldpose подтверждены; terminalmedicalACK/retry и previewclonebind order compiled, native retest pending. Docker/PG16/55432 live, Rootcontroller63996 defaultt3-r1/runtimeefbd…; версии/процессы — CURRENT.

Тот же независимый reviewer принял конкретные функциональные результаты ECON/charge1933, COM, R8 biography, R5/R6 fault44, R7 linkedtyped611, recovery graceful53, R9 warning/arrival, Calendar linked774, D1/A1 native+durable641. Их границы и старые partial FAIL не заменяются full uninterrupted/crash/fullWtx PASS и не повторяются без нового дефекта.

**Согласованный visual freeze13 интегрирован guarded:**254 файла,550MB, все source/preimages/meta GUID и protected author4scenes/5icon.meta/Player.meta/DefaultNetworkPrefabs/BuildSettings проверены. Новая производная S3_Meshy_S3B включает7existing item mappings и6props, без новых ID/веса/слотов/actions/savefields. Runtime10 visible clothing/preview/face marker/corpse fallback прошёл source review; scene contract340/340+6anchors/network/M700 сохранён. Временная procedural head не является новым Meshy human или art acceptance. Первый настоящий rendered показ готовит Main на healthy47; Root48/49 остаются ему недоступны. Full clothing on/off/две сети/FP/preview/corpse/showcase ещё требуют native evidence.

V8 одним отдельным corrected-muzzle выстрелом реально устранил мутанта; старый cap6/FAIL и расход сохранены. V8/V9 остановили clinical до лечения из-за+.70м при Continue. Найден и source-исправлен self-collision с временной reservation; meaningful regression реальных Reserve/Unlock дал6physical checks, собственныйXZ сохранён, чужойCC/query сохраняют занятость, послеdisable проход открыт. Это Editor scoped PASS; обычный cold Continue обоих и runtime cleanup ещё pending, guard.5м не расширен.

V10 действительно остановил кровотечение49 одним Bandage: durable Aidreceipt af91… и свежие typedcheckpoints7f0…/c711… подтверждают sameBody/всеUID/кошельки/53ammo. Врач48:19UID/9985/1BandageHands/3Sedative/1Medkit/Medicine+5, ужеpatient-side;49:18UIDfullfieldsunchanged/10000/Unconscious84/blood4879.035/lastbleed0shock100. WholeV10FAIL missingACK сохранён; ACK+retry corrected/compiled. V11 остановился ДО входа/0steps на startupheartbeat, own48sessionstopped/logouttrue/sourceexact; причинаещёнеустановлена. Следующийclinical — новыйboundeddiagnosticV12 послеMain47cleanhandoff, безповтораcommittedBandageприbleed0/безreset/respawn/giveup/forcedHP/noAI/kit/loot.

Свежий actual Root Editor load-sites S3B cbac2c1d… прошёл51supported/50selected/4rejected; ordered50/contract/всеcandidatefields exact прежнему2313, runtime_verified=false. Validator/единственный driver literal rebinding приняты, caps/FIFO/roles/cutoffs прежние. Новые measured phases ещё не начинались.

**Оставшиеся ворота:** actual clinical и combined game show13, ordinary signed TEST_ONLY QA6 launcher GUI install/login/installedchild/admission/cleanlease/logout, rendered Metal20s; smoke5/240s →50awake/30cluster≥600s →отдельный50connected mixedrestsoak8h иCPU/GPU/GC/tick/network/disk/memory/leaks. QA6 изMac30подписан/публичнопроверен offline, promotion/GUIpending. СтарыеQA4/QA5/sharedtrust/normalS2seq29/installwitnessсохраняются. Editor/Blender/import/faulttraceduringmeasureOFF, capsрадиPASSнеповышать. Выход — реальная игра/версия/кадры/воспроизводимыймаршрут, затемsameT3review.
