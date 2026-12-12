# Дополнение превью прежних предметов

30.10.2026. Готовы8 PNG512RGBA: `Rifle1`, `Magazine2`, `Torso4`, `Pants5`, `Boots6`, `Backpack7`, `Knife8`, `Saline20`. Названия Jacket/Trousers в поручении соответствуют фактическим enum Torso/Pants. Exactmapping и SHA — `ICONS.json`, минимальный вход импортера — `IMPORT.json`. Девять готовых ItemsV2 и frozen item-previews-v1 не изменены.

`CONTACT_SHEET.png` — только обзор. Для игры брать отдельные `icons/*.png`. У каждого предмета есть `source/<enum>.blend`; К-1/магазин взяты из настоящей геометрии К-1, одежда/обувь из реального CharacterTemplate с его UV/текстурами. Для рюкзака/ножа/NaCl изготовлены небольшие новые редактируемые модели. Подробная таблица, ограничения/лицензии — `SOURCE.md`. Новых held/wearable/worldprefab не создавали.

После releaseсогласованного Editorокна координатор вызывает `DevGame.S1.Editor.S3LegacyItemPreviews.Apply()` (меню DevGame/S3/Importlegacyitempreviews). Он проверяет frozenmanifest SHA/8точных enum/PNGsha, копирует только эти8 PNG в `Assets/Resources/DevGameItems/<enum>.png` и сохраняет существующие `.meta`, если они есть. Сцены, runtimeкод, персонаж, prefab и девять иных PNG не изменяются.

Импорт: Texture2D/SpriteSingle, FullRect, Center, PPU100,512, sRGB, InputAlpha/AlphaIsTransparency, Clamp/Bilinear, без mipmaps/readwrite/compression. Каждую копию importer повторно загружает как Sprite и проверяет512×512. Файлы в Resources исполнителем не записаны: Applyещё не запускался.

Воспроизводимость из корня:

```sh
python3 assets-source/art-sample/item-previews-legacy-v1/prepare_label.py
work/tools/blender-visual/Blender.app/Contents/MacOS/Blender --background --factory-startup --disable-autoexec --threads 2 --python-exit-code 1 --python assets-source/art-sample/item-previews-legacy-v1/build_previews.py
python3 assets-source/art-sample/item-previews-legacy-v1/finalize_pack.py
```

После `--` можно передать конкретные enum. Не запускать Blender во время измеряемого load/soak. Готовые .blend открываются без скачивания; текстуры читаются из сохранённых пакетов репозитория. Finalize обновляет frozenSHA только своего нового importer.

Производственный результат: выполнены все8рендеров; просмотрены обзор/отдельные PNG; размер/RGBA/полностью прозрачный внешний край/внутренний отступ проверены упаковкой, входныеSHA сверены. `IMAGE_QA.json` и `VISUAL_REVIEW.md` фиксируют границы этих проверок. Blender boundedCPU2, UnityEditor/клиенты/серверы/тесты не запускались. Importer не компилировался здесь. Nativeинвентарь/торговля/светлаяподложка/фактический маленький размер/окончательная художественная приёмка владельцем остаются непроверенными. К-1 сохраняет прежний простой силуэт и не объявляется новым реалистичным оружейным ассетом.
