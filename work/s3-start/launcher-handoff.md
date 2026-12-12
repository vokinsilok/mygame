# S3 — доставка и локальный маршрут

30.10.2026. Статус: код подготовлен; launcher компилируется. S3 bundle/release не собирался и не публиковался этим исполнителем. `selected.json`, immutable S2 `s2.0.2-dev-macos-r6 / sequence29`, private keys, trust и работающие процессы не менялись. Common/Unity компиляция и T3 принадлежат координатору.

## Контракт и изменения

Профиль `s3` / `s3.0.0-dev`; SHA256 UTF-8 строки `s3.0.0-dev` — `fbee582889c3872ac082a4d5416a62d04199d45f51f969b5d4903f1f18128d11`. HTTP/IPC остаётся `s1-v1`, NGO — 203; продукт `DevGameS3`, версия `3.0.0`. Формат сохранений не менялся этим исполнителем: контракт координатора Format5 с чтением 1–4.

- `apps/common-server/S1ReleaseEndpoints.cs`: `GET /s1/v1/releases/current` требует точные protocol/profile ID/revision/hash S3, иначе `503 PROFILE_INCOMPATIBLE`. Неизменные адреса `/releases/{release}/{name}`, правила безопасных путей, hash ETag и range delivery сохранены.
- `apps/launcher/DevGame.Launcher/S1ReleaseInstaller.cs`: точная проверка descriptor S3 до подписанной установки. Это фактическое имя файла вместо отсутствующего `S1Updates.cs`. Trust остаётся локальным, remote descriptor не добавляет signing keys; проверка подписей/digest/sequence, staging и атомарная активация не ослаблялись. Прежний install store `DevGame/S1/installed-client` сохраняется для обычного обновления, а не отдельной пустой установки.
- `apps/launcher/DevGame.Launcher/S1GameBridge.cs`: admission допускается только для каталога `s1-v1` / `s3.0.0-dev`; stdin/stdout IPC, nonce/lease/lifecycle сохранены.
- `apps/launcher/DevGame.Launcher/S1Window.cs`: заголовок, текст маршрута и успешной установки показывают S3 / `s3.0.0-dev`.
- `apps/common-server/package-s1.py`: сохранённый CLI теперь пакует S3 TEST_ONLY. До любых записей release root/ключа требует новый build marker, нужный entrypoint, SHA256 executable; macOS дополнительно требует plist `com.devgame.s3`, executable `DevGameS3`, version `3.0.0`. Прежний S2 не получает новую compatibility одним переименованием release. Linux dedicated не упаковывается как клиент. Подписание, immutable publish, проверка sequence и локальное доверие сохранены.
- `apps/unity/DevGame/Assets/DevGame/S1/Editor/S3Builder.cs`: после успешного `BuildPipeline.BuildPlayer` добавлена только запись публичного `s3-build.json` в каталог результата. Существующая генерация сцены и настройки build pipeline не менялись.
- `tools/s1/run-local.py`: точная проверка четырёх compatibility полей S3 до старта служб; ожидание dedicated требует `S1_SERVER_READY s3.0.0-dev`. Default launcher — `apps/launcher/Builds/S3/DevGameLauncher.app/Contents/MacOS/DevGame.Launcher`. Старые пути данных, блокировки и безопасный cleanup сохранены.

## Build marker и будущий маршрут

`s3-build.json` содержит `schema=devgame-build-v1`, `profile_id=s3`, `profile_revision=s3.0.0-dev`, `protocol=s1-v1`, `network_protocol=203`, `product=DevGameS3`, `product_version=3.0.0`, `target`, `role`, `entrypoint`, `entrypoint_sha256`. Target — Unity enum (`StandaloneOSX` / `StandaloneWindows64` / `StandaloneLinux64`), role — `client` / `server`. Publisher принимает только два клиентских target. Метка включается в подписанную inventory; это локальная защита от ошибочной сборки, а не production build attestation.

После интеграции и T3 координатор собирает S3 прежними Unity output paths:

| Назначение | Source и entrypoint относительно source |
| --- | --- |
| macOS client | `apps/unity/DevGame/Builds/S1/macOS`; `DevGameS1.app/Contents/MacOS/DevGameS3` |
| Windows client | `apps/unity/DevGame/Builds/S1/windows`; `DevGameS1.exe` |
| Linux ARM64 dedicated | `apps/unity/DevGame/Builds/S1/linux-arm64/DevGameS1Server`; отдельная прежняя server delivery |

Marker должен соответствовать финальному executable. Изменение executable после сборки, включая последующую подпись, приводит к отказу publisher; нельзя вручную подставлять marker под старую S2. Фактический native build/signing порядок ещё не проверен.

При будущей упаковке launcher нужен явный output, поскольку `apps/launcher/tools/package-macos.py` вне scope и сохраняет старый default S2:

```sh
python3 apps/launcher/tools/package-macos.py --output apps/launcher/Builds/S3/DevGameLauncher.app
```

Будущая публикация — только новым immutable release ID и новой возрастающей sequence (после принятой 29), после проверки фактического selected; прежний r6 не перепаковывать. CLI publisher сохранён: `--source`, `--entrypoint`, `--os`, `--arch`, `--release-id`, `--sequence`, `--root`, `--private-key`. `--root` и private key остаются вне репозитория. Никакой publisher в этой работе не запускался.

После сборки common, нового dedicated и подписанного S3 release обычный маршрут — `python3 tools/s1/run-local.py` с прежним локальным release root/public trust. До появления выбранного S3 route намеренно завершится с сообщением несовместимости, не запустив службы. Переход launcher → verified install → game → выбор мира → admission остаётся прежним. Режим запуска непроверенного файла не заменяет этот маршрут.

## Выполненная проверка и ограничения

- `dotnet build --no-restore -c Release` launcher: успешно, 0 warnings / 0 errors; output/intermediate только `/private/tmp/devgame-s3-launcher-check`. Avalonia telemetry target отключён свойством `UsedAvaloniaProducts=` после первоначального отказа записи его build log за пределами workspace. `.app` bundle не пересобирался.
- Python `compile()` для publisher и local route: синтаксис двух файлов корректен, `.pyc` не создавались.
- Адресное чтение подтвердило отсутствие S2 compatibility literals в назначенных launcher/release/route файлах. Common compile, Unity compile, build marker runtime, подпись/установка/отказ старому пакету, native Windows/macOS и все T3 сценарии этим исполнителем не выполнялись.

## Исходный SHA256 до правок

Снято до записи; git metadata в workspace отсутствует. Существовавшее содержимое сохранено адресными правками.

| Файл | SHA256 |
| --- | --- |
| `apps/common-server/S1ReleaseEndpoints.cs` | `166cdfc48b658bec933fd11780a802210e67c093374da0003cbf227f2a62a5e6` |
| `apps/common-server/package-s1.py` | `16537d6d847244051812afe1c2e662c9e5ce5f8c1223edd8bca05e5dc8dbd70e` |
| `apps/launcher/DevGame.Launcher/S1GameBridge.cs` | `c03f1069e56a07dc44d0fb4a5099478e9b145fd947729e4b7a3773596438e8d5` |
| `apps/launcher/DevGame.Launcher/S1ReleaseInstaller.cs` | `ece24a3acfb40d808eb69094b12631752e87284029636c7fd51d16cc86f8095b` |
| `apps/launcher/DevGame.Launcher/S1Window.cs` | `a605e9352f42830fa776e93716790997bf4d7d9874d12803ff2855c8f7b0253e` |
| `tools/s1/run-local.py` | `d76e422bd4515e509067b385976f10e0157d06950fa1d180ee455c6ec7040521` |
| `apps/unity/DevGame/Assets/DevGame/S1/Editor/S3Builder.cs` | `a0d0a7daa8c7d589025e4e45ca09c590100698125f579459664e761714e440b8` |
