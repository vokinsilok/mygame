# DevGame — текущее состояние

10.12.2026, МСК. Владелец поручил довести С5 до работающей игры. С5 ещё не завершён; приёмка владельца не присваивается автоматически. Старые переданные AGENTS отменены 09.12. Сохранность данных, несколько клиентов для адресных проверок, массовые/длительные проверки только в заключительном Т5 и уборка неиспользуемых бинарников — действующие решения владельца.

## Сборка и доставка

Unity CLI1.3.0 установлен с разрешения владельца; Editor6000.3.27f1, лицензия active. Разрешение на условия Hub получено, блокер устранён. Docker/PG работают. Локальный TEST_ONLY TLS проверяется с новой цепочкой (leaf до16.12.2026); отключения TLS нет. Исходный мир, QA13 trust/install и приватный signer сохранены.

Candidate83 — S5/protocol206, 26438 единых frozen sources SHA2c05ad6556d857d6fd0d46caf52c82beafb9c14ac5a46045137bbae52327b15e. ARM66:311.37с/4127runtimefiles, Mac83:287.50с/5437, Windows59:284.98с/5440, всеexit0 и sources unchanged. FROZEN_BUILD_HASHES962d8774462cba3559bac311866a428a6005aa55c9a0835df0257520b7495962, witness37e2693b868e88554274eab34d5c25c3cf916088226b8735a63bea029565c19c. Это компиляция, не Windows runtime/game/T5.

QA26/s5.0.0-dev-qa-r26 сейчас упаковывается для локального TEST_ONLY. После signature/selection: common-only83 → фактическая установка существующим launcher36 → полный file/codesign check → world-start → один native route. Текущий установленный проверенный клиент — QA25/82; GUI лаунчера пока не проверен. Новая found activation/refund/reset запрещены: replay только исходной e760 с исходными args.

## Реально проверено

Ground81: новые derived visual ground meshes следуют верхней поверхности существующих коллайдеров. ActualEditor Apply/Validate exit0;2144Physicsraypairs maxdelta1.1921e-7м, author/collision/Nav сохранены. Native81/QA24 прошёл21/21, реальные3кадра просмотрены: прежняя вертикальная seam устранена. Это адресный ремонт, не полная приёмка мира. GROUND-AND-RECOVERY.json и ground-surface81/Repairs/unified-ground-081/RECEIPT.json содержат pins/границы.

Native80 проверил вход/arrival/content-adopt/originale760replay и повторный вход после настоящего world-restart. Сохранены деньги/body/itemUID50 и fleet9VehicleUID/71PartUID/states. Native81 повторил bounded recovery/ground route. QA22/79 и QA23/80 неиспользуемые installedruntime удалены после hash/use checks; metadata/evidence сохранены. QA24/81 и QA25/82 пока сохранены. Frozen80/81 runtime retired,82/83 retained.

Первый coldboot82 успешно мигрировал все50 персонажей Format6→7,49 ожидаемых новых chamberUID, все прежниеUID и остальные поля точны кроме заданного перераспределения патрона. Деньги/body/боезапас/масса сохранены; UIDглобально уникальны. Proof evidence/s5-coldboot82-format7-migration50.json SHAf856a094…. Перед миграцией полный backup2БД с проверкой TOC/typed50/doc7/alltablehashes.

Native82 первые8шагов входа/foundreplay/K1snapshot/capture прошли. OpenBolt реально применён и сохранён (op90b45f02-83e8-5733-b1b2-7b642c0f40db), но harness ждал не подключённый S3 faulttrace и завершил шаг CONTROL_SEQUENCE_OR_DEADLINE. Это НЕ complete route. Leasecleanuptrue/nativeexit0. Сохранён K1 OPEN:bolt2/chamber1empty, ammo60/mass12410/money99393. Новый извлечённый патрон2fb33eca-2998-098d-f1a0-a0f57f1b2b09 корректно создан из chamber по deterministic actionUID; все старыеUID сохранены,49othersnapshot/stateSHAexact. Exactactionaudit и первоначальный failedstrictset-equalityaudit сохранены.

## Активный код С5

82: независимый K1 chamber/autofeed/bolt/reload, безопасная явная migrationFormat7/corpse5 и cap128, атомарный ReceiveTree; ammo H/M/Origin сохранён; одежда/H/намокание связаны с климатом/водой/энергией; fatigue penalties; owner-only death/NLRmap; атомарная обычная NLRсанкция (death/corpse/fee/delay/pendingzone/4hworldban); durable warningentity с исходным10sdeadline черезdetach/reentry/restart.

83: strict moderation preview/correction NLR с правами/currentadminrevision/recordversion/originalsanctionreceipt/reason и ban-tombstone+subjectaudit одной транзакцией; без возврата имущества/денег/body. Bodyframecap1000 при прежних32batch/128txnchar/192MiB/96pagesguards/default500, НЕ доказательство нагрузки. Явный owner_nv_commit для обычных weaponchecks проверяет freshop/result/shotsdelta; не выдаёт NV за faulttrace/lostACK. Старый faulttracemode сохранён. K1openHUD/genericboltlabels. ActualEditorcensus83 первый раз failedCS0266, uint исправлен с receipt; r2 и roots83 exit0.

Следующий маршрут83 возобновляет сохранённый OPENK1: blockedfire,close/open/close, moderatorview и реальные кадры, без выстрелов/новой активации. NLRdeath/detach/reentry/restart/admincorrection positive/negative/replay ещё требуют реальной игры. Код/compile не означают эти проверки.

## Стенд и следующие работы

Стэнд work/s3-t3-stand/stands/t4-world-migration-r1; world627b1fae-7420-4177-9128-3ad5e7bab657/common5380/world8077/PG55432. World/common82 штатно остановлены. БД теперь Format7: старый81/Format6 writer сюда НЕ запускать. Перед83 создан ещё один полный Format7checkpoint: evidence/s5-format7-pre83-checkpoint-20261210.json,2TOCverifieddumps,before/aftertyped50/doc7/alltablehashesexact.

Полный С5 остаётся открыт: все WPNклассы/боеприпасы/модули/obstruction/recoil/wear/jams/lagcomp и полная матрица систем/контента/GUI/эксплуатации. work/s5-completion/recoil-context — изолированный неактивный расчёт K1/M700 recoil по позе/нагрузке/H/M/рукам:38purechecks и scopedC#overlaycompile0, не native/game. WindowsruntimeС4/С5 не проверен; исключения владельца были дляС2/С3. Т5:1000active/hotspot200/fullvoiceeconomy/72h/реальныеОСиFPS ещё не выполнены. Массовую нагрузку сейчас не запускать; новых платных ресурсов/productiondeploy нет.

Подробное продолжение: work/s5-completion/active-integration83/NEXT.md; scope docs/tasks/S5.md. Исторический CURRENT до этой редакции сохранён рядом как CURRENT-before83.md; старые утверждения о pending/active состояниях относятся к своему времени.
