# M700: реальные руки, затвор и один патрон

30.10.2026. Отдельный source-only overlay для frozen `first-person-v4`. Написаны редактируемые Blender actions и малые данные анимации; Unity/игровая интеграция здесь не выполнялась. Стабильный v4, его UV/веса/масштаб и игровые права/патроны не изменялись.

Входы интегратора:

- `export/FP_M700_ACTIONS.json` —19 точных bone paths,30Hz rigid delta samples, отдельные точные Closed/Open rests; около280KB.
- `source/M700SourceActionPlayer.cs` — source helper `SampleNormalized`, `SetRest`, `StopBlendBack`, `TickBlendBack`. Компиляция Unity не выполнена.
- `source/fp-m700-actions-v1.blend` — три пары Hands/Mechanism actions и отдельные RestClosed/RestOpen actions; проп и именованные авторские сокеты.
- `export/load-round-visual.fbx` и `ROUND_PROP.json` — один общий .308 visual prop для рук и предметной иконки, case51мм/общая71мм, две mesh/материала Brass/Copper, без текстур и gameplay authority.
- `ACTION_CONTRACT.json` — длительности, синхронизация и координаты; `FREEZE.json` — SHA и read-only зависимости.

| Клип | Длина | Действие |
|---|---:|---|
| `OpenBolt` |1.90с| Правая отпускает ложу, подходит к рукояти; index/thumb берут настоящий knob, поднимают65° и отводят bolt на92мм; кисть возвращается на ложу. |
| `CloseBolt` |1.80с| Из Open rest правая берёт отведённую рукоять, подаёт bolt вперёд и опускает; возвращается в bind хват. |
| `LoadFixedRound` |1.90с| При открытом bolt правая приносит один патрон, опускает его справа снаружи сплошной планки, подаёт сбоку в открытую коробку и возвращается. Визуальный проп виден0.30–1.20с. |

Левая рука поддерживает оружие в исходном хвате; её bone basis не меняется. WeaponRoot и весь viewmodel не вращаются ради имитации работы кисти. Меняются18 правых костей arm/forearm/hand/phalanges и реальная weighted `WeaponRoot/M700_WeaponRig/WPN_308SNIPER/ANCHOR/BOLT`. Размеры костей/фаланг, UV, weights и исходные mesh vertices не менялись. Фиксированный магазин не выпадает и не заменяется выдуманным съёмным.

## Перенос данных в фактический Unity rig

Сначала захватить **нетронутый закрытый bind v4**. Для фактического Ready prefab выбрать **spaceRoot=outer FirstPerson identity**, **lookupRoot=его inner FirstPerson с фиксированным Y180**. Конструктор: `new M700SourceActionPlayer(outerFirstPerson, innerFirstPerson, json, roundVisualWrapper)`. JSON paths ищутся от lookupRoot; bind/delta/prop вычисляются от spaceRoot. WeaponRoot в outer уже(.16,−.17,.42). FBX может менять локальные оси костей, поэтому JSON quaternion нельзя присваивать напрямую `localRotation`. Точный разбор — `BASIS_HANDOFF.md`.

Каждый `delta.pq` — translation XYZ и quaternion XYZW **в пространстве outer camera wrapper, Unity +Z forward/+Y up**. Для каждой кости: `desiredWrapperMatrix = delta * capturedBindWrapperMatrix`; затем `localMatrix = inverse(actualParentWrapperMatrix) * desiredWrapperMatrix`. Родители идут раньше детей. Helper делает это преобразование; исходный localScale сохраняется. Inner Y180 и FP_ArmsRig X−90 входят в захваченные bind/parent matrices; повторно поворачивать данные не нужно. Round visual wrapper — прямой ребёнок outer spaceRoot. Текущая prop mesh base уже Unity+Z по подтверждению интегратора: дополнительного Y180 нет. Все текущие round rotation identity, helper при этом поддерживает Quaternion interpolation по XYZW. Общая outer wrapper может двигаться/целиться вместе с камерой; другой animator/IK/процедурный bolt не должен одновременно переписывать эти кости или внутренний WeaponRoot.

`closedRest` — все19 delta identity. `openRest` —18 hand delta identity, только настоящий BOLT открыт65°localY и отведён+.092мlocalY исходного rig. `SetRest(bool)` всегда возвращает кисти в bind и скрывает prop; никакого зависшего промежуточного хвата в rest нет. `StopBlendBack` за0.16с по умолчанию сводит текущую визуальную позу к **переданному игрой подтверждённому** состоянию bolt, prop скрывает сразу.

## Серверное время и подтверждения

Source helper не содержит RPC, обработки ACK, авторизации, собственного таймера операции, счётчиков патронов и dedup gameplay. Интегратор начинает показ по настоящему replicated `WeaponAction` и серверному интервалу/`ActionEnds`, вычисляет normalized progress и вызывает `SampleNormalized(clipName,t)`. Один локальный keydown не доказывает начало операции. Естественные авторские1.9/1.8/1.9с не сжимаются здесь автоматически до прежних0.6/0.8с; согласование длительности серверного действия принадлежит игровому координатору.

Завершение: сопоставить `LastWeaponOperation` с operationId и `LastWeaponResult==1`, а также получить соответствующее authoritative bolt/ammo state. Отказ2, отмена, смена оружия или reconnect ведут в `StopBlendBack`/`SetRest` с фактическим состоянием. Повторный ACK того же operationId не запускает клип заново. Уже подтверждённый ammo state остаётся серверным: ни появление, ни исчезновение visual prop его не создаёт/не расходует. До definitive outcome нельзя предполагать успех по одной завершившейся визуальной шкале.

## Контактные ориентиры

Сокеты находятся только в новом editable source, weapon-local метры; frozen v4 не дополнялся:

- `Animation_BoltKnobContactClosed`: (.03320067,−.00635378,.04578915). Это closed-reference; во время захвата кисть следует actual BOLT matrix.
- `Animation_RoundPresentation`: (.045,.065,.120).
- `Animation_RoundPreInsert`: (.045,.025,.112) — справа вне верхней планки и уже ниже неё.
- `Animation_LoadingPort`: (.010,.025,.112); `Animation_RoundSeat`: (.004,.020,.112).

Подавать патрон прямо вниз сквозь сплошную верхнюю планку нельзя; это найдено и исправлено при source-просмотре. Проп — простая наружная игровая форма .308, ориентирован +Z, без инженерных внутренних деталей/коллизий.

## Фактическая проверка и ограничения

Просмотрены пять финальных кадров `preview/01-open-grasp.png`…`05-loading-press.png`: настоящий захват/отвод/подача и один prop. Blender Cycles28/CPU2, daylight SUN2; это не Unity. Данные overlay офлайн восстановили evaluated geometry соответствующих actions в пяти контрольных позах с допуском30мкм; actual ошибки записаны в `source/animation-report.json`. Подтверждено точное сохранение rest vertices/UV/весов четырёх mesh. Проп FBX повторно импортирован с общей длиной0.071м.

Хват авторский для одного M700 и одной пары рук; это не универсальная IK-система, не непрерывное collision решение и не моделирование физических пальцев. Native FPS ракурс/клиппинг рукавов и свободных пальцев, совместимость с отдельным коллиматором, аппаратная плавность, source-helper compile и репликация/отказ/повторы/T3 ещё не проверены. Звук, выбрасываемая гильза и gameplay ammunition не добавлялись. Художественная приёмка реализации владельцем не заявлена.

Воспроизведение: bounded Blender `--background --factory-startup --disable-autoexec -t 2 --python-exit-code 1 --python` последовательно для `source/build_animation.py`, `source/finalize_contract.py`, `source/check_overlay.py`, `source/review_animation.py`. Тяжёлого видео нет. Все записи ограничены этой новой source-папкой.
