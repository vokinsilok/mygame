# S3 — перенос source-вывода на фактически собираемую сцену

Проверена `apps/unity/DevGame/Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity` (GUID `84f7ba9a8343b47179d5afe848dd367c`), а не автоматически принята VIS-v1.
Её текущий SHA `11e28c88999b6272eb2cac69f2163624e2137d1366798c3608acfe61bc9cd773` совпадает с Mac46 source-pins; build-вход подтверждён в соседней fp-grip-note.md.
В S3B строка14856 ссылается на Yard prefab GUID `7ff33b8cdc575460bacafc13022ee3ea`; соответствующий полный PrefabInstance-блок побайтно совпал с VIS-v1 блоком до строки14589 (read-only text diff exit0).
Следовательно, S3B не добавляет overrides материалов/enable/shadow к 70 leaf renderers: наследуются те же 35 LOD0 + 35 LOD1 и TreeV3_Foliage GUID `0c43650b636d242e18f58f4946895490`; 35 LODGroups остаются без crossfade.
Текущий `packages/com.devgame.realism-sample/Ready/Materials/TreeV3_Foliage.mat` SHA `1a71907443fe708fa00e3a3118f87d694f905b2446418b8c39d9c0dae0460cef`: Standard fileID46, cutout.38; custom FoliageCutout по-прежнему не привязан.
Текущий Yard prefab SHA `957ea90bbd2aab93c3bafff047abc371cc0a893c3426eb42eaff683614636fa1`.
S3B строка47461 ссылается на YardLighting GUID `6c6a95a99ec974f9481bc70ba4c22baf`; полный PrefabInstance-блок также побайтно совпал с VIS-v1 (text diff exit0).
Все serialized RenderSettings, LightmapSettings и Light-блоки двух сцен совпали (text diff exit0), включая ambient/fog/sun/skybox GUID `0a3398bda5f9a4f63bcd3742dcce4319`; различий lighting в этом scope нет.
S3ApprovedCameraStyle в S3B9424/VIS9157 имеет одинаковые ToneShader GUID `274fe2bd2a01245ef8bb82110fc43f57` и Exposure.85.
Это равенство конкретных environment/lighting-блоков, не целых сцен: FP/weapon и другие различия S3B находятся вне сравнения. Прежняя граница отсутствия package-material/prefab pins в flat source46 остаётся.
Source-вывод о листовом binding применим и к собираемой сцене; причина чёрного/пунктирного вида и фактические material/shader values кадра05 всё ещё не доказаны. Patch и visual PASS не объявлены.
Unity/render/тесты не выполнялись; active, старые MANIFEST.json и HANDOFF.md не изменены.
