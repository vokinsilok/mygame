# Единый одобренный участок — интеграционное окно root

## Итог продолжения v2

**S3-VIS-v2-mac21 / LinuxARM64r8 / NGO204.** [Поставка и ограничения](../../deliverables/S3-VIS-v2/README.md). Root принял SOURCE/EDITOR/NATIVE WINDOW RELEASED после gameplay Mac18/faultшага и собрал Mac19/20/21 последовательно. Finalsource:9environment5.2файлов с сохранёнными GUID, локальный Ground shader finish,8legacySprites, UI0.3.2overlay + контраст/скрытие HUD при modal; FrameWholeBody включён только VIS. Авторские S2/S3 SHA прежние, frozenv4/дизайн/v1delivery/normalS2 не менялись. Последний серверLinux8 содержит R5/R6, новые клиентские изменения сохраняют NGO204/NVlayout.

Final native `a3f3d60ce9894de78e9f4ea7738f4fad`:31шаг35.736с complete, пять фактических кадров в `docs/art/evidence/S3-VIS-v2/`. Root просмотрел все5, также native клавиатурой I/Escape открыл inventory и вернулся в мир. Physical CUA mouse не засчитывается. Source/import/build/in-game различаются; это не полный T3 и не художественная приёмка.

Исправление немедленного reconnect: failed `5656a5f2c00647239824c61c6d7f2481` сохраняет доказательство sent474/accepted543/rejected948 и неподвижного тела. Lifecycle Despawn(false)/SpawnAsPlayerObject оставлял server inputGate, новый client начиналsequence0. В PrototypeAvatar ownerOnNetworkSpawn теперь seed=LastAcceptedInputSequence; nextInput0, ++unchecked. Servergate/rate/validation/lease/сохранения не сброшены. Stagedreason/SHA — `work/s3-input-reconnect-fix/v1/`. Новый немедленный вход `9834e1db65e844cb8f9fc7e70204dbb6`: три точки reached, accepted602/664/682, rejected0; дальше bounded manualпоказ. Jump/vault/полныйlocomotionreconnect остаются в T3.

Финальное наблюдение процессов: root controller59595/PTY48773, common5280/world7977 Linux8; parentpreview PTY25754, native9834e1… живой. Старые failedpreview/пустые окна закрыты, Editor/Blender завершены. PID/статус перепроверять на resume. Измеряемую нагрузку/soak не совмещать с видимым показом. PG16/55432/Docker не трогать. После закрытия boundedпоказа gameplay может забирать окно; текущий CURRENT остаётся его single-writer.

Root передаёт sourcefile ownership обратно gameplay/UI: S1Game строку версии удалил сам gameplay; Root S3GameplayPresentationAdapter, S2CharacterPreview optionalflag, новые RenderProfile/PolishR2, PrototypeAvatar sequence и активные UI/Environment. До следующего назначения root их не меняет. Остальные подробности/история ниже относятся к v1.

## Итоговая передача 30.10.2026

**S3-VIS-v1-mac17-r2**, s3.0.0-dev / NGO204: окружение5.1, FP M700v4/actions, UI0.3.1 + исправление ammo. Mac17r2 и dedicated LinuxARM64r7 собраны; последний сервер предшествует финальным декоративным изменениям клиента. [Запуск и ограничения](../../deliverables/S3-VIS-v1/README.md), [хэши](../../deliverables/S3-VIS-v1/DELIVERY.json).

Финальный native route `native-f6a603b46136429388812fcf113db5ff`:29шагов/27.244с, routeComplete. Четыре фактических framebuffer1600×900 просмотрены и сохранены в `docs/art/evidence/S3-VIS-final/`. Ранее игровыми деньгами приобретены M700/50патронов; native J/R дали4в магазине/1в патроннике/45в резерве. Итоговый маршрут запрашивает котировку без покупки. Failed evidence сохранены отдельно; это не полный T3 GO и не художественная приёмка.

Исправлены item Sprites/CharacterPreview/осмотр, рекурсивная сериализация Unity.Object в UI stamp, старый дублированный HUD, взаимодействие E с торговцем; подключены реальные hand/bolt/round actions. WrapYaw исключает360° от отрицательного машинного эпсилона: до исправления22/476 принятых movement intents, после121/121,0отклонённых в адресном проходе. Программные uGUI handlers не подменяют аппаратные клики: CUA перемещала видимый курсор, Unity Input.mousePosition оставалась в центре. Native клавиатура проверена отдельно.

Авторские S2/S3, frozen packagev4/галерея, normalS2sequence29 и обычные сохранения не переключались. Новые source FPanimation-v1/environment-detail-v5-1/item-models-v2 содержат редактируемые модели, происхождение и SHA.

На момент передачи: root controller PID44474/PTY59984, t3-r1 common5280/worldUDP7977; preview wrapper PID53110/PTY95239, client53113, native `1a6007c9df894fa28a66573e485b0523`, bounded до22минут. Запущен через `deliverables/S3-VIS-v1/Показать участок.command` без reset/seed. PID — наблюдение при передаче, на resume проверить состояние. Preview завершается сам/по закрытию окна. Root Editor/Blender завершены, измеряемую нагрузку/soak не совмещать с показом. PG16/55432/Docker не останавливать.

При финальной попытке вывести окно CUA сообщила, что Mac заблокирован; разблокировку не обходили. Клиент продолжал работать, status `command_ready`. Четыре итоговых кадра выше получены и просмотрены до блокировки. Для живого просмотра владелец разблокирует Mac; при истечении bounded показа запускает ту же команду снова.

Ниже — история предыдущих промежуточных стадий; актуальна итоговая передача выше. Полный S3/T3 и художественная приёмка остаются открыты.

## Предыдущие стадии

30.10.2026, МСК. Прямое поручение: довести и показать в игре окружение/FP/оружие/GUI вместе. Root исполняет короткое окно основного Editor и native; игровой координатор уведомлён не запускать параллельные Editor/controller/load и не менять эти files до release. Это последовательное объединение в существующем T3, не отдельный гейт.

Mac13root-r2 и Linux6root собраны, исходная авторская S3 сцена SHA0d2eaf00cf3451bf08b81b353257f4e99d7dd9f84b798c9b1cebf586be3c7cbe сохранена. VIS-производная создана отдельно. Compilefix: public S3ItemTree.Stamp между runtime/server assembly; uint beforeShots; отсутствовавший S3OwnerMapTexture (только разрешённые отметки/метрическая сетка, без выдуманной географии).

Native r1: private/native-84dc94c8b05b4429a1287d5eb8e45b05, bounded route complete. Публичные raw кадры docs/art/evidence/S3-VIS-r1/{yard,inventory,trader}.png. Настоящий actor0/NGO204, вход/движение/HUD/inventory/trader. Нет утверждения о полном арт-соответствии: выявлены missingSprites/CharacterPreview/осмотр/дубльHUD. Escape через CUA закрыл trade; mouseclickdefaultdurationнеподтверждён, retest150ms. Не путать программный Button.onClick с физическим кликом.

Собственные процессы root: QAcontroller PTY59984, common5280/worldUDP7977, тотже t3-r1 безseed/reset. Прежний controller22631 завершён штатнымSIGTERM/finally; PG16/55432/Docker/normalS2 не менялись. Native r1 PTY17922 завершён, client44560 закрыт. До изменения Linuxbundle world останавливать только этим controller.

Root пишет gameplay presentation adapter/icons и M700 presentation helper/Editor FP assets, отдельный rootbuildentry, скрывает старый миниHUD. UIчат единственный writer packages/com.devgame.presentation/Runtime/** до fixedhandoff. Materialwriter — новый S3ApprovedEnvironmentPolish.cs/EnvironmentV5, itemwriter — новый S3ApprovedItemImporter.cs/ItemsV2/ResourcesSprites; они не запускают Editor и не пишут сцену вне своих исполняемых методов. Frozen v4 и approved design сохраняются.

После готовности source: последовательные EnvironmentApply/ItemApply/FpApply, Mac+соответствующий Linux, реальный проход с M700/новымGUI, физические клики/кадры и visualfix. Затем sourcehashhandoff/gameplayrelease. Полный S3/T3, нагрузка/soak/Windows runtime и приёмка владельца не заявлены.
