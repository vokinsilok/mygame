# T4 native adapter — исходники для Root QA

Пакет только в `work/s4-integration/t4-native-adapter/`: семь полных target-файлов и один узкий composition patch. Active, Unity, native clients, сборки, тесты, БД и сервисы этим writer не запускались/не менялись. Предложение не означает компиляцию или T4 PASS.

## Применение

`MANIFEST.json`/`PINS.json` фиксируют before/after SHA, `preimages/` — точные исходники. `APPLY.py` без флага только сверяет семь полных targets и исходник narrow patch; `--apply` Root копирует их при остановленном Editor. Нужны затем Root composition и обычная компиляция.

Полные C# targets:

- `apps/unity/DevGame/Assets/DevGame/S3/Verification/S3GameplayProbe.cs` + исходная .meta.
- `apps/unity/DevGame/Assets/DevGame/S3/Presentation/S4VehicleClientBridge.cs` + исходная .meta.
- **`apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3PresentationContract.cs`** + исходная .meta: только три development-only forwarding signatures в существующем interface.

Новый исполняемый Python target: `tools/s4/gameplay-probe.py`. Старые `tools/s3` и frozen65 не изменяются.

**Общий `S3GameplayPresentationAdapter.cs` намеренно отсутствует среди full targets.** В `COMPOSITION.json` находятся точные target/base SHA/source preimage/insertion SHA и сам текст трёх forwarding methods; `patches/S3GameplayPresentationAdapter.diagnostic-forwarding.patch` — narrow unified patch перед `public bool IsActive =>`. Root объединяет эту вставку с sibling world-resources, сохраняет его поля/методы и .meta. Standalone afterSHA относится только к применению вставки к зафиксированной базе, не объявляет SHA объединённого файла. До объединения interface signatures ожидаемо требуют эту реализацию; не компилировать половину композиции.

## Профиль и private fences

Probe проверяет compile-time `S1Game.Version/NetworkProtocol`, snapshot сообщает те же константы. Поддерживаются только точные tuple S3/204 либо текущий S4/205, не произвольная строка. Для S4 нужны `--s4-world --s4-qa-adapter`; common только `http://127.0.0.1:5380`, world port8077 из проверенного config. Purpose/пути остаются `devgame-s3-qa-v1`, `work/s3-t3-stand/stands/<run>/private/native-<UUID>`.

Wrapper S4 принимает только executable `DevGameS4`/`DevGameS4.exe`, tuple `s4.0.0-dev`/205 и exact config5380/8077/PG55432. ROOT ищется по настоящим ancestors с CURRENT, Unity project и original isolated-world helper: работает и из proposal в work, и после переноса в tools/s4. Длина/дубликаты JSON, permissions0600/0700, owner UID, symlink/hardlink fences, nonce/private IPC, account/server/run/DB namespace/credential schema, owner binding, immutable sequence, expires/once/focus guards сохранены. Сервер/мир не создаются, не чистятся, не seed/reseed.

Текущий stand `t4-world-migration-r1` использует тот же world UUID `627b1fae-7420-4177-9128-3ad5e7bab657`; конфигурация проверяется при каждом setup, её secrets не копируются в пакет. Отдельный Root runtime runner должен запустить согласованный common release4/world/client; этот wrapper runner не заменяет.

Read-only ownership preflight отправляет заведомо invalid heartbeat capacity=-1: после auth он должен получить HEARTBEAT_INVALID без записи heartbeat. Прежнее51 в S4 могло стать допустимой capacity, поэтому не переиспользуется. Любой неожиданный ответ останавливает setup.

## Обычные маршруты и движение

Сохранены request/move/fire/weapon/item/UI/capture возможности прежнего probe. Для S4 movement bounds берутся из уже проверенного Bootstrap runtime manifest Surface (32×32×640м), cached по manifest SHA; origin/end из фактического документа, верхняя граница half-open. Это обычный owner input с текущим Y и серверной физикой; setter pose/teleport отсутствует. Точки за пределами мира либо неподготовленный bootstrap не допускаются.

Snapshot добавляет `s4_content`: initialized/stopping/revision/manifest SHA, owner space, collision/nav readiness только около текущего owner и число локально resident scenes. Не перечисляет скрытые источники/актеров/неизвестные позиции.

Запуск будущей QA, **не выполнялся writer**:

```text
python3 work/s4-integration/t4-native-adapter/proposed/tools/s4/gameplay-probe.py --run t4-world-migration-r1 --ordinal 0 --client <.../DevGameS4> --route <private-route-0600.json> --seconds 180 --vehicle-input
```

Для другого реального клиента Root запускает тот же инструмент с другим prepared ordinal и своим private route; каждый получает отдельные native directory/nonce/lease. Window focus передаётся реально, не подделывается. Headless vehicle route отклоняется.

## Диагностическое вождение

Работает только в DEVELOPMENT_BUILD/UNITY_EDITOR, не UNITY_SERVER, при synthetic env=1, прежнем QA purpose, точном S4 profile/common и явном **`--s4-probe-vehicle-input`**. Wrapper добавляет этот флаг только с CLI opt-in `--vehicle-input`.

Перед `vehicle-input` должен существовать **штатный** driver grant текущего owner/body/admission/avatar/transport, а обычный keyboard release должен перевести bridge в armed state. Его получает реальный UI/control-view flow при focus+locked cursor; adapter не создаёт grant, не принимает token/UID/epoch/generation и не меняет server state. Удобная последовательность Root route: обычные UI enter/start-engine/close → короткое `manual` окно для штатного grant+armed → snapshot с `ordinary_grant_current/ordinary_input_armed` → diagnostic input. Между manual и следующей IPC-командой уже полученный armed grant удерживается не более2с исключительно neutral/brake packets; чтение status не продлевает этот handoff, новый grant не получается. По истечении он закрывается. Отсутствие grant даёт `vehicle_input_not_granted`, а не обход.

Новый private command:

```json
{"id":"drive-short","kind":"vehicle-input","throttle":0.35,"steer":0,"brake":0,"collective":0,"pitch":0,"roll":0,"seconds":2,"timeout":4}
```

Все шесть чисел обязательны, finite: throttle/steer/pitch/roll[-1,1], brake/collective[0,1], seconds(0,29]. Unknown fields, в том числе fake grant/vehicle/token, отвергаются. Duration должна помещаться в private command deadline. Отправка проходит прежние Drive→SendControl→EmitControl, тот же grant sequence и cadence; старый armed/deadman и focus/locked cursor/settings/text/modal guards остаются. Verification input mask допускает только этот уже разрешённый bounded input и однократный2с neutral handoff, не получение нового grant.

`vehicle-stop` (alias private command `stop`) без аргументов вызывает обычный neutral/CloseGrant. Это остановка **ввода**, не утверждение нулевой скорости автомобиля. Native stdin stop по-прежнему отдельный stop процесса/lease cleanup.

При expiry/context loss/death/despawn/focus loss/disable/exception положительные входы очищаются и начинается допустимый neutral/brake tail. Он не переносит старый grant в новое body/admission. При уже потерянном transport/context доставка пакета физически невозможна: локальный input очищается, никаких новых ускоряющих packets, прежний authoritative server deadman остаётся последней границей. Не заявлять guaranteed server ACK.

`vehicle_control`/`vehicle_command` различают:

- `input_wire_packets_sent`: метод SendNamedMessage действительно вернулся при активном diagnostic input.
- `wire_packets_sent`/`neutral_wire_packets_sent`/last sequence: локальное отправление, включая neutral tail.
- `server_accepted_sequence=null`, `server_ack_observed=false`, `motion_is_control_ack=false`: нынешний public contract не даёт ACK входа.
- `vehicle.uid/seat/motion`: только собственное место и существующий public replica, sequence/simulation time/position/velocities/rotation/engine/wreck. Это фактическая серверная проекция движения, не доказательство принятия конкретного input.

`vehicle_input_completed` означает завершённый bounded interval с хотя бы одним отправленным input и requested neutral. Root route отдельно проверяет public motion/видимый результат. `network_input.accepted` прежнего snapshot относится к Avatar, его нельзя выдавать за vehicle ACK.

## Проверка Root

Нужны composition+Unity compilation, S4/205 admission на5380/8077, два или более настоящих клиента, штатная выдача grant/armed, движение/поворот/тормоз и фактические кадры, stop/deadline/focus/body/admission/transport loss и неизменные данные после reconnect. Истинные server effects/accepted control, UI/визуальный кадр и перезапуск подтверждает только реальная QA/review Root. Этот пакет ничего из этого не запускал и не отмечал PASS.
