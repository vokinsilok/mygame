# CHAR-JOG-FRAME-FIX-001 — native JogV2 checkpoint

Режим implement/animation без делегирования. Unity character content первого сервера; backend=N/A, test server_id=v01-zone, GAME-003/§24. **Реализован и проверен автором отдельный native sample; review-pending/owner approval pending.** Это не сетевая интеграция. Sole Editor принят явно от root после release Unity presentation; теперь снова освобождён.

## Exact freeze

| Область | Файлов | SHA256 manifest |
|---|---:|---|
| Product `product-manifest.json` | 18 | `b32cc291cbffd84767e384ab4bc2aa3a2e00810061bb21e05a00453f34d5a401` |
| Source `assets-source/visual-slice/animations/owner-kolya-jog-v2/MANIFEST.json` | 5 | `8acada77b1543907a80e26522295ba9f9286e2bd52b865c51d37b3e48206faf9` |
| Tools `tool-manifest.json` | 12 | `322cf17228b72d5fe386cce026940594f17581a4afdea4a5ac5fb3e4101b9a5a` |

Новый clip `Assets/DevGame/VisualSlice/Content/ModelPorting/OwnerKolyaJogV2/Jog.anim`, pure `JogSample.prefab`, `Sample.controller`, собственные Editor/runtime scripts и паспорт. Сцена `Assets/DevGame/VisualSlice/Scenes/OwnerKolyaJogSampleV2.unity`. Prefab не содержит demo driver; он только в новой scene. Model/mesh/materials/Idle/Run — ссылки на принятые frozen assets, новых геометрии/rig/weights нет.

Показ: `front-play.mp4`, `side-play.mp4`, `motion-final.png`;489 real Play frames в play-front/side + play-recording.json. Не выдавать за видео из сетевой игры.

## Дефект, исправление и передача input

V1 helper скомпилировался у импортёра, но запретил необходимый внешний metric frame: identity raw FBX renderer height184,97/scale100/feetZ. V2 использует **точный принятый RunSample prefab TRS**, без новой rig calibration/blind twist: placement scale0,01/quat(0;0,7075998;0;0,7066135)/position(−0,000043511;0,003698885;0,035268200), вложенный Animator root local identity. Native probe height1,84972548м/renderer net scale≈1, feet поX. RIG_CONTRACT.json хранит hashes FBX/approved calibration, полный TRS и численные измерения. Никакого дополнительного ×100 или÷100 для local curves.

Build API: `DevGame.VisualSlice.JogAuthoringV2.OwnerKolyaJogAuthoringV2.Build(animator.gameObject, absoluteJogTargetsPath)`, точный helper в tools и собственной Editor области. Он требует approved frame/bind/metric axes/scale, возвращает несохранённый clip и восстанавливает local position/rotation в finally. Импортёр может взять уже проверенный Jog.anim/meta по product manifest вместо повторного authoring; binding paths относительно вложенного Animator совпадают с Run1176/1176. Полный пошаговый контракт — source IMPORT_CONTRACT.md.

Фактический Build выявил дополнительный motion reach: phase0,2857143/left/error23,47135мм (create.json). Только toe-off pitch32°→40° в конце contact/начале swing изменён по этому repro; остальные targets3,5м/с/0,7с/duty0,28 не менялись. Прежний guard8мм не ослаблен; все43 новые позы прошли. Sourcev1 и frozen failed import сохранены. Первое обращение к изменённому builder до окончания reload дало compile unavailable overload; повтор после reload успешен. Первый вызов записи на границе Play reload дал network error; последующий actual record успешен. Не считать эти ранние ответы проверкой результата.

После native Build в source дополнены только описательные rig.measuredFrame/contactAnchorIndices и asset ID v2; численные motion samples и используемые Build rig names/vertex count не менялись. Итоговый source manifest включает эти metadata.

## Проверки автора

- Unity6000.3.27f1: calibrated frame probe, compilation helper/builder/runtime, Build43poses, clip0,7с/60Hz/1176bindings/loopTime, root binding absent. Mesh/material references те же, Avatar отсутствует/Generic/isHuman=false, rootMotionOff. asset-check.json.
- Build restore delta position/angle0; после warm и cold Play restore0. Сцена сохранена clean и Play=false.
- Dense native mesh scan121поз: finite=true, loop position/angle0; minimum sole−1,79672мм, max central stance sole+0,06807мм; central forefoot worldXZ drift0,487/0,625мм; max rigid proxy vs mesh error0,000342мм. motion-validation.json. Центральная фаза0,025..0,255; остальные участки/переходы не входят в slip metric.
- Actual Play afterEndOfFrame:489кадров front/side Idle→Jog→Run→Jog→Idle;28 центральных эпизодов, max proxy worldXZ drift0,51990мм; animator/renderer visible/enabled на всех кадрах, rootMotionOff на всех, обе записи заканчиваются Idle weight1. Принятый Run также наблюдён. Реальный SMR, CPU bake не подменяет рендер. play-contact-check.json/record-ready-result.json.
- Cold reopen отдельный PID39637: сохранённая scene, actual Jog weight1/length0,7, Animator initialized, SMR64456vertices, rootMotionOff, afterEndOfFrame. cold-probe.json. Clip/scripts/scene из pre-cold snapshot неизменны. Единственное изменённое metadata — новый PASSPORT.md.meta при cold import; его итоговый GUID включён в product freeze, старые metadata не менялись.
- Source verify_source.py: exact calibration hash/metric measurements/finite/loop/8400target samples; motion delta ограничен доказанным toe-off pitch. Это дополняет native scan, не заменяет его.

Ограничения: skin rendering Auto/globalFourBones; исходные данные до8influences, GPU8 не доказан. Контакт proxy/центральные фазы не являются полной физической/биомеханической приёмкой. Визуальная естественность/одежда/руки/стопы требуют решения владельца по видео и независимой QA. Новые client/dedicated builds и сетевая игра не выполнялись; shared/gameplay/server speeds/authority не менялись. Idle/Walk/Run принятые не перезаписывались. Оружие/женский персонаж исключены из всей V0.1, новые направления не добавлены.

## Воспроизведение и release

CLI `unity command script run --file <absolute.cs> --entry <Type.Main> --project-path /Users/vokinsilok/DevGame/apps/unity/DevGame --timeout60 --json`; использованы Probe.cs/JogFrameProbe.Main, RecordJog.cs/JogRecordV2.Main, ColdProbe.cs/ColdJogProbeV2.Main. Eval snippets в work: create.cs/resume.cs/validate-motion.cs/asset-check.cs/play.cs, restore-stop.cs в tools; run_eval.py пишет только свой work. Entry sample builder `JogSampleBuilderV2.Create()` создаёт только новую сцену/clip; повторный Create после freeze запрещён существованием scene/clip. Не запускать старый Run generator.

Read-only exact hash check: `PYTHONDONTWRITEBYTECODE=1 python3 tools/v01/character-jog-v2/verify_freeze.py`. Источники/тесты/encode/source helpers включены в tool manifest;24-bitRGB/sRGB4xMSAA/Forward запись и VFR MP4 с2threads используют прежний capture protocol.

45135 защищённых прежних файлов сверены:0 изменений. Новых Assets/Packages/Settings/Builds вне разрешённого JogV2+scene0. Git в корне отсутствует, evidence SHA snapshot. Source/Editor baseline 2026-10-23T15:18:30.839418+03:00; release 2026-10-23T15:27:48.269886+03:00 (9.3мин, предварительное чтение отдельно). PID39005/39637 закрыты штатно и отсутствуют, release.json/close-warm/cold.json. Editor/sample больше не выполняются; можно вернуть sole Editor Unity integration. Root показывает exact freeze владельцу и назначает независимый QA, затем передаёт input Unity.
