# S3: небо и хват, 12.11.2026

Editor Metal-калибровка, не standalone/game PASS. Active/runtime/CURRENT/сохранения не менялись. Root solewriter интеграции.

Поставка: новый panorama shader+material, один sky reference только в S3_Meshy_S3B, и 12 localQuaternion правой arm/forearm/hand/9finger bones RifleGameplay. Не меняются transform positions/scales, длины костей, recoil carrier, geometry, Muzzle, GunFeedback, ID/physics/сетевой код. Полные before/proposed SHA, сохранённые existing meta и 2 новых GUID в manifest. Проверить before и коллизии GUID, затем применить как один связный пакет. Авторская ZastavaRoleplay/S2/VIS и package YardSky не меняются. Shader использует исходную HDR с периодической интерполяцией лишь края u=0 на8 texels, не меняет облака, tint/exposure/rotation. Для других форматов sky не предназначен.

Реальные статические Metal-кадры: r4-environment-A-original и r4-environment-E-seam-sampler — линия исчезла; fp-A-original и fp-C1-wrist-lift — пальцы больше не висят под рукоятью так, как в исходнике. CPU BakeMesh применён явно для отображения изменённых bone matrices в Editor Render. Запрос wrist+Y .06 ограничен прежней длиной цепи (residual .01707627м); позиции/длины не растянуты. Это ограниченное улучшение rest pose, не полная IK/анимация или ArtGO.

Листва ОТКРЫТА: R1 проверял Yard Fir, а чёрные кроны относятся к старым S1Content LeafBirch/LeafLight/LeafShrub. R4 albedo-only230 slots делает их зелёными при том же покрытии: проблема shading подтверждена, геометрия/плотность отдельно плохие. Диагностический unlit не production; его и S3VisualCalibration не импортировать. Нужны нормальный тонкий лист/нормали либо замена legacy крон существующим licensed деревом, затем действительный game retest. Первичный source-only folklore про единственный StandardTree неполон; не принимать его за атрибуцию всех крон.

После Root integration/rebuild проверить в текущей реальной игре: панораму при повороте360/горизонт/границу и HDR/экспозицию; FP idle/ADS/recoil/reload позы и отсутствие пересечений, тот же Muzzle. Скрины выше не заменяют этот прогон. UI62 ужеcompiled отдельно; actual RP GUI и полнота T3 открыты.
