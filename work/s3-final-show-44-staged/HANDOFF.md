# Финальный игровой показ S3 / Mac44 — staged, НЕ запускался

Подготовлен следующий local **TEST_ONLY QA11**, `s3.0.0-dev-qa-macos-r11`, sequence11. Публичный `selected.json` реально прочитан: QA10/sequence10, SHA `e5f0c7b97e7f4affecc5e16a520272801099bf2a68b7bcf286fd678797e92af6`. QA10 остаётся immutable установленным Mac37. Никаких публикаций/подписей/установок/запусков этим пакетом не выполнено; credentials/key не читались. RESOURCE HOLD действует до выделенного Root окна. Root сообщил actual30mini44 PASS; 50active/30cluster600+1320 resource и separate8h ещё впереди. Показ не объявляет эти ворота прошедшими.

Цель: coherent **Mac44 / Windows22 / LinuxARM64r29**, NGO204/Character6/Corpse3. Freeze SHA `f913e4f6a23b5fe84a35cab83364ad7c48674cda84daedcd18ef435ffca35194`, source587 `8f4fab2795933bad4f7941faa9f628159018e357a7e8397d5fd5d9a004d29bf5`, witness `feb9f994c9adeb33e104966d613e3632dad9cfcac437582f44976d0fffd8e648`. Mac311+genuine marker, Windows318, server957. Frozen source: `work/s3-t3-integration/candidate-44-inventory-preview/FrozenBuilds/Mac44/DevGameS1.app`; entry `DevGameS1.app/Contents/MacOS/DevGameS3`, SHA `636c59d233fbaced9520ca2b698dba52c2eda84697712836c08e34245d90c5b1`. Art37 неизменен в44; новых моделей этот пакет не добавляет.

## Что адаптировано

`qa11-release.py` — существующий `qa10-release-root37-v2.py` с перечисленными в `LITERAL_CHANGES.json` literal path/version/sequence/label заменами. Алгоритмы packaging/sign/immutable promotion/normal installed-tree proof прежние; нет нового installer. `binding.pending.json` закрепляет44/29/587/311/957; все readiness false, runtime/package-summary null. Legacy `old_QA9_install_state_sha256` дополнен положительными pins QA10 states; прежние QA9 guards сохранены. QA10 release archive pin взят из существующего package-summary, большой архив здесь не читался. Input map сохраняет QA10 release/state/proof и старые public/source witnesses. Если любой pin устарел — остановиться и передать Root адресный mismatch, не переснимать всё автоматически.

`owner-route.py` запускает только прежний S3Bootstrap30 с теми же четырьмя публичными env, после exact frozen/runtime-ref/package-summary/selected/installed-proof checks. `window.pending.json` failclosed: Root создаёт отдельные immutable approved siblings для install/play, подставляет SHA wrapper, actual runtime path+SHA, package-summary и для play installed-proof. Требуются выделенное окно и подтверждение Root живых PID/argv/Linux29. Сам wrapper **не проверяет живость процесса**, не делает up/query/API/БД и не выбирает latest. Обычный existing stand `t3-visual-corpse-s3b-r1`, actor4; clinical49/corpse-target3 не используются. Старую команду `run-isolated.py up` с Linux22 из owner-route37 здесь НЕ запускать.

## Точные будущие команды Root

Только после согласованного окна, с exact SHA нового sibling; pending-файлы не менять. Все команды из `/Users/vokinsilok/DevGame`. `ROOT_*` и `EXACT_*` — обязательные значения Root, пока отсутствуют; shell `:?` откажет при отсутствии. Указанный Python — тот же release runtime, никаких скачиваний.

```sh
/private/tmp/devgame-s3-release-py312/bin/python work/s3-final-show-44-staged/qa11-release.py \
  --phase prepare --execute-reviewed \
  --binding "${ROOT_PREPARE_BINDING:?}" --binding-sha256 "${EXACT_PREPARE_SHA:?}"
```

Root проверяет actual `prepared/package-summary.json`; в новом binding связывает его path/SHA и разрешает только promote. Той же командой с `--phase promote`, `${ROOT_PROMOTE_BINDING:?}` / `${EXACT_PROMOTE_SHA:?}`. Это только локальный QA11/selected10→11, не normal29/production/external. Сохранить partial/once/FAIL, не повторять prepare/sign на partial.

Root предоставляет уже работающий exact Linux29/Common runtime сохранённого stand без prepare/reset и создаёт approved install window binding:

```sh
/private/tmp/devgame-s3-release-py312/bin/python work/s3-final-show-44-staged/owner-route.py \
  --mode install --binding "${ROOT_INSTALL_WINDOW:?}" --binding-sha256 "${EXACT_INSTALL_WINDOW_SHA:?}"
```

В launcher нажать **«Установить / проверить / восстановить»**, дождаться «Подписанный S3 клиент установлен и проверен», закрыть launcher. Без login/регистрации/запуска child на install-шаге. Новый data root только `work/s3-final-show-44-staged/fresh-launcher-data`; старый QA10 root не использовать. После этого Root создаёт approved verify-installed binding с actual summary; та же publisher-команда с `--phase verify-installed`, `${ROOT_VERIFY_BINDING:?}` / `${EXACT_VERIFY_SHA:?}`. Полученный `installed-proof.json` связывается SHA в новом play window binding:

```sh
/private/tmp/devgame-s3-release-py312/bin/python work/s3-final-show-44-staged/owner-route.py \
  --mode play --binding "${ROOT_PLAY_WINDOW:?}" --binding-sha256 "${EXACT_PLAY_WINDOW_SHA:?}"
```

## Один обычный маршрут и новые кадры44

1. Existing synthetic QA4/ordinal4 того же stand. Credentials берутся только локально из `work/s3-t3-stand/stands/t3-visual-corpse-s3b-r1/private/client-04.json`, не помещать в отчёт. **«Войти» → «Запустить игру»**, child выбирает launcher, не открывать game.app вручную. **«Выберите мир» → «S3 — Зона» → обычное «Продолжить»** своего персонажа. Сохранить фактическую identity установленного child/версию44 и родителя-launcher, actual entry и штатный выход; freeze/installed proof сами по себе запуск не доказывают.
2. На безопасном участке короткий обычный проход/поворот: общий вид двора/окружения, FP hands+текущее оружие. Если оружие убрано — `I` (либо назначенная клавиша «Инвентарь / меню») → выбрать **уже имеющееся** оружие → доступное обычное действие «Взять в руки»; закрыть Escape. Если его нет — отметить отсутствие evidence, не покупать/выдавать. Не стрелять/перезаряжать/умирать ради кадров.
3. `I` → **«Снаряжение»**: полный inventory+equipment/owner preview, читаемые иконки/слоты/руки. Не переодевать и не повторять покупки ради переименования старых кадров. Новый actual44 кадр `03-inventory-equipment`.
4. Верхняя **«Торговля»** открывает настоящий каталог. Если далеко — обычным движением к торговцу заставы, HUD подсказывает «Торговец заставы · Торговля» в пределах3м. Показать каталог/цену/доступность без Buy/Sell/повторных операций. Кадр `04-trader`.
5. **«Другие действия · F8»** (либо F8) → legacy **«Мир / RP»**. Внутренние вкладки S3: **«Задания»** (список/существующий прогресс без принять/сдать/награды), **«Карта»** (реальная owner карта/разрешённые метки), **«Группа»** (текущая группа либо честно пустое состояние/каталог, без Create/Join/Leave/Dissolve). Отдельные actual44 кадры `05-quests`, `06-map`, `07-group`.
6. Там же **«Хранение» → «Комнаты и содержание»**: настоящий bunker UI/доступные текущие комнаты, срок/долг/уровень. Кадр `08-bunker-ui`; без покупки/продления/улучшения/изменений шкафа. Если комнат нет — это evidence пустого bunker UI, интерьер и владение не подтверждены; не подставлять исторический кадр. Вход внутрь для данного обзорного маршрута не требуется.
7. Escape → общий FP/окружение (можно `09-world-return`). **Command-Q** в игре либо «Завершить игру» launcher → дождаться child exit → «Выйти» → закрыть launcher. Сохранённый мир/common штатно останавливает только Root своим текущим controller; этот пакет не посылает `quit` старой сессии.

Кадры создавать штатным Capture (по умолчанию F12) либо согласованным runtime capture. Имена здесь — план, не существующие файлы. Записать actual absolute path/SHA/время/связь с текущим child44, маршрут/вход/обычный Continue/exit и присутствующие UI. Если F12/GUI шаг не работает — записать точный шаг и отсутствие evidence. Старые Mac32/34/36/37 кадры остаются historical scoped carry, **не кадры44**. На момент передачи весь перечисленный GUI44/launcher11/фото/exit **не проверен**, evidence нет. Никакого full T3 GO/owner acceptance этим пакетом не заявлено.

Источники: `CURRENT.md`, `docs/tasks/S3.md`, `agents/game/AGENTS.md`; existing QA10 README/owner-route/root37-v2/binding/package-summary/installed-proof; freeze44/source/witness; текущие выводы/границы `docs/slices/S3/T3-REVIEW.md`; pinned44 `S3GameplayPresentationAdapter.cs`, `S2Controls.cs`, `S2Hud.cs`, `S3Hud.cs`. Проверка пакета только чтение/подстановка текста/расчёт SHA малых файлов, без импортов/CLI-help/тестов/бинарей/Unity/CUA/сервисов/архивирования. Это подготовка завершающего показа текущего T3, не новый QA этап.
