# Контракт Jog motion input v1

CHAR-JOG-SOURCE-001; Unity character content первого сервера, backend=N/A, test server_id=v01-zone. Стадия source-only: `.anim`, FBX-экспорт и actual Animator/SMR пока не созданы/не проверены.

## Вход

- `Jog-targets.json`, schema `devgame.owner-kolya-motion-targets.v1`: rig, config, samples. Это точные цели authoring, не локальные костные ключи и не Unity clip.
- `AUTHORING.json`: редактируемые параметры; `RIG_CONTRACT.json`: исходный FBX SHA256, 168 имён `jnt_*`, 64456 вершин, 130 skin bones, Generic. Иерархия и bind-поза берутся из того же неизменённого исходного FBX. Имена сами по себе не доказывают совпадение hierarchy/weights: импортёр сверяет исходный hash и импорт.
- `tools/v01/character-jog/OwnerKolyaJogAuthoring.cs`: namespace `DevGame.VisualSlice.JogAuthoring`, entry `OwnerKolyaJogAuthoring.Build(GameObject bindActor, string targetsFile)`; targetsFile — абсолютный путь к зафиксированному Jog-targets.json.

43 samples с шагом1/60с, включая повтор первой позы при time=0,7с/phase=0. Left phase=p, right phase=(p+0,5)%1. `pelvis.x` — смещение X от bind hips; `pelvis.y` — высота Y от пола. Для каждой стопы z — положение передней опорной точки ботинка относительно bind hips Z, height — целевой минимум подошвы от пола, pitch — градусы поворота вокруг мирового +X относительно bind foot. X опорной точки ±footHalfWidth; левый X отрицательный. Метры, Y вверх, Z вперёд, X вправо. support — диагностическая фаза, не авторитетное gameplay событие.

## Вызов после отдельной передачи Unity

Импортёр в своей выделенной области временно компилирует helper как Editor-only код, использует новый instance исходного Generic FBX в bind-позе при root position=0, rotation=identity, lossyScale=1, Animator disabled. Нельзя передавать уже позированный персонаж/живой сетевой объект. Нельзя вызывать Build на prefab asset. Не менять старые Run/Idle/Walk/rig/settings ради импорта.

Build проверяет уникальность имён, набор joints/vertex count/finite input, формирует двухзвенную IK для ног с двумя коррекциями по фактической подошве через BakeMesh, прекращает работу при reach error>8мм или нечисловой позе. 8мм — аварийный guard автора, не критерий готовности контакта. В finally восстанавливает входные localPosition/localRotation. Не создаёт сцен/controller/material/prefab, не пишет Assets, source или файлы. Возвращает **несохранённый** `AnimationClip` `OwnerKolya_Jog_v1`: Generic nonlegacy in-place, 0,7с/60Hz/loopTime, localPosition.xyz+localRotation.xyzw для168 joints (ожидается1176 bindings); линейные tangents, quaternion continuity, без root Transform curves/events. Сохранение нового `.anim`, lifecycle временного instance/clip и собственный разрешённый output path — ответственность импортёра.

Источник targets — 3,5м/с при playback rate1. Не менять gameplay WalkSpeed и не ускорять approved Walk; root motion должен оставаться false. Root translation делает существующее gameplay/presentation. При другой скорости отдельное решение/проверка: таблица не обещает отсутствие скольжения при произвольном blend/playback rate.

## Проверки импортёра и передачи на показ

Compile/import helper ещё не выполнялись. Проверить исходный hash, Generic/Avatar contract, unchanged mesh/bind/weights/materials/масштаб, clip bindings/loop/finite/reach. Отдельно измерить реальную подошву и контакт: линейная интерполяция локальных rotations и skinning не гарантируют совпадение с аналитическими targets между43 ключами. Длинная опора и низкий таз могут требовать визуальной доводки; source не утверждает естественность.

Записать actual Play Idle→Jog→Run→Jog→Idle спереди/сбоку с настоящим Animator/SMR после EndOfFrame, под фактическую скорость3,5/6м/с. Проверить переходы, руки, одежду, стопы, конечные bounds и восстановление; холодное открытие; build/игровой сценарий по интеграции. Не измерять контакт до Animator update; BakeMesh здесь только инструмент authoring, не подмена real rendering. QA и согласование движения владельцем относятся к версии импортированного результата и остаются pending. Новые направления/back/strafe/turn-in-place в этот input не входят.
