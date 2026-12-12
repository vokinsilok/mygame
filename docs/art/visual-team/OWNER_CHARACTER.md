> Справочный материал прежнего прототипа. Ссылки на удалённые исторические проверки сняты; действующие требования — ТЗ 1.0.

# Предоставленный владельцем персонаж: owner-kolya-v1

Задача CHAR-OWNER-001, дата23.10.2026 МСК. Компонент source character art; контур/server_id N/A. Импортный пакет подготовлен; финальная Unity-интеграция и независимый QA принадлежат назначенным куратором исполнителям.

Владелец передал архив `VaranBan_KolyaGastroler.zip` и подтвердил: **«Наша/заказная модель, права есть»**. Это зафиксированное основание использования, не придуманная публичная лицензия. Оригинальные .blend/FBX/PNG сохранены неизменными.

- [HANDOFF](../../../assets-source/visual-slice/characters/owner-kolya-v1/HANDOFF.md) — вход Unity, данные и непроверенные области.
- [Паспорт](../../../assets-source/visual-slice/characters/owner-kolya-v1/ASSET_PASSPORT.md).
- [Точная таблица материалов](../../../assets-source/visual-slice/characters/owner-kolya-v1/MATERIAL_BINDING.md), [машиночитаемая версия](../../../assets-source/visual-slice/characters/owner-kolya-v1/MATERIAL_BINDING.json).
- [Скелет/клипы](../../../assets-source/visual-slice/characters/owner-kolya-v1/RIG_AND_CLIPS.md).
- [SHA оригиналов и права](../../../assets-source/visual-slice/characters/owner-kolya-v1/source_manifest.json), [снимок пакета](../../../assets-source/visual-slice/characters/owner-kolya-v1/manifest.json).
- [Проверка повторного открытия/геометрии/текстур](../../../assets-source/visual-slice/characters/owner-kolya-v1/evidence/package_validation.json).

В реальном FBX один skinned mesh:66240 vertices/92302 triangles/10 materials;71 vertex groups, max8 influences,0 clips. .blend содержит130 bones; FBX200, дополнительные70 `_end` не имеют vertex groups. Геометрия/веса/UV preview побитно совпадают с новым импортом FBX. Preview родитель scale0.01 даёт измеренный рост1.848818м; итоговый scale проверяет Unity. Одна UVMap использует Repeat за пределами0..1.

Packing установлен по реальным узлам исходника: у большинства материалов R→Roughness/G→Metallic; `fac RA` имеет обратную привязку. У SRC применён тот же R/G baseline, B/alpha не используются и их назначение неизвестно. `thr` переиспользует tor Normal/packed. Подробности переноса и проверки декодированных значений — в таблице.

Portable Blender4.5.15 LTS работал с autoexec disabled и4 CPU; source сообщает newer binary502.45. Авторский файл не пересохранялся; отдельный editable preview содержит восстановленные material graphs и28 доступных PNG. Все30 исходных SHA проверены после подготовки.

Ниже **Blender-рендеры реального FBX**, фактически просмотренные производителем. Они показывают подготовленный материал для сравнения и не заменяют кадры Unity/игровую проверку.

![owner-kolya-v1, front, Blender](../../../assets-source/visual-slice/characters/owner-kolya-v1/preview/owner-kolya-v1-front.png)

![owner-kolya-v1, three-quarter, Blender](../../../assets-source/visual-slice/characters/owner-kolya-v1/preview/owner-kolya-v1-three-quarter.png)

Независимое review/QA: pending на стороне куратора. Owner visual approval: awaiting-owner для конкретного итогового Unity-варианта. Не поставлены анимации/LOD/коллизии/женский вариант; не проверены retarget/деформация/runtime/производительность. Пакет не объявляется принятым игровым персонажем до этих относящихся проверок.
