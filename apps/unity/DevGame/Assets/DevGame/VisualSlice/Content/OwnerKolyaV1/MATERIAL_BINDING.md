# Привязка материалов owner-kolya-v1

Версия 1, CHAR-OWNER-001. Фактический граф `KolaGastroler.blend` восстановлен для исходного FBX; это baseline для Unity. Имена RMA/RA/SRC не интерпретировались по соглашениям. Машиночитаемый контракт: `MATERIAL_BINDING.json`; исходные узлы/связи: `evidence/source_blend_inventory.json`.

| FBX slot | Material | Base Color (sRGB) | Tangent Normal (Non-Color) | Packed (Non-Color) | Roughness | Metallic |
|---|---|---|---|---|---|---|
| 0 | `MI_tor_ban_01_a_01` | `T_tor_ban_01_a_D.png` | `T_tor_ban_01_a_N.png` | `T_tor_ban_01_a_RMA.png` | R | G |
| 1 | `MI_thr_01_a` | `T_thr_01_D.png` | `T_tor_ban_01_a_N.png` | `T_tor_ban_01_a_RMA.png` | R | G |
| 2 | `MI_leg_sel_01_a_01` | `T_leg_sel_01_a_D.png` | `T_leg_sel_01_a_N.png` | `T_leg_sel_01_a_RMA.png` | R | G |
| 3 | `MI_sho_sel_02_a` | `T_sho_sel_02_a_D.png` | `T_sho_sel_02_a_N.png` | `T_sho_sel_02_a_RMA.png` | R | G |
| 4 | `MI_fac_20_00_mas_01_a_02` | `T_fac_20_00_mas_01_a_01_D.png` | `T_fac_20_00_mas_01_a_01_N.png` | `T_fac_20_00_mas_01_a_01_RMA.png` | R | G |
| 5 | `MI_fac_20_00_a` | `T_fac_20_00_a_01_D.png` | `T_fac_20_00_a_01_N.png` | `T_fac_20_00_a_01_RA.png` | G | R |
| 6 | `MI_hea_sta_17_b_04` | `T_hea_sta_17_e_D.png` | `T_hea_sta_17_e_N.png` | `T_hea_sta_17_e_RMA.png` | R | G |
| 7 | `MI_tor_sta_17_a_05` | `T_tor_sta_17_a_D.png` | `T_tor_sta_17_a_N.png` | `T_tor_sta_17_a_RMA.png` | R | G |
| 8 | `MI_han_01_a_01` | `T_han_01_a_01_D.png` | `T_han_01_a_01_N.png` | `T_han_01_a_01_SRC.png` | R | G |
| 9 | `MI_glo_gen_01_a_01` | `T_glo_gen_01_a_01_D.png` | `T_glo_gen_01_a_01_N.png` | `T_glo_gen_01_a_01_RMA.png` | R | G |

Все PNG расположены в `source/VaranBan_KolyaGastroler/Textures/`; точные подкаталоги и размеры приведены в JSON. Файлы RGBA8. Tor/leg: 4096²; остальные наборы 2048², отдельно `T_thr_01_D.png` 1024².

Важные особенности исходника:

- `MI_fac_20_00_a`: RA подключён R→Metallic, G→Roughness. Это отличается от остальных материалов и сохранено намеренно как фактическое поведение автора; предполагаемую ошибку нельзя исправлять догадкой.
- `MI_han_01_a_01`: SRC подключён R→Roughness, G→Metallic. Иное значение букв SRC из графа не устанавливается.
- `MI_thr_01_a`: Base Color взят из `T_thr_01_D.png`, Normal и packed действительно переиспользуют набор tor. Отдельных thr N/RMA архив не содержит.
- Во всех десяти графах B/alpha packed не подключены. Их назначение неизвестно. AO в графе отсутствует, нельзя автоматически использовать B как AO. Альфа D тоже не подключена, Principled Alpha=1; материал соответствует Opaque baseline.
- Source normal напрямую RGB→Normal Map, tangent, strength=1, без инверсии G. Конвенция исходной normal относительно Unity ещё не доказана; проверить направленным светом, не угадывать по имени файла.
- Одна UVMap, координаты выходят за 0..1 (U до7; V до1.980957). Текстурные узлы используют Repeat; Clamp нарушит исходную раскладку.

Для Unity Standard metallic: сформировать новую карту с R=указанный Metallic, A=1−указанный Roughness; читать исходный packed линейно (sRGB off), значения Metallic/Smoothness scale=1. Для другого шейдера использовать его явный контракт с теми же значениями. AO оставить нейтральным1. Не использовать импортированные FBX-материалы как доказательство PBR: FBX сохранил D/N и автоматически связал alpha D, но не сохранил packed-логику исходного графа.

Неустановленные семантики проверяются конкретно: получить авторский экспортный preset/описание packing либо просмотреть отдельные R/G/B/A на UV и сравнить материал с исходным графом при одинаковом свете. До этого B/alpha сохраняются в файлах без назначения шейдеру.

Unity должен проверить фактически декодированные каналы после импорта, normal orientation, Repeat, отсутствие потери alpha и кадр при одинаковом свете. Техническая готовность графа не является Unity/игровой приёмкой.
