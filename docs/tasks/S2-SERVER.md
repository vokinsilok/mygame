# S2 — dedicated server, checkpoint

28.10.2026. Написана серверная интеграция; **Unity compile/runtime/БД/T2 этим исполнителем не запускались**. Единственный writer `Assets/DevGame/S1/Server/**` на время пакета — server_s2. Root владеет Runtime/Avatar/scene/Editor, живые сервисы и сохранения не менялись.

## Пакет

`S1Dedicated.cs`, `S2SurvivalServer.cs`, новые `S2PersistenceServer.cs`, `S2CommunicationStore.cs` (+meta).

Boot до admission читает generic corpses, calendar-expiry tombstone+owner character и RetireOwned артефакта одной транзакцией; загружает stocks clocks. Все существующие characters мигрируют1/2→3 без повторного starter grant, persistent craft отменяется, directory identity bind выполняется вместе с character write. Legacy Dead без death record превращается в зарегистрированную смерть+corpse устойчиво. Проверка уникального полевого UID учитывает inventory либо active corpse. Первый персонаж создаётся с identity атомарно.

S2 intent receipt сохраняет тип действия/item/target/body part; replay сверяет payload/actor, resultUID детерминирован от operationUID. Craft reserve/completion имеют разные устойчивые operationID, повтор reserve не создаёт job/материал заново. Intent rate120мс; отмена craft останавливает simulation до durable release. При неопределённой ошибке I/O commit повторяется один раз **тем же request**; concurrency/validation исключены из retry. Последующий отказ закрывает session; полноценная проверка сетевого неопределённого исхода остаётся T2.

Q запускает обычный Hands intent0,6с с durable commit; legacy side-effect-only detector toggle удалён. Fire требует реальный RifleId в Hands. Физиология/радио/вещи идут через domain proposals; Capture не пишет HP. Death с −5%/corpse/перемещением вещей атомарен, respawn180с и выбор одной из двух допустимых сценой точек вне всех active NLR+последней смерти. Офлайн физиология после исчезновения120s тела заморожена; corpse/NLR/ban живут по UTC.

Corpse inspect EmptyUID в2,5м — owner-only named `s2-corpse`, JSON<=16000UTF8 `{corpse_id,items:[{id,name,quantity}]}`; name — template key для локализации UI. ConcreteUID выбирает ближайший corpse с таким rootUID. Fresh entity перечитывается перед CAS; character+corpse+optional artifact ownership transfer — одна транзакция. LootUnconscious требует5с неподвижности/дистанцию, target unconscious и actor conscious; EmptyUID выдаёт такой же список плюс `target_client`/`corpse_id:"unconscious"`; concreteUID переносит целое дерево, два characters и optional artifact ownership атомарны. Истечение corpse не создаёт нового поколения/таймера артефакта.

Harvest5 порций и NPC10 каждого template конечны; общий каталог SupplyPurchase, stock decrement+character в одной транзакции. Пополнение после1800 **рабочих секунд server runtime**, persisted elapsed на каждом изменении и штатном stop; офлайн время не добавляется. При аварийном kill теряется прогресс рабочих минут после последней stock записи, расход/деньги не откатываются. Это ограничение не объявлено пройденным T2.

Disconnect отзывает client lease/input, сохраняет server-owned `DontDestroyWithOwner` тело ещё120с; domain damage/mutant/physiology не зависят от старой lease. Freeze сохраняет state до удаления GO, при save failure тело остаётся для retry. Reconnect того же character использует то же State/BodyId/GO с despawn(false)/SpawnAsPlayerObject и новой sole lease. Stop по указанию root не ждёт120с: прекращает мир, ждёт pending writes до10с, сохраняет live/detached characters, stock clocks и ACK stopped. На неудачном character final save чистый STOPPED не публикуется. Нативный reconnect/ownership/restart не проверены.

NLR проверяется5Гц, вход в радиус300м даёт10с на выход; далее durable per-world ban entity на4часа и disconnect. Ban читается до admission и не продлевается restart/stop. Длительности NLR30мин и независимые зоны обеспечивает domain.

`ConfigureProfile(S1Player player,string operation,string callsign,string biography,int appearance,int skin,int hair)` — bounds/domain proposals+fees/cooldown+directory unique в одной транзакции; payload-bound replay. Root отдельно уточняет free initial setup pure rules. PublicID canonical определяется root S2Identity.

`IS2CommunicationAuthority`: trusted publicID/callsign/position/life/radio из server aggregate. TX hints принимают только уже проверенные модулем голосовые кадры320samples/16кГц (модуль ограничивает55кадров/с, дополнительный интервал15мс); длительность TX накапливается по20мс и в текущем physiology tick отдельно вычитается из RX, без двойного сложения. Squad/faction без authoritative membership закрыты. `CommunicationReady(S2Communication module)` подключает durable anonymous audit (private entity с sender/publicID/hash/UTC) перед relay и inbox PM (max1000/recipient, TTL30сут, directory lookup, dedup MessageId). Доставка inbox через module.Deliver при подключении, затем durable очистка; отсутствие пользовательского ACK оставляет окно потери при немедленном disconnect между queued reliable send и durable очисткой — требует интеграционного решения/T2. Payload/содержимое PM в логи не печатаются.

Snapshot producer публикует точную allowlist view2 из `contracts/platform/s1/v1/README.md`, уровень согласован с Player.Project; полное inventory/операции/секреты отсутствуют.

## Открытые интеграционные границы

- Root/Avatar writer подключают `ProjectServerHealth` без lease для projection HP detached body; extended locomotion stamina callback назначен в Connected, Swimming/Submerged передаются из Avatar в domain tick.
- Root вводит ephemeral `S1Player.InteractionClient` token: Connected присваивает текущий sessions key; offline120s сохраняет старый, reconnect обновляет новый. Server lookup/range/lifestate checks разрешают detached target. Это связывает offline unconscious inspect/loot без раскрытия accountID; compile/runtime ещё не проверены.
- Медицинский station использует server-validated WorkbenchPosition и QualifiedNpc=true по прежней root интеграции; визуальное/семантическое место квалифицированного NPC и финальная геометрия должны совпасть перед T2.
- Не проверены Unity compile, настоящий PostgreSQL migration/receipt/CAS/restart, gameplay/death/reconnect/NLR/инвентарный UI/PM, клиенты10/mixed2ч/Windows. Пакет — написанный код; readiness/приёмка не заявлены.

Следующий шаг: root Editor compile и адресная интеграция контрактов, затем единый T2 с независимым review и реальным игровым маршрутом.

## Уточнение интеграции root / T2

Прежнее окно потери offline PM закрыто: очередь не удаляется при send, stable message ID, recipient ACK/confirm с retry и durable удалением своего inbox entry. ACK допускается только для предложенного этому получателю сообщения. Реальный fault/reconnect ещё не проверен. Combat queue/root hooks подключены; Format4/domain66 passed, SQL16 на прежнем subset, macOSr3 собран. Native ARM64/DTLS/игровой T2 выполняются. Отсутствующие rifle/detector owner snapshot передаются null, включая смерть/лут, без фиктивного UID.
