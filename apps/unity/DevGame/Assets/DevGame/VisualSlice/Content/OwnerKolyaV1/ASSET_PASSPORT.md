# Паспорт owner-kolya-v1

| Поле | Значение |
|---|---|
| ID / версия | owner-kolya-v1 /1 |
| Назначение | Подготовка предоставленного готового персонажа к отдельному Unity-импорту |
| Компонент / контур / server_id | source character art / N/A / N/A |
| Источник | Владелец, `VaranBan_KolyaGastroler.zip`; SHA256 в `source_manifest.json` |
| Права | Подтверждение владельца23.10.2026 МСК: «Наша/заказная модель, права есть»; публичная лицензия не заявлена |
| Автор | Из предоставленных данных не установлен; имена путей не принимаются за юридическое авторство |
| Редактируемый оригинал | `source/VaranBan_KolyaGastroler/KolaGastroler.blend`, immutable |
| Экспорт оригинала | `source/VaranBan_KolyaGastroler/KolaGastroler.fbx`, immutable |
| Просмотр | `preview/owner-kolya-v1-fbx-preview.blend`, отдельная сцена реального FBX с восстановленными material graphs |
| Единицы / масштаб | Source scene METERS/1, mesh height184.881858; preview-only root scale0.01; целевой рост1.8488186м проверяет Unity |
| Pivot / оси | Root(0,0,0), Z-up в Blender; лицо+X; Unity axis conversion ещё не проверена |
| Геометрия | 66240 vertices,92302 triangles,1 skinned mesh |
| UV / материалы | 1 UVMap с Repeat,10 slots; `MATERIAL_BINDING.json` |
| Текстуры | 28 PNG RGBA8;21×2k,6×4k,1×1k; source hash manifest |
| Rig | Source130 bones / FBX200,71 weighted groups,max8 influences; `RIG_AND_CLIPS.md` |
| Сокеты | Исходные socket/helper bones присутствуют; runtime-контракт не утверждён |
| Анимации | Не поставлены:0 actions/clips |
| LOD / коллизии | Отдельных LOD/коллизионных моделей не поставлено; не созданы в этой задаче |
| Одежда / совместимость | Один готовый одетый персонаж; модульная смена/женский вариант не поставлены и не проверены |
| Prefab / Unity | В области отдельного Unity-владельца; здесь not-verified |
| Зависимости | PNG в архиве, portable Blender4.5.15 для просмотра; игровые packages не менялись |
| Совместимость Blender | Проверен portable4.5.15 LTS; исходник сообщает newer binary502.45. Возможна потеря неподдерживаемых данных только в отдельном preview; оригинал не пересохранён |
| Изменения оригинала | Нет; paths исправлены только в отдельном preview |
| Приёмка | Source audit passed; independent review pending; Unity/игра и owner visual approval pending |

Точный handoff, ограничения версии Blender, память и будущие проверки — `HANDOFF.md`. Проверка в игре, deformation/animation/LOD/одежда/оружие/транспорт не заменяются статичным рендером.
