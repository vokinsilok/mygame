# JogV2: подтверждённый frame и импорт

CHAR-JOG-FRAME-FIX-001. Unity content, backend=N/A, test server_id=v01-zone. V1/frozen failed import неизменны. V2 проверен в Unity6000.3.27f1 автором; независимый QA/owner approval ожидаются.

## Исправление контракта

Raw identity FBX не является metric frame: rendererScale≈100, feet поZ, renderer height184,97. Для authoring применять **точный принятый** RunSample.prefab wrapper, закреплённый hash в RIG_CONTRACT.json. Placement world position=(-0.000043511;0.003698885;0.035268200), quaternion=(0;0.7075998;0;0.7066135), scale=(0.01;0.01;0.01). Вложенный Animator actor local position0/rotation identity/scale1. Полные float значения и measured frame в RIG_CONTRACT.json/frame-probe.json. Это прежняя калибровка, не новый rig/twist/normalization.

Порядок: approved placement T*R*S → неизменённый FBX/Animator hierarchy. Renderer net lossyScale≈1, renderer bounds height1,84972548м; hipsY0,9151859м, left/right feet X−0,2050633/+0,2046664м. Bounds консервативны; геометрический рост старой модели1,84881783м. Дополнительный scale после BakeMesh не добавлять; world geometry получалась прежним проверенным протоколом skin.BakeMesh(mesh)→skin.transform.TransformPoint(vertex) при этом renderer scale≈1. V1 identity и double-scale диагностика не применяются.

## Рекомендуемый потребителю путь

Уже проверенный клип `Assets/DevGame/VisualSlice/Content/ModelPorting/OwnerKolyaJogV2/Jog.anim` и его meta берутся по product-manifest.json из HANDOFF. Использовать совместимый calibrated actor/Animator-root протокол. 1176 path/property bindings точно совпали с принятым Run; root placement не анимируется клипом. Model/mesh/material references прежние. Сохранён чистый JogSample.prefab без preview driver. Не копировать driver в сетевого персонажа.

Для повторного authoring: выделенное окно Unity и новый instance approved RunSample.prefab в исходном world TRS, Animator disabled, bind-поза всех костей из raw Run FBX. Скомпилировать `tools/v01/character-jog-v2/OwnerKolyaJogAuthoringV2.cs` в разрешённой Editor области. Вызвать `DevGame.VisualSlice.JogAuthoringV2.OwnerKolyaJogAuthoringV2.Build(animator.gameObject, absoluteJogTargetsPath)`.

Build проверяет exact approved placement/actor TRS, metric renderer height/scale, lateral feet/hips, raw local bind, joint names/vertex count/finite; не сбрасывает TRS в identity. Возвращает несохранённый AnimationClip; AssetDatabase/CreateAsset выполняет отдельный sample builder только в своей новой области. В finally возвращает localPosition/localRotation. Guard reach8мм и nonfinite не ослаблены. Сборка sample сохранила restore position/angle delta0. SaveAsPrefab/сцена/контроллер — отдельный JogSampleBuilderV2, API и команды в HANDOFF.

## Motion и единицы

AUTHORING.json/Jog-targets.json: те же3,5м/с, цикл0,7с,60Hz,43samples, duty0,28, world targets в метрах/Y-up/Z-forward/X-right. `pelvis.x` относителен bind hipsX, pelvis.y от пола; foot z относителен bind hipsZ, height=minimum sole, pitch° around worldX от bind foot. Left X отрицательный; right phase=p+0,5. Local channels сохраняют исходные единицы и Transform paths FBX; не делить их дополнительно на100. In-place/rootMotionOff, скорость gameplay не меняется.

Единственная motion-коррекция после доказанного native дефекта: toe-off pitch32°→40° в конце contact/начале swing. При32° reach на phase0,2857143 left был23,47135мм; с40° все43 позы прошли guard8мм. Остальные цели не менялись. Это не признание V1 неудачной frame-проверки достаточным доказательством достижимости поз.

## Проверки и ограничения

Actual Play записал489 кадров front/side Idle→Jog→Run→Jog→Idle afterEndOfFrame, настоящий Animator/SMR. Центральный forefoot proxy XZ drift≤0,520мм в28 эпизодах; плотный геометрический clip scan121поз отдельно. Переходы/весь подошвенный контакт не покрываются одной proxy-метрикой. Нет GPU8 утверждения: Auto/FourBones. Общий retarget/Humanoid, женское тело/оружие, back/strafe/turn не входят в объём.

Сетевая интеграция/новые client/dedicated builds не выполнялись этим sample. Визуал показывает куратор, согласование владельца и независимый QA не заменяются метриками. Статусы и точные hashes — HANDOFF.
