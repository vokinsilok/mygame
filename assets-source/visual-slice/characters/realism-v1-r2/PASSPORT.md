# REALISM-CHAR-001-r2 — адресная alpha-коррекция и ограниченная проба коротких волос

22.10.2026, VIS-003; implement art/characters, backend N/A, server_id N/A. Только новая versioned поставка. Frozen r1, старые character v1/v2, product/Unity/GUI/API и соседние области не менялись. Blender 4.5.15 background CPU, CLI `-t 4`, rendering FIXED/4. Новых инструментов/пакетов/агентов нет.

## Причина и исправление глаз

Независимый QA r1: `work/visual-slice-qa/realism-char-r1/eye-alpha-results.json` и `qa-char-eye-alpha-portrait.png`. Материал source глаза использовал alpha brown_eye.png, но авторская таблица MATERIAL_BINDING r1 объявляла high-poly eye как Opaque. Это была ошибка таблицы, закрывавшая склеру/радужку. Предыдущее объяснение только роговичной оболочкой не устраняло эту причину.

В r2:

- Source eye материал имеет прямые связи одного brown_eye RGBA: RGB→Base Color, A→Alpha. Без промежуточного неподдержанного material graph.
- Повторный импорт FBX сохраняет direct texture Alpha; значение alpha 1 при linked=true не означает Opaque: оно заменяется текстурой.
- MATERIAL_BINDING явно требует **Fade**, `alpha_from_albedo=true`, `alpha_source=albedo.a`, `_Color.a=1`, TextureImporter alpha FromInput. Для Built-in Standard: `_Mode=2`, `_SrcBlend=5` (SrcAlpha), `_DstBlend=10` (OneMinusSrcAlpha), `_ZWrite=0`, `_ALPHABLEND_ON`, queue 3000. Получатель должен обработать Fade/alpha, а не молча оставить прежний Opaque.
- Cornea source/export fallback теперь прямой Principled alpha=0,025; default FBX reimport действительно сохраняет 0,025. Это отдельно от первичной ошибки eye binding. Новый Cycles preview держит cornea включённой; непрозрачной маской её не прячут.

`evidence/eye-alpha-regression.png`: один реально повторно импортированный FBX, одинаковые камера/свет/геометрия. Положительный кадр использует alpha; отрицательный меняет только eye Alpha на Opaque/1 и воспроизводит чёрные глаза. Свет ради исправления не менялся. Это авторский regression proof, не независимый QA и не Unity screenshot.

## Волосы: что реально сделано и что осталось

На той же импортной студии оценены два уже локальных CC0 core варианта: short04 и short02. Short02 оказался более объёмной оболочкой; его source/FBX/кадры сохранены в work/hair-trials, в stable import он не включён. Выбран short04 с ограниченной авторской посадкой по настоящему MPFB scalp: nearest-surface projection и нормальный offset 2,5 мм. Плотность не увеличивалась: 865 vertices / 1 050 triangles против r1 short01 2 984 / 3 678. Цвет/alpha atlas происходят из short04, выполнен умеренный brown tint и matte roughness 0,84.

**Волосяная задача художественно не закрыта.** Крупные пряди/объём уменьшены, но core atlas/поверхность остаются сплошными, тонкие пряди и естественный силуэт недостаточны; эффект шапки полностью не устранён. Новый вариант не объявляется финальной реалистичной стрижкой. Дальнейший подбор/производство волос в этот последний ограниченный refinement не расширялись.

CC0 подтверждён заголовками short04.mhclo/mhmat и официальной System Assets table. Исходные obj/mhclo/mhmat/atlas сохранены в `source-assets/hair/short04/`. Происхождение анатомии, skin, одежды и бровей прежнее MPFB/System CC0, не наш исходный скульпт; полный ledger и наш вклад — PROVENANCE.json, лицензии — licenses/. Никакого Tarkov/DayZ extraction.

## Поставка и воспроизводимость

- `REALISM-CHAR-001-r2-short04-source.blend`: editable source, morphs/анатомия/одежда r1, новый scalp-fit hair, исправленные материалы и экспортная коллекция.
- `REALISM-CHAR-001-r2-short04.fbx`: статичные шесть meshes. Rig/animation/LOD не добавлены.
- `REALISM-CHAR-001-r2-reimport-preview.blend`: **положительный** actual-FBX preview с canonical binding, packed изображениями и исходной нейтральной QA-студией.
- `reimport-default-short04.png`: реальный default import; `reimport-bound-short04-portrait.png` / `reimport-bound-upperbody.png`: импортированный FBX после таблицы binding. Это не рендер более плотной source subdivision.
- `MATERIAL_BINDING.json`, `verification.json`, PROVENANCE, HANDOFF, manifest и evidence.
- `source/prepare_r2.py`, `preview_reimport.py`, `verify_r2.py`, `pack_preview.py`: авторские выполненные scripts. Regenerate из корня DevGame с прежним BLENDER_USER_RESOURCES и portable Blender `--background -t 4 --python .../prepare_r2.py -- short04 --crop`. После freeze поверх r2 не запускать.

Source r1 читается как точный неизменяемый predecessor; воспроизводящая подготовка требует того же локального MPFB 2.0.18/System pack. Сам editable r2 .blend packed; preview открывается без addon. Все текстуры FBX self-contained внутри новой папки; нет зависимости импортной геометрии/материалов на файлы старой версии.

Метры, source +Z up/−Y forward, FBX −Z forward/+Y up, scale=1. Номинальная анатомия 1,80 м не менялась; меньшая стрижка уменьшила верхний габарит. Проверенный FBX: 6 meshes, 50 322 vertices, 99 478 triangles, Z min≈0,000811 / max≈1,80095 м. UV/finite coords/texture paths проверены. Точные source/default Alpha states — verification.json. Размещение +Z/шейдеры/alpha sorting в Unity ещё предстоит проверить.

## Статус

Frozen narrow-retest candidate. Авторская alpha-регрессия и source/export/default checks выполнены; независимый r2 QA pending. Unity rendering/игровая приёмка/owner approval не заявляются. Hair quality остаётся открытым ограничением. Source анатомии, одежда, свет, skin-детализация, женский вариант, rig и вся карта в этой фазе не расширялись. Следующий шаг — узкий независимый retest и actual Unity-показ по версии HANDOFF.
