# Передача предметных превью v1

Готовы8 PNG RGBA512: Food9, Water10, Bandage11, Medkit12, RepairKit18, ArmorVest28, Helmet29, M70030. Файлы в `icons/`, точное соответствие `S1ItemTemplate` → PNG и SHA — `ICONS.json`. Для Ammo30832 отдельного source нет: `missing_source`, `png:null`. Другие шаблоны этой поставкой не закрываются.

`CONTACT_SHEET.png` — обзор для просмотра, **не игровой Sprite/atlas**. В UI передавать отдельные прозрачные PNG. Семь S2-моделей простые и без детальных текстур; превью честно отражают их текущий уровень. M700 использует разрешённую настоящую PBR-модель. Полный паспорт — `PROVENANCE.md`.

## Unity Sprite import

Интеграцию делает единственный writer gameplay в своём согласованном snapshot. Рекомендуемое назначение — новая папка `Assets/DevGame/S3/Content/UI/ItemIcons/`; исходные модели, prefab, сцены, `.meta` и GUID не перезаписывать. Этот исполнитель ничего туда не копировал.

1. Скопировать8 отдельных `icons/*.png` с теми же именами. Texture Type **Sprite (2D and UI)**, Sprite Mode **Single**, Mesh Type **Full Rect**, Pivot **Center**, Pixels Per Unit100. Для inventory UI физический размер задаётся layout.
2. **sRGB=true**, **Alpha Source=Input Texture Alpha**, **Alpha Is Transparency=true**, Wrap Mode **Clamp**, Filter Mode **Bilinear**, Max Size512, Generate Mip Maps=false, Read/Write=false. Для первого native показа Compression **None/RGBA32**; возможную компрессию оценить отдельно по контурам.
3. Связать по точному enum/templateId из ICONS.json. Food→Food.png и так далее; не сопоставлять по переведённому отображаемому имени. Существующим ItemSnapshot.Icon, CatalogEntrySnapshot.Icon, SaleItemSnapshot.Icon, TradeSnapshot.PreviewIcon отдавать импортированный Sprite того же настоящего шаблона. Image.preserveAspect=true, белый tint.
4. Счётчик стека, condition, выбранное/pending состояние и фон ячейки остаются живыми элементами UI. В PNG их нет. Для Ammo308 и прочих непокрытых шаблонов оставить явное «Нет превью» по действующему UI-контракту; не подставлять M700 или generic geometric item.

В Unity ещё нужны импорт и фактический показ в inventory/trader/HUD в T3: проверить тёмную/светлую подложку, обрезку/альфа-края, различимость на реальном размере ячейки и соответствие серверному owner item. PNG/Blender не доказывают этот игровой результат. Для длинной M700 сохранять весь силуэт; при маленькой квадратной ячейке она закономерно читается хуже, чем широкое превью осмотра.

## Воспроизводимость

Из корня репозитория:

```sh
work/tools/blender-visual/Blender.app/Contents/MacOS/Blender --background --factory-startup --threads 2 --python-exit-code 1 --python assets-source/art-sample/item-previews-v1/render_previews.py
python3 assets-source/art-sample/item-previews-v1/finalize_pack.py
```

Опционально после `--` у render script передать точные типы, например `-- Water Helmet`. Скрипт пишет только в собственную папку, открывает source `.blend` без запуска embedded scripts, не запускает Unity/сервисы. `finalize_pack.py` использует Pillow, формирует обзор/manifest и проверяет размер/альфа-экспорт. Blender ограничен2CPUпотоками; это не игровой тест и не измеряемая T3-нагрузка.

После нового рендера визуально просмотреть обзор и отдельные PNG, затем фиксировать этот snapshot. SOURCE_SHA256.json охватывает точные прочитанные source; SHA256SUMS — файлы поставки, кроме собственного checksum и технических render logs.
