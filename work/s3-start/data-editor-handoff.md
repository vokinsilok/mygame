# S3: подготовленные редакторы данных

30.10.2026. Область: новый Server/S3DataEditorServer.cs и его `.meta`, дополнение Runtime/S3Hud.cs, этот документ. Существующие server commands/projection, Runtime progress/admin, сцена и сохранения не менялись исполнителем. Service-offers в S3Hud сохранены; SHA256 файла до шага: `5bf908931a3d1d32995469d8b21c8c4384d04f8768bb0b1a0968c870bb8a09a0`.

Координатор подключает cases `admin-catalog` → `ApplyS3CatalogEdit(work,args)`, `admin-quest` → `ApplyS3QuestEdit(work,args)`. В ответе присваивать `dataEditors = ProjectS3DataEditors(actor)` **включая null при отсутствии прав**, чтобы убрать старую проекцию после отзыва роли. Методы private внутри partial S1Dedicated.

Каталог требует Economy; задания — Content. Все аргументы обязательны, неизвестные поля отклоняются. Общие поля `revision` (текущая Administration.Revision), `reason` (3–256 символов). Изменение повышает admin revision и сохраняет S3AuditEntry в RecentAudit плюс отдельную EntityWrite audit той же world-транзакции. Полный аудит остаётся серверным; editor projection не содержит actor/recipient GUID.

`admin-catalog`: `catalogId`, `sellEnabled`, `buyEnabled`, `dynamicPricing` (null — правило NPC, false — фиксированная, true — динамическая цена), `sellMinimum`, `sellMaximum`, `buyMinimum`, `buyMaximum`, `physicalMinimum`, `target`, `physicalMaximum`, `priceMinimumStock`, `priceMaximumStock`. Редактируется существующая строка на полном клоне Economy с Validate; Revision строки повышается. Количества/UID не выдаются и не удаляются. Уменьшение верхнего физического предела ниже имеющегося запаса запрещено. Если новый порог уже достигнут открытой позицией, включается обычный общий перерыв без изменения количества. Старые котировки инвалидируются.

`admin-quest`: `questId`, `minimumLevel`, `rewardMoney`, `rewardXp`, `objectiveId`, `objectiveRequired`. Меняется количество одной выбранной подготовленной цели. Использованы предоставленные координатором runtime helpers PreparedDefinitions/ApplyPreparedDefinition; структура/ID/вклад сохраняются, для активных целей Required не ниже уже учтённого Progress, Completed и RewardRights не трогаются. Новых схем/прав на выполнение кода редактор не принимает.

Projection: `{revision,catalog:[id,name,rowRevision,<поля выше без revision/reason/catalogId>],quests:[id,title,minimumLevel,rewardMoney,rewardXp,objectives:[id,title,required]],pages}`. Каждый список доступен только своему разрешению, максимум128 строк и20КБ; при усечении pages.hasMore и явное сообщение UI. Полной серверной пагинации сверх этой границы пока нет; текущий исходный каталог и4 задания укладываются по числу строк, реальный размер ещё не измерялся.

В существующей вкладке управления добавлены сворачиваемые формы, человеческие названия и локальный preview разницы/основания. Затем отдельное подтверждение с текущей revision и устойчивым OperationId; повтор использует прежнее тело. Смена revision запрещает старое подтверждение. Ошибка/успех/переподключение сбрасывают preview. Сети и BlocksControl не менялись.

Проверка: адресное чтение контрактов и нового кода. Компиляция, Unity, сервисы, тесты, авторизация в игре и сохранение/восстановление **не выполнялись**; необходимы общая компиляция координатора и T3. Незавершённая интеграция двух cases и projection — ответственность координатора, не заявлена готовой.
