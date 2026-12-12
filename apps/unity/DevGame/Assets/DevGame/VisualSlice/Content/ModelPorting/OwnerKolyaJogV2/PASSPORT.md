# OwnerKolyaJogV2 — проверяемый sample

CHAR-JOG-FRAME-FIX-001; Unity character content, backend=N/A, test server_id=v01-zone. Заказная мужская модель/права подтверждены, собственные motion curves без стороннего mocap. Реиспользуются принятые исходный Generic FBX, материалы, Idle и Run; geometry/weights/bind/серв.скорости неизменны. Оружие/женский персонаж вне V0.1.

Отдельный Jog.anim:0,7с/60Hz/1176 bindings, in-place3,5м/с. Sample.controller и чистый JogSample.prefab; driver только в отдельной сцене OwnerKolyaJogSampleV2. Калиброванный wrapper TRS точно из принятого RunSample.prefab: scale0,01, rotation≈Y90, offset(-0,000043511;0,003698885;0,035268200). Вложенный Animator-root остаётся прежним. Полные параметры/hashes в source RIG_CONTRACT.json. Local bone channels сохраняют единицы исходного FBX; world targets — метры. Дополнительный scale не применяется.

Frame/preflight/Build/loop/restore/actual Play проверены автором, не независимый QA. Во время первого Build обнаружен reach23,47мм после отрыва; перекат40° вместо32° устранил его при прежнем8мм guard. Это единственная смена motion target отJogV1.

Actual Play afterEndOfFrame:489 кадров front/side Idle→Jog→Run→Jog→Idle, центральный forefoot XZ drift≤0,520мм; dense mesh sole minimum−1,80мм/central support maximum+0,068мм. Это ограниченная диагностика контакта, не физическая и не сетевая приёмка. Auto/FourBones, исходные данные до8influences; GPU8 не заявлен. Нужны независимый QA, интеграция/build по влиянию и показ владельцу. Полный freeze/ограничения — work/model-porting/owner-kolya-jog-v2/HANDOFF.md.
