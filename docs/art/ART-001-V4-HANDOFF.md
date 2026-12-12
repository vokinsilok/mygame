# ART-001 v4 — первый комплект по одобренному дизайну

30.10.2026, МСК. Дизайн VIS-2026-10-30-v1 одобрен; [решение](../../assets-source/design-approval/VIS-2026-10-30-v1/APPROVAL.json). Это поставка ассетов для интегратора S3, не приёмка всего среза. Root владеет packages/com.devgame.realism-sample и отдельным PreviewProject. Активная игра/сцены/сохранения не менялись.

## Вход

- Пакет `packages/com.devgame.realism-sample`; готовые `Ready/Prefabs/{Yard,FirstPerson,YardLighting}.prefab`, `Ready/Materials`, `Ready/Meshes`, `Ready/LIGHTING_PROFILE.json`.
- `Content/ImportManifest.json` ART001-v4; исходники/каналы/права `assets-source/art-sample/realism-yard-v1/{first-person-v4,environment-detail-v4,vegetation-v3}` и vendor/stein-m700. Фиксация поставки — `Ready/ART001_V4_DELIVERY.json` после последнего native-просмотра.
- Одобренный GUI 0.3.0 — отдельная поставка `assets-source/ui/UI-001/approved-runtime-v1/README.md`. Сохранить .meta/GUID старых9 C# при замене, добавить4 новых, Roboto Condensed+OFL; не подключать две одинаковые assembly/namespace одновременно. UI не содержит AI-атласа; игровые Sprite ещё предоставляются командой.

## Подключение в игру

Только игровой writer меняет активный manifest, S3Builder, scene, адаптеры и CURRENT. **Не вызывать RealismSampleBuilder.Build на основном projectPath:** он намеренно ограничен отдельным PreviewProject и создаёт сцену с локальным посетителем. Не переносить `RealismWalkthrough`, Preview visitor/camera, локальную отдачу/тур или placeholder HUD в настоящий клиент.

Yard root — мировой метр, исходная композиция x/z±40, мастерская x−10…3/z4…14, eye-height1,72. Коллизии находятся внутри Yard. Исходный FBX сохранён, для31 штукатурных/кирпичных/бетонных mesh сделаны отдельные физические UV (горизонтальU/высотаV,2м); tangents пересчитаны на копиях. Три прежних scatter отключены, подключён малый overlay с исправленными внешними гранями всех744 камней; исходная ошибка `reversed(f)` подтверждена численно. Кроны35 елей используют Standard Cutout, не старый AlphaToMask. Трава имеет пространственные группы и не получает коллайдер.

Свет: отдельно YardLighting и глобальные RenderSettings из LIGHTING_PROFILE. Built-in/Linear, готовый sky/ambient/fog; реальные light/reflection probes. Камере клиента можно добавить RealismGrade с NeutralGrade shader и согласованными настройками; это клиентский эффект, не сетевой источник данных. WallWeatheringOrigin в Yard сохраняет высоту загрязнения при размещении участка на другом уровне. Macro грунта512² покрывает32м, detail2K/2,25м. Плоские старые эллипсы луж отключены, влажность задаётся отдельной alpha-картой.

FirstPerson root монтировать под owner camera с **identity local transform**, не повторять старый offset(.22,−.25,.5). WeaponRoot уже(.16,−.17,.42), Muzzle≈(.16,−.1394,1.1573) в пространстве камеры. Истинная геометрия M700,48bones рук/18weapon, BOLT деформирует1203vertices. Сохранить child-only layer30 и исключение чужой модели layer31; компонент не создавать у dedicated/не-owner клиента. Урон/патроны/права/сохранение остаются на сервере, gun model не определяет баллистику.

В комплекте отдельный1×коллиматор. Его ADS_Optic camera≈(.16,−.087,.565); смещение общего wrapper для aim≈(−.16,+.087,−.24). Применять один раз к рукам и оружию вместе. Unity FBX WeaponRoot имеет basis rotation, поэтому reticle-axis берётся из двух реальных сокетов SightOrigin/SightForward, не из Transform.forward и не из stock-to-muzzle наклонённого вектора. Направление/материал уже настроены в prefab; переносчик использует тот же сокет. Muzzle для GunFeedback задать явно. Авторитетное место вылета/преграды согласовать с действующим серверным огнестрелом.

## Проверка и ограничения

v4 player собран в изолированном проекте; build-20261030-184929.log succeeded694205929bytes. Native-проход r1 выявил basis-поворот оптики и чрезмерный повтор wornplaster; они адресно исправлены до r2. В r2 обнаружено полосатое затенение от экспериментального screen-space AO; эффект удалён, r3 просмотрен без него (03 aim/06 interior), процесс exit0/ART_TOUR_COMPLETE/8PNG. Нативный r3 — производственный просмотр материалов/прицела/интерьера, не игровой сетевой маршрут/нагрузка/T3 GO. Основная сборка Windows и точное соответствие одобренному GUI в S3 ещё проверяются интегратором.

**Полноценная ручная bolt/reload анимация пока отсутствует.** Прежний локальный roll/движение BOLT не выдавать за неё. UI требует настоящих item preview Sprite, NAV texture, radio/chat/heading/interaction/ammo read models; отсутствие данных не заменять примерными значениями. Остальные классы оружия, женщины/сменный гардероб, все транспорт/мутанты не изготовлены этой поставкой. Сначала полный вид первого участка с GUI в реальной игре, затем тиражирование по срезам. Написание значимых тестов/интеграционные проверки и независимое review остаются в текущем T3.
