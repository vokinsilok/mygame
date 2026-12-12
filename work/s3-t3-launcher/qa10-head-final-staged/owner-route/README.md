# Запустить S3 Mac37 через установленный QA10

Локальная TEST_ONLY версия `s3.0.0-dev-qa-macos-r10`, sequence10, установленный Mac37. Голова/шлем/FP hands показаны в настоящей игре и получили scoped art visual GO Main. Штатная установка QA10 выполнена кнопкой лаунчера без login/запуска child; полный набор311 app+настоящий buildmarker проверен по SHA/размерам/режимам, состояние committed=ready. Обычный вход/каталог/admission/выход лаунчера — принятый scoped carry QA9; его повторный игровой прогон здесь не заявлен. S3/T3 ещё HOLD до нагрузок, owneracceptance отдельно.

1. Дождаться окончания других QA/нагрузок: порты5280/7977 используются одним стендом. Docker/PostgreSQL16 уже подготовлены, локальный PG55432. Существующий сохранённый мир не создавать/не prepare/reset. В Terminal:

```sh
cd /Users/vokinsilok/DevGame
python3 tools/s3/run-isolated.py up --run t3-visual-corpse-s3b-r1
```

Дождаться `S3_QA_COMMON_READY` и `S3_QA_ROUTE_READY`. Это обычный запуск сохранённого мира с текущим canonical LinuxARM64r22; оставить Terminal открытым. Будущие PID/runtime неизвестны. Без fault/probe/prepare флагов и новых имён стенда.

2. Во втором Terminal открыть прежний проверенный лаунчер с публичными настройками QA10:

```sh
env DEVGAME_COMMON_URL=http://127.0.0.1:5280 \
  DEVGAME_RELEASE_TRUST=/Users/vokinsilok/DevGame/work/s3-t3-launcher/qa10-head-final-staged/prepared/config/dev-trust.json \
  DEVGAME_LAUNCHER_DATA_ROOT=/Users/vokinsilok/DevGame/work/s3-t3-launcher/qa10-head-final-staged/fresh-launcher-data \
  DOTNET_ROOT=/Users/vokinsilok/.dotnet \
  /Users/vokinsilok/DevGame/apps/launcher/Builds/S3Bootstrap30/DevGameLauncher.app/Contents/MacOS/DevGame.Launcher
```

3. Использовать существующий синтетический QA4 (ordinal4) этого мира. Логин/пароль владелец берёт только локально из `/Users/vokinsilok/DevGame/work/s3-t3-stand/stands/t3-visual-corpse-s3b-r1/private/client-04.json`; здесь их нет, передавать их не требуется. Нажать «Войти», затем «Запустить игру». Лаунчер проверит и выберет установленный child; вручную game.app не открывать. При необходимости кнопка «Установить / проверить / восстановить» повторяет штатную проверку уже существующего QA10.

В игре: «Выберите мир» → «S3 — Зона» → «Продолжить» своего сохранённого персонажа. Смотреть участок, снаряжение, новые модели рук/предметов и меню; не использовать corpse-target3/clinical49. Для маршрута не нужны микрофон/PTT/Vox/Development/bypass/probe/seed. Свежую регистрацию не выполнять.

4. Обычный выход: Command-Q в игре или «Завершить игру» лаунчера; дождаться child exit, нажать «Выйти» и закрыть лаунчер. В первом Terminal ввести `quit`, дождаться штатного сохранения/остановки world/common. БД/версии/FAIL не удалять.

Доказательство установленной версии: `/Users/vokinsilok/DevGame/work/s3-t3-launcher/qa10-head-final-staged/installed-proof.json`. Buildmanifest: `/Users/vokinsilok/DevGame/work/s3-t3-integration/candidate-37-lower-neck-fit/FROZEN_BUILD_HASHES.json`. Источник публичных параметров — prepared/config/launcher-environment.json. Shared localQAselected=10; QA4..9, normalS2sequence29/trust/старые установки сохранены. Ничего повторно не подписывать/публиковать. Маршрут не запускать параллельно smoke/50awake/8h; этот документ не выполняет новый GUI/игровой прогон.
