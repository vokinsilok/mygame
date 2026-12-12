# CHAR-GENERIC-SAMPLE-001 — male sample, ожидает оценки

23.10.2026. Unity visual content, backend/server_id N/A. Author checks выполнены, **review-pending / owner visual approval pending**. Не интегрирован в gameplay; Humanoid RIG-OWNER-001 не закрывает.

Отдельная Generic-копия принятой модели с неизменной иерархией/весами. Два настоящих editable Unity clips: Idle4сек, Walk1.2сек,30Гц, root motionoff. Собственные curves/authoring keys/C#, CMU motion bytes не получены и не использованы. Это не новая процедурная модель и не HumanPose fixture. Pure actor prefab и отдельная сцена/scene-only preview с visualSpeed.6451613м/с, не gameplay speed.

Проверены actual Animator/SkinnedMeshRenderer **Editor Play**, Idle→Walk→Idle/blend, исходный bind restore delta0. Оба loop seam delta0.52offline и102Play проверок переноса таза к опорной ноге passed.20Play episodes: max ankle world drift.485мм в центральной flat stance; CPU sampled sole min−.329мм,max+.197мм. Это flat-ground geometry, не physical terrain/IK pass. Mesh/weights/normals/bindposes/hierarchy/localbind равны source; bindheight1.848818м. Import8data/previewAutoFourBones; GPU8/runtime/performance не подтверждены.

Исправлены излишне присевшая первая версия, неверный знак sway, маленький floor; preview плавно разгоняется/останавливается. Final170rawframes→две фактические MP4 по7.12сек. Предыдущие trial/pre-* остаются историей, не final. Субъективная естественность движения и стиль ещё не приняты владельцем. Другие тела/terrain/grip/полный locomotion/сеть/standalone targets/нагрузка остаются непроверенными; полные backend/builds к этому Editor art sample не запускались.

**Показ root:** [спереди](../../../work/model-porting/owner-kolya-generic-v1/front-play.mp4), [сбоку](../../../work/model-porting/owner-kolya-generic-v1/side-play.mp4), [фазы](../../../work/model-porting/owner-kolya-generic-v1/motion-final.png), [кисть](../../../work/model-porting/owner-kolya-generic-v1/details/idle-hand.png), [стопы](../../../work/model-porting/owner-kolya-generic-v1/details/walk-feet.png). Root назначает независимый QA и получает visual решение до расширения набора.

Product21 manifest SHA `decdcb21c05a8b0e8089f30ba3a26dd944b0d1d5333e87e90c6031b3a147739e`; source7 SHA `e60e8ef137df4891540d3de8df0638c088c437f0c29d1c56037186fee9d2e272`.45034protected files0changes,unexpected[].05:56:04–06:23:48МСК≈27мин44с. **PID21456 штатно закрыт, Editor/MCP/GUI освобождены, продукт/source frozen.**

[Передача/проверки/воспроизведение](../../../work/model-porting/owner-kolya-generic-v1/HANDOFF.md) · [Unity manifest](../../../work/model-porting/owner-kolya-generic-v1/product-manifest.json) · [редактируемые источники](../../../assets-source/visual-slice/animations/owner-kolya-generic-v1/SOURCE.md).
