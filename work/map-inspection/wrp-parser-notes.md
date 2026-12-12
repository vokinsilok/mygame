# Декодирование исследуемого OPRW v32

Компонент: исследование референсной карты; контур N/A; server_id N/A. Это локальный анализ исходного архива, не импорт ассета и не подтверждение прав переноса.

Декодер: `wrp_decode.py`, запуск bundled Python с numpy, аргумент — полный путь `MGStalkerMap_World.pbo`. Дополнительные зависимости не устанавливались. Используется существующая системная `/opt/homebrew/lib/liblzo2.dylib` и её безопасная функция `lzo1x_decompress_safe`. Библиотека ограничивает размер выхода; поиск точной границы входного потока ограничен 28 итерациями. Формат намеренно ограничен конкретной сеткой и версией; неизвестные версии отклоняются.

Первичные исходники, прочитанные как данные, без исполнения:

- https://github.com/habitualdev/IntelPackage/blob/main/armaformats/wrp/oprw.go
- https://github.com/habitualdev/IntelPackage/blob/main/armaformats/core/quadtree.go
- https://github.com/habitualdev/IntelPackage/blob/main/armaformats/wrp/staticentityinfo.go
- https://github.com/habitualdev/IntelPackage/blob/main/armaformats/core/stream/reader.go

Дополнительное эмпирическое описание v32, затем проверенное на текущем файле:

- https://github.com/willy92wins/DayZ-Modding-Knowledge-Pack/blob/main/knowledge/vault-notes/dayz-wrp-roadgraph-extraction.md

Старый parser не объявлен поддерживающим v32. Его quadtree/базовая структура сверялись с конкретным потоком. В текущем файле обнаружены дополнительный byte перед appid, ENFI перед heights, 20 byte хвост static entity и 64 byte полный object record. Последнее подтверждается точным совпадением конца sections с концом WRP, диапазоном model_index и конечностью всех матриц. Поле raw_id полных objects находится в диапазоне 0..11050042, совпадающем с header max_object_id. Идентификаторы static entities сохранены как два сырых слова, без необоснованной интерпретации.

`wrp-heights.npy`: 2048×2048 little-endian float32, шаг 10 м, координаты X=столбец×10, Z=строка×10. Для север-вверх строку нужно перевернуть. `wrp-objects.npz`: raw_id, model_index, transform (12 float32, XYZ в элементах 9..11), flags, extra. Все 1 981 290 записей сохраняются, включая находящиеся за краем terrain. `wrp-models.json` задаёт model_index. `wrp-entities.jsonl` содержит 122859 именованных static entities, это отдельный список, не дополнительный набор для слепого объединения с objects.

`wrp-summary.json` фиксирует sha256 исходного WRP, точные границы блоков, сетку и диапазоны. `wrp-validation.json` фиксирует четыре отрицательных проверки ограничений и инварианты полного массива объектов. Чужие скрипты/бинарники не запускались, исходный PBO не изменялся. Исследование не доказывает возможность использования геометрии в Unity, корректность collision/LOD или визуальное принятие владельцем.
