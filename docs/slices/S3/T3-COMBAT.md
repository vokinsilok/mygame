# T3 — отдельный игровой профиль M700

30.10.2026. Статус: продуктовый код написан; адресная pure-проверка пройдена. Продолжение того же T3: R5/R6 проверены настоящим native-прогоном Mac18/Linux8 NGO204 и отдельным read-only PostgreSQL readback после cleanup — см. точную область ниже. Полная проверка M700, геометрии/анимации/Windows и общие ворота остаются незавершёнными. Это не T3 GO.

Основание: VIS-2026-10-30-v1; отдельный профиль M700 по BAL-038, без переименования/замены К-1. Принятый art v4 и ручные bolt/reload animation clips — разные результаты: полноценные clips отсутствуют. Исходники/сцены/UI/art-пакеты этой поставкой не изменялись.

## Реализованное состояние

`S1ItemTemplate` дополнен в конце: M700, M700FixedMagazine, Ammo308. Старые значения/UID/детерминированные роли/киты сохраняются. M700 хранит BoltState (None=0, Closed=1, Open=2), ChamberState (None=0, Empty=1, Live=2, Spent=3). В дереве оружия всегда находятся несъёмный магазин, .308-стопка магазина 0–5 и отдельная .308-стопка патронника 0–1 со слотом Chamber. Магазин входит в массу оружия, его дополнительная масса нулевая.

Ручной маршрут: J открыть → R по одному патрону → J закрыть → огонь → J открыть/извлечь гильзу → J закрыть/дослать. Открыть/закрыть по0,6с; завершённый шаг снаряжения0,8с сохраняется отдельно. При заполненном магазине следующий R снаряжает один патрон непосредственно в открытый патронник; закрытие сохраняет его без второго досылания. Так доступен отдельный5+1. Извлечение живого патрона сохраняет количество, происхождение и H/M либо отклоняется целиком при отсутствии свободного места. Нет автоматического цикла после выстрела.

J включён в обычное переназначение; B сохранён радио PTT. Aim — Mouse1, также переназначается. Чтение прежнего файла настроек накладывается на исходные значения, сохраняя старые поля. `VerificationOwnsGameplayInput` и прежняя блокировка интерфейсом сохранены.

Каждая принятая пуля получает неизменяемый снимок профиля оружия/боеприпаса: скорость оружия, урон/пробитие/сопротивление и reference speed патрона. Смена оружия после launch не изменяет летящую пулю. К-1 остаётся750/55/30, M700790/80/45; новые значения — игровой баланс.

## Данные и совместимость

- Character binary Format6 читает1–5. После Origin каждого item добавлены два byte: BoltState/ChamberState. Старые предметы получают None/None, без конверсии в M700.
- Corpse binary Format3 читает1–2; те же два byte добавлены к каждому item. UID и сохранённый патронник идут с оружием через смерть/лут.
- `S3StoredItem.From/ToItem/Stamp`, `S3StorageItem.From/ToItem`, `S3SpawnRules.InventoryFingerprint` учитывают состояние. Stamp/fingerprint старых None/None предметов сохраняет прежнюю строку.
- S3 JSON world-document envelope остаётся Format1. Economy добавляет WeaponContentRevision=1. Явно добавляются только M700 и Ammo308, без внутреннего магазина. Прежние строки/stock/revision/kit не пересоздаются. Additive revision включается в следующую настоящую character/world transaction; до неё при рестарте применяется повторно идемпотентно.
- NPC продаёт полное пустое дерево M700. Заряженная M700 при продаже возвращается целиком; внутренние узлы не продаются и не отделяются поштучно. Аукцион и хранилище передают полное дерево с состоянием.
- `S2ItemView` wire дополнен byte BoltState/ChamberState; `S1Player` получил owner NV оружия. В первоначальном handoff NGO203 временно оставался; текущий согласованный адресный runtime ниже использует NGO204. Старый immutable S2 не изменён.

## Контракт интегратора

`S1Game.m700Prefab` — отдельный prefab для нового M700 template; `gunPrefab` по-прежнему К-1. M700 монтируется под owner camera с identity transform, old offset к нему не применяется. Доступны MountedWeapon, MountedWeaponTemplate, MountedMuzzle, M700AdsOffset. При использовании GunFeedback его Muzzle должен быть заранее явно назначен в интеграционном prefab, до Awake. Клиентский сокет не передаётся серверу.

Server hip offset относительно eye/camera rotation: (.16,−.1394,1.1573); ADS: (0,−.0524,.9173), из art v4 muzzle плюс общий wrapper (−.16,+.087,−.24). ADS — проверяемое сервером намерение позы; linecast плечо→muzzle и projectile origin остаются серверными. Совпадение в игре ещё не измерено.

Owner NV: WeaponTemplate, WeaponCapacity, WeaponBolt, WeaponChamber, WeaponAiming, WeaponAction (ExpeditionAction либо−1), LastWeaponOperation/LastWeaponResult (1успех/2отказ). LoadedAmmo/ActiveLoadedAmmo для M700 — **только магазин0–5**. Патронник отдельно: Live=2 означает ещё1. Ammo NV при M700 — все .308, включая свободные стопки, магазин и патронник. Inventory policy items[].weapon содержит capacity/ammoTemplate/boltState/chamberState/actions(kind,can,reason); S2ItemView содержит byte BoltState/ChamberState.

OpenBolt/CloseBolt/LoadFixedRound добавлены после прежних ExpeditionAction; AimWeapon/LowerWeapon — поза. Сохранены старые actions и binary receipt. Клиент повторяет M700 намерение с тем же operation и payload, сервер проверяет durable receipt до повторного proposal. Pending фиксирует UID и stamp дерева; смена рук/дерева, движение, ранение, сон/потеря сознания прерывают незавершённый шаг. Окончательное подтверждение только после durable commit.

## Адресная проверка

`tests/s3/M700Probe`, исходники подключены непосредственно из продукта. `work/s3-m700/pure-run7.log`: **53 PASS**, включая чтение character1–5 и corpse1–2, сохранность UID,5+1, отдельный патронник, второй Fire без bolt, несовместимые патроны, прерванный checkpoint, live ejection при64слотах, corpse3/loot, storage deposit→JSON checkpoint→withdraw, auction escrow→JSON checkpoint→buy/collect и запрет повторной выдачи, purchase M700/.308, additive catalog, неизменённые киты и receipt payload binding.

Checkpoint/receipt replay в этом наборе — чистая модель с сохранением бинарного персонажа и receipt; это не подтверждение PostgreSQL unknown-outcome, настоящего server restart или сетевого ACK. Failed run1–6 сохранены; промежуточные ошибки относились к настройке новых fixture/ожиданий, итоговый run7 прошёл. Адресный legacy regression отражён рядом в work/s3-m700/legacy-regression.json. Полный старый тест `formats1to5-skills` содержит SourceFormat==5 и требует адресной актуализации на6 координатором; как passed после изменения не заявлен.

Остаётся текущий T3: согласованные Mac/Linux/Windows builds и protocol/content snapshot; реальный reload/bolt с прерыванием до/после0,8с, потерей ACK, повтором operation, reconnect/restart и точным ammo/UID readback; hip/ADS у стены/угла/при разных pitch; physics projectile origin, урон и броня обоих профилей; не-owner/dedicated без FP; реальный показ GUI0.3 с магазином5 и отдельным патронником; полноценная art-анимация и независимое review. Общие50clients/backup restore/soak этим набором не заменены.

Полный список файлов и SHA фиксируется в `work/s3-m700/HANDOFF.json` и `source-sha256.txt`. Серверные hooks S1Dedicated/S2CombatServer/S2SurvivalServer/S3CommandsServer/S3WorldServer/S3EventsServer/S3InventoryProjectionServer/S3ProjectionServer и Unity-facing S1Game/S1Player/S2Controls/S2Hud/S2ItemView в этом окне не компилировались Unity.

## Адресное продолжение R5/R6: native и сохранённый итог

Mac18 + Linux8/NGO204,30.10.2026: настоящий сценарий ordinal4 завершён за34.456с. Evidence: [native summary](../../../work/s3-t3-economy/fault-native/t3-r1-r5r6-v1-f816e8cc6d89/summary.json). Реальная покупка M700/.308, движение, Hands и bolt/load/fire intents; F fault после успешного commit дал durable replay false→true и ровно один launch/Shot. Обычный sameF не дал дополнительного launch/расхода/таймера; changed-payload F отвергнут. Первый L ACK подавлен; после HandsFood/Sleep sameL вернул сохранённый success, новый L2 отвергнут. Для sameF подтверждены свежая **серверная** ACK-строка и совпадающее NV, нового owner NV transport перехода нет; L replay после suppression дал наблюдаемый переход на L/1. Native/lease cleanup завершён; controller/world штатно остановлены. Персонажи/мир не reset.

После cleanup отдельный console выполнил **PASS44 read-only** через production store/decoder/`S3WeaponReceipt.Read`: [summary](../../../work/s3-t3-economy/typed-readback/readback-24bbb32c8b60470899a22eb2ce669656/summary.json), SHA256 `7a3b65f1e680d6a95b86c4838d729c09989b8c8f344fff5a715e01017e6580fc`; [команды, guards и SHA](../../../work/s3-t3-economy/typed-readback/README.md). PostgreSQL startup default_transaction_read_only и transaction_read_only проверены как on; SQL только SELECT, игровые процессы не запускались. Helper завершён, оставшихся процессов этого QA-фрагмента нет.

Все23 UID/template/parent/slot/quantity/H/M/charge/water/bolt/chamber и money22744 точно совпали с nativeR6 final, Format6. M700 Open/Empty, HandsM700/Wake, .308 loose4/magazine1/chamber0. F и L принадлежат actor4, по одной строке ledger/world receipt; L2 отсутствует. Производственный decoder подтвердил F с известным native aim и L zero aim. Actor versions F26/L32/final43;42 уникальных ledger version, последний43. Единственный F WorldAction/fire event version1 входит в F receipt, processed event устойчив; item provenance для WorldAction без ItemId отсутствует по смыслу. Raw actor/receipts только в private0600/dirs0700. Отдельный readback закрывает pending-отметку исходного native summary, сам первоисточник не переписан.

**Граница:** подтверждены описанные R5 unknown-response и R6 saved replay после смены состояния. Target impact/damage, disconnect/revoke barriers до dispatch/после commit, delayed-lookup/pending cancellation race, server crash/restart, полная5+1/hip/ADS/анимация/Windows, load/recovery/8hsoak этим прогоном не проверены. Общий T3 остаётся HOLD; полного suite повторно не было.
