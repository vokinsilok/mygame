# DevGame — текущее состояние

10.12.2026, МСК. Владелец поручил довести С5 до работающей игры. С5 ещё не завершён; приёмка владельца не присваивается автоматически. Старые переданные AGENTS отменены 09.12. Сохранность данных, несколько клиентов для адресных проверок, массовые и длительные проверки только в заключительном Т5, уборка неиспользуемых бинарников — действующие решения владельца.

## Сборка и доставка

Candidate86 готов: 26450 frozen sources SHA f9a9271189c09e5226ceada4de8f71bfa7fd4a37e1e5c2fdb382bc69712aca96; ARM69/Mac86/Windows62 exit0, sources unchanged. Full manifest2cde38259a91dc43d1fdeed676f72437a5f60e1c4248a5432ee719ee2102c1dd, witnessdf072cb6c0a8d29232004541fdd6d730a69f478cb96048b46ec1485088f429af. QA29 TEST_ONLY подписана/выбрана и реально установлена launcher36:5437 файлов exact/codesign0. Census/roots86 exit0. Это не Windows runtime или Т5.

86 исправляет стартовые точки: прежний backup ошибочно брал соседний legacy transform, обе базы оказывались в одном NLR. Теперь camp/backup и новый station используют существующие измеренные anchors Заставы/Депо/Станции полного мира; прежние preload/геометрия/NLR/occupancy/kit/receipt guards сохранены. Remote presentation учитывает LifeDead, cosmetics восстанавливаются при новом живом visual. Schema/RPC/UID/денег/авторской сцены не меняли; protocol206.

Native86-r2 завершён: сохранённый dead actor2 появился новым телом в Депо, money95000; observer0 видит существующего remote peer без standing visual. Два реальных PNG просмотрены. Повтор exact spawn operation cb443b5d-7740-59b7-bdd3-215f6f954ac0 вернул replayed:true и не изменил тело/17 предметов/деньги. Auditfc5f63ff…:48 остальных snapshot/state exact, observer inventory/money/body/XP exact, один kit issue и один durable receipt, все living UID уникальны. Owner lastDeath/NLR1800с присутствуют на собственной карте и отсутствуют у observer. NLR warning/sanction/detach/restart/moderation всё ещё не проверены. APPLIED/BUILD/NATIVE/NEXT находятся в active-integration86.

85 actual player hit и ordinary death тоже подтверждены: IMPACT-DEATH9c3c6ea0…; audit21fa974c… сохранял19 предметов в одном Format5corpse, fee100000→95000, shooterammo58→57/mass−11g/H wear иXP+5,48 остальных точны. Часовой corpse TTL истёк в11:01UTC10.12;86 не восстанавливает его фикстурой. Новыйbody actor2 —1adc935f-caa4-263a-3daa-f1927c0b88f9, старый—37453972…, DeathOp46d79c04…. World/common86 штатно остановлены; Docker/PG доступны.

Unity CLI 1.3.0 установлен с разрешения владельца; Editor 6000.3.27f1, лицензия active. Разрешение на условия Hub получено, блокер устранён. Docker/PG работают. Локальный TEST_ONLY TLS проверяется с новой цепочкой (leaf до 16.12.2026), без отключения проверки. Исходный мир, QA13 trust/install и приватный signer сохранены.

Предыдущий кандидат 85: S5/protocol206, Format7/corpse5 без новой миграции. Единые frozen sources: 26450 файлов, SHA ea059f8c15b6b88172c114863fccf1a4a875b08cf9969002401d2f06bd6405ac. Actual Editor census85 и roots85 завершились exit0. ARM68 завершился exit0 за 330.314с, Mac85 — exit0 за 297.349с; runtime inventories сохранены, sources unchanged. Windows61 завершился exit0; QA28 установлена и native85 выполнен позднее, результаты выше.

85 исправляет запрос попадания по игроку: отдельная query-only capsule точно повторяет текущие размеры CharacterController и привязана к session/body/physics scene. Физика движения, авторская сцена, защита, урон, UID и receipts не меняются. Триггер исключён из обычных world rays; комнаты и поверхность используют явную фильтрацию актуального тела. Есть выключенный по умолчанию ограниченный debug trace одной QA операции. Это не ACK/faulttrace.

Actual Play Mode diagnostics85 на настоящем player prefab: CharacterController пропускает снятый луч; обычная capsule и новая query capsule попадают. Финальный контроль player-shot85-play-r3/RESULT.json проверил голову, торс, near miss, другое physics space и исключение query trigger из world rays. playerQueryControlsPass=true. Эти проверки изолированы от сети/БД; реальный PvP85 выполнен позднее, результат выше. Активированная версия и scoped compile4 assemblies закреплены в active-integration85/APPLIED.json и player-query85/overlay-r4.

## Последние игровые результаты

Candidate84 полностью собран: 26444 sources SHA0919891bd809563d9aa9bcbeeaa0fafd636d645088ca42aff322b857fe75de77; ARM67/Mac84/Windows60 exit0, full manifest d96a9537c4707ec83a85a2ccf353a2bc38e655004d96e46ea636458952ca8763. QA27 TEST_ONLY подписана и реально установлена launcher36: 5437 файлов exact, codesign deep/strict0.

Native84 K1 cycle прошёл18/18: запрет выстрела с открытым затвором, close/open/close, исходный found replay, moderator inactive preview. Три stable operations с тремя RPC попытками каждая дали по одному durable receipt. Все старые UID, деньги, боезапас60 и масса12410 сохранены; mag29→27, chamber0→1, loose ejected1→2. Два реальных кадра просмотрены. Exact action audit: evidence/s5-native84-k1-cycle-exact-action-audit.json.

Ещё один native84 сделал один настоящий выстрел: подъём камеры1.1455° через0.35с, ammo60→59, масса−11г, gunH100→99.95/magH100→99.98. Деньги/UID/XP точны. Последний live diagnostic snapshot был перезаписан OWNER_CONNECTION_LOST при cleanup; ошибка сохранена. Новый внешний helper запечатывает каждый проверенный sample и SHA до cleanup; это реально проверено на17 шагах наблюдения события мира.

Контролируемый PvP84 двумя QA персонажами вне радиуса60м: выстрел actor0 подтверждён, actor2 не ранен. Его маршрут остановился на ожидаемой смерти; смерти/respawn/NLR/ban этим не проверены. Исходные poses/aim/PNG/ошибка сохранены в active-integration84/PVP-NO-DAMAGE.json. World/common84 штатно остановлены. After50 conservation7f18546f… сохраняет деньги/UID/body всех50; actor0 ammo58/mass12388/gunH99.899994/magH99.96001, actor2 жив/money100000 в x75.7275/z−13. Причина native промаха ещё требует trace; фикс85 подкреплён actual physics control.

## Данные и уже сохранённые результаты

Первый coldboot82 мигрировал все50 персонажей Format6→7:49 ожидаемых новых chamberUID, все прежние UID/деньги/body/боезапас/масса сохранены, UID глобально уникальны. Proof evidence/s5-coldboot82-format7-migration50.json SHA f856a094…. Перед миграцией и перед83 сделаны полные проверенные backups двух БД: custom dumps/TOC/typed50/doc7/all persisted table digests.

Ground81: новые derived visual ground meshes следуют верхней поверхности существующих коллайдеров. Actual Editor Apply/Validate exit0;2144 Physics ray pairs maxdelta1.1921e-7м, author/collision/Nav сохранены. Native81 прошёл21/21, реальные3кадра просмотрены: адресная вертикальная seam устранена. Это не полная приёмка мира. Авторская сцена SHA f2e2aea7a6d90bffd0c0c5a016cf9e5bcc09bbe5b38ae9f1a9f347c6cd1c3bc4 сохранена.

Native80/81 проверили вход/arrival/content adopt/исходный e760 replay и повторный вход после настоящего world restart. Fleet после83:9VehicleUID/71PartUID/states точны, a731aee6…. Неиспользуемые installed runtimes QA22–QA25 удалены после hash/use checks, metadata/evidence сохранены; QA26/83 удалён после сверки5437 файлов и use checks (~6.39ГБ); QA27/84, QA28/85, QA29/86 и исходная QA13 сохранены. Frozen84 runtime удалён при freeze86, сохраняются frozen85/86. Полезные art sources не удаляются.

## Активный код С5 и оставшаяся работа

82: независимый K1 chamber/autofeed/bolt/reload, явная migrationFormat7/corpse5/cap128 и атомарный ReceiveTree; ammo H/M/Origin; одежда/H/намокание связаны с климатом/водой/энергией; fatigue penalties; owner-only death/NLR map; атомарная обычная NLR санкция и durable warning с исходным10sdeadline через detach/reentry/restart.

83: strict NLR moderation preview/correction с правами/current admin revision/record version/original sanction receipt/reason, ban-tombstone+subject audit одной транзакцией; без возврата имущества/денег/body. Bodyframecap1000 сохраняет прежние batch/transaction/memory guards. Это не доказательство нагрузки.

84: отдача K1/M700 по позе/нагрузке/H/M/рукам, общий muzzle и barrel capsule с опусканием модели, повтор стабильной оружейной операции, ownerNV verification. 38 pure recoil checks,4 scoped assemblies и actual Unity124 physics checks/12 сценариев прошли. Реальный K1 shot и cycle проверены; near-wall gameplay и все контексты ещё открыты.

Fists-combat — отдельный неактивный пакет:96 pure/exact legacy receipt checks,4 scoped assemblies exit0. Не подключены анимация/сетевой rollout и игровой класс; не считать завершённым оружием. Прежние knife receipt bytes сохранены. Остальные WPN классы/боеприпасы/модули/jams/lag compensation и полная матрица систем/контента/GUI/эксплуатации С5 открыты.

Следующий адресный прогон85 использует только двух QA персонажей: один headshot, наблюдённая смерть, настоящая задержка181с от sealed death snapshot, respawn backup, вход в собственную NLR zone и проверка durable warning/detach/4h ban. После этого нужны negative/replay/permission moderation checks, restart/reentry и проверка сохранности. Новая found activation/refund/reset запрещены; replay только исходной операцией e760 с исходными аргументами.

## Стенд

work/s3-t3-stand/stands/t4-world-migration-r1; world627b1fae-7420-4177-9128-3ad5e7bab657, common5380/world8077/PG55432. БД Format7: старый81/Format6 writer сюда не запускать. Сейчас world/common86 штатно остановлены после native проверки.

Readonly inspect-life в ScenarioFixture квалифицирован: прежние inspect/snapshot не меняются, два существующих Format7 персонажа прочитаны точно, все persisted table digests двух БД до/после совпали. Proof959049fa…,68 source pins и DLL hash. Команды записи fixture этим не квалифицированы.

Windows runtime С4/С5 не проверен: исключения владельца были дляС2/С3. Т5 —1000active/hotspot200/full voice economy/72h/реальныеОС/FPS — не выполнен, массовую нагрузку сейчас не запускать. Новых платных ресурсов/production deploy нет.

Полная карточка: docs/tasks/S5.md. Предыдущий CURRENT сохранён в work/s5-completion/active-integration85/CURRENT-before85.md; перед native86 — active-integration86/CURRENT-before86-native.md. Исторические планы не означают текущую стадию.
