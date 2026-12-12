# NO-FIRE lower-head query — SOURCE ONLY

Новый staged QAfile, original before cc7bef2f…; base observer shape20 6a68f7a… сохранён. Combined patch применяется только к existing QAfile ВНЕ459; delta-from-shape20.patch показывает минимальное изменение observer. Никаких active/game/aim-proposal/scene/build/runtime изменений.

Сохранены natural actor2 played-time world commit, captured Unity context/Post, все namespace/actor/healthy/ammo58/60/no-Shots/no-fire guards, caps3 callback/rows/16KiB, thread/time/CC/scene metadata, overlaps16 и защита normal store от исключений. SavePose напрямую hook не вызывает — прежнее уточнение остаётся. Weaponfault/launchdiag absent/0, отдельный SHAPE_QUERY/queryIDCLI. Новый query-id и temporary artifact Root связывает отдельно; previous shape20 packet/runtime/evidence immutable.

Только query delta: current head .92→.88 и label current_head_geometry_088; добавлен planned_west_yaw270_head_geometry_088 от CURRENT authoritative Eye/target с вычисленным right(Euler270), Rifle offsets−.205up+.22right и nominal muzzle+aim1.37. Ни Yaw, ни transform, ни gameplay не меняются; west geometry явно counterfactual. Recorded launch ray и chest.55 control прежние. Итого4 raysets×global/targetScene/directCC плюс2 overlaps, в тех же≤3rows/16KiB.

Для actual hit именно targetCC добавлен hit_fraction=target.transform.InverseTransformPoint(hit.point).y/target.height; server_head_threshold_exclusive=.84 записан явно. Другой collider или miss не получает придуманный hit_fraction. Это соответствует существующему HitPart при наблюдаемой height1.8; серверное условие Head строго >.84. Query hit не выдаётся за damage/ACK/новый shot.

Root сообщает: shape20 head.92/recordedray false, chest true, target registration/default scene/thread/ticks исправны и observed cylinder radius≈.28 при declared.35. Исходный raw evidence ещё не передан этому packet, поэтому это Root-reported input, не новая local measurement. Из одного cylinder hit нельзя восстановить весь query cap/универсальную shrink-модель. Endpoint .88 выше .84, но точная entry fraction пока неизвестна; фактический <=.84 означает недостаточную head-геометрию, не разрешение выстрела. Не предполагаем uniform20% shrink/engine bug/upgrade.

Проверены source hashes, minimal reverse delta и byte-exact client exclusion. Compile/runtime/SQL/tests/native/apps/services не запускались. Source only, не runtime/fire GO. Existing accepted2/ammo58 сохраняются; никаких новых выстрелов/изменений cap.
