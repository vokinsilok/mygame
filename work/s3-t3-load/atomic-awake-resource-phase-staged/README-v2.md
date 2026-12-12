# Atomic phase v2 — direct Python.app child launch

V2 — отдельный source-only sibling. Предыдущие runner ef26f516… и manifest200d3a75… не изменены. Root сообщил actual negative FAIL: OWN_PROCESS_EXECUTABLE до Docker inspect/setup, Docker PID15388 оставался unverified при cleanup, затем оба child завершились. Это FAIL; source packet не переименовывает его в PASS. Краткое объяснение launcher→Python.app перехода пока остаётся гипотезой до отдельной проверки Root.

Единственная поведенческая замена: spawn Python children использует PYTHON_IMAGE['path'] напрямую вместо sys.executable. Это тот же закреплённый реальный Mach-O Python.app image7e88…, который проверяется по SHA; helper/source аргументы прежние. Прежние parent launcher check5029…, uid/PID/lstart/exact argv, сравнение ps executable с pinned image самого parent, source pins и SIGINT-only cleanup сохранены. Нет retries identity или расширенных вариантов executable.

Три self-filename literals теперь run_atomic_awake_phase_v2.py: exact main path и обе части c.phase_source. Все остальные байты исходника совпадают с ef26. Окна main1380/cleanup180/resources1320, cumulative clock threshold5, mandatory setup→traffic→resource-finals gates, optional thread contract и approved V10 outer478f… не изменены.

Root после source review создаёт НОВЫЙ private600 config с phase_source={absolute v2 path, actual v2 SHA} и новым filename; старый config и его atomic-awake-config-SHA256(path).once.json не переиспользуются/не удаляются. Новый V10 outer once должен по-прежнему отсутствовать; если он уже существует, runner откажет. Manifest READY/material/runtime/preflights и physical readiness связывает Root. Private bindings/actual refs в этом пакете отсутствуют.

Будущая команда Root; здесь не выполнялась:

~~~sh
/Library/Frameworks/Python.framework/Versions/3.14/bin/python3 /Users/vokinsilok/DevGame/work/s3-t3-load/atomic-awake-resource-phase-staged/run_atomic_awake_phase_v2.py "$ATOMIC_V2_CONFIG_PATH" "$ATOMIC_V2_CONFIG_SHA256"
~~~

SHA v1/source manifest и шесть внешних pinned source/executable inputs сверены. Literal counts и forward/inverse textual patches byte-exact; Python source не импортировался, не компилировался и не исполнялся. Helper/runtime/services/tests/SQL не запускались. Source review, direct-image diagnostic и actual negative v2 остаются Root; actual50/PASS не заявлены. Остальной output/ownership/cleanup contract изложен в неизменённом README.md v1.
