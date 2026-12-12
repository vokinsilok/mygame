> Справочный материал прежнего прототипа. Ссылки на удалённые исторические проверки сняты; действующие требования — ТЗ 1.0.

# Решения владельца по визуальному направлению

22.10.2026, исходный чат куратора. Источник — прямой ответ владельца после показа трёх исходных изображений: «Принимаю направление поселения, персонажей. Худы в качестве референса возьми с таркова … подготовьте небольшой красивый участок в Unity, рабочий HUD и первые 3D-модели персонажей. Покажи результат перед оформлением всей карты».

| Образец / версия | Решение и границы |
|---|---|
| VIS-DIR-001-v1 / environment-eye-level.png, SHA256 `74cf4eb8a6237ee46448373a46725c2d5c845f4d1caa26b0ce9153b8775138b7` | **approved-direction**: свет/материалы/характер поселения/растительность как направление малого Unity-образца. Это не приёмка построенной карты/проходимости/производительности |
| CHAR-001-v1 / CHAR-001-v1-turnaround.png, SHA256 `61b0d90c80919137cff9750269b8b7162f815bbaffefe66f32ad4f69d2e4b067` | **approved-direction**: мужской/женский образы и практичная одежда. Разрешены первые 3D-модели/импорт/показ; rig/анатомия/анимация/финальный результат требуют реальной проверки и итогового показа |
| UI-001-v1 / UI-001-v1-states.png | **changes-requested**: HUD взять по референсу Tarkov; прежний макет не утверждён. Подготовить обратимый рабочий UI-образец и показать владельцу |

Разрешён следующий ограниченный production/integration срез VIS-002. Массовая детализация всей карты пока не разрешена. Итоговый участок/HUD/реальные 3D ещё не представлены/не приняты. Данное решение заменяет awaiting-owner исходных направлений окружения/персонажей, сохраняя независимость QA и owner approval реализации. PROTO-VIS-001 остаётся отдельным прежним техническим согласованием.

## Последующее отклонение промежуточного3D

После показанных первыхBlender/Unity кадров владелец прямо сообщил: **«Визуал вообще слабый, модели персонажей и объектов мультяшные. Референс — Тарков»**. Это **changes-requested/rejected-current-3d** для показанного художественного качества ENVIRONMENT-KIT-1.0.0/CHAR3D-v1/Unityv3sample, а не отмена ранее принятого2Dнаправления и не согласие на будущуюv2. Массовое использование слабогонабора остановлено. Новый ограниченный quality gate — VIS-003: анатомическийcharacter и достоверный фасад/prop с реальнымиPBR, затем фактическийUnityпоказ. HUDостаётся отдельной реализацией/проверкой и ещё не принят.

## Промежуточный показ переработанного 3D-образца

22.10.2026, текущий чат куратора: показан [фасад REALISM-ENV-001-r3](../../assets-source/visual-slice/environment/realism-v1/previews/REALISM-ENV-001_mid_r3.png). Прямо обозначен как Blender-рендер повторно импортированных OBJ; это не Unity и не воссозданная карта. Версия закреплена в manifest r3 `6b67f5d53218b5bbfb16cecf7bf63a4b4174c5c0a79c655d7ee49167ac6b796e`. Ответа владельца по этому образцу пока нет — **awaiting-owner**.

Последующие Unity lookdev-кадры и ревизии r4/r5 окружения, r1/r2 персонажа — рабочие проверки. Их технические review и сообщения авторов не означают художественного согласия владельца. Новый итоговый показ ещё готовится; оформление всей карты этим не разрешается.

## Рабочий Unity-показ technical-control1

22.10.2026, текущий чат куратора: показан ENV-r5 фасад в Unity, SHA256 `0f2672d7a0cafd03af4bb831ac7bacd6d1c09475c02838f77adc2a74c747e927`. Actual Editor Camera.Render, HDRI используется для освещения, камера SolidColor; это не standalone/in-game и не готовая карта. Прямо обозначены оставшиеся стыки/износ. Согласие владельца не получено.

Независимое художественное review предшествующих сопоставимых r2/r4 кадров — **changes-requested**: персонаж/одежда и конструкция объектов требуют исправления. Root не выносит заведомо слабый character-r2 на повторное формальное утверждение. Назначены отдельные character-r3 и bucket-r6 в рамках принятого направления; всё прежнее сохранено. Технический control1 freeze и его QA не означают художественной приёмки.


## CHAR-OWNER-001 — переданный владельцем персонаж

23.10.2026 МСК владелец предоставил `VaranBan_KolyaGastroler.zip`, затем подтвердил: **«Наша/заказная модель, права есть»**. Подтверждение относится к правам использования и не подменяет приёмку Unity-переноса.

В текущем чате показан [реальный FBX в Blender, три четверти](../../assets-source/visual-slice/characters/owner-kolya-v1/preview/owner-kolya-v1-three-quarter.png) с явной подписью источника кадра. Source package44: manifest SHA256 `8baac8d3c4dae540be3653133ced0321b7b4a3690814577ab9182df0c3404546`. Это промежуточный просмотр; отдельный Unity-показ готовится в CHAR-OWNER-001. **pending-presentation для итогового Unity-варианта**; массовое применение и готовая игровая анимация не утверждены.


## Одобрение владельца CHAR-OWNER-001 Unity lookdev1

23.10.2026 МСК. На вопрос «Принимаешь показанный перенос персонажа в Unity для прототипа — материалы, масштаб и общий вид? ... анимации в этот вариант ещё не входят» владелец явно ответил: **«Принять перенос для прототипа»**.

**approved-for-prototype** относится к показанному статичному переносу персонажа OwnerKolyaV1 в Unity: материалам, масштабу и общему виду. В чате показаны actual `full-three-quarter.png` и `upper-detail.png`; они просмотрены root. Анимации/retarget/деформации/LOD/performance, женская модель и оформление всей карты этим не принимаются. Независимая техническая проверка продолжается отдельно.

Unity handoff, product144 manifest SHA256 `2f66f3d99877a48d5e45cc3827c134fd6ca31fa1396b0bbbd9d458fb2d044c06`.
- `full-three-quarter.png` SHA256 `80cfadf9ff3dfa8989bbf29843d34334572a72c525e5a78df19c011dfec181b6`.
- `upper-detail.png` SHA256 `83d6b3f3d225d4087e585f384fca7ec4ac021f884e3d980df8c03a3d1f17528b`.
- `full-front.png` SHA256 `fe22862cf1efb1da0138f63589039dbcc2fe5dc8dd286986087ea75cdd6c5bf1`.


## personal-locker sample-v2 — направление принято

23.10.2026 МСК, текущий чат куратора. Root фактически просмотрел и показал реальную Blender-модель (открытый шкаф, ссылка на закрытый). На вопрос о конструкции, зелёно-сером цвете и степени износа владелец ответил: **«Принять направление этого шкафа»**.

**approved-direction-for-single-locker**: подготовка этой модели к Unity с сохранением показанного направления. Финальные LOD/коллизии/импорт/игровой вид и взаимодействие ещё не приняты; массовая линейка не разрешена этим решением.

- Manifest sample-v2 `1627e21893b7dc8cba1b50a2a0540a09522ee54e66bf314b43d4417ac998813a`.
- `captures/v2_open.png` SHA256 `bc55e4c472949eb2c3ddf57a86644a313203aa0a26e69190847b0d7d4dd87109`.
- `captures/v2_closed.png` SHA256 `05ff754bb6eb56e7085bd3f252501c8b763e75e0a34425127d4e1774a5274fb6`.

Исходный пакет `assets-source/model-production/personal-locker-v1/` frozen; производные делаются отдельно. Текущая очередь — V01-ART-LOCKER-001.

## PersonalLockerGameV1 — Unity, принят для прототипа

23.10.2026. Root показал в текущем чате крупный план и общий вид рядом с approved персонажем. На вопрос «Принимаешь показанный перенос шкафа в Unity для прототипа — материалы, масштаб и общий вид? Техническая проверка LOD и коллизий идёт отдельно» владелец явно ответил **«Принять перенос для прототипа»**.

Статус: **owner-approved-for-static-prototype-transfer**. Одобрены материалы, масштаб и общий вид конкретного Unity-переноса в нейтральной тестовой сцене. Предыдущее одобрение source sample-v2 сохраняется. Это не приёмка сетевого хранилища/прав/UID/persistence, динамики двери, финального освещения всей карты или массовой линейки. Независимый технический QA завершён passed-scoped для статического прототипа; его доказательства и ограничения сохраняются отдельно от согласия владельца.

- Product54 manifest SHA `6d36cf98b1fa6e6516f2f498360f8c5439fd4009d2d5b28fc54fa5a254a7c63a`, work/model-porting/personal-locker-game-v1/product-manifest.json.
- Input source25 manifest SHA `a9c7f673bceacbabe87e5a0d8fae7ad81126b483e5a5654fa0513db787ba7081`.
- Показанный крупный план frames/closed-lod0-near.png SHA `11e5139c4e0d6fae90053efa914e4850457fb93b69fa4a848e194a00260151bc`.
- Показанный обзор frames/overview.png SHA `fecd61395107a88fa613e4d346c98e6d6e9a2e6442e6a66be0ad6d9193b2a1a0`.

Исходники, показанные кадры и manifests frozen; изменение внешнего вида требует нового ограниченного показа. Будущая игровая интеграция проходит собственные проверки.

## V01-CORE-RUNTIME-001 — диагностический экран внутреннего стенда

23.10.2026. Root просмотрел и показал actual Macclient capture `work/v01/core-vitals-runtime/smoke-v2/client-A.png`, SHA256 `0df2cb678fbbcbd42e91216b4c8fd90111617db54dbcf4a7b22bca8c6240c882`. На кадре technical capsule/плоскость/health-stamina diagnostic label, отдельный synthetic network harness. Художественное направление HUD/персонажа/карты этот вариант не меняет.

Статус **awaiting-owner**: в текущем чате задан вопрос о принятии только этого диагностического экрана для внутреннего стенда V01-CORE-RUNTIME-001. Ответ ещё не получен; отсутствие ответа не согласие. Код/review/QA продолжаются независимо, визуальная приёмка pending. Авторский actual smoke не является independentQA или durable backend integration. Handoff.


## OwnerKolyaGenericV1 — покой и медленная ходьба

23.10.2026, текущий чат куратора. Root просмотрел реальные последовательности и показал два actual Unity Play MP4: [спереди](../../work/model-porting/owner-kolya-generic-v1/front-play.mp4) и [сбоку](../../work/model-porting/owner-kolya-generic-v1/side-play.mp4). **Awaiting-owner**: вопрос о принятии только этих двух движений для прототипа отправлен, ответа пока нет. Бег, оружие, женская модель, сетевой персонаж и финальный игровой вид не входят в показ.

- Product21 manifest SHA `decdcb21c05a8b0e8089f30ba3a26dd944b0d1d5333e87e90c6031b3a147739e`.
- Source7 manifest SHA `e60e8ef137df4891540d3de8df0638c088c437f0c29d1c56037186fee9d2e272`.
- Front MP4 SHA `699881d31d0387a8f3395367fdf0ddded775881453bad37c3806c8942e65a0a6`.
- Side MP4 SHA `d4bace3591e9f5e52b9f7f89fe9278c4465efe8d4163ec0233586b2e385b8aec`.

Независимый технический QA passed-scoped для мужского Editor sample: настоящий Animator/SMR Idle→Walk→Idle, loops/restore/rootMotionOff, центральная опора ≤0.63мм,45063 защищённых файла unchanged. Это не согласие владельца и не Humanoid/network/native gameplay acceptance. Editor освобождён; без явного решения движения массово не распространять.

## Launcher login sample r1 — технический экран входа

23.10.2026, текущий чат куратора. Root фактически просмотрел и показал нативный macOS capture, SHA `81799152d2c8bcdd0768395208a7aaaccd3f3938722d76aa51056c6c4de0a6fe`. **Awaiting-owner**: задан вопрос о допуске только этого экрана для технических тестов. Финальное оформление и прочие экраны не приняты; отсутствие ответа не согласие.

Это обратимый экран настоящего native consumer, без выдуманного online/news. Показ сам по себе не подтверждает browser/OSstore/restart/full launcher. Технические проверки продолжаются отдельно по задаче; массовые экраны и визуальное закрытие ждут решения владельца.


## Решения владельца: Generic Idle/Walk и технический login screen

23.10.2026, текущий чат куратора; явный ответ владельца на два вопроса.

**OwnerKolyaGenericV1 — approved-for-prototype.** Ответ: «Принять для прототипа» на вопрос о показанных покое и медленной ходьбе. Источник: question reply `call_1360e6dae46748308ca83db94a3eb0d0`. Одобрены только эти движения показанного мужского персонажа для прототипа; бег, оружие, женский персонаж и итоговый игровой вид согласуются отдельно. Технический QA sample уже passed-scoped; вместе это закрывает sample, а не GAME-002/003 целиком.

Версия одобрения: product21 `decdcb21c05a8b0e8089f30ba3a26dd944b0d1d5333e87e90c6031b3a147739e`, source7 `e60e8ef137df4891540d3de8df0638c088c437f0c29d1c56037186fee9d2e272`; front MP4 `699881d31d0387a8f3395367fdf0ddded775881453bad37c3806c8942e65a0a6`, side MP4 `d4bace3591e9f5e52b9f7f89fe9278c4465efe8d4163ec0233586b2e385b8aec`. Интеграция в сетевого персонажа требует своего технического QA и итогового игрового показа.

**Launcher login sample r1 — approved-for-technical-tests.** Ответ: «Принять для технических тестов» на вопрос о показанном экране входа. Источник: question reply `call_8c2be4e97e0842458309ea97482af5eb`. Одобрен этот экран, SHA `81799152d2c8bcdd0768395208a7aaaccd3f3938722d76aa51056c6c4de0a6fe`. Финальное оформление/другие экраны/полный launcher не приняты. Это решение о внешнем виде не закрывает четыре функциональных P2/re-review/native r2 QA; автор продолжает отдельную техническую доработку. R1 shown snapshot сохраняется.

Предыдущие awaiting-owner записи отражают состояние до этого ответа и больше не являются текущим статусом этих двух показов.


## SkySampleV1 r1 — показан, требуется художественная доработка

23.10.2026, текущий чат. Root просмотрел representative raw frames calm/windy/transition и показал actual native transition MP4. Root прямо отметил плоскостность облаков и несоответствие выбранному реалистичному ориентиру. Статус **shown / needs-art-iteration / owner-not-approved**; это triage куратора, не независимый graphics QA и не замена решения владельца. На карту sample не распространяется, визуальная задача не закрыта.

Handoff: source38 SHA `38f81d60f5c35ba53dc568c2838cdf754d4fae3b8ec017e6d0dfc144bed73bb0`, native Client2 build282 SHA `5b2de54bb66fc0f8537a39a286817b86b78a7eb9ab87366035bc7efdd6ffba3b`. Три видео — спокойное/ветреное/переход; thin layers, local clock, без аудио/volumetric/server sync.

- Calm MP4 SHA `77daf6c37728657dee15a17a0c094515ab0b8bc94f95f657be4905730834d7e4`.
- Windy MP4 SHA `a3e0deefbc46dfe6cec92bf150073dd8127cebf1f4185f41750a35236a8b4864`.
- Показанный transition MP4 SHA `5f755acca7dc1996e0b7a3445a497749c56cb112bc8e54e4c84207ae6280ad88`.

Исходники и неудачный первый import/capture сохранены. Editor release подтверждён автором/release.json и передан следующему Run агенту. Следующая итерация качества — отдельное назначение/показ; молчание не согласие.

## Уточнение выпуска: Run нужен, оружие и female после V0.1

Владелец явно подтвердил исключение оружия и женского персонажа из всей V0.1. Предыдущее одобрение мужских Idle/Walk сохраняется. Run заказан отдельно, actual sample показан отдельной записью ниже и ожидает решения. Старые мужские/женские концепты и источники не удаляются; направление женского персонажа не означает его обязательную поставку текущего выпуска.

## CHAR-RUN-SAMPLE-001 — мужской бег, показ владельцу

23.10.2026. Root просмотрел фактические front/side frames motion-final.png и показал side-play.mp4 в текущем чате; вопрос владельцу отправлен через request_user_input_async. **Awaiting-owner**, прежний Idle/Walk approval не перенесён на Run. [Handoff](../../work/model-porting/owner-kolya-run-v1/HANDOFF.md): product20 SHA404299aa6578786a39dfe76de120ab4cae81f6b79156ec2c1c110f46bd3fce36/source6 SHA5bd18d6cfedc49938855131e4f8b63f6aa392f7a01e93c07cef4e278ad783f9e/tools8 SHA01303012c0d3125bc2d2a3ebb6e227069d1a18bbc9fbb4e0986f206f6e69cad7. Отдельный Generic Run0.6с/6м/с preview/Idle→Run→Idle0.22с, actualSMR/Animator/EndOfFrame. Gameplay/network не интегрированы, independent technical QA следующий. Source/protected files сохранены. Оба own Editor PID29426/30830 gone, root явно передал GUI launcher QA для native фазы.

### Решение владельца по Run

23.10.2026. Прямой ответ в текущем чате на questionItem call_fc28d434763d47d89236ba0846bcfc45: **«Принять для прототипа»**. Принят показанный OwnerKolyaRunV1 и переход Idle→Run→Idle, side-play.mp4 SHA256 `a19745df7004ceb54346f6af58072e022995f369bfbe7f0776d4b07fe7800810`. Product/source/tools версии из записи выше неизменны. Статус **owner-approved-for-prototype**; independent technical QA и интеграция в сетевую игру ещё не выполнены. Новое одобрение не распространяется на другие клипы/тела/небо/итоговый HUD.

### Независимый technical QA Run

23.10.2026. CHAR-RUN-QA-001 passed-scoped: 299 actual EndOfFrame кадров, переходы/цикл/cold reopen/restore, product/source/tools exact,45125 protected unchanged. Sample Mac282/Windows288 файлов, обе Mono сборки0errors; actual Mac просмотрен, native Windows не проверен. Центральный forefoot proxy maxXZdrift0.437мм относится только к выбранным фазам; sole penetration≈5.79мм зафиксирована ограничением. Owner approval сохраняется в прежних границах; сетевой результат ещё не показан. Все own Editor/client processes закрыты, root передал GUI Unity-автору новой presentation задачи.

## OwnerKolyaJogV2 — показ и решение владельца

23.10.2026. Root просмотрел motion-final.png/representative actual side frame и показал actual [side-play.mp4](../../work/model-porting/owner-kolya-jog-v2/side-play.mp4) SHA58ce5ef22a1f8be0070feaf986997f620f7714124af58c3b3b7c9f80f5c45b89 и [front-play.mp4](../../work/model-porting/owner-kolya-jog-v2/front-play.mp4) SHA90c216cd676a4af4d73c9b47ab0284f9b5e06f493c62c2cf66b23db95754fe32. Владелец явно ответил **«Принять для прототипа»**, reply call_87d19b6d7587476c812f14191305c374.

Приняты только показанные Jog3.5м/с и переходы Idle→Jog→Run→Jog→Idle для прототипа. [Handoff](../../work/model-porting/owner-kolya-jog-v2/HANDOFF.md): product18b32cc291cbffd84767e384ab4bc2aa3a2e00810061bb21e05a00453f34d5a401/source5 8acada77b1543907a80e26522295ba9f9286e2bd52b865c51d37b3e48206faf9/tools12 322cf17228b72d5fe386cce026940594f17581a4afdea4a5ac5fb3e4101b9a5a. Rootverifyfreeze45135protectedunchanged. Actualsample/авторскиеframe/loop/contact/cold/restore не independentQA. НезависимыйtechnicalQA active, сетевойимпорт/итоговыйигровойвидотдельно; другихклипов/тел/HUD/небаодобрениенекасается. Sourcev1/failedimportсохранены.

### Независимый technical QA JogV2

23.10.2026. Отчёт passed-scoped:422 actual runtime frames, cold Jog/restore/loop, Mac+Windows Mono builds0errors; прежние product18/source5/tools12 и45135 защищённых файлов неизменны. Центральный forefoot drift0,236мм относится к14 выбранным эпизодам, не ко всей биомеханике. Ранний lazy-proxy trial исключён из contact evidence и сохранён. Native Mac увиден в Idle, полный standalone motion после restart не подтверждён; motion отдельно проверен в Editor. Native Windows/GPU8/network не принимались. Owner approval остаётся только для показанного sample; сетевая интеграция требует своего показа.

## Launcher CharacterWindow r2 — native sample, readability fix нужен до показа

23.10.2026. Root просмотрел actual QA screenshot `work/v01/qa/launcher-character/r2/native/03-saved-owner-sample.png`, SHAe38ae6dcee7b978c5a54cd235d106f9977da3eb525f4d179b1c3200a612b679d. Профиль сохранён в реальном приложении; выбранный сервер читается плохо из-за почти чёрного текста на тёмном фоне ComboBox. Статус **needs-readability-fix / owner-not-shown / owner-not-approved**. Root передал замечание независимому QA, финальный native verdict ещё ожидается. Старое technical approval login screen не распространяется. После минимального исправления нужен новый actual screenshot, показ и явное решение владельца; текущий снимок сохраняется.


## CharacterWindow UI r3 — принято для технических тестов

23.10.2026. Владелец сообщил о разблокировке Mac. Root фактически открыл native форму и показал actual collapsed screenshot, SHA `6d8874da5d9670d2477d9834184d036c5d258fef71c43daf9da1fb2dfda76605`. Прямой ответ **«Принять для технических тестов»**, reply `call_5a87e84541924487b21e54b4f3f6df1d`. Статус **owner-approved-for-technical-tests**, только показанная временная пустая RP-форма/читаемый selector. Финальный стиль/полный launcher/предпросмотр внешности не приняты. Независимый retest: collapsed/focus/keyboard passed-scoped; popup pixels/hover/busy-disabled not-verified. Owner consent не подменяет эти технические проверки. Старый r2 снимок остаётся historical failed readability, новая версия source19/build108 в отчёте.


## ENV-FACADE-007 r7 — направление source принято

23.10.2026. Root после независимого source review фактически просмотрел final quarter/hinge и показал [quarter PNG](../../assets-source/visual-slice/environment/realism-v1-r7/previews/ENV-FACADE-007_r7_three-quarter.png), SHA `a043ec5296fda791acf6185f63140bc683c870655a07fd034643dca81fd3eb08`. Владелец **«Принять направление образца»**, reply `call_5ac36d74fe5a4b668c26f160719fc5fb`. Статус owner-approved-source-direction: только конструкция и направление материалов одного узла. Manifest47 `96e3ebb6230826d74286ef82ed3237531e4490beba1bc938e47be4bb339b38b8`. Independent source review passed-scoped; повтор древесных полос и тёмное frontglass раскрыты. Unity import008 отдельно; никакого принятого native/game prefab или массовой карты.

## Forward locomotion r4 — sample принят для прототипа (история показа ниже)

23.10.2026. Independent QA limited technical gates passed: source28 `cb1585536076f1d3e652ead4d8d0d1bf02503e0e2ba0dc48ce992955ea97922b`, evidence261 `7157f36245eabc4b4e34d69d5cf07f40a4358a2340e247317b7f41262b214cfa`. Root прочёл handoff/report/release, independently пересчитал QA source20/evidence999 и просмотрел actual60fps low/Jog/Run/stop frames105/191/375/540. Показал actual60fps MP4, SHA `bcde4854a1fe937f86aa9162062c2e90d78bcf237864d1e700161edf32e998e8`. **Shown / awaiting-owner**, явный вопрос о переходах/постановке стоп для прототипа отправлен. Старое Jog approval не заменяет это решение.

Переходы проверены только в sample; input smoothing/reset contract R4-QA-INPUT-001 перед default/network integration остаётся обязательным. Abrupt unfiltered stop117° сохранён отдельно. QA7606CPU/975Metal frames, root exact exe scan пуст; Editor передан ENV008. Сетевые builds/2clients и полный игровой вид не приняты.


### Решение владельца по r4 forward sample

23.10.2026. Прямой reply `call_0304b01eb32b44808be9c7254b92d601`: **«Принять для прототипа»**. Приняты показанные переходы r4/постановка стоп sample60.mp4 SHA `bcde4854a1fe937f86aa9162062c2e90d78bcf237864d1e700161edf32e998e8`, только prototype sample. Pending запись выше историческая. Runtime/worldground/smoothing/reset/сетевые2clients/performance проверяются отдельной integration005; новый сетевой вид показать отдельно. Прежние source28/evidence261 и QA20/999 snapshots не меняются.

## Facade r8 — перенос в Unity принят для прототипа

24.10.2026. Root независимо проверил manifest77 SHA `c377a3ce368e1bb103af49cddb1fa04a44f02380ea8a200b737f71316a9c77d9`, исходный OBJ,13 remapped material GUID и старые160 r7 файлов; фактически просмотрел все6 Camera.Render PNG. Техническое review accepted-scoped, дефект inward normals закрыт в sample. Показаны дневной ракурс, SHA `8d8db410cf5418c63010459382e681cbfc42f4b3b56946995e2c919b2e47fdf0`, и пасмурный, SHA `c9aa27e8d8cf5f2181d8ba8e135ee4d2cdfa12689588818617e73c3ae2faab66`.

Прямой reply владельца `call_e62d09314f2542629376a33f4c6aa5ab`: **«Принять перенос для прототипа»**. Scope: материалы, масштаб и общий вид одного показанного фасада r8 в Unity. Не приёмка всей карты, игровых коллизий/LOD/UV2/runtime performance/native game; это Camera.Render редактора. Прежние limitations стекла/простого интерьера/повтора древесины сохраняются в паспорте. Старые r7/source snapshots не изменяются.
