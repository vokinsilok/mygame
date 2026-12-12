# COM-002 / ADM-005 — передача интеграции

30.10.2026. Написано, адресно прочитано; Unity/сервисы/тесты специалист не запускал. T3 не объявлен пройденным. Все назначенные исходники освобождены.

## Что изменено

- `S2TextChannel` имеет явные прежние значения Local=0, Server=1, Private=2, Squad=3, Faction=4, Anonymous=5; Formation=6 добавлен в конец.
- Старый `IS2CommunicationAuthority` не изменён. Optional `IS2FormationPublicationAuthority` реализован новым partial `S3CommunicationServer.cs`; добавлять interface в S1Dedicated.cs не требуется.
- Formation публикуется всем в общем канале под текущим именем формирования только при текущем `S3SocietyPermission.Publish` (именно Society, не Group). Членство/ранг читаются с authoritative society; лидер получает All. PublicId автора не отправляется.
- Групповые доставки сохраняют серверную проверку SharesChannel. Новый named message `s3.t.groups` передаёт server, собственный session scope, sequence и непрозрачные squad/faction tenure stamps. При смене/утрате stamp соответствующая история сразу удаляется; сообщения со старым stamp отвергаются. Kick другим игроком покрывается общей рассылкой после commit. PM не входят в revoke и никому дополнительно не выдаются.
- Bind/disconnect/смена session context очищают всю локальную историю, PM dedup/ACK и черновик overlay; это исключает перенос PM в следующую сессию. Старый ACK callback по-прежнему связан с прежним Budget/session.
- Anonymous доставляет пустой PublicId, Callsign=Аноним и `S2TextMessage.AnonymousReference`: реальный N-Guid operation устойчивой anonymous-audit. Reference не является sender ID. В чате номер виден в копируемом поле. Это отдельное поле протокола, не PM delivery MessageId и не требует ACK.
- Anonymous audit дополнен позывным на момент публикации и ExpiresAt=90 дней. Поддержано чтение прежнего payload без callsign. Текст в аудит не копируется, только SHA256. Reveal логически отказывает после 90 дней даже старым записям без ExpiresAt.
- Текст обрезается по краям, лимит 500, запрещены controls кроме перевода строки; PM recipient trim/max96/required. Для других каналов recipient очищается перед отправкой. Лимит 5/10с сохранён. Enter в поле чата отправляет один раз; при локальном отказе текст остаётся. Успешный SendText означает отправку намерения, последующий серверный отказ показывается обычным системным сообщением.

## Обязательные root hooks (файлы root не изменялись)

1. Клиент: после `Communication.Bind(Network, authority)` в `StartCommunication`, только для клиента, восстановить admission из `Network.NetworkConfig.ConnectionData` или сохранённых admission полей и вызвать:

   ```csharp
   Communication.SetSessionContext((string)envelope["server_id"],
       S2Communication.AdmissionScope((string)envelope["session_id"], (string)envelope["generation"]));
   ```

   Передаётся session_id:generation; ticket/account_id не передавать. Без контекста групповые сообщения fail closed.

2. Сервер: после `CommunicationReady` и после полной успешной выдачи/восстановления активной сессии вызвать `SyncS3CommunicationMemberships()`. В `CommitS3Work` после принятия `s3Realm=work.Realm` и версий/персонажей вызвать тот же метод. Это должно происходить после durable commit, включая Kick/Leave/Dissolve/новый tenure, и до следующей доставки/ответа. Метод сам отправляет только изменившиеся stamps; можно ограничить вызов изменением society. Предварительные proposals/rollback revoke не рассылают.

3. В самом начале `ApplyS3Command`, после извлечения args/action, но ДО игровых ограничений, RecordCombat, ApplyS3Settings/Economy.Maintain:

   ```csharp
   if (action == "admin-reveal") { await ApplyS3AnonymousReveal(work,args); return false; }
   ```

   Helper меняет только Administration audit в том же S3Work + AdditionalEntities. Не создаёт IDs/инвентарь автору публикации, не загружает его персонажа и не читает PM. Обязательная actor CAS-запись существующего WorldTransaction остаётся без изменения gameplay state. Reply с detail отправлять только после CommitS3Work.

4. В replay-ветке `RunS3Request` ПОСЛЕ успешной проверки предыдущего receipt actor+intent, перед SendS3:

   ```csharp
   if (action == "admin-reveal")
       replay["detail"] = new JObject { ["anonymous_author"] = await ReplayS3AnonymousReveal(actor,operation,request) };
   ```

   Повтор с тем же pending operation не пишет новый аудит/не повышает revision. Текущие Audit/lease/90 дней проверяются заново; утрата права запрещает replay.

5. В `SendS3` до сериализации: `SanitizeS3CommunicationReply(session,message);` Финальная проверка удаляет anonymous_author при истёкшей lease, отозванном Audit или истечении 90 дней во время await.

6. Root HUD: форма видна только при локальном `S3WorldPermission.Audit`. Запрос:

   ```json
   {"action":"admin-reveal","args":{"reference":"<N-Guid из доставленного сообщения>","revision":123,"reason":"Основание проверки"}}
   ```

   Обычная обёртка server/operation обязательна. Args принимаются ровно reference/revision/reason. Reason — trim 3–256, controls запрещены; revision должен совпасть с текущей Administration.Revision. На конфликт обновить окно и требовать новое подтверждение, не заменять revision автоматически. Пока исход не определён, retry использует тот же полный request/operation. Ответ только actor:

   ```json
   {"detail":{"anonymous_author":{"reference":"...","public_id":"...","callsign":"...","hash":"...","at":123}}}
   ```

   Результат не помещать в общий projection/PM, не кэшировать после нового view без Audit, Bind/disconnect или смены server. Internal sender Guid в ответ не входит.

## Аудит и retention

Reveal повышает Administration.Revision, сохраняет основание/actor/reference/hash/at и итог disclosed=true в RecentAudit и отдельный `s3-audit` entity того же commit с ExpiresAt=365 дней. В 365-дневную запись намеренно не копируется sender/public_id/callsign: сведения об авторстве живут в anonymous-audit 90 дней. Replay повторно читает именно 90-дневную запись, поэтому audit365 не продлевает срок раскрытия. Архив обычному клиенту не выдаётся.

PM прежние: 1000 на адресата, 30 дней; client history100, dedup/ACK1000. Групповой revoke не затрагивает PM ACK. Новый хвост TextDown содержит anonymousReference/server/scope/stamp; первые пять полей сохранены, чтение прежнего хвоста для негрупповых сообщений допустимо.

Физическая фоновая очистка БД по ExpiresAt не добавлялась и не проверялась в этой области; срок доступа enforced в reveal. Нужно проверить существующий owner storage retention route отдельно, не заявляя физическое удаление состоявшимся.

## Не проверено

Компиляция новых исходников, сеть/реальная игра, UI admin-reveal, cross-client kick/смена membership/возврат в ту же группу, поздний пакет старого tenure, restart/replay с тем же operation, утрата Audit/lease во время commit, 90/365 дней и PM retry не запускались специалистом по условиям назначения. Это адресные сценарии T3 после root hooks; исходники не доказывают их прохождение.
