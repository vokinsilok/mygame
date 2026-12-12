# ART-MESHY-REPLACE — голова, руки и показ S3

03.11.2026. Прямое поручение владельца «правь это» касается временной головы персонажа и части рук от первого лица. **Голова и новые FP-руки проверены в реальном Mac37; Main дал scoped art visual GO. Root подтвердил сохранность37UID/балансов/патронов/XP. S3/T3 целиком HOLD до нагрузок, владельцем не принят.** Gameplay, сохранения и прежние механики этим поручением не меняем.

## Сейчас

Root применил и проверил в Mac37 [delivery-v4-lower-neck-fit](../../work/meshy-integration/head-hands-v1/delivery-v4-lower-neck-fit/HANDOFF.md), PROMOTION `7b898d36…`:2existingfiles/5247B. Shader сужает только добавленное нижнее окончание шеи внутрь воротника; нижний cap получает то же преобразование. Положение лица/головы/волос/шлема, исходные meshassets, FP/sharedFPshader, C#/physics/scene/save не меняются. Base587 exact,585прочих inputs unchanged, union остаётся587. Main processes0, тяжёлое окно у Root. [Итоговый игровой показ Mac37](../../work/meshy-integration/evidence/Mac37-head-hands-final/RESULT.json):3неизменённых actualMetalPNG/54.264s/2clean/restore, нижнийсрезустранён. QA10 установлен штатно, full311+marker/signature/ready проверены: [установка](../../work/s3-t3-launcher/qa10-head-final-staged/installed-proof.json), [запуск Mac37](../../work/s3-t3-launcher/qa10-head-final-staged/owner-route/README.md).

Факт active/build/runtime/сохранений/исполнителей — только [CURRENT](../../CURRENT.md). Main-art resume — [CHECKPOINT](../../work/meshy-integration/CHECKPOINT.json). Не применять исторические guard47=18UID/10000: после обычных старых покупок у47=20UID/9720;48=17UID/9985.49неboot. Все данные/UID/балансы/FAIL/once markers сохраняются. Main не запускает Editor/Blender/native/CUA без нового handoff.

## Что заменено

Meshy base_male: настоящая PBR-голова/шея,3LOD, прежний jnt_head/skeleton130,8форм лица/8оттенков/16индексов волос. Meshy fp_arms: L/R руки в перчатках/3LOD, правая baked-grip, новые представления Food/Water/Bandage/RepairKit/Medkit и7medicinealiases. Старые RifleFP не менялись. Optional arm-follow flags по умолчанию false, только новые held следуют прежнему движению предмета; таймеры/RPC/NV/ID/saveformats прежние.

Новых Meshy jobs/расходов не было. Локальные авторские sources/Blender/FBX/GLB/текстуры/лицензии сохранены. Бюджет и jobs — только [Meshy STATUS](../../work/meshy/STATUS.json).

## Проверено и не проверено

- Mac34:10actualMetalPNG/2clients/NoUse/NoSave, новые4owned held просмотрены Main; original slots восстановлены,37UID/items/Origin/floatbits/балансы/патроны/XP сохранены. Найден и затем исправлен зазор шеи.
- Mac35:зазор закрыт; actualfront выявил полосы освещения новой боковины. Адресно исправлены отдельным headshader. SharedFPshader не затронут.
- Mac36:Main лично просмотрел5actualPNG:frontbare/fronthelmet/sidehelmet/sidebare/MedkitFP. Материал/front/helmet/FP нормальные, но широкий lowercap виден позади воротника в side. Это исправлено v4 и проверено в actual Mac37 side/combinedphoto.
- Mac37:3actualMetalPNG/2clean/restore/54.264s, Main лично просмотрел bare/helmet side иMedkitFP; широкоеокончаниешеиустранено. Rootguard78de82 подтверждаетall37UID/балансы/патроны/XP, scopedartGO.
- Final v4 Unity compile/MetalEditorReview exit0,13PNG/errors0, Main4headangles просмотрел: [074856-080](../../work/meshy-integration/head-hands-v1/integration/editor-review-20261103-074856-080/REVIEW.json). Editor bindpose/blackcoat не доказывает runtimecamo/collarfit.

Ограничения:1male source head; female не интегрирована. Hair16 —8вариаций одного scalp×2цвета, не16авторских стрижек. Baked fingers без runtime finger rig. RepairKit native пока не проверен: допустима одна обычная NPC-покупка existingQAне47/48/49 с сохранением debit/newUID, без refund/reset/grant; не задерживает основной показ. Не все32предмета заменены. Windowsruntime исключён владельцем, compilation не равна runtimePASS.

## Пакеты и доказательства

- [v1](../../work/meshy-integration/head-hands-v1/delivery-v1/HANDOFF.md):125files, настоящие голова/руки/helmetfit/runtimevisualflags.
- [v2](../../work/meshy-integration/head-hands-v1/delivery-v2-neck/HANDOFF.md):27files, новая нижняя шея; старые face/skull/UV/R/pivot exact.
- [v3](../../work/meshy-integration/head-hands-v1/delivery-v3-neck-material/HANDOFF.md):3files, исправление lowerneck shading; отдельныйheadshader, FPcarry.
- [v4](../../work/meshy-integration/head-hands-v1/delivery-v4-lower-neck-fit/HANDOFF.md):2files, inward lower-taper; текущая поставка, nativepending.
- [Mac34](../../work/s3-t3-head-hands-staged/evidence/Mac34-addressed-v1/INDEX.json), [Mac36 raw case](../../work/s3-t3-head-hands-staged/neck-v3-material/runs/head-neck-two-b53a2686b7404f5d8576acc44d6123d9/summary.json). Все прежние FAIL и частичные кадры остаются историческими.

Старые квалифицированные части не повторять без нового finding: [13семейств Meshy](../../tools/art-sample/meshy-import/unity-s3b/HANDOFF.json), [Mac32](../../work/meshy-integration/evidence/Mac32-S3B-final/RESULT.json), [ordinaryGUI33](../../work/s3-t3-launcher/qa9-remote-equipment/ordinary-GUI-r2-bootstrap30/summary-scoped.json), [единый T3 review](../slices/S3/T3-REVIEW.md). Старый launcher33 показ не выдавать за новые модели.

Следующий шаг: Root RepairKitONEbuy46 иоставшиесяT3нагрузки. QA10package/install/launcherroute37 готовы. Art37 actual/native/durable проверены scoped; Main новыхproductionзадачнеоткрывает. Внешний framer1..2.2m при читаемом кадре разрешён; performance/data guards прежние. После visualGO — оставшиеся T3 нагрузки, без нового широкого suite. Полный показ требует версии, actualкадров и воспроизводимого launcherroute.
