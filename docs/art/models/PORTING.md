# Портирование моделей — PersonalLockerGameV1

23.10.2026. V01-ART-LOCKER-PORT-001, Unity visual content, backend/server_id N/A. **Авторская проверка выполнена, review-pending; независимый QA и показ владельцу назначает root.** Approved source sample-v2 не означает финальное Unity approval.

Source25 MANIFEST SHA `a9c7f673bceacbabe87e5a0d8fae7ad81126b483e5a5654fa0513db787ba7081` проверен. Созданы отдельные Built-in PBR материалы, Closed/Open prefabs, один LODGroup3 и13BoxCollider в Content/ZoneV01/Props/PersonalLockerGameV1; новая scene/helper в VisualSlice/PersonalLockerGameV1. FBX/PNG совпали с frozen source. PBR поJSON: albedo sRGB, metallic/roughness/normal linear, smoothnessalpha сохранена, Repeat/noGflip. Полная packed conversion+3GPUfloat samples passed(max1.38e−8). Scale/pivot/slots/normals/collider coordinates проверены.

LOD0/1/2:30414/5940/2620tri,2mesh/8slots каждый. Выявлен и удалён вложенный автоматический importerLODGroup только в новых prefab. Пороги.5/.2/.03; при неизменном global lodBias2 auto3.4/16/40м побайтово совпал с forced0/1/2 дляClosed/Open, forced near уровни отличаются. История неудачного LOD capture сохранена, причина nestedLOD установлена.13collider PhysicsScene rays/BoxCast/OverlapSphere/contact passed;22дискретных положения двери без body пересечений. Динамика/continuous/terrain/nav/оба тела/authority/storage не приняты.

Unity6000.3.27f1/AppleM5/Metal/Built-inLinear. SourceCamera/syncshaders/MSAA4/sRGBresolve,31PNG+GIF шагов двери; cold reopen/validation и реальный native Macclient просмотр прошли. Cold кадр99.1993%pixel совпал, meanRGB≈.0139/255, точныйpixel parity не заявлен. Build universal x86_64+arm64 Succeeded/0errors/345warnings,15.37с; native runtime проверен только AppleSilicon. **Windows build/import/render/runtime и MacIntel runtime not-verified:** установлен только MacStandaloneSupport, модули не ставились. Dedicated N/A, shared gameplay/runtime не добавлялся. **Изолированные batches/setpass/framecost/VRAM not-verified**, rawобщиеUnityStats не выдаются за drawcall шкафа.

Product54 manifest SHA `6d36cf98b1fa6e6516f2f498360f8c5439fd4009d2d5b28fc54fa5a254a7c63a`; Macbuild277 SHA `9c5343447ae4732e69d8aa844e38e16ac806a666df22ec1e4478240680ead05b`.42110protected files0changes,331новых только вscope. Основной проход02:25:40–02:33:02МСК≈7мин22с, внутри30мин. **Editor/MCP/GUI освобождены:** PID96034/97470 закрыты,alive[]. Frozen, не править одновременно сQA.

[Передача и ограничения](../../../work/model-porting/personal-locker-game-v1/HANDOFF.md) · [Unity вид](../../../work/model-porting/personal-locker-game-v1/frames/overview.png) · [LOD](../../../work/model-porting/personal-locker-game-v1/lod-contact.png) · [Дверь](../../../work/model-porting/personal-locker-game-v1/door-preview.gif) · [Macclient](../../../work/model-porting/personal-locker-game-v1/client-window.png).

---

# Предыдущий пакет: OwnerKolyaRigV1

23.10.2026. ART-PIPELINE-001, OwnerKolyaRigV1. Компонент Unity visual content; backend/server_id N/A. Implement, без делегирования.

Исправлены 24 Humanoid-записи четырёх пальцев обеих рук на отдельном FBX; 52 выбранные кости существуют и уникальны, Avatar valid/human. Отдельные prefab и `OwnerKolyaRigValidation.unity`, исходные OwnerKolyaV1/source/кадры frozen. Материалы и масштаб переиспользованы; рост1.848818м. Все11707защищённых файлов без изменений, включая ProjectSettings/Packages.

Получены38PNG CPU BakeMesh-деформаций: bind, roundtrip Avatar, Humanoid fist, кисти, локти, плечи, присед; FourBones/Unlimited. Исходная Camera, sync/MSAA4/sRGB resolve, finally restore. Это настоящие Unity Camera.Render временных запечённых mesh, не GPU/runtime skin8. CPU разница Four/Unlimited до15.49мм на приседе. Устаревшие skinned-capture сохранены отдельно как невалидная история.

Открыто **RIG-OWNER-001:** исходная A-поза через Humanoid Get→Set меняется до50.11мм, особенно большой палец; отдельная калибровка reference/T-позы и finger muscle axes/limits нужна до retarget/clips. Ошибка source weights не доказана; source/mesh/weights не правились. Куратору: назначить Avatar calibration на копии; если выяснится нужда в source edits — назначить владельца соседнего слоя, frozen originals не заменять. Локомоция/игра/сборки/GPU8/IK/LOD/collisions not-verified, клипов0.

Собственные проверки выполнены Unity6000.3.27f1/Metal/Built-in Linear; просмотрены full/hand/upper сравнения и крупные ракурсы приседа/плеч/кулака. Около5мин основного прохода; задержки — старт/компиляция Editor и устранение устаревшего skin-capture. Статус **review-pending**, QA назначает куратор, движение владельцем не принято. Собственные диагностические виды показаны в текущем чате, статичное approval не распространяется на них автоматически.

Product13 manifest SHA256 `3ca5b533e6ad756ab02a6599060b8caacbda0f5e0a6271eaf18ada56628db7f3`. [Передача](../../../work/model-porting/owner-kolya-rig-v1/HANDOFF.md), [manifest](../../../work/model-porting/owner-kolya-rig-v1/product-manifest.json), [кадры](../../../work/model-porting/owner-kolya-rig-v1/contact-full.png), [кисти](../../../work/model-porting/owner-kolya-rig-v1/contact-hand.png).

**Editor/MCP/GUI освобождены:** собственный PID88789 закрыт штатно, alive=false в release.json. Пакет заморожен. Не открывать/менять проверяемую область одновременно с QA; передачу окна назначает root. Другим чатам сообщения не отправлялись.
