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

01.11.2026. **T3 HOLD; S3 ещё не принят.** Действующие pins/процессы/следующий шаг — CURRENT.md, полное scoped evidence и сохранённые FAIL — единый docs/slices/S3/T3-REVIEW.md. Windows runtime прямо исключён владельцем и для S3; compilation выполнена, runtime не объявляется PASS.

**Coherent Mac32/Windows10/LinuxARM64r17 собраны exit0**, source459 exact до/после всех3targets. Immutable `work/s3-t3-integration/candidate-32-counter-final/FROZEN_BUILD_HASHES.json` ed585192… /source da4ba0… /witness436be… . Mac universal2/311files, Windows318/runtimeexcluded, Linux956/GameAssembly379c…; NGO204/Character6/Corpse3 прежние. Финальная производная S3B scene65c133… сохраняет author3/meta/GUIDs/340colliders/6anchors и gameplay. Относительно31 изменены ровно2counterprop positions, имя NavR3 и loadreportSHA; fullR3static50/51/4 exact и sourceclothingcarry приняты reviewer. Nativecounter32 и всяэкипировка/launcher/perf не следуют автоматически из compilation.

**Clinical rescue49 CLOSED scoped:** V13actual81.859s/дваклиента clean, freshmedicalACK/15sRevive/обычный отход в безопаснуюзону + ROtypedreceipts. Samebody49/all18items/10000/ConsciousHealth84blood4879.035; врач48/17remaining/9985/ammo53/Medicine25/GeneralXP40. Bandage1+Sedative3+Medkit1 acrosslinkedV10/V12/V13, прежние partialFAIL ирасходысохранены; не full uninterruptedPASS. OwnCCreservation и terminalmedicalACK/retry исправлены/reviewed/nativeverified. Пациента49 радиart неboot/неубивать.

**Clothing two-client CLOSED Mac31:** V2a0fcb6…68.731s,12UIequipactions/12remote publicstates/6realrenderer/24MetalPNG, обеleasesclean. RO80e52…: all18/17fulltypedfields/body/money/ammo/health/XPskills exact,12uniqueEquipreceiptslinked; ordinaryclearcamera иactualfullbody/front/preview/fallback просмотреныreviewer. Framepath/версия/маршрут — CURRENT. Sourcecompatibilitycarry31→32 accepted толькоaddressedunchangedclothingcode/assets; Armor/Helmet/corpse отдельны. Согласованный freeze13:7existing item mappings+6props, временнаяhead не новыйhumanartacceptance; новыеbody/FP/backpack сюда не добавлять.

Ужеacceptedscoped ECON/charge1933, COM, R8 biography, R5/R6 fault44, R7 linkedtyped611, recovery graceful53, R9 warning/arrival, Calendar linked774, D1/A1 native+durable641 — границывreview; не повторятьбезновогодефекта и не заменятьfulluninterrupted/crash/fullWtxPASS.

**Оставшиеся ворота:** finalcounter32/commonmenus/FP/version, ordinaryArmorVest+Helmet purchase/equip/fullfrontsideback/preview+typedwalletUIDXP; отдельныйfreshsyntheticcorpse normaloneshot+Basefallbackactualframes+durableuniqueentity/UIDcustody; ordinary signedTEST_ONLYQA8 freshGUIinstall/login/verifiedINSTALLEDchild/admission/cleanlease/logout, renderedMetal20s; smoke5/240s →50awake/30cluster≥600s →отдельный50connected mixedrestsoak8h иCPU/GPU/GC/tick/network/disk/memory/leaks. Нагрузкиещёне начинались. QA8actualoffline312files signed/PUBLIC+tar verified18.295s, sharedselectedstill4/oldQA4–7/sharedtrust/normalS2seq29/installmarkersunchanged; publication/GUIpending. СтарыеFAILevidence/immutablepackages/сохраненияне стирать, capsрадиPASSне повышать. NoEditor/Blender/import/faulttraceво времяmeasure. Выход — реальнаяигра/версия/кадры/reprolaunch, затемsameindependentreview; owneracceptanceотдельно.
