# Отдельный soak50 с перекрывающим resource tail — source-only

Пакет содержит один foreground sequencer для будущего отдельного `t3-soak-meshy-r1`. **Здесь ничего не запускалось: namespace/private bindings не создавались, runtime/tests/SQL/services отсутствуют.** Старые900/1320 phases, SDK и collectors не изменены. Build40 и будущие collector siblings Root передаёт точными refs; в программе нет hard39/40 source/build/GA pins.

Root сначала проводит независимое source review, готовит отдельный soak namespace и actual baseline/runtime, затем сам запускает основные Docker и host collectors28800. До запуска phase у обоих должны существовать immutable bindings и непустые собственные metrics files. Phase не создаёт исходную population и не запускает/останавливает игровой мир.

## Маршрут и время

| От phase-start monotonic | Действие |
|---|---|
|0|Проверить explicit config/pins, primary bindings/first rows; создать once/audit. Запустить только idle caffeinate `-i -w OWN_PHASE_PID`, затем reviewed traffic outer.|
|28500s|Снять before UUID set; запустить OWN Docker tail1800. По его actual binding создать новый host-tail binding0600 и запустить OWN host tail1800.|
|Далее|Ждать traffic exit0, четыре корректных resource summaries и exit0 обоих собственных tail collectors.|
|30360s|Execution deadline: ошибка и адресное завершение только своих children; первые два collectors остаются Root для ручной owned cleanup.|

Traffic contract фиксирован в source:50connected mixed-rest, cluster30, measured28800s, ramp cap420s, drain cap120s. Phase передаёт outer прежний `--execute-owned-qa --manifest ... --manifest-sha256 ... --binding ... --binding-sha256 ...`; traffic timing/caps/SDK не переопределяются. Значение contract в config — проверяемая декларация Root; реальное соответствие pinned outer/manifest/driver проверяет независимый source review. Exit0 раньше28800s отклоняется. Tail начинается от phase-start, не от начала measured window; actual timestamps сохраняются для последующего review.

Каждый tail collector должен выдать binding в течение20s от собственного spawn. Порядок строгий: Docker binding → bounded deep copy исходного primary host binding → изменения **только** `phase='soak-tail'`, `seconds=1800`, `docker_observer_binding=<actual tail Docker ref>` → host spawn. Purpose, collector SHA, canonical refs, runtime, disk и PG directories сохраняются.

## Exact Root config

Root создаёт новый JSON0600 непосредственно в существующем `.../t3-soak-meshy-r1/private/`0700. Каждый ref имеет ровно `path` и `sha256`: абсолютный путь в локальном `work/`, без symlink, собственный обычный файл без group/world write, SHA64lowerhex. JSON/source inputs ограничены2MiB; private inputs/outputs —0600. Ниже описана схема, а не исполняемый binding:

```text
purpose: ROOT_ONE_SOAK50_WITH_RESOURCE_TAIL_V1
source_review_accepted: true
exclusive_tail_collectors: true
phase_source: ref текущего Root-soak-resource-tail-phase.py
phase_manifest: ref текущего manifest.json этого пакета
runtime: ref EXACT actual soak runtime JSON0600
canonical_source: ref будущего source-pins.json
canonical_build: ref будущего FROZEN_BUILD_HASHES.json
game_assembly_sha256: EXACT actual GA SHA64
traffic:
  outer: ref reviewed будущего outer.py
  manifest: ref его READY manifest
  binding: ref actual soak traffic binding0600
traffic_contract:
  count: 50
  cluster: 30
  seconds: 28800
  rest_profile: true
  ramp_cap_seconds: 420
  drain_cap_seconds: 120
docker_collector: ref reviewed будущего Docker collector sibling
host_collector: ref reviewed будущего host collector sibling
primary_docker_binding: ref actual Docker28800 output/binding.json
primary_host_binding: ref actual host28800 output/binding.json
```

Runtime должен относиться строго к `t3-soak-meshy-r1`, profile `s3.0.0-dev`, protocol204, с валидными run/server/container/owner IDs и без QA fault flags. Traffic binding должен точно ссылаться на тот же runtime/run/server. Primary Docker binding требует те же runtime SHA/GA/run, window28800 и full containerID/StartedAt/restart0. Primary host binding должен иметь phase `soak`, seconds28800, collector SHA, canonical/runtime refs и Docker binding, совпадающие с config. Никакой выбор latest или автоматическая подстановка текущего build не выполняются.

Для будущих collectors требуется тот же CLI/binding protocol, что у прочитанных `dockerstats-observer-candidate39.py` и `Root-bound-host-resource-v2-interrupt.py`; программа не импортирует их и не меняет исходники. Если будущий sibling меняет интерфейс или binding schema, нужен новый source review. Наличие настоящих build40 refs и их совместимость здесь не проверены.

После review и actual pins Root запускает вручную:

```text
python3 /Users/vokinsilok/DevGame/work/s3-t3-load/soak-resource-tail-phase-staged/Root-soak-resource-tail-phase.py ABSOLUTE_ACTUAL_ROOT_CONFIG_JSON ACTUAL_CONFIG_SHA256
```

Без полного config с настоящими SHA запуск отказывается. Фиксированный `Root-soak-resource-tail-phase.once.json` создаётся O_EXCL и сохраняется при любой последующей ошибке; автоматического повторного запуска нет. Новый output `soak-resource-tail-phase-<uuid>/`0700 содержит только новые0600 audit/binding files. Source/manifest/runtime/binding pins проверяются до запуска, каждые30s, при tail-start и в конце; новые actual tail binding refs также добавляются в pins.

## Владение и получение output

Прочитанные collectors сами выбирают UUID output и сообщают его через stdout лишь в конце. Поэтому перед каждым OWN tail Popen phase фиксирует bounded set существующих strict `dockerstats-<32hex>` либо `host-resource-<32hex>` имён. После spawn принимается ровно один новый каталог0700, с binding0600/nlink1/no symlink, mtime не раньше spawn, полным точным совпадением binding. Docker tail binding равен primary Docker binding с единственной заменой seconds1800; host output binding равен созданной exact copy. Старые каталоги не выбираются и не трогаются.

**Root гарантирует отсутствие параллельного создания других collectors в этом stand во время tail discovery** и подтверждает это `exclusive_tail_collectors=true`. При неоднозначном set difference, неверном имени/владельце/mode, несовпадении runtime/GA/containerID/StartedAt или задержке>20s сбор завершается ошибкой. Scan ограничен4096private entries и64каталогами каждого collector kind; необъяснимое увеличение не угадывается.

Для phase и каждого собственного child сохраняются PID, host `ps lstart`, exact argv, source ref/SHA и spawn Unix+monotonic timestamps. Args содержат только известные программы, paths и pins. Перед SIGTERM проверяются тот же Popen, PID/start/argv и source SHA. Нет broad kill, process groups или сигналов в контейнер. Caffeinate получает только `-i -w OWN_PHASE_PID`; stdout/stderr children направлены в DEVNULL, их собственные evidence files сохраняются collectors/driver.

При FAIL phase пытается адресно завершить только OWN traffic/tail children и inhibitor. Grace до180s ограничен оставшимся phase deadline; hard-kill escalation отсутствует. Если identity нельзя подтвердить либо child не завершился, final audit явно требует ручной owned cleanup Root. Проверки PID ограничены3s каждая; завершение и запись аудита могут добавить краткий служебный overhead после execution deadline. Первые два Root collectors phase никогда не сигналит: при FAIL их проверка/завершение остаются Root, как и возможные оставшиеся native descendants/world services. Никакие данные/leases/сохранения не удаляются и не переинициализируются.

## Что означает завершение

Normal exit0 означает traffic0 и четыре collection finals: Docker `COLLECTED`, host `RAW_COLLECTED_REVIEW_REQUIRED`, failure=null, правильные declared windows/phase/full bindings. Это **не resource PASS и не T3 PASS**. Actual coverage, границы measured window, первые/последние numeric timestamps, restart/cleanup, нагрузка и сохранения проверяются отдельно.

Host collector резервирует10s в конце и штатно завершает собственный iostat; declared28800/1800 не равны непрерывной numeric длительности. Первый host report может быть since-boot. Появление headers/первых rows или наличие summary не доказывает полное покрытие. Docker counters округлены; host disk/CPU относятся ко всему host; PG allocated WAL уже внутри data. CPU cap,50capacity,8h stability и отсутствие утечки этим sequencer не утверждаются.

Выполнены только чтение адресных source inputs, ручной source review и создание этого пакета. Runtime, parser/fixture tests, компиляция, SQL, Docker/host probes и actual bindings не выполнялись. Требуется независимый review до использования Root.
