# OwnerKolyaRunV1 — отдельный male Run sample

CHAR-RUN-SAMPLE-001. Unity visual content, backend N/A, test server_id=v01-zone. Author sample, visual approval/review/QA pending. Оружие и женский персонаж исключены из всей V0.1 решением23.10.2026; новых соответствующих поз/клипов нет.

Тело — готовая заказная модель владельца, approved static OwnerKolya; не наш скан/скульпт. FBX byte-copy, исходные mesh/weights/hierarchy/local bind/materials сохранены. Generic direct Transform curves, не Humanoid/общий retarget. Принятые Idle/Walk source/product/evidence frozen. Новый controller ссылается на approved Idle, создаётся только Run.anim. Pure RunSample.prefab без camera/demo driver; RunSamplePreview только в новой сцене.

Текущий PrototypeAvatar:WalkSpeed3.5,SprintSpeed6м/с; Vitals разрешает/отклоняет sprint по stamina и серверным условиям. Demo target6м/с соответствует активному sprint, не имитирует Vitals/network. DiagnosticWalker.fastSpeed12 не взят как целевая скорость. Код/скорости/authority не менялись.

Новый цикл.6с/60Гц,200шагов/мин, stance1/6=.1с, forefoot travel.6м при6м/с, между опорами.2с flight; отдельная тазовая траектория/lean12°/согнутые90° локти/возврат пятки/мягкая кисть. Это не ускоренный Walk (там1.2с/30Гц/stance.62/нет фазы полёта). Собственные target-curves/keys/authoring C#; mocap/чужие motions не использованы. Gravity9.81 используется для формы траектории таза, не доказательство полной биомеханики/rigidbody dynamics.

Root motionoff. Scene-only preview2.5сIdle→3.6сRun→Idle,blend/ramp.22с,скорость6 только показа. Foot target — proxy передней подошвы, pitch/перекат учтены; отдельные sole/geometric и actualPlayXZ проверки. CPU BakeMesh — авторинг/геометрия; видео actual SMR/Animator после EndOfFrame, без подмены mesh. PreviewAuto/globalFourBones, importdata8; GPU8/standalone/performance не подтверждены.

Измеренные пределы: loopposition/angle0; finite. Геометрический minsoleYдо−5.79мм/centralmax+2.32мм между ключами; это не физический contact pass. Центральный actualPlay forefoot-proxyXZ drift≤.4мм в12эпизодах. Восстановление bind послеstopdelta0. Подробности/точные версии/ограничения: work/model-porting/owner-kolya-run-v1/HANDOFF.md. Показ/независимый QA выполняет root послеfreeze. Отдельные движения/terrain/игровые переходы скоростей/сетевой аватар не приняты.
