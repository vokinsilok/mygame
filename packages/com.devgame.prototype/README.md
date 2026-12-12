# Ранний сетевой прототип DevGame

Внешний локальный UPM package, Unity6000.3.27f1, NGO2.13.3/Transport2.7.4. Два клиента + отдельный dedicated, авторитетное движение/предметы/H2, постоянные данные через отдельный gameplay API v1. Подробности и ограничения: `docs/prototype/NETWORK_DESIGN.md`, ADR-0002. Production identity/1000игроков этим срезом не реализованы.

## Подключение владельцем рабочего проекта

После завершения MAP-006 QA владелец проекта подключает local package `file:../../../../packages/com.devgame.prototype` из `apps/unity/DevGame/Packages/manifest.json`; точное относительное разрешение сверяется Unity Package Manager. Package сам рабочий manifest не меняет. Понадобится добавить пакет в `testables`, чтобы запускать его EditMode tests.

В отдельной bootstrap scene:

1. Root bridge реализует `IPrototypeWorldStreaming` и `IPrototypeWorldLayout`; Assembly-CSharp может ссылаться на пакет, обратной зависимости нет.
2. `DevGame.Prototype.Editor.PrototypePrefabBuilder.EnsurePrefabs("Assets/DevGame/PrototypeGenerated/v1", out GameObject avatar, out GameObject world)` создаёт только отсутствующие технические prefabs.
3. Добавить `DevGame.Prototype.Composition.PrototypeBootstrap`, назначить `avatarPrefab`, `worldStatePrefab`, `streamingComponent=bridge`, для Editor test `allowEditorDevelopment=true`. Scene builder root сохраняет новую сцену и отдельные build targets; исходные сцены не перезаписывает.
4. Bootstrap scene должна быть первой в dedicated/client builds; весь MAP-006 scene catalog включён как additive resources/build scene entries без полной загрузки. Scene Management NGO отключён: streaming локально управляет только terrain/colliders, сетевые prefabs создаёт NGO.

Методы bootstrap для test UI: `StartClient()`, `StartDedicated()`, `Disconnect()`. Generic host отсутствует. Interface definitions лежат в Runtime/Core; managed PrototypeSession создаётся только bootstrap после приобретения lease.

## Локальный запуск после реальной сборки

Сначала поднять и явно seed gameplay API/PostgreSQL по `services/gameplay-prototype/README.md`. В shell окружении dedicated должны находиться `PROTO_ENV=prototype`, `PROTO_API_URL=http://127.0.0.1:18761`, `PROTO_SERVICE_TOKEN` из ignored0600 environment файла. Client запускается без service credential; не экспортировать dedicated environment глобально перед запуском двух клиентов.

Аргументы dedicated: `--prototype-dev --prototype-role server --prototype-port 17777` вместе со стандартными `-batchmode -nographics -logFile <server-log>`.

Аргументы client A: `--prototype-dev --prototype-role client --prototype-port 17777 --prototype-character 40000000-0000-0000-0000-000000000001`.

Client B использует UUID `40000000-0000-0000-0000-000000000002` и отдельный `-logFile`. Пути исполняемых файлов фиксируются root после действительной сборки, вымышленных build commands здесь нет. Текущий ранний стенд принимает только loopback и эти две test identities.

## Проверка

`dotnet run --project work/prototype-net/domain-tests/DomainTests.csproj` — независимые от Unity domain examples (не сетевой тест). Tests/Editor — EditMode сценарии. Unity import/ILPP, обе сборки, реальная сеть/сохранение/игра/визуал проверяются после интеграции root и независимым QA. Новый HUD/capsule/cubes — обратимый образец для согласования владельцем, не финальный контент.

Для программного QA у bootstrap есть `LocalAvatar`, `WorldState`, `DiagnosticStatus`, `IsConnected`, `IsDedicated`, `ActiveSessionCount`. В Development client `SetDiagnosticInput(Vector2,float,bool)`/`ClearDiagnosticInput()` используют обычный input RPC; `SendDiagnosticRawIntent(uint,Vector2,float,bool)` проверяет отрицательные сетевые сценарии. У owner реплицируются `LastAcceptedInputSequence` и `RejectedInputCount`. Серверного teleport RPC нет. Подробнее — раздел QA в NETWORK_DESIGN.md.

v2: lease authority проверяется до игровых эффектов независимо от HTTP ожидания; поздний heartbeat не возобновляет сессию. Непроверенные mutation ответы, включая500 и oversized200, после ограниченных повторов закрывают сессию. Регрессии находятся в SessionSafetyRegressionTests; реальный fault-proxy QA ещё требуется.

## Проверенный JSON-контракт Unity

Ответы gameplay API читаются Newtonsoft JSON3.2.2 с сохранением null и запретом полиморфного создания типов. Unity JsonUtility не сохраняет null-вложенные DTO; использование его для ответов нарушает инвариант одного местонахождения предмета. Запросы остаются простыми JsonUtility DTO. Проверки GameplayJsonTests и PrefabScriptBindingTests выполняются в Unity EditMode; результаты реальной интеграции — docs/prototype/UNITY_THREAD_HANDOFF.md.
