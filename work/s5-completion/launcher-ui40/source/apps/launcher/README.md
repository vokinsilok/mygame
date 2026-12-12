# Desktop-лаунчер DevGame

Активный S1 поток — S1Window: регистрация/вход через C# common-server, установка/проверка signed dev release, запуск Unity через nonce stdin/stdout IPC, просмотр своих readonly копий. Мир выбирается в игре. [Протокол](../../contracts/platform/s1/v1/README.md), [настройка common/release/env](../common-server/README.md). Старые OAuth/gameplay адаптеры сохранены кандидатами, но активный Program их не вызывает.

## Локальный macOS artifact

Из корня проекта:

```sh
python3 apps/launcher/tools/package-macos.py
```

Helper выполняет locked `dotnet publish -c Release --self-contained false`, сохраняет настоящий Avalonia apphost и зависимости, добавляет Info.plist `com.devgame.launcher.s1`/APPL, notices и local ad-hoc signature. Вложенные Mach-O подписываются перед outer bundle, финальный deep sign учитывает managed payload; затем strict deep verify и plist lint. Выход — `apps/launcher/Builds/S1/DevGameLauncher.app`, entrypoint `Contents/MacOS/DevGame.Launcher`. Повторная упаковка заменяет только bundle с тем же ID и восстанавливает прежний при ошибке переключения. Опции `--dotnet` и `--output` задают локальные пути.

Это framework-dependent локальная сборка; нужны Microsoft.NETCore.App и Microsoft.AspNetCore.App10.0. В Info.plist LSEnvironment хранится только публичный путь DOTNET_ROOT выбранного runtime (по умолчанию ~/.dotnet), не секреты. При переносе на другую машину перепаковать с её runtime; bundle не self-contained. Общий URL/public trust задаются снаружи через DEVGAME_COMMON_URL/DEVGAME_RELEASE_TRUST. Ключи, account token и серверные env в bundle/plist не записываются.

Для отдельного TEST_ONLY стенда `DEVGAME_LAUNCHER_DATA_ROOT` задаёт абсолютный путь к собственному закрытому каталогу установки. Без него используется прежний `LocalApplicationData/DevGame/S1`. Это отдельное пространство установок и antirollback witness: QAsequence4 не подменяет принятую S2sequence29 и не требует стирать или понижать её witness. Проверки подписи, неизменяемости, lease и antirollback в каждом пространстве сохраняются. Не направлять QA в обычный каталог; полный маршрут включает проверку неизменности обычного witness до/после. Это настройка запуска, не новый пользовательский экран.

Фактически на macOS arm64 выполнены Release publish, ad-hoc signing, codesign strict deep verify и plutil lint. GUI запуск и native пользовательский маршрут проверяет координатор в T1; упаковка этого не доказывает. Production подпись/notarization/публикация не выполнялись. Windows native artifact/QA отдельно.

SDK закреплён в global.json, Avalonia12.1.4 и зависимости — packages.lock.json; сохранены NuGet.Config, локальный feed work/v01/launcher-login/r1/packages и THIRD_PARTY_NOTICES. [Карточка S1 платформы](../../docs/tasks/S1-PLATFORM.md).
