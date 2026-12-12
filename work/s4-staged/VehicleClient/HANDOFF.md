# S4 VehicleClient — исходники игрового управления и Canvas/TMP

07.11.2026. **Написано; не скомпилировано, не импортировано, не проверено тестами/в игре и не принято владельцем.** Только новый `work/s4-staged/VehicleClient/`; active, Root42/T3/процессы/сохранения/CURRENT не менялись. Unity/сервисы/компиляция/тесты/рендеры/скачивания не запускались. Дальше — связанный `VehicleClientServer/`, общая guarded интеграция после ресурсного разрешения, затем единые T4.

## Что написано

Два C# и стабильные новые `.meta`. `S4VehicleClientBridge` — реальный owner input/intent bridge; `S4VehicleClientView` — Canvas/TMP на уже созданном approved S3 canvas с тем же runtime Roboto Condensed. RichText выключен через существующий Theme; UUID, nonce, body/session/revisions и происхождение игроку не печатаются. Шрифт повторно не создаётся, растровых превью/JSON-консоли нет.

В мире existing Interact выбирает ближайший реальный collider лучом actual FP camera, разрешает server-owned spawned `S4VehicleReplica`; стену не проходит. Свой подтверждённый seat выбирает свою машину. Полезные кнопки Enter/Exit/StartEngine/StopEngine отправляют настоящие existing `vehicle` commands. Никаких client pose/exitpoint, local forces или ownership transfer. Exit остаётся server reserved safe capsule. Seat count — только additive публичный getter авторского rig, не private occupants.

Driver grant ставится только из ответа своей exact `vehicle-control-view` operation с VCS1 server-issued UID/epoch/nonce/body/avatar/admission и фактическим public seat0. Random generation не имеет порядка: unsolicited rotation только закрывает старый grant и вызывает новый current query, поэтому delayed rotation не откатывает свежий nonce. Реальный named wire84 совпадает с source03 server.20Hz, UInt64 monotonic sequence, bounded throttle/steer/brake/pitch/roll/collective; сервер сам разрешает peer→current body/session. Release gate требует отпустить клавиши после меню/нового grant. Local frame gap больше actual deadman закрывает grant до следующего ускоряющего пакета.

Используются **существующие** rebinds: Forward/Backward — тяга, Left/Right — поворот; Crouch — тормоз. Вертолёт: Forward/Backward — тангаж, Left/Right — крен, LeanLeft/LeanRight — рыскание, JumpAscend/Walk — увеличение/уменьшение общего шага. Boat — обычные тяга/руль/тормоз. Мышь и keyboard look остаются у existing seated Avatar/camera. UI показывает фактические назначения клавиш.

Pending, UI, focus loss, смерть/сон/Ready/arrival/warning loss, seat loss и reconnect прекращают driving и дают короткий neutral brake1 tail (до0.2с; учитывает minimum interval); отсутствие пакетов закрывает server deadman. Tail никогда не уходит через другое admission/peer/avatar. Никакого второго cursor/input writer: adapter HasModal расширен OR, ApplyInputBlock остаётся единственным владельцем, остальные экраны/mandatory warnings/arrival/capture остаются в прежнем OR.

Груз использует настоящий `vehicle-cargo-view`: cargo/part custody, server total grams, actual character Items/Weight/CarryLimit, `S2Hud.Name` и PartKind names; Take/Load идут существующими durable intents. Части/кошелёк не копируются в локальный ledger. Узлы/работы/гараж читают VCS1 private rows и конкретные серверные actions с tool/part/slot/payment/station; бесплатное действие явно подтверждается. Платное/материальное получает настоящий `vehicle-quote`, показывает состав/цену/последствия и лишь отдельным согласием отправляет `vehicle-confirm`. Garage action сохраняет server-issued args.vehicle для доступной сохранённой машины, без текстового ввода UID.

Все requests используют **существующий S3Hud**. Mutation retries сохраняют operation+payload; ambiguous busy/not-confirmed не превращается в новую оплату. При смене owner/admission/life/Ready свой retry отменяется новым `S3Hud.CancelRequest(Guid exactOperation)`: только matching local pending, без warning deliveries/чужого запроса и без обещания rollback уже принятой сервером операции. Этот helper также нужен Main ZoneUI.

## Композиция

`parent: S4_SOURCE_03`, `COMPOSE_BASELINES.json`: repo-relative baseline/proposed SHA для **4** адресных targets. `integration.patch` имеет `a/apps/...`/`b/apps/...`; целые существующие C# в copy_mapping не включены. Mapping — лишь два новых C# и их `.meta`. `prepare_patch.py` готовит только собственный пакет, не применяет patch.

- `S1Game.cs`: source03 d7ea545d…; только два read-only context getters и Interact hook. Root42 queue sizing здесь не читается/не патчится; Main позже сохраняет его при explicit merge со стабильной T3 базой.
- `S4VehicleReplica.cs`: source03 b0bf5f42…; только `ClientSeatCount`.
- `S3GameplayPresentationAdapter.cs`: source03 6bfeddbe…; bridge init/HasModal OR/close/disposal. Main ZoneUI меняет свой proposal отдельно; нужен явный merge обеих OR/init/close веток.
- `S3Hud.cs`: унаследованный неизменный source03 base `82111810f73bbde1ef823d5b32b0b8a7eeee02270260288bcf13ebde0b8b9f4a`; только `CancelRequest`. Генератор pins проверяет этот вход, не читает чужой S1Game WIP.

## Следующий связанный шаг и непроверенное

VCS1 contract — [SERVER_ADDITIONS.md](SERVER_ADDITIONS.md), SHA256 `4bf34dce04cf95c49d2c4cbe58bade669030351122424c181ab98f475c62dc01`. Реализация сервера принадлежит `VehicleClientServer/`. Без неё legacy grant безопасно не допускает input; inspection/quote work не выдумывается. Server queue обязан захватить реальный current body/admission **до** await lane и проверить ту же binding при применении: отмена local retry не защищает уже queued Enter. Quote/confirm должны иметь durable replay до разрешения протухшего/утраченного token; token не заменяет receipt/CAS/custody.

Реального authored vehicle/station rig/fleet ещё нет: motor+replica server-owned prefab с совпадающими seat/eye anchors, collider/wheels/water/rotor, content registry, collision residency и garage/workshop station нужны из остальных S4 пакетов. Сидячая анимация, FP hands/eye fit, wheel/rotor visuals, звуки/VFX и поставки tools/parts/fluids здесь не произведены; сохраняются общий persistence migration4MiB/128-character blocker и интеграционные обязательства VehicleAuthority/VehicleSeating.

Ручной проход actual API/patch contexts и фиксация SHA выполнены как подготовка исходников; **не compilation/тест/review**. В T4 нужны единые client/dedicated build+independent review, фактический маршрут: живой персонаж→луч/Interact→выбор seat→server attach→закрыть UI/отпустить input→start→drive→stop→exit; груз/работы/отдельная оплата/Store→Issue; stale ACK/rotation/reconnect/new body/menu/focus/warning/seat-loss races; camera/mouse/rebinds и чужие cursor blocks; UID/деньги/part audit, restart/safe-exit и нагрузка. Показ с версией/кадрами/маршрутом отсутствует до реального прохождения.
