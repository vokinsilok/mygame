# OwnerKolyaCalibrationV1 — не принятая диагностическая копия

CHAR-RIG-CALIBRATION-001, Unity visual content, backend/server_id N/A. **Критерий нейтрального roundtrip не пройден. Этот пакет нельзя интегрировать как исправленный rig.**

Источник — готовая заказная модель владельца, не скан/скульпт агентной команды. Права и атрибуция по CHAR-OWNER-001, source44/Unity144/rig-v1 остаются замороженными. FBX — побайтовая копия rig-v1. Проверено равенство mesh vertices/triangles/normals/bindposes/weights и исходной transform hierarchy/local poses; mesh/веса/кости не редактировались.

Изменена только HumanDescription.skeleton reference-поза новой копии и корректное имя её корневого reference-элемента/parent links. Mapping01/02/03 сохранён; все human muscles/стандартные limits активны, twist-политика .5 восстановлена. ReferencePose.json — редактируемый отчёт конфигурации, importer.meta — каноническая Unity-конфигурация. Helper привязан к6000.3.27f1 и штатному внутреннему Editor AvatarSetupTool, runtime зависимости от него нет.

Unity IsPoseValid reference: false→true, GetPoseError680.0018→0. Это исправляет reference directions восьми конечных phalanx03 (~84–95°), но **не деформацию нейтрального положения**. CPU FourBones BakeMesh A-pose Get→Set: max50.111→51.648мм, RMS9.314→9.557мм. Trial twist1 ухудшил до74.032мм; отклонён, сохранён только в work evidence. Большой палец по-прежнему меняет положение; новые distal directions дают дополнительную нежелательную деформацию пальцев. Native validator недостаточен как критерий готовности.

Максимум исходного drift находится в области левого колена, а не кисти. В unmapped метакарпальных костях тоже меняются local rotations при Humanoid Get→Set. Эти наблюдения требуют отдельного анализа reference axes/auxiliary chain и Humanoid reconstruction; необходимость source mesh/weight/skeleton edits не доказана. Не заменять это состояние обещанием готового retarget.

Минимальный HumanPose source rig-v1 Avatar→target Calibration Avatar на трёх fixture-позах кисти/локтей/сгиба ног выполнен, 95muscles finite, readback error≤1.83e−6. Это проверка API/данных на той же модели с разной Avatar-конфигурацией, не независимое тело/внешний motion clip и не качественная приёмка анимации. Fixture crouch неестественен: подбор контакта/IK/переходов не выполнен.

10PNG получены actual SkinnedMeshRenderer Camera.Render после Editor update, не подменены CPU MeshRenderer снимками. SourceCamera/sync shaders/Forward/MSAA4/sRGBresolve. Политика Auto/globalFourBones; GPU8/runtime/Play/builds/performance not-verified. CPU BakeMesh используется только для численных метрик и приведения minY диагностической позы к полу; клипов0. Сохранённая сцена/префаб — исходная bind A-pose с выключенным Animator, материалы и освещение переиспользованы без изменения.

Доказательства и запрос куратору: work/model-porting/owner-kolya-calibration-v1/HANDOFF.md; docs/art/visual-team/OWNER_KOLYA_CALIBRATION.md. Независимый review/QA ожидаются, владелец не принимал это движение.
