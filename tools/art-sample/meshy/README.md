> Актуально 01.11.2026: владелец повторно разрешил API («Можешь с АПИ работать - так быстрее будет»). Прежний web-only отменён. Лимиты40/предмет с текстурой и1000 суммарно сохранены; existing backpack не дублировать; API free retry отсутствует.

# Meshy: ограниченная локальная партия

## Текущее производство (обновление 01.11.2026)

**Действующая политика: новые задачи только через официальный веб-интерфейс Meshy в Chrome.** Прямое указание владельца: «создавай через веб». Канонический guard — `work/meshy/STATUS.json → generationPolicy.webOnly=true`. `submit_approved.py` останавливается ДО резервов и сетевого вызова. Ни create, ни новые retexture/remesh/rig jobs через CLI/API больше не разрешены. Existing6APIисточников сохранить, платно не дублировать. CLIget/wait/download уже созданного разрешены. Нижеследующее описание APIinitial-процесса — история выполненной партии, не разрешение его продолжать.

Владелец разрешил первоначальные генерации согласованных отдельных предметов: до40кредитов/предмет с текстурами, после1000 новых расходов снова запросить. Premium/OAuth подтверждены. Meshy должен оставаться открыт в Chrome: параллельный IAB-вход не выполнять. Устаревшие нулевые лимиты ниже относятся к подготовительному этапу. Актуальные факты — work/meshy/BATCH.json, STATUS.json и READY-ASSETS.json.

Для существующего игрового каталога очередь work/meshy/CURRENT-GAME-QUEUE.json. `python3 tools/art-sample/meshy/submit_approved.py ASSET_ID` резервирует35 ДО единственного первоначального CLI create (Meshy7.1/Ultra2K/PBR4K, тариф проверен по https://docs.meshy.ai/en/api/pricing); повтор запрещён даже при неопределённом ответе. `python3 tools/art-sample/meshy/collect_approved.py ASSET_ID` только ждёт/скачивает по известному ID, проверяет положительный расход<=40 и поставляет GLB/PBR/thumbnail/metadata/READY. Локальные записи последовательные с batch.lock, независимые Meshy-задачи могут выполняться параллельно в пределах резерва.

Free retry в обычном API отсутствует, платные переделки не выполняются. Бесплатные web-повторы допустимы только при явном UI0; уже оплаченный web-backpack не дублировать. CLI list не показывает web-задачи, но get по известному web ID работает. Для web API consumed_credits может быть0 при реальном списании в UI: этот0 не обнуляет BATCH. Исходные rawGLB не перезаписываются; receive_glb.py извлекает встроенные изображения без перекодирования и пишет связи PBR. Экспорт не является подтверждением Unity/LOD/rig/посадки.

01.11.2026. Официальный `meshy-cli@0.7.3`, Node >=22.12; package-lock фиксирует зависимости и integrity. Установка: `npm ci --prefix tools/art-sample/meshy --ignore-scripts --no-audit --no-fund`. Текущие version/help/dry-run работают без install scripts. Коннектора Meshy в доступных инструментах нет, глобального CLI при подготовке не было.

Из корня проекта: `python3 tools/art-sample/meshy/prepare.py`. Только чтение PNG, локальный dry-run и паспорта; платных команд в программе нет. Паспорта не перезаписываются. CLI всегда запускать с `--no-update-check`, чтобы не создавать фоновую проверку обновлений.

## Доступ и разрешение

Личный вход владельца: `tools/art-sample/meshy/node_modules/.bin/meshy --no-update-check auth login`. Открывает официальный OAuth в браузере; секреты хранятся CLI вне проекта. Не передавать ключи через чат/аргументы и не сохранять сырые auth/task ответы в отчёты. После входа — `auth status`, затем бесплатный `balance`; в STATUS сохранять только результат/доступный баланс без профиля и секретов. Вход не разрешает трату.

Для запуска нужны явное разрешение партии, общий предел API-кредитов, пределы ящика/рюкзака и отдельный остаток для текстур. Сейчас лимит 0. Один вариант геометрии на предмет, без автоматических повторов/Ultra/remesh/rigging. Два варианта всего — предложение процесса, не разрешение владельца.

## Последовательное резервирование (пока шаблон, не проверенный платный runner)

Один оператор и одна операция одновременно. Перед платным запуском атомарно создать каталог `work/meshy/batch.lock` (если существует — остановиться). В BATCH.json зафиксировать разрешение/актуальную API-цену, проверить баланс и неравенство `spent + все удержанные резервы + новая верхняя оценка <= batchCap`; аналогично предел ассета. Записать резерв и stable operation ID ДО create. Не уменьшать резерв по оценке и не освобождать при timeout/неопределённости. Если фактические кредиты не возвращены — `unknown`, удерживать верхнюю оценку; без доказанной верхней цены запуск запрещён. Для общего ограничения нескольких процессов нужен лимит ключа у Meshy. Текущий шаблон не является программной защитой от произвольного ручного CLI.

Планируемый geometry-only вызов после разрешения (НЕ выполнять сейчас):

```sh
CLI=tools/art-sample/meshy/node_modules/.bin/meshy
"$CLI" --no-update-check --format json image-to-3d create \
  --image-url assets-source/asset-selection/MESHY-2026-11-01/TEST-INPUTS-v1/metal-crate-v1.png \
  --model-type standard --data '{"ai_model":"meshy-7.1"}' \
  --geometry-resolution standard --should-texture false --image-enhancement false \
  --target-formats glb,fbx --operation-id devgame-test-v1-crate-geometry-01 --async
```

Для рюкзака — его PNG и ID из паспорта. Не передавать `meshyPrompt` как geometry prompt: такой опции здесь нет. Текстурирование — отдельное решение после просмотра формы, endpoint retexture по существующему task ID; не text-to-3d refine.

Сразу сохранить task ID/состояние submission в паспорт и BATCH. Не печатать сырые ответы со ссылками в чат. `operation-id` — локальная защита, не серверная идемпотентность. `started`/`unknown` после потери ответа: остановить партию, сверить `image-to-3d list` и `operations show`, затем `operations resolve <operation-id> --task-id <id>` только при доказанном соответствии. Не использовать `--not-created` без доказательства, не повторять create вслепую.

## Ожидание и локальная поставка

По известному ID продолжать GET/wait, без нового create. Пример после разрешённой генерации:

```sh
CLI=tools/art-sample/meshy/node_modules/.bin/meshy
"$CLI" --no-update-check --format json image-to-3d wait TASK_ID --timeout 3600 \
  --workspace "$PWD/assets-source/meshy/crate/v1" \
  -o "$PWD/assets-source/meshy/crate/v1/delivery" --all-assets
```

Ожидание и скачивание выполняет CLI. После timeout продолжить тот же ID. Ошибка скачивания сохраняет уже полученные файлы; повторить get/wait с тем же путём и ID. Забрать все произведённые форматы/карты/thumbnail, проверить manifest sha256 и material_links. GLB/FBX не гарантированы до действительного ответа. Сырые sidecar могут содержать временные URL: держать локально, не копировать в отчёты; в паспорт переносить только task ID, параметры, расход/unknown и хеши. Превью из Meshy не заменяет просмотр 3D со всех сторон.

В паспорт внести дату/условия лицензии аккаунта; затем отдельно масштаб, оси, pivot, UV, коллизии/LOD, посадку рюкзака. Существующий `tools/art-sample/prepare.py` использует roughness→smoothness и упаковку масок; новый importer не нужен. Unity/Blender не запускались. До будущего игрового прогона статус Unity остаётся false.

## Что подтверждено

Версия 0.7.3 и её help; auth status: authenticated=false; два make dry-run: requests_made=0, по 30 оценочных кредитов для textured default. Это НЕ цена нашего geometry-only вызова, не HTTP-проверка create и не генерация. Баланс без доступа не запрашивался.

Официальные источники: [CLI](https://www.meshy.ai/cli), [usage](https://github.com/meshy-dev/meshy-cli/blob/main/docs/usage.md), [scripting](https://github.com/meshy-dev/meshy-cli/blob/main/docs/scripting.md). Локальные снимки справки — work/meshy/docs; установленный help и package-lock — опора для версии 0.7.3.
