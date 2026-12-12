# Передача head/hands v1 — source

02.11.2026. Исходники готовы в изолированном PreviewProject; Editor/Blender/compile/build/test/services этим исполнителем не запускались. Основные входные geometry/PBR и итоговый config принадлежат Main и арт-исполнителям. Это ещё не импортированная поставка и не проверка в игре.

Изменён только `Assets/DevGame/S2/Content/Runtime/S2AvatarCosmetics.cs`: resource prefab с валидным `TexturedAvatarHead` замещает старый face/headgear, направление фиксируется до удаления face; новый head монтируется на jnt_head с противомасштабом и прежними Face[8]. Процедурные head/hair остаются только fallback. Tone0 сохраняет исходный albedo. HairCovered переключает новый scalp на базовую форму.

Новые исходники и метаданные (все пути относительно PreviewProject):

- `Assets/DevGame/S2/Content/Runtime/TexturedAvatarHead.cs` и `.meta`.
- `Assets/DevGame/S1/Editor/S3HeadHandsV1Builder.cs` и `.meta`.
- `Assets/DevGame/S1/Editor/S3HeadHandsV1Preview.cs` и `.meta`.
- `Assets/DevGame/S3/Content/HeadsHandsV1.meta`.
- `Assets/DevGame/S3/Content/HeadsHandsV1/HeadHandsPbr.shader` и `.meta`.

Полный точный список/хеши/переносимые source-копии: `SOURCE_PATCH_MANIFEST.json` и `source/`. Старая версия единственного изменённого файла: `preimages/`; узкий diff — `S2AvatarCosmetics.patch`. `PREIMAGES.json` сохраняет исходную сверку. Все проверенные защищённые файлы unchanged: active apps runtime, isolated S2UsePresentation/S2PresentationController, S2AvatarCosmetics.meta, GraphicsSettings. Main отдельно синхронизировал canonical scene/player/renderclone: `canonical-sync.json`; эта работа их не меняла.

Вызовы координатором: `S3HeadHandsV1Builder.Run` и после него `S3HeadHandsV1Builder.Review`, с `-headHandsConfig /abs/config.json`. JSON и выходы описаны в `CONFIG.md`. Builder не собирает игру: импортирует FBX/PBR, создаёт 3×8 head meshes, L/R по3LOD, resource и пять новых held, назначает пять основных и семь medicine overrides в новой производной сцене. Старые hand renderer/LOD полностью отключены, прежние motion anchors/предмет/таймеры/fallback/Rifle не переписываются. `IMPORT_RECEIPT.json` содержит source/generated hashes, метры/число вершин/треугольников/material slots и anchor TRS.

Review создаёт несохранённую примерку реальных prefab, 13 отдельных кадров/contact sheet + bounds/errors. Не запускался; компиляция Unity API/шейдера, реальная импортная ориентация/масштаб, UV/PBR/cap, рука/предмет на всех фазах, посадка шлема, удалённый avatar/preview/corpse, LOD-переходы и итоговая игра пока не проверены. Следующий шаг Main: заполнить config по фактическим SHA, Run, Review, подогнать позы/цвета, затем обычная сборка и игровой показ.

Follow-up source: albedo/normal до4k, roughness до2k, mask4k linear/uncompressed; последние LOD-пороги 0 разрешены и стоят по умолчанию. Review клонирует только geometry и не создаёт `S2AvatarCosmetics` Mono, поэтому его runtime `OnDestroy` в cleanup не вызывается. Editor по-прежнему не запускался.


Узкий follow-up после первого Main Run/Review: optional `reflectX` для коррекции FBX chirality; import receipt хранит correction/determinants/bounds/submesh triangle counts. Optional `helmetFit` создаёт новый identity-wrapper `FittedHelmet.prefab` и меняет только Helmet reference новой производной сцены; оригинал/.meta защищены, runtime attachment/статистика прежние. Review отдельно пишет реальные helmet bounds. Для этой головы config order `[cap, skin]`; Main исправляет свой итоговый config. Preimages последних двух Editor files — `preimages-chirality-helmetfit/`, SHA — `PREIMAGES_CHIRALITY_HELMETFIT.json`, diff — `CHIRALITY_HELMETFIT.patch`. Manifest/source/example обновлены. Этот follow-up ещё не компилировался и не запускался в Editor.
