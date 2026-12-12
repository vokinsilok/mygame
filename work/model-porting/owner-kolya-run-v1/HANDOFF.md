# Передача CHAR-RUN-SAMPLE-001

Статус: реализован отдельный проверяемый образец Run; review-pending, согласование владельцем ожидается. Unity visual content; backend=N/A; test server_id=v01-zone. Оружие и женский персонаж исключены из всей V0.1. Общие карточки не редактировались.

## Замороженный результат

- Product: 20 файлов, product-manifest.json SHA256 `404299aa6578786a39dfe76de120ab4cae81f6b79156ec2c1c110f46bd3fce36`.
- Source: 6 файлов, assets-source/visual-slice/animations/owner-kolya-run-v1/MANIFEST.json SHA256 `5bd18d6cfedc49938855131e4f8b63f6aa392f7a01e93c07cef4e278ad783f9e`.
- Tools: 8 файлов, tool-manifest.json SHA256 `01303012c0d3125bc2d2a3ebb6e227069d1a18bbc9fbb4e0986f206f6e69cad7`.
- Сцена `Assets/DevGame/VisualSlice/Scenes/OwnerKolyaRunSample.unity`; чистый RunSample.prefab; отдельные Run.anim/Sample.controller. Принятый Idle подключён ссылкой; Idle/Walk и исходная модель неизменны.
- Показ: front-play.mp4, side-play.mp4, motion-final.png; детали в details/. Это настоящее Play Animator/SkinnedMeshRenderer, захват после EndOfFrame, без подмены CPU-снимком.

## Проверено автором

Собственный Run 0,6 с/60 Hz/1176 bindings, тестовая скорость 6 м/с прочитана из Core SprintSpeed; код gameplay/Vitals не менялся. Собственные фазы полёта/опоры, работа таза/рук/стоп, без ускорения Walk. Переходы Idle→Run→Idle 0,22 с. 283 кадра Play, RootMotionOff и renderer активны во всех; оба видео заканчиваются Idle weight=1.

Loop position/angle delta=0; finite=true. Центральный контакт: 12 эпизодов Play, max proxy world XZ drift 0,391 мм; плотная геометрическая проверка до 0,526 мм. Это передняя опорная точка ботинка, не ankle-lock, только центральные фазы. Подошва минимум −5,79 мм, центральная опора максимум +2,32 мм. Полная биомеханическая/физическая приёмка не выполнена.

asset-validation.json подтверждает неизменность vertices/indices/normals/bindposes/weights/hierarchy/local bind, масштаб 1,8488 м. Generic без Avatar, root motion false. Исходные данные до 8 influences, настройка Auto/FourBones; GPU8 не доказан. Restore после Play даёт position/angle delta=0.

Холодное открытие отдельным Editor: cold-probe.json — Run weight=1, initialized, SMR 64456 vertices, root motion false, afterEndOfFrame. После него изменён только Editor authoring: те же значения fingerCurl читаются из JSON вместо литералов; refresh-final-authoring.json успешен, сцена clean/Play=false. Runtime/clip/scene после cold probe не изменялись.

## Воспроизведение и ограничения

Инструменты tools/v01/character-run: prepare_source.py, build_authoring_source.py; RecordRun.cs (RunRecord.Main), DetailRun.cs (RunDetails.Main), ColdProbe.cs (ColdRunProbe.Main), analyze_run.py, encode_recording.py. Native CLI: `unity command script run --file <absolute.cs> --entry <Type.Main> --project-path /Users/vokinsilok/DevGame/apps/unity/DevGame --timeout 60 --json`. Eval проверки через run_eval.py, исходники validate-motion.cs/validate-assets.cs в этой папке. Сначала открыть сохранённую сцену, затем Play; для записи требуется EndOfFrame. Код инструментов/результаты зафиксированы manifests.

В процессе исправлены выход ноги за reach до запекания (перешли от ankle target к forefoot proxy/перекату) и слишком открытые ладони; окончательные записи повторены. Старые trial-артефакты сохранены как история. Source-only подготовка предшествовала работе Assets; Assets/Editor начаты после явной передачи root и освобождения Sky. baseline фиксирует начало участка Editor 07:32:12 МСК; отдельный точный таймер предварительной source-фазы не сохранён.

Client standalone build не выполнялся; dedicated/backend/gameplay/network N/A по отсутствию изменений. Проверка в сетевой игре не выполнена. Естественность пластики и принятие визуала определяет владелец; независимый QA назначает root по этому freeze.

45090 защищённых файлов сверены SHA256: изменений 0, новых файлов вне разрешённой Assets-области 0 (integrity.json). Оригинальный FBX byte-equal. Оба собственных Editor закрыты штатно, PID 29426/30830 отсутствуют (release.json/close-*.json). Можно передавать Editor следующей задаче.
