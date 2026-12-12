# OwnerKolyaGenericV1 — изолированный male animation sample

CHAR-GENERIC-SAMPLE-001, Unity visual content, backend/server_id N/A. Author checks выполнены; visual approval и независимый review/QA ожидаются. Не общая замена сетевого аватара и не закрытие Humanoid RIG-OWNER-001.

Статическая модель/материалы — готовая модель владельца, принятый OwnerKolyaV1. Отдельный FBX byte-copy, Generic, прежние200bone hierarchy/130skin bones,92302tri,64456Unityvertices,max8data influences. Исходные mesh/weights/skeleton topology и local bind transforms равны source; материалы/освещение переиспользованы. Bind height1.848818м,source placement scale/оси сохранены.

Два authored неlegacy loop clips: Idle4с и Walk1.2с,30Гц,1176Transform bindings каждый; source keys и код в assets-source/visual-slice/animations/owner-kolya-generic-v1. Generic Animator без Avatar asset/Humanoid, direct Transform curves; его реальная работа проверена в Play. applyRootMotionfalse. Pure actor prefab GenericSample.prefab содержит Animator/controller; scene-only GenericSamplePreview держит camera/visual translation, prefab не содержит внешнего camera reference.

Sample controller: Idle→Walk→Idle, boolWalk,blend.22с. Preview3сidle/6сwalk/idle, движение по+Z с плавным ramp.22с, visualSpeed.6451613м/с только для показа; gameplay speed не менялась. Пол/контактные полосы отдельной сцены, без физического terrain/коллизий. Оба клипа возвращаются к одинаковому первому/последнему ключу.

Запись: actual Editor Play/Animator/SkinnedMeshRenderer, sourceCamera/syncshaders/Forward/MSAA4/sRGBresolve, raw170PNG→двеMP4 с recorded time intervals. Не CPU mesh snapshot/HumanPose fixture. Skin Auto/globalFourBones; GPU8/standalone native runtime/performance не подтверждены. CPU BakeMesh использовался только при авторинге/численных проверках геометрической опоры.

Проверены loop seam, finite pose/mesh, направление переноса таза к опорной ноге, flat-ground foot contact, clip changes и восстановление исходных local transforms после остановки (delta0). Реальные final numerical limits, версия/manifests и видео — work/model-porting/owner-kolya-generic-v1/HANDOFF.md. Небольшие submillimetre sole penetration/interpolation ошибки измерены, не скрыты.

Ограничения: первый медленный мужской цикл, субъективная естественность ещё не принята владельцем. Terrain/slopes/steps, feminine body, modules/weapon grip, starts/stops/turning locomotion, сеть/authority, Windows/MacIntel/dedicated builds,1k load/VRAM/CPU budget не проверены. CMU bytes/чужие proprietary motions не использованы. Нельзя объявлять весь animation pipeline/gameplay готовым по этому sample.
