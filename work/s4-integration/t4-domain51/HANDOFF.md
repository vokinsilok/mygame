# Передача T4 domain51

Пакет RELEASED, writer больше не меняет файлы. Область записи: только `work/s4-integration/t4-domain51/`. Продукт/Unity/сервисы/БД не изменялись и не запускались. Результат: 21 доменный сценарий PASS, 83 проверки/22 категории отказов; единственный найденный product defect исправлен Root52 и адресно повторно проверен. Это не game/T4 PASS.

Основные файлы: `SUMMARY.md`, `RESULTS.json`, `STATUS.json`, `DEFECTS.json`, `LINKED-SOURCES.json` (50 actual productfiles), `INPUT-PINS.json`, `SOURCE-TRANSITIONS.json`, `Domain51.csproj`, `Program.cs`, `run.py`, ограниченные `evidence/attempt-*`.

Воспроизведение на точном pinned snapshot из корня репозитория:

```sh
python3 work/s4-integration/t4-domain51/run.py --attempt root-domain51-all
```

Либо адресный прогон:

```sh
python3 work/s4-integration/t4-domain51/run.py --attempt root-domain51-territory --cases T02,T05,J01,J02
```

Имя попытки обязательно новое: каталог существует → отказ без перезаписи. Runner проверяет pinned исходники/manifest до компиляции, между компиляцией и запуском, после запуска; чужой снимок не принимается. Дедлайны90с компиляция/30с выполнение. Нет NuGet package dependencies/сетевого restore source. .NET SDK10 нужен установленный; Newtonsoft берётся из SDK. Каждый запуск создаёт собственные STATUS/RESULTS/logs и снимок использованных тестовых исходников, не перезаписывает сводный выпущенный RESULTS. Сценарии не открывают существующий Save и не создают мир на сервере.

Переход exact source Root52 отражён в SOURCE-TRANSITIONS. Старые FAIL сохранены. Текущий runtime Root55 имеет отдельный SHA; см. пределы эквивалентности в SUMMARY. Для повторной проверки на другом product snapshot требуется явное новое pin-согласование; runner не обновляет pins сам.

В исходники игры ничего переносить не требуется. Оставшиеся T4 действия выполняет Root: durable transaction/integration, native owner-intents на нескольких клиентах, физика/контент и единое независимое review. Служебный SDK JSON-binding в этом probe не подтверждает Unity JsonUtility поведение.
