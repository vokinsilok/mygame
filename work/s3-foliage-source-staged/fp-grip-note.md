# S3 — источник FP хвата, source-only, 12.11.2026

Рабочий root ниже: `/Users/vokinsilok/DevGame`; active не изменён, старый foliage packet неизменён. Скрипты/рендер/Editor/тесты не запускались.
Сборочный вход: `apps/unity/DevGame/Assets/DevGame/S1/Editor/S3Builder.cs:17,306` → `Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity`, GUID `84f7ba9a8343b47179d5afe848dd367c`.
В этой сцене S1Game (fileID369406571): `playerPrefab` → `S1/Prefabs/S1Player.prefab`, GUID `e44795bf1f0894c8e84348d8ab007c20`; `gunPrefab` → RifleGameplay, GUID `ad99af42a84af47338e9ed344a57ad2c`, root fileID5736966757859004068.
Актуальный prefab: `apps/unity/DevGame/Assets/DevGame/S3/Content/Meshy/ak74m-v1/Generated/Prefabs/RifleGameplay.prefab`.
SHA scene/player/rifle совпадают с `work/s3-t3-integration/candidate-46-arrival-keyboard/source-pins.json`: `11e28c88999b6272eb2cac69f2163624e2137d1366798c3608acfe61bc9cd773` / `2f86f596978a1015f8d0e04ca4166a85caa514cdde4cd5cf7f4a8cbd2cba9b5e` / `4cb8b62f8e229c10b483a89f337985d66024c597d530e13f0d95acec005f136d`.
Runtime `S1/Runtime/S1Game.cs:239–244` выбирает gunPrefab для не-M700 и монтирует его под Camera локально `(.22,-.25,.5)`; руки не являются частью player rig.

Фактическая цепочка: `RifleGameplay/Meshy recoil carrier/Meshy_FP_Arms_Static/FirstPerson/FP_ArmsRig/FP_Root` → `jnt_r_arm/jnt_r_fore_arm/jnt_r_hand` и левая аналогичная.
Carrier: fileID1051150748868091592, position0/rotation identity/scale1; под ним отдельно находятся weapon geometry и arms.
Arms root: fileID5836196033219284183, localPosition `(-.16,.13499999,-.0119999945)`, rotation identity/scale1. Weapon geometry имеет отдельный override `(0,-.155,.408)`.
`FP_ArmsRig` quaternion `(-.7071068,0,0,.7071067)`; `FP_Root` `(.7071068,0,0,.7071067)` — сохранять базис.
Правая кисть fileID8504399436219631532: localPosition `(.28338927,.0000012144446,.114592806)`, quaternion `(.7605009,.19081932,.579295,.22280894)`.
Левая кисть fileID6495927378411877473: localPosition `(-.30804038,.00000081025064,-.08207409)`, quaternion `(-.15681587,.33768123,.09276417,.9234582)`.
Это запечённые Transform; в RifleGameplay нет Animator/IK-компонента, единственный MonoBehaviour — GunFeedback. Исходник `tools/art-sample/meshy-import/unity-s3b/Editor/S3MeshyPoseFit.cs:56–74` меняет arm/fore_arm/hand, не пальцы.
`S3MeshyFpArmsBuilder.cs` копирует статические кости/пальцы и два 48-bone skins из `Packages/com.devgame.realism-sample/Ready/Prefabs/FirstPerson.prefab` (M700-source); боевые actions M700 не копирует.
`work/meshy-integration/PreviewProject/MESHY_FP_POSE.json` читается только Editor Run в isolate, не runtime. Root offset согласуется с armsRootRaise.12, но это само по себе не доказывает все wrist/euler значения JSON.

Два точных edit roots для одного изолированного art-окна: `jnt_r_hand` и `jnt_l_hand` с их finger-поддеревьями (`*_hand_*_meta`, `*_01/02/03`); подогнать ладони и сгиб пальцев по реальному ракурсу. Одного изменения wrist недостаточно для закрытия разжатых пальцев.
Сохранять длины/позиции костей и базис; при переносе кисти использовать её существующую arm/fore_arm цепочку, а не растягивать skin. Новые значения без рендера не предлагаются.
Не менять camera mount, carrier, weapon geometry/GeometryPose, GunFeedback, Muzzle и gameplay: GunFeedback запоминает/двигает непосредственных детей RifleGameplay; Muzzle создаётся отдельно в `(0,.045,.88)`.
Граница: exact source соответствует Mac46, но фактические transform values кадра05 не снимались; визуальная пригодность хвата/сгиба, отсутствие пересечений и принятие владельцем остаются непроверенными.
