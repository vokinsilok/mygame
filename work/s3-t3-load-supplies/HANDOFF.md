# T3 — новый профиль стартовых запасов для нагрузки

30.10.2026. Изменены только `tools/s3/isolated-world.py`, `tools/s3/run-isolated.py` и `tests/s3/ScenarioFixture/Program.cs` с локальной пересборкой fixture. Сервисы, Docker, БД и native clients не запускались. Существующий t3-r1, его config/population/персонажи/evidence не менялись и не пере-seedились.

## Запуск координатором

```sh
python3 tools/s3/isolated-world.py create --run t3-load-r1
python3 tools/s3/run-isolated.py up --run t3-load-r1 --prepare-population --sustain-supplies
```

Перед запуском root освобождает QA-порты5280/7977 штатной остановкой текущего собственного controller. Создаются только новые QA DB/роли/50 аккаунтов. `--sustain-supplies` допустим только с `--prepare-population` на новом стенде без owner/population. Preflight с ошибкой завершает команду до создания Route/доступа Docker. После успешного seed новый запуск этого же стенда — обычный `up --run t3-load-r1`, без повторной подготовки/флага запасов.

Внутренний bootstrap CLI, если используется common-only: `isolated-world.py population --run t3-load-r1 --prepare-population --sustain-supplies`. Он сохраняет флаг в private/config.json, private/population.json и безопасном public manifest.json; child environment содержит `DEVGAME_S3_QA_SUSTAIN_SUPPLIES=1`. Fixture требует совпадения CLI/plan/env, generation0 у каждого account, отсутствие leases/snapshots и любых world characters/entities/operations до seed. Новые версии только0→1; на существующего персонажа запас не добавляется. Частичная попытка сохраняется и не сбрасывается.

## Содержимое и размещение

Каждый новый персонаж получает ровно20 отдельных чистых Food по1 и8 отдельных чистых Water по1000мл, итого8000мл. Стартовые Food/Water и их UID сохраняются, остальные19Food/7Water создаются настоящим public `S2Rules.ProposeGatherNutrition` с уникальными переданными UID; после чистой выдачи origin отмечается `qa-synthetic`. Произвольного несуществующего CreateS2Item API нет. Материалы/gear/деньги/XP прежних economy-basic/society-ready профилей сохраняются. Все запасы и семь начальных документов явно synthetic, не earned, что входит в receipt/seed report. Это не подтверждает восьмичасовой игровой прогон.

Старт всех50 — y=1.12 над camp GroundLOD0 с верхом1.025. Cluster30 сохраняет сетку6×5 около x±3.125/z10…15 с шагом1.25м. Остальные20 стоят перед service points (storage4,6; guide8,6; shared−6,6; faction−10,6): смещения `(0,−2.5)`, `(−1.25,−2.5)`, `(1.25,−2.5)`, `(−.625,−3.75)`, `(.625,−3.75)`. Они отделены от NPC/столов/порталов и ступеней по подготовленной геометрии; минимальное расстояние между50 стартовыми телами1.25м. Фактические collisions/arrival надо проверить в новой игре.

Обычный профиль без флага сохраняет прежнюю выдачу1Food/1Water и прежние координаты, включая y=.09, ради сравнимости старого evidence. Это не изменяет уже созданные данные t3-r1; фактическое продолжение/исправление его игрового появления выполнял root отдельно.

## Проверка

Python AST/CLI, flag gate и pure placement50/30/min-spacing прошли без DB/Docker. Release build fixture и self-check:

```sh
dotnet build tests/s3/ScenarioFixture/ScenarioFixture.csproj -c Release --no-restore
dotnet tests/s3/ScenarioFixture/bin/Release/net10.0/ScenarioFixture.dll self-check
```

Self-check проверяет обычный профиль, production Format5 roundtrip, семь typed документов и50 подготовленных supply-персонажей (8 society-ready,42 basic). Для каждого: state.Validate, ровно20Food/8×1000мл, чистота, отдельные UID, сохранность всех starter UID/slot/quantity и weight≤реальномуCarryLimit. Глобальные UID всех50 уникальны. Никакие карманы/лимиты не расширялись. Получено max weight27710г, min carry limit45000г, свободно минимум17290г. Логи: `tests/s3/ScenarioFixture/load-supplies-build.log`, `load-supplies-self-check.json`, `load-supplies-self-check.err`.

Не проверены новый seed на PostgreSQL, native admission/safe arrival новых50, активное питание/питьё под нагрузкой,50active/30cluster и8ч soak. T3/load passed не приписан.
