# Регрессия Continue / restore: границы и маршрут

## Статус

Источник fixture подготовлен отдельно от минимального production-пакета. Он не добавлен в Assets, не импортирован, не скомпилирован и не запускался. Реальный результат отсутствует. Исходный S3ReservationPhysicsRegression.cs42dab2d3… использован только как паттерн guard/temporary scene/reflection/cleanup; оригинал не менялся.

## Что покрывает staged Editor-fixture

S3ArrivalRestorePhysicsRegression.Run требует явных environment opt-in, batch Editor без PlayMode, сохранённых чистых сцен и нового пустого output-каталога. Он не вызывает Boot, не стартует network и не открывает store/сохранения.

В новой временной сцене создаются floor, обычная CharacterController-капсула и PrototypeAvatar. Через reflection вызывается настоящий production TryEnableRestoredPose. Временный blocker внутри капсулы, выше начала support ray, должен дать настоящий PROTO_RESTORE_COLLISION и оставить controller disabled без изменения входной позы. После удаления blocker контроль без повторного restore остаётся disabled. Новый вызов того же production restore должен включить controller в той же позе; обычный CharacterController.Move подтверждает свободную физику. Сцена удаляется, исходная setup восстанавливается, hashes авторских сцен/meta/исходников сверяются до/после; отчёт ограничен64KiB.

Это осмысленная проверка реального отказа/повторного восстановления и физического движения. Она ожидаемо может проходить и на старой, и на новой версии S3WorldServer: postcommit condition здесь не вызывается. Поэтому её PASS не является regression-PASS production-правки.

## Честная граница

CommitS3Work — async production transaction с настоящими world state/store/session/authority; изменённая ветка inline, отдельного callable seam нет. SetServerState требует IsServer у реального spawned NetworkObject. Полный Editor-вызов потребовал бы сети/хранилища или крупных mock/подмен server flags. Fixture не создаёт такие подмены и не пишет Avatar.Ready вручную. Значения production_commit_branch_tested, avatar_ready_transition_tested и native_input_ack_tested в её отчёте всегда false.

## Обязательный полный integration regression после review/build40

1. В отдельном disposable тестовом мире с настоящими session/lease/store вызвать реальный restore failure временным fixture-blocker, затем убрать только fixture-blocker. Не задавать Ready=false вручную, не patch/reset сохранения. Зафиксировать actual RestoreDiagnostics.phase и неизменную позу; дождаться ready=false/restorePending=false.
2. Обычным клиентским Continue отправить новый spawn-select. Настоящие ReserveS3Point/NLR выбирают точку, где все coordinate deltas≤0.1; важен также случай одинаковых XZ и small-dY. До durable commit Avatar не перемещается и не rearm. После успешного commit подтверждаются выбранный validated next, новый restore и Ready=true, затем обычный native Move с accepted input и полной XYZ-проверкой. Версия/receipt должны свидетельствовать единственный commit. Старый before-код на этом условии должен остаться unready; новый — выполнить rearm. Если failure не удалось воспроизвести, пометить ветку непроверенной.
3. Проверить controls: Ready=true+малый delta успешного Continue не перезапускает restore; view/no-commit не rearm; успешная другая операция с малым delta не rearm; отказ Reserve/NLR или commit не rearm/не даёт durable position; повтор immutable operation после успеха не повторяет SetServerState и не создаёт второй commit. Прежний moved>.1 путь сохраняется для всех операций.
4. Сопоставить имущество/body/wallet/XP и свои durable координаты до/после с ожидаемыми естественными изменениями. Не округлять Y к0.03/0.09 и не снижать порог. Используется ровно validated next.Y; последующее обычное physics settling оценивается отдельно.

Новый native7 на build39 показал Ready=true в первом snapshot; это наблюдение до исправления. Будущий addressed smoke build40 также не заменяет этот regression, если новая ready=false ветка не была фактически исполнена. Первый отказ исходного actor7 остаётся необъяснённым;15s-unready воспроизведение не заявлено.
