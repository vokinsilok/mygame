# Atomic awake/resource phase — исходный пакет

Runner связывает только ресурсы и один traffic50/600 на уже seeded t3-load-meshy-r1. Подготовка world, normal return и typed/durable audit остаются отдельными действиями Root. Этот пакет не запускался: review, private bindings и actual evidence ещё нужны.

Caffeinate запускается рано с ровно -i -w ownPhasePID, внутри try/finally и до mkdir/collectors. Проверяются собственные uid/PID/lstart, точные аргументы и source SHA. Для macOS Framework отдельно закреплены реальные launcher python3.14 и Python.app image; ps executable каждого Python child обязан совпасть с наблюдаемым pinned executable самого runner. Разные launcher/app-image не сравниваются как один файл. env/log contents не читаются; ps argv применяется для точного сравнения; в private evidence сохраняются только ожидаемые аргументы и подтверждённая identity.

До traffic обязательны новый binding Docker, новый binding host, первые полные JSONL строки metrics.jsonl и host-iostat.jsonl, живые оба collector и отсутствие summary.json. Перед Popen traffic gate повторяется. Любая setup ошибка исключает traffic. Во время traffic FAILED final либо неверный exit collector завершают phase ошибкой; exit0 traffic недостаточен: обязательны exit0 и естественные finals COLLECTED / RAW_COLLECTED_REVIEW_REQUIRED обоих ресурсов. Их source и окна не изменены: Docker/host объявляют 1320; штатный host tail reserve остаётся прежним. Финальный resource profile verdict проверяется отдельно, ATOMIC_PHASE_COMPLETE_REVIEW_REQUIRED не означает T3/PASS.

От начала runner: main 1380 секунд по wall и monotonic, затем cleanup максимум180 по обеим шкалам, общий1560. При ранней ошибке cleanup также не превышает собственные180. Cumulative wall↔monotonic расхождение более5 секунд, уменьшение monotonic и конечный выход за границы дают FAIL; anchors не сбрасываются. Эти проверки действуют и в cleanup. -i исключает idle sleep лишь пока own phase жив, но не отменяет принудительный sleep/закрытие крышки. После возобновления clock audit обнаруживает пропуск; физическая готовность остаётся отдельным условием Root.

Все Popen сразу попадают в tracking до identity. Cleanup отправляет только SIGINT после повторной проверки PID/lstart/uid/exact argv/source; никаких process groups, SIGTERM/KILL или escalation. None identity означает запрет сигнала и manual_root_cleanup с PID. Inhibitor убирается последним, его ожидание ограничено5 секундами внутри общего cleanup; -w ownPhasePID снимает assertion после выхода phase и при непроверенной identity. Ошибки mkdir/initial identity также идут через finally; когда output ещё не создан, итоговый console JSON содержит безопасные оставшиеся owned PID. Контроль исходников подтверждает файлы на диске, не hash памяти процесса.

Thread observer необязателен: thread_source/thread_binding либо оба null, либо approved source cd2d… и pinned private binding seconds1320 на тот же runtime. Его exit/failure — diagnostic. Если он ещё работает после required finals, runner делает обычный audited SIGINT и помечает partial; это не полное thread observation. Живой child без подтверждённой identity остаётся safety failure с ручной проверкой Root.

Root создаёт новый private600 config в private700 того же stand. Обязательные поля:

- purpose = ROOT_ONE_AWAKE50_ATOMIC_RESOURCES_V1; source_review_accepted = true только после принятого source review.
- phase_source = точный absolute path/SHA run_atomic_awake_phase.py этого пакета.
- outer = approved V10 outer478f…; manifest = новый explicit READY V10 manifest с wrapper478f… и новым V10 once; старый failed V9 once не используется.
- material_binding = новый pinned private material binding; его runtime = explicit pinned stand runtime. Baseline, preflights и actual refs Root связывает в нём как раньше.
- docker_source / host_source = approved 70b4… / 462d…; host_binding_template = pinned private template с seconds1320, phase awake, purpose devgame-s3-canonical40-host-resource-v1 и тем же runtime. Runner заменяет только docker_observer_binding на собственный новый binding, сохраняет новый host-binding600 и исходник не меняет.
- seconds = 1320; host_binding_purpose = devgame-s3-canonical40-host-resource-v1; game_assembly_sha256 = actual frozen40 GA.
- thread_source / thread_binding = оба null либо approved source и explicit pinned private binding.

Config path используется один раз: runner создаёт отдельный exclusive atomic-awake-config-SHA256(path).once.json даже если setup позднее FAIL. Для повторной попытки требуется новый config filename; этот marker и outer V10 once не удаляются. Runner также проверяет exact V10 once literal в pinned outer и отсутствие started.once до setup и непосредственно перед traffic. Старые profiles/helpers/C#/SDK/builds/once не изменены.

После review Root может вызвать только явно проверенные новые path и SHA; здесь команда не выполнялась:

~~~sh
/Library/Frameworks/Python.framework/Versions/3.14/bin/python3 /Users/vokinsilok/DevGame/work/s3-t3-load/atomic-awake-resource-phase-staged/run_atomic_awake_phase.py "$ATOMIC_CONFIG_PATH" "$ATOMIC_CONFIG_SHA256"
~~~

Output: новый private700 atomic-awake-UUID, phase-owned.json/setup-complete.json/summary.json и owned identity records600. Summary хранит оба elapsed, максимальное наблюдённое расхождение часов, required output paths, child exits и manual PID; game50_or_T3_PASS всегда false. При отсутствии output итог остаётся в console JSON. Private runtime/bindings в этом source packet отсутствуют.

Статически проверены SHA pinned source inputs, обе Python executable files, fixed literals, порядок setup→traffic→finals и прямой/обратный textual patch byte-exact. Python source не импортировался, не компилировался и не исполнялся; collectors/services/tests/SQL/runtime не запускались. Root draft сохранён byte-for-byte, source.patch/inverse.patch и inverse.json дают проверяемый откат только этого файла.
