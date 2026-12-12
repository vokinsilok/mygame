# DevGame — текущее состояние

09.12.2026, МСК. Поручение владельца — довести С5 до работающей игры. Старые переданные AGENTS.md отменены. Сохранность данных, максимум несколько клиентов до финального Т5 и удаление неиспользуемых бинарников остаются прямыми решениями владельца. Приёмка не присваивается автоматически.

## Выполнено

Условия Unity Hub больше не блокируют запуск; разрешение владельца получено. Автоматический Agree не нажимался: приложение изменилось пользователем. Официальное обновление Unity CLI до1.3.0 выполнено; лицензия Unity Personal active/signedIn. Editor6000.3.27f1 реально компилирует и собирает. Docker Engine29.5.2 отвечает; существующий PG55432 используется без initdb/seed/reset.

Candidate79 полностью собран из26395 единых frozen inputs: LinuxARM64r62, Mac79 universal2, Windows55. Source SHA34c02a8e451d342187efd6ac5a3a5253cbe791ebbac8fb667149d7f9d585f2bc, full manifest37485e5565b19db54e8a843c6bd299e67a061c768f2bbb60d0cdfecb56bbe80f. Native server79 достиг естественного READY, восстановил9машин, штатно завершился. NGO cold-start исправлен без ослабления interest guards.

QA22/s4.0.0-dev-qa-r22 подготовлена, подписана и выбрана только на TEST_ONLY стенде. Проверена реальным production S1ReleaseInstaller из launcher35 через harness:5437files exact Mac79, codesign deep/strict0, без resign. QA13 selected/install сохранён. Это проверка API установки, не GUI лаунчера. Доказательства: launcher-install79/INSTALL.json, FILES.json, SIGNATURE.json.

Свежие TEST_ONLY CA/leaf используются с проверкой цепочки; private вне репозитория DevGame-local-s4/transport-20261209. CA08.01.2027, leaf16.12.2026. Старые trust/install не переписаны.

## Текущая ошибка и исправление80

Два rendered native79 входа отклонены сообщением «Сервер завершает действие персонажа». Owner не создан, шаги маршрута не выполнялись. Отдельные headless попытки завершились NATIVE_EXITED; их причина не доказана. Одна повторная попытка получила NATIVE_IPC_FAILED на фоне неистёкшего revoking lease; обхода lease не делали. Все неуспешные private summaries сохранены.

Readonly проверка обнаружила9605 сохранённых s4-vehicle-contact; все9605 — чистый контакт со статической средой ниже существующего FreeJoules, без второго транспорта/пешехода/NPC. Это реальные нулевые по урону контакты, а не нагрузочный тест. Source80 пропускает только такую ветку до freeze/DB; остальные контакты и пороги сохранены. Старые записи не удаляются.

Source80 резервирует account и ждёт завершения предыдущей записи до5с перед созданием admission-placeholder; фоновые writer уступают резерв. Не очищает блокировки и не обходит bans/lease/UID/CAS. Бюджет ожидающих входов учтён. Receipts: root-fixes/admission-drain80/APPLIED.json и static-contact80/APPLIED.json. Runtime исправлений ещё не проверен.

Стенд t4-world-migration-r1 штатно остановлен; S1_SERVER_STOPPED наблюдался. Новая подготовка candidate80 начата: actual Editor census/roots, затем единый freeze и ARM63; клиентские сборки после проверки server boot. Продуктовые исходники79 больше не текущие; frozen79 metadata не переписываются.

## Сохранность и recovery

World627b1fae-7420-4177-9128-3ad5e7bab657. После завершения79 readonly50 полных snapshots exact, money/body/itemUID/character exact, changedSnapshotOrdinals=[]; evidence/runtime79-admission-failure-conservation50.json SHAd668c5fd956e8ed4f5e2b3c2c690bbed3da557e3433f6c7302f8af0dfb68d171. Actor0 money99393, actor1 100007. Исходный мир не меняли.

Found e7600f31-531e-8429-5ba6-ac1e5bbc701d уже COMMITTED. Текущие попытки не дошли до replay и content-adopt. Следующая успешная игра должна восстановить те же9VehicleUID/71PartUID и повторить ТОТ ЖЕ e760 с исходными args. Новая activation/refund/reset запрещены смыслом сохранения данных. Последний boot79 fleet proof e707a05a… сохранял UID/parts; изменял только штатные runtime/pose поля. Post79 fleet readonly0d52f5d7… подтверждает те же9/71UID и состояния всех деталей; изменялись только штатные runtime/pose поля.

## Земля и игра

Actual Editor Apply ремонта земли завершён0: Main34070b82…, runtime30af5dff…, full8ae8284e…, receiptb8d82c6a…. Только2 bootstrap поля Main изменены; авторская S3f2e2aea7… сохранена.4 derived meshes заполняют4236м² недостающей проекции; старые collision/Nav/тайлы сохранены.75 контактов с растительностью/камнями/фундаментом проверены адресно,525 negative controls. Нет неизвестных/ground-vs-ground/copla­narity конфликтов. Стыки/рендер/материал/движение требуют настоящей игры. Пакет garage-ground-clip78 и ROOT-CHECKPOINT.md содержат полные hashes/ранние неуспешные измерения.

Mac заблокирован по CUA; владельцу уже задан один вопрос о ручной разблокировке. До ответа CUA не используется. Это блокирует оконный осмотр, но не source/build работу. ПолныйТ4 не закрыт; Windows runtimeS4 не проверен. Массовую нагрузку/soak сейчас не запускать.

## С5

11 подготовленных source файлов реально интегрированы: атомарные обычная смерть+corpse+fee+delay+pending NLR+4h world-ban, owner-only карта смерти/NLR, fatigue penalties. Холодный boot fix S1Dedicated сохранён адресным merge. Receipt work/s5-completion/root-integration/APPLIED.json. Эти изменения включаются в80; пока не скомпилированы actualEditor и не проверены в игре. Ammo H/M/Origin ff2a09ca… уже входил в79.

Открыты NLR warnings/detached/reentry/admin correction; одежда/климатHP004; WPN005 K1 chamber с полной безопасной миграцией и прочие WPN классы/модули/боеприпасы. root-integration/chamber-storage-decision.json — только инженерное решение, реализация отсутствует. docs/tasks/S5.md задаёт полный объём и финальныйТ5; исходники/сборка не означают завершения. Нужны bounded gameplay79→80/replay/restart/гараж/ресурсы/территории/AI/Зона/комнаты/бой и реальные кадры, затем дальнейшая реализацияС5 и заключительные воротаТ5.

История и полные доказательства: work/s4-integration/ROOT-CHECKPOINT.md. Ранние документы, где terms/QA22 ещё pending или installed77, исторические; текущее состояние выше.

Дополнение80: actual census/roots/ARM63 exit0,26398sources exact/source162f1175…. Native server80 READY,20с без новых contact rows(9605→9605), graceful stop. Mac80 exit0/5437files; Windows56 строится. Интегрированная базаС5 уже компилируется в этих native сборках; игровой результат ещё нужен.

ДополнениеС5: chamber-implementation содержит конкретный изолированный patch12files,48pure checks pass,3C#overlay assemblies182sources compile0. Не активирован: до новых save7/corpse5 нужен согласованный кодом rollout206/common/launcher/QA/build metadata; это инженерная следующая работа, не запрос разрешения. Полный WPN005 и другие классы/модули не закрыты.

Дополнение native80: QA23 реально установлена (5437files exact/codesign0). Native d8070b… завершил14шагов за38.94с: entry/arrival/content-adopt/same-adoption-replay/original-found e760 replay Accepted,marketfound9,money99393,collision/nav ready; leasecleanuptrue/nativeexit0. Readonly50postreplay a4806d97… money/itemUID/body/character exact; actor0 physiology/runtime changed as expected, others unchanged.

Native597d0b… прошёл9шагов движения и снял3реальных кадра. VISUAL REVIEW FAILED: резкая вертикальная seam/растянутыйworldXZ, светлая незакрытая область слева отнавеса требует source/ray диагностики. Не считать ремонт земли качественно законченным. Доказательства native80-results/RECOVERY.json и GROUND-REVIEW.json. Владелец сообщил о разблокировкеMac; прежний async unlock вопрос закрыт, CUA ещё не перепроверялось. Сейчас fullroute99763 делает world-restart для проверки recovery после перезапуска, затем дальнейший ground repair81 иС5.

Изолированный clothing-climate: одна sourceправка связывает надетую одежду/H/намокание/температуру степлом/водой/энергией;54purechecks вместе сchamber прошли. Не активна/не native/gamepass. Profile206 пакет9files подготовлен,не скомпилирован/не активирован.

Дополнение 10.12: restart native80 завершён 8/8, lease cleanup true/native exit0, original e760 replay Accepted после реального перезапуска. Полный route99763 штатно остановлен; common/world сейчас выключены, PG/Docker остаются. Final conservation50 money/itemUID/body/character exact (41642b26…), fleet9/71UID и partstates exact (207ece6f…). Устаревший установленный QA22 runtime79 удалён после проверки файлов и использования; QA23/80 сохранён.

Ground81: новый бинарный mesh plan 266579triangles следует existing collider upper envelope; parent-source maxY1.59e-7м, projected distance2.14e-6м. Independent serialized float32 footprint: raw uncovered7.22e-5м², outside0, outside float guard0.1mm — uncovered0/outside0; не игровой pass. Helper S4UnifiedGroundRepair81 добавлен с create-only Editor preflight/apply/validation. Первый preflight остановился до Apply: шейдер превысил D3D sampler16. Сэмплеры повторяющихся world-space PBR слоёв объединены, bindings-r2 и исходная неудача сохранены. Повторный actualEditor preflight выполняется; Main/author/collision/Nav ещё не менялись. Ни reset, ни новая found activation не запускались.

Ground81 actualEditor preflight r6 exit0: 799737vertices source-checked, maxYerror1.5834e-7м, projected2.1315e-6м; 2144 actual isolated Physics rays maxdelta1.1921e-7м,4 outside negative controls. До этого сохранены sampler failure и transient lifetime failures; transient меши теперь создаются после source scene transitions. PREFLIGHT SHA c08f4354…. Actual Apply+ValidateForBuild exit0, RECEIPT2b733a08…:131 oldground renderers disabled только в4derivedvisualscenes,4newmeasuredmeshes/1PBRmaterial,20assetpins; collision/Nav/author неизменны. Main изменён только2bootstrapfields:53ab5a9f…, runtimee6e15739…, fulld6c8facb…. Это Editorрезультат, не gamepass; необходимые кадры в следующем candidate81. READINESS81/source freeze/ARM64 последовательная подготовка запущена; профиль покаS4/205, изолированныеchamber/climate/profile206 ещё не активированы.

Candidate81: actual census78.25s/roots9.97s/ARM64build276.36s exit0,26432 frozen sources exact SHA18907b0d…. READINESS81aac58e60…. Server81 nativeREADY на сохранённой копии,20сemptyworld contacts9605→9605, штатно остановлен. Начаты последовательныеMac81/Windows57; это компиляция, не Windows runtime. S5integration82 подготовлен21file с сохранением ground81 validator/evidence; не активирован. Migration-readers содержит будущий backupFormat7 reader и строгий readonly audit до игровой активности: допускает только определённые UID патронников/перенос одного патрона, остальныеполя/деньги/масса/боезапас должны совпасть.

Candidate81 тройка готова: ARM64r64 276.36s, Mac81 279.43s/5437files, Windows57 250.08s/5440files, всеexit0/26432sourcesunchanged. FROZEN_BUILD_HASHES ada967b5ab7248a3c130f0493d747c5209537058377f11bd84627bd95bc192df; witnessfcb45d76…. QA24 local TEST_ONLY подписана/проверена/selected, QA13 untouched. World81 запускается из полного pinnedinventory; установка81/единый21step native route ещё впереди.

NLR warning пакет вwork/s5-completion/nlr-warning:4stagedfiles (2new/2mergedagainstintegration82), чистыйboundedworldentityFormat1 105..1113bytes безновогоcharacter/corpseschema; original10sdeadline переживает reconnect/detach/restart, start/clear фиксируютсяатомарноспозойчерезS3ACK, detachedcheckдоClosing skip, activewarningразрешаетсяпередfreeze, sanctionвключаетwarningtombstone.134domainchecks и3scopedC#overlayassemblies184sources compile0. Неактивен/не actualEditor/native/game, admincorrectionOPEN. OverlayDLL/PDBretiredпослеуспешнойпроверки.

Native81/QA24 завершён21/21 за46.844s (native1e93d9e2…),leasecleanuptrue/nativeexit0. Триactualкадрапросмотрены: прежняявертикальнаяseamудалена/переходы грунтанепрерывны. Этоboundedtargetgroundfix,неполныйТ4/С5/Т5 и неowneracceptance. GROUND-AND-RECOVERY.json — publicsafeproof. Postnative50conservation4e421106… money/itemUID/body/character exact; fleet11f73336… same9/71UID/partstates exact. World/common81 штатноостановлены.

АктивныйsourceтеперьС5/206:24files/2new, work/s5-completion/active-integration82/APPLIED.json SHAd60efc99…. K1chamber+safeFormat7/corpse5,clothing,profile206,NLRdurablewarningintegration. БДещёFormat6, world82 НЕзапускатьдоverifiedbackup/fixture7/freshbaseline50. Actualcommon/fixture/Editorcensus82 сейчаспроверяются. NEXT.md втекущемпакетеописываетпоследовательность. NLRadmincorrection/остальныеWPN/fullmatrix/масштаб512→1000/finalT5OPEN; неостанавливатьсянасource.

S5 actualEditor census82/roots82 exit0: профильs5.0.0-dev/206,2049scenes, READINESSf974eba6…. CommonServerbuild0. ScenarioFixture обновлённа52актуальныхpureSource+2exactsourcefragmentsсbuildtimeSHAguard;66sourcewitness,FIXTURE-BUILD-RESULT.json. Новыйreaderпрочитал50старыхFormat6: snapshots/versions/stateSHA/UID/money/bodyexact, proof5f006764….

PRE-FORMAT7 BACKUP complete: evidence/s5-pre-format7-checkpoint-20261210.json; дваpgcustomarchivesTOCverified;typed50/doc7/alltable digestsbefore/afterexact. Перваяattemptпослепервогоcommon.dumpупалавTOCbytes-vs-stringcheck,неБД;неполныйr1сохранён,исправленныйr2завершён. Backupprivate/s5-pre-format7-20261210-r2/BACKUP.json. НиоднойFormat7worldwriteпокаНЕбыло.

Candidate82freeze26436sources SHAf66986d4…;ARM65exit0/339.48s/4127runtimefiles;Mac82exit0/272.99s/5437files;Windows58строится. Launcher36нативноупакован76files/signatureverifiedпоактивнымS5sources:work/s5-completion/launcher36/BUNDLE.json,apps/launcher/Builds/S5Current82/DevGameLauncher.app,GUInotchecked. QA25package/world82runner/native206helperподготовлены, ещёневызывались. World82runner --defer-world позволяетсначалаcommon/installQA25,затемworld-start/первуюмиграцию.

NLRcorrectionизолированwork/s5-completion/nlr-correction:4files,3scopedC#overlayassemblies185sourcescompile0; runtimeUIpreviewчерезpublicID,permissionModeration/currentrevision/banversion/originalatomicreceiptbinding/reason,ban-tombstone+subjectauditоднойтранзакцией,безденежного/имущественного/bodyrollback. Неактивен,братьвследующийcoherentcandidateпосле82,неизменятьегоfreeze. Actualnative/moderationnegative/replayнепроверены. ОстальныеWPN/fullmatrix/body512→1000/finalT5OPEN.

S5firstcoldboot82READY,sameworld/UID,noreset/activation. QA25installed5437filesexact/codesign0viaactualnewlauncher36installer. StrictFormat6→7audit50PASSbeforegame:all50format7,49expectednewchambers,oldUIDs+metadata/fullsnapshots exactexceptknowncanonicaldistribution;money/body/ammo/mass exact;globalUIDuniqueness/newIDsdisjointtrue. Prooff856a094f555b3ba0b479932a1a03f3da372a30ccc7c0bd6632a14c9a37bedf1. ТеперьданныеFormat7:старый81/Format6неписатьвэтотстенд. Native82oneclient14stepsentry/K1bolt/originalfoundreplayзапущен;route70907worldrunning. Body-budget1000proposal2files+NLRcorrection4filesизолированыдляследующего83,ненарушатьfreeze82.

Native82 вход/arrival/owner/worldcontent/originalfoundreplay/canonicalK1snapshot/realcapture прошлипервые8steps. OpenBolt реальноприменён: ownerNVresult1,bolt2open/chamber1empty,op90b45f02-83e8-5733-b1b2-7b642c0f40db. СамstepNOTPASS:CONTROL_SEQUENCE_OR_DEADLINE,потомуweapon-actionждиагностическийfaulttracecollector (S3/204-only),вобычномS5ненастроен.Tracefiles0;нефальсифицироватьtrace/непомечатьroutecomplete.Nativeleasecleanuptrue/nativeexit0.ДанныеleftK1open,неreset.

ReadonlystrictUIDsetпослеOpenBoltзаконнонеexact:добавился1живойизвлечённыйпатронUID2fb33eca-2998-098d-f1a0-a0f57f1b2b09(DeterministicIdop,m700-ejected-round,sharedrole),старыеUIDнепотеряны,ammo60/mass12410/money99393same.49othersnapshots/stateSHAexact;ordinal38versiononlychangedbyworldcoordinator. Exactactionauditвevidence/s5-native82-openbolt-exact-action-audit.json;исходныйfailedset-equalityauditсохранён. World/common82штатноостановлены.

Следующий83долженвключитьowner-weapon-probe3files:явныйowner_nv_commitmodeдляfreshop/NVbefore-after/expectedresult/shotsdelta,неclaimfreshstdouttrace/lostack;старыйtracemodeбезизменений;genericboltlabel+K1openHUD. Пакетпоканескомпилирован/неактивен. Foldв83вместеNLRcorrection4files(overlaycompile0)иbody-budget1000twofiles(неloadpass). СначалаresumeсохранённогоopenK1,blockedfire/closeсобычнымиcontrols,неповторятьOpenBoltкакновыйуспех.

Source83активирован9files/1new APPLIEDdeb910645b9ff5dc1992d6480ae4a5e0f7019d24b7ad92cd4203fc2781214dd6: NLRmoderationpreview/correction/auditSubject,1000participantcap(existing192MiB/96pages/32batchguards),explicitfreshownerNVweaponverification/K1HUD+keylabels.READINESS83/ROOTS83names.БДformats7/currentK1openunchanged.ActualEditorcensus83выполняется. НоваяполнаяbackupFormat7before83выполняетсянаштатноостановленномстенде,сbefore/aftertyped50/doc7/alltablehashguards.
