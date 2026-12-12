# Замена видимой части старых деревьев

Root,12.11.2026. Только изолированный PreviewProject; activeproject и игровые данные не изменены. Реальный Editor Metal `before.png`/`after.png`, result:13замен, physicsExact=true, gameVerified=false. Main просмотрел пару и принял улучшение для переноса, не игровой результат и не весь ArtGO.

Выбор охватывает **всю активную иерархию сцены**, а не фрустум камеры: материалы LeafBirch/LeafLight → ближайшие активные LODGroup birch_young. Это13активных групп/26старых renderer. Ещё36неактивных групп остаются прежними. Первоначальная проверка49групп отказала до записи/кадров: default GetComponentInParent исключил неактивных родителей; результаты query/r2/r3 и отказ сохранены. Правильный scope —13активных объектов образца.

Использован существующий `Ready/Prefabs/Yard.prefab` → `Photographic fir grove/Photo fir 0` из `com.devgame.realism-sample`;13clone имеют2LOD и не содержат Collider/MonoBehaviour. Источник Poly Haven Fir Sapling Medium, CC0; provenance и лицензия остаются в `assets-source/art-sample/realism-yard-v1/vegetation-v3`. Два FBX, две material и восемь texturemaps/meta в active и изолированном LocalPackages побайтово совпадают; их26dependency pins включены в финальный candidate63 (включая import manifest и прежний публичный CA).

Сохранены старые root transforms и физические компоненты. Высота и нижняя точка новых крон совпадают с прежними bounds с точностью.005м; x/z и yaw задаются прежним root. Старые26renderer и13LODGroup явно disabled, старые игровые GameObject не выключаются. Новый LODGroup работает самостоятельно; отсутствие возврата старых крон при движении/повороте ещё нужно проверить в настоящей игре.

3078старых scene documents сохранены, удалённых нет. Добавлены только65GameObject,78Transform (включая13strippedparents),26MeshRenderer,26MeshFilter,13LODGroup. Из существующих изменён один PrefabInstance:39новых `m_Enabled=0` overrides, каждый target проверен по исходному ZastavaPump.prefab:26type23 и13type205. Все прежние overrides точны; физическая карта до/после byteexact. Окончательное независимое review и game/culling/360/FPS ещё нужны.

Candidate63 объединяет этот scene YAML с ровно одной заменой sky-material reference из Main20b. Его обратная замена восстанавливает tree proposal байтово. Author Zastava/S2/VIS, исходный ZastavaPump.prefab и package assets сохраняются. Остальные Main sky/FP и QA17 передаются отдельно в том же composite manifest.

Предыдущие custom-leaf shader/cutout trials не поставляются: RGB-текстуры не имеют alpha, Mode0 не был доказанной причиной. Все эти кадры/логи сохранены как недостаточный результат.
