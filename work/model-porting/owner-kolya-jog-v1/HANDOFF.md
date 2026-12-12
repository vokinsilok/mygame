# CHAR-JOG-SOURCE-001 — source checkpoint

Режим implement/source-only, профиль animation, без делегирования. Unity character content первого сервера; backend=N/A, test server_id=v01-zone, GAME-003/§24. Статус: source input подготовлен, review-pending; Unity/native/визуальный результат not-verified. Editor остаётся у Unity presentation, Editor/MCP/GUI/импорт/build не запускались; Assets/meta/settings/Packages не писались.

## Freeze

- Source: 5 файлов, `assets-source/visual-slice/animations/owner-kolya-jog-v1/MANIFEST.json` SHA256 `cfb3b575059d68734a0298ad3042658d98777f394640c14ad181cb89d29d3f08`.
- Tools: 5 файлов, `tool-manifest.json` SHA256 `d063ff31e86883269790146c60b33d80a05e724c21834393cc147416f04124fa`.
- `Jog-targets.json`: конкретные43 целевых позы; `AUTHORING.json` редактирует движение; `RIG_CONTRACT.json` фиксирует FBX/168 joints; `IMPORT_CONTRACT.md` задаёт точный API/единицы/выход/проверки.
- Helper: `tools/v01/character-jog/OwnerKolyaJogAuthoring.cs`, namespace `DevGame.VisualSlice.JogAuthoring`, static `OwnerKolyaJogAuthoring.Build(GameObject bindActor, string targetsFile)` возвращает несохранённый AnimationClip без файловых записей, восстанавливает входную bind-позу в finally. Компиляция не заявляется.

## Содержание и проверки автора

Отдельный in-place Jog: цикл0,7с/60Hz, 3,5м/с при playback rate1; stride2,45м, cadence171,43/min, опора0,196с, ход опоры0,686м, flight0,154с. Собственные hip/foot/arm targets, больший duty/меньшие подъём и размах чем Run; это не ретайм slowWalk. Solver/curve writer повторно использованы из собственного Run. Естественность параметров требует реального просмотра.

`source-check.json`:43 exported/8400 dense target samples, finite=true, exact loop=true, target sole height0..0,27м, pelvis0,80787..0,88408м, bothAir fraction0,44. Аналитическая world-XZ опора совпадает с движением3,5м/с (ошибка≈3,89e−16м); это вычислительное свойство target-кривой, **не замер реального skin/contact**. Позиционная непрерывность и скорости на границах проверены finite differences; delta скорости включает угловую компоненту и не является игровым jerk budget. Отрицательные сценарии wrong-speed/bad-duty/contact-seam/nonfinite отклонены. Фактический Core WalkSpeed прочитан, hash speed source `77891ebfb0e7e5b06ebefe5ae8f5eb70db8a89e2ad45f8fdf5b411d1e316e48a`.

Команды из корня, без сторонних зависимостей:

```text
PYTHONDONTWRITEBYTECODE=1 python3 tools/v01/character-jog/prepare_source.py
PYTHONDONTWRITEBYTECODE=1 python3 tools/v01/character-jog/check_source.py
PYTHONDONTWRITEBYTECODE=1 python3 tools/v01/character-jog/verify_freeze.py
```

196 защищённых прежних файлов source/tools/Run/Generic/OwnerKolya/speed сверены:0 изменений (baseline.json/integrity.json). Git в корне отсутствует; снимок SHA256. Новые четыре разрешённые output path до начала отсутствовали. Начало source-baseline 2026-10-23T14:48:56.046936+03:00; freeze 2026-10-23T14:52:23.026978+03:00, 3.4мин после baseline; предварительное чтение карточки/регламентов отдельно. Чужая область Unity может меняться своим владельцем; этот baseline относится к перечисленным старым character-файлам.

## Передача импортёру через куратора

В выделенное окно importer проверяет manifest и source FBX, компилирует helper в собственной разрешённой Editor области, создаёт новый instance raw Generic FBX в identity/bind, отключает Animator, вызывает Build с абсолютным Jog-targets.json. Сохраняет новый Jog.anim только в назначенный ему путь. Старые Idle/Walk/Run, controller/rig/weights/materials не перезаписывать. Не запускать старый Run generator. Контракт содержит preconditions и native checks; helper требует exact168 имён/64456 vertices, проверяет finite и аварийный reach>8мм.

Actual rig reach/skin contact/деформации/loop интерполяции/SMR и переходы ещё не проверены. Линейные локальные curves между43 позами могут давать ошибки контакта; guards и аналитические цели их не исключают. При проблеме импортёр возвращает конкретную phase/side/target/error через куратора, без ослабления guard ради passed. После импорта нужны actual Play front/side Idle→Jog→Run→Jog→Idle afterEndOfFrame, последующая QA/build/игровая проверка по влиянию и явное согласование движения владельцем. Source не содержит preview-видео и не объявляется готовым игровым ассетом.

Мужской Jog — единственный новый input; weapons/female исключены из всей V0.1, back/strafe/turn-in-place не добавлены. Gameplay/server speed/authority/network не менялись. Дальнейшее native выполнение ждёт отдельного владельца/окна; текущая задача не захватывает Editor.
