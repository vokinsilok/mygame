# S3B: шапка и перчатки вне render-only полки

Actual Mac31 native-869c5b5e025e46078dad0945674b6cb3/step-0019.png показал шапку среди полок. Статический FBX+prefab audit подтвердил пересечения старых hat И gloves со SteelShelf.001: board X2..2.6/Y1.07750..1.12250/Z6.05..8.35. Gameplay collider340 не включает эти render-only boards.

Исправлены только положения двух visual instances: hat world(1.00,.91,6.92), local(1,.86,.22); gloves world(1.75,.91,6.75), local(1.75,.86,.05). Y/Euler/scale/mesh/ID/meta сохранены. Прилавок, NPC, ПМК, канистра и предыдущий перенос брюк/стойки не менялись.

Итоговые ALL-LOD world AABB, XYZ min→max, метры:

| Предмет | Min | Max |
|---|---|---|
| ПМК | (.574471,.909679,6.539551) | (.825058,1.177840,6.859749) |
| Канистра | (1.162577,.909948,6.626793) | (1.537827,1.379912,6.773231) |
| Шапка | (.888455,.910383,6.790371) | (1.111302,1.140061,7.050424) |
| Перчатки | (1.590282,.909654,6.700226) | (1.909600,1.160954,6.799415) |

Все шесть пар AABB разделены; минимальный зазор поX .051274м. Все footprint внутри tableX.4..2.8/Z6.3..7.1; минимальный край .049576м. MinY отличается от support plane .91 менее .000384м, Y не менялся. Rack clearance положителен; ближайший conservative X-gap перчаток до upright .072900м.

NPC: canister/newhat/newgloves правее conservative skin/bind AABB maxX.677636. ПМК пересекает этот широкий envelope на .103165м; это не доказательство пересечения actualidle-треугольников. Exact animated NPC pose здесь не проверен; ПМК не сдвигался. Ограничение явно записано в STATIC_AUDIT.json.

PROMOTION.json: один scene target, preimage23324a35…, полный staged scene/meta и compact diff. Reproduction config основан на предыдущем принятом addendum, сохраняет trousers(1.3,.2,2.6); исходный immutable tools packet не перезаписывать.

STATIC_VERIFICATION.json: только2records/3position scalars; inverse replacement восстанавливает исходную сцену побайтово. Остальные records/order/GUID/meta, все74 самостоятельные collider records, четыре авторские сцены/meta и312файлов оригинального packet exact.

Это source-only, не compilation/runtime PASS. Дальше: Root review → guarded promotion → coherent build → actual unoccluded hat/gloves reshoot и контроль общего прилавка. Editor/Blender/тесты/сервисы/клиенты/CUA не запускались; active unchanged.
