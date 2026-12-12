# S4 vehicle ballistics — передача Root

**Writer RELEASED.** Написаны изолированные исходники; active/Unity/build/тесты/сервисы/SQL не запускались и не изменялись. Это implementation автора, не независимый review/QA/T4/GO.

`PINS.json`: 12 targets (8 existing + 2 новых C# с 2 .meta), exact before/after/patch SHA и source-set `2197c513180a1193265c7e8ecec109b9403db86b9e521009880f6f53fa9129a3`. Existing preimages — **составная основа current + RELEASE collision6**, не старый active: четыре collision targets имеют beforeSHA из collision source-set f242ed0945fc2853c7305f794e045aa103f99790ba9468cd816ddec04da37bf5. К моменту закрытия Root уже применил collision6; все 8 actual active targets совпали с expected composed-before. Root S1Dedicated services/shotProtected/heartbeat guard сохранены точным patch. S3WorldServer, world-services/admin/HUD/adoption, PopulationReplica, readonly InitialParts/Water и сцены/ассеты в пакет не входят.

## Входы и включение

1. Root guarded применяет collision6, затем этот пакет целиком. Все existing beforeSHA и meta должны совпасть. NEW допускает отсутствие либо уже добавленные **те же exact after bytes** (Runtime DTO мог быть early-added Root); чужие версии не перезаписывать.
2. Отдельный finalizer s4_content дополняет уже созданные 9 vehicle prefabs. Runtime `S4VehicleBallisticRig.cs` API/Validate/MeasureLocalBounds SHA **eb207aadf5b77b8850bd9563c69cd59d68f6c9d2d10a47e87de3a3980e038938**, GUID 674e40416bd14a0ca4d076c4606a86d0. Этот DTO был заранее передан consumer. Перегенерация всех25 не требуется.
3. Finalizer: все model.Slots → точные primitive trigger query colliders, unique enabled, layer2 Ignore Raycast, S2BallisticSurface на каждом part shape; явные JoulesPerHp/MinimumPenetration. Ни одного query shape в motor hull/solver. Все model.Seats → реальные serialized motor/replica seat/eye refs, 7 явно названных S2BodyPart shapes (head содержит EyeAnchor). LocalQueryBounds содержит measured геометрию **и полный swept envelope** реальных mechanical pivots/колёс. Consumer подтвердил exact refs и аналитические sweeps main/tail/propeller + actual suspension/steering.
4. `CreateS4VehicleObject` требует и проверяет rig до materialization. Отсутствующий finalizer останавливает bootstrap; fallback на сплошной hull/standing CC и forcedReady нет. Root обновляет точный S4Vehicles.cs ContractPin после интеграции optional поля. Затем реальная компиляция и единый T4.

## Адресные изменения

- `Server/S1Dedicated.cs`: один pre-ray hook StepProjectiles + существующий backpressure catch для полного результата query. Весь остальной Root baseline сохранён.
- `Server/S2CombatServer.cs`: world material path обёрнут capture→прежний material/ricochet→record absorbed J. Rider shape обрабатывается до standing Player hit. Для обычной принятой пули ActorBody берётся из Round.ShooterBody; смерть/смена тела стрелка больше не отменяет повреждение жертвы. Knife поведение сохранено. Self character safezone exception приведён к WRL-002.
- новый `Server/S4VehicleBallisticsServer.cs`: scene-scoped nearest union, точные SlotId/partUID и rider body snapshots, ограниченный live-shot dedup, immutable ballistic event, shared S2 armor/health/death/corpse + actual parts, ACK-only private inspection refresh через прежние access/range/admission проверки.
- `Server/S4VehicleAuthorityServer.cs`: cached rig, immutable ballistic variant в существующем contact event, глобальный порядковый номер принятия. Это та же очередь/координатор, нового backend нет.
- `Server/S4VehicleTransactionsServer.cs`: FIFO accepted order вместо GUID порядка одинаковых ms; source ballistic IDs в locks; canonical first bullet-target receipt/reload; новый snapshot после ricochet/epoch/owner change не заменяет первый outcome. Старые boot/avatar/admission injury fences не отменяют новые действия при replay.
- `Server/S4VehicleLifecycleServer.cs`: проверка authored rig, ветка ballistic damage в прежнем work participant.
- `Runtime/S4VehicleLifecycleRules.cs`: `ApplyBallisticDamage` повреждает точный установленный partUID, сохраняет здоровье/остов/engine-off/seat release и receipt. Старые contact pose/time не восстанавливаются. Cargo не уничтожается выдуманным процентом.
- `Runtime/S4Vehicles.cs`, `S4VehicleValidation.cs`: optional persisted LastCombatUnixSeconds (старый JSON → 0), допустимый UTC range. Capture/shot используют max, BeginRuntime/replay поле не сбрасывают. Store проверяет persisted timestamp, поэтому пустую обстрелянную машину нельзя мгновенно спрятать в гараж. Броня/порог узла могут остановить HP damage, но разрешённое реальное попадание остаётся combat event.

## Контракты сохранности

Источник — существующий authoritative Round: shooter/body/shot operation/profile и latched ShooterProtectedAtAttack. Позднего водителя, владельца и нового intent стрелка нет; ammo/wear уже сохранены Fire и здесь повторно не списываются.

Damage: 0.5 × ProjectileGrams/1000 × actual velocity², из него вычтена энергия продолжившей трассу пули. Ricochet .65 и penetration resistance/thickness/cos законы прежние. HP = absorbed J / authored JoulesPerHp при выполненном explicit MinimumPenetration. Цена не используется. Запуск сегмента внутри настоящей convex query primitive обрабатывается как t=0 containment с реальным collider/exit raycast и помечается StartedInsideShape; иначе engine volume сразу под пробитой панелью мог бы быть потерян обычным inside-ray поведением.

Ключ принятого события стабилен по миру, shot/shooter/body, weapon/ammo и конкретному partUID либо rider BodyId. Runtime epoch/pose/owner/body/admission/seat attachment захвачены **до await** и проверяются перед первым damage proposal. Ключ дедупликации намеренно переживает новый runtime epoch: найденный canonical receipt разрешает только reload, не повторный HP damage и не откат позднего ремонта/владения. Полный первый immutable proof сохраняется рядом с world operation. Pending queue сохраняет тот же request/operation; UNKNOWN сохраняет gate/lane/Busy/резервы и quarantine, без refund/rollback/respin. Health, armor wear, смерть/деньги/тело и fleet фиксируются одним существующим WorldTransaction. Новое состояние/публикация — после ACK; 10-секундный watchdog и graceful drain collision пакета действуют и на пули.

WRL-002 разделяет цели: Common/world-owned parts не получают owned immunity; Character self property разрешено; чужое Character/Group property подавляется при source-protected-at-shot или target-protected-at-impact. Rider self body damage разрешён, другой rider защищён теми же latched source/impact флагами. Точная часть rider тела берётся из authored shape, не из standing CharacterController height. Armor использует существующий S2 ballistic proposal, включая wear и backface injury.

## Выполненная проверка и честные края

Проверены exact composed preimages, 8 active/meta pins, NEW/GUID, адресные call sites и C# whitespace/diffs. **Компиляции, Unity raycasts, игры, fault injection и T4 не было.** Это source artifact, не готовая стрельба/игровой срез.

Root T4: реальные K1/M700 попадания по hull/wheel/engine/rotor и HP→engine/solver/UI; стена/стекло/vehicle material continuation/ricochet, open motorcycle head и закрытый cabin; self/other/Group/Common, source exits/dies before impact, target body/seat/epoch changes; canonical repeated part/rider receipt, ACK loss/deadline/restart/garage combat и целые ammo/money/cargo/corpses. Численные damage profiles — authored начальный баланс, не измеренная этим пакетом стойкость.

Ограничения: explicit Collider.Raycast по trigger primitive, origin-inside handling и движение mechanical pivots требуют реальной проверки в Unity. Broadphase должен включать полный swept envelope (финализирует consumer). Снятый installed slot исключается из query; старое visual/puncture отображение снятых/разрушенных деталей не переделывалось — действуют существующие presentation/Operational правила. Схема одного durable work на impact может давать паузы движения при очереди; latency/каденция и большие counts не измерены. Лимиты прежней очереди 1024 total/64 per vehicle, result512, live dedup8192; fleet document4MiB сохранён, 500 онлайна не доказано. Гранаты/новый weapon framework/новые store слои не добавлены.
