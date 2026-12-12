# Открыть установленную QA9 через готовый лаунчер

Это воспроизводимый маршрут к уже установленной локальной TEST_ONLY QA9/Mac33. [Ordinary GUI r2](../ordinary-GUI-r2-bootstrap30/summary-scoped.json) подтвердил вход, каталог, admission, движение, 3 кадра, Metal, обычный выход/stopped lease/logout. Нового GUI-прогона этот документ не выполняет и S3/T3 GO не объявляет. Сборка содержит 13 согласованных Meshy; новые body/FP/рюкзак вне freeze и остаются временными. Windows runtime исключён из S3.

**1. Окно для запуска.** Дождаться остановки других QA/нагрузочных прогонов: общий QA-порт 5280 и мир 7977 здесь используются одним стендом. Нужны уже подготовленные Docker/PostgreSQL 16 (локально 55432). Ничего не создавать/не выполнять prepare/reset: сохранённый мир — `t3-visual-corpse-s3b-r1`. Будущие PID/runtime пока неизвестны.

В первом Terminal:
```sh
cd /Users/vokinsilok/DevGame
python3 tools/s3/run-isolated.py up --run t3-visual-corpse-s3b-r1
```
Это штатно поднимает common `127.0.0.1:5280` и default canonical Linux18 world `127.0.0.1:7977` из сохранённого QA run. Дождаться `S3_QA_COMMON_READY` и `S3_QA_ROUTE_READY`; оставить Terminal открытым. Команда `status` в нём показывает текущее состояние. Никаких `--prepare-population`, дополнительных QA/fault/diagnostic флагов или новых имён стенда.

**2. Готовый launcher.** Точный app: `/Users/vokinsilok/DevGame/apps/launcher/Builds/S3Bootstrap30/DevGameLauncher.app`. Во втором Terminal запустить его с уже проверенными публичными настройками QA9:
```sh
env DEVGAME_COMMON_URL=http://127.0.0.1:5280 \
  DEVGAME_RELEASE_TRUST=/Users/vokinsilok/DevGame/work/s3-t3-launcher/qa9-remote-equipment/config/dev-trust.json \
  DEVGAME_LAUNCHER_DATA_ROOT=/Users/vokinsilok/DevGame/work/s3-t3-launcher/qa9-remote-equipment/fresh-launcher-data \
  DOTNET_ROOT=/Users/vokinsilok/.dotnet \
  /Users/vokinsilok/DevGame/apps/launcher/Builds/S3Bootstrap30/DevGameLauncher.app/Contents/MacOS/DevGame.Launcher
```
Откроется `DevGame · S3`. Это готовый launcher app, не прямой запуск game.app. Источник этих параметров — `config/launcher-environment.json`; private config/ключи не копировать в отчёт. Без этих QA-настроек другой ярлык может использовать другой профиль/data root.

**3. Войти и открыть установленную игру.** Использовать существующий синтетический QA4 (ordinal 4) этого стенда, без регистрации нового аккаунта. Логин/пароль владелец берёт локально из `work/s3-t3-stand/stands/t3-visual-corpse-s3b-r1/private/client-04.json`; здесь их нет, передавать их не требуется. Ввести в поля и нажать **«Войти»**. **«Установить / проверить / восстановить»** повторно проверяет подпись и существующую установку; **«Запустить игру»** также выполняет штатную проверку и запускает именно установленный child.

В игре: **«Выберите мир» → «S3 — Зона» → «Продолжить»** для своего сохранённого персонажа. Не использовать Development/bypass/непроверенный файл, probe, seed или rawgame.app. Микрофон/PTT/Vox для этого маршрута не нужны. Не выбирать corpse-target 3 или clinical 49.

Установленные данные находятся в `.../qa9-remote-equipment/fresh-launcher-data/installed-client/`; конкретный version tree закреплён в `ordinary-GUI-r1/installed-proof.json`. Вручную его executable не открывать: нужный файл выбирает и проверяет launcher. LocalQA selection — `/Users/vokinsilok/DevGame-local-s3-qa/releases/selected.json`, sequence 9 / release `s3.0.0-dev-qa-macos-r9`; пакет хранится в соседнем каталоге этого release. Ничего повторно не публиковать/не подписывать. Normal S2 sequence 29 и его trust/data остаются отдельными.

**4. Обычный выход.** В игре Command-Q или закрытие игрового окна; при необходимости — launcher **«Завершить игру»**. Дождаться завершения child, затем в launcher **«Выйти»** и закрыть launcher. В первом Terminal отправить `quit`, дождаться штатной остановки world/common и сохранения данных. PostgreSQL/БД не удалять. Старые PID 78763/78920 — исторические, не команды для остановки будущей сессии.

Маршрут не запускать параллельно smoke / 50 awake / 8h. Полная приёмка S3 и capacity/soak не следуют из этой инструкции.
