# Staged v2 — R5/P1 + R6/P2

Режим: только staged patch, не применён. Активные source/тесты/сцены не записывались, compile/QA/native не запускались. Координатор применяет после общего freeze release и сверки before SHA. Before/after копии — before/ и after/; SHA — manifest.json и before-sha256.txt.

Нужны только `Server/S1Dedicated.cs` и `Server/S3EventsServer.cs` внутри apps/unity/DevGame/Assets/DevGame/S1. Runtime/S3ItemTree.Stamp, UI, map/uint, Editor, сцены, manifests, protocol и схемы данных не меняются.

Текущий S1Dedicated baseline — aef3ad0f480b0d43fff5dbddbbc5fa3739e9c26c0728296cb525edfeb8d4e0cb. Прежняя побайтная v1 копия37cb… была перезаписана при staging; точный diff37cb→aef3 не подтверждён. Активный чужой aef3… сохранён целиком в before; v2 строится по нему и сохраняет остальной текст. Известные v1 SHA и вердикт честно сохранены в failed-v1/known-only.json, без утверждения о наличии исходных v1 файлов. V1 не применялся.

## R6 и same-pending

Auth/owner/Guid/action/finite payload проверяются до обработки. Если incoming operation равен текущему pending operation, проверка action и трёх float aim выполняется **синхронно до Busy/lookup/await**: точный retry возвращается, изменённый payload отклоняется без отмены исходного pending. Это не создаёт окна, в котором movement cancellation уже отдала ACK2, а старый resolver создаёт таймер заново.

Для остальных durable intents Busy берётся до первого lookup await; после него повторно проверяются dictionary session object, player, исходный client owner и тот же активный AuthorityWindow. Чужой actor/иной action/aim отклоняются. Найденный сохранённый receipt возвращается до Conscious/Sleeping/Hands/Weapon/arrival/pending prerequisites и без нового таймера/расхода. Текущий персонаж не заменяется старым snapshot.

Для **другого** operation, пришедшего при pending, захватывается pendingAtEntry. Если receipt найден — возвращается прошлый результат, не отменяя текущий pending. Если receipt не найден, новый не-Fire intent по-прежнему игнорируется, даже когда первоначальный pending успел отмениться за lookup await; новый таймер из него не возникает. Новый Fire сохраняет прежний путь: mutable проверки → отмена ещё существующего pending → новый Fire. Повтор старого сохранённого Fire ничего не отменяет и не запускает.

Busy передаётся продолжающимся Execute/CancelSurvivalJob явно; resolver не снимает чужую продолжающуюся блокировку. Current weapon UID/tree stamp проверяется для новых операций/завершения pending. Он не сравнивается с прошлым при receipt replay, поскольку после успеха мог закономерно измениться. Semantic intent binding — прежний ReadReceipt(action+aim) плюс world/operation/actor; exact WorldTransaction fingerprint по-прежнему проверяет store.

## Guard непосредственно перед первой отправкой

API в `CommitS3EventsAsync`: последний необязательный аргумент `Func<bool> preDispatchGuard=null` после edit. **Только Execute** передаёт `()=>IntentSessionActive(s,requestPlayer,requestClient,requestAuthority)`; остальные callsites ничего не меняют.

После ожидания s3Lane, prior lookup, event/history I/O и полного создания immutable WorldTransaction helper вызывает predicate один раз непосредственно перед `CommitWorldDurableAsync`, без await между predicate и вызовом. False бросает отказ до отправки, не принимает предложенные state/realm и не создаёт bullet. Если request уже отправлен, predicate больше не проверяется: uncertainty retries того же request и уже принятый commit переживают последующий revoke/disconnect. Для lifetime QA барьер нужен **до predicate**, а не внутри uncertainty loop после первой отправки.

## R5 без дополнительного postconfirmation read

Ранний prior receipt в CommitS3EventsAsync по-прежнему перечитывает актуальное состояние и возвращает CommitAttempted=false. Если prior==null и собственный request отправлен, успешно вернувшийся CommitWorldDurableAsync означает принятый exact immutable request, в том числе при Replayed=true. Новый бесконечный reload retry удалён. Helper принимает свои work.Realm/characters и фактические committed versions как при обычном успехе, возвращая CommitAttempted=true и исходный committed.Replayed. После подтверждения нет нового await до возврата и runtime launch.

Полнота подтверждена чтением `packages/com.devgame.world/Runtime/Server/PostgreSqlWorldTransactions.cs`:

- CommitWorldAsync: replay читает fingerprint, actor и world_receipt; прежде возврата проверяет точное совпадение fingerprint и actor, затем вызывает тот же DecodeReceipt, что обычный commit.
- EncodeReceipt:220–229 записывает количество и **каждый** request.Character/Entity с его ID и ExpectedVersion+1.
- DecodeReceipt:231–238 читает обе полные коллекции через ReadVersions и передаёт их в WorldTransactionResult. Обычный путь тоже возвращает этот receipt через DecodeReceipt.

Это фактические версии из durable receipt, локальные фиктивные версии не создаются. Busy и s3Lane удерживаются; изменяемые work документы/characters являются теми же bytes, что были приняты в request. Неизменённые world documents сохраняют прежние версии под той же lane.

Execute запускает пулю только при CommitAttempted, из захваченных до I/O origin/aim/profile/shooter protection. Обычный intent replay до proposal не доходит. После принятого request последующий disconnect/revoke не отменяет пулю; owner ACK/проекция идут только исходной ещё активной привязке. Close/Admit уже ждут Busy. Нет возврата патрона или общего effects framework. Полный process crash/Shutdown с исчезновением летящей пули этим изменением не решается.

## Staged source checks — не runtime PASS

Сопоставлены следующие пути без компиляции/исполнения продукта: exact same-pending retry до await; changed payload без cancel; other pending incoming после отмены; receipt до mutable условий; session identity после lookup; guard после всей подготовки и перед первой отправкой; отсутствие guard внутри uncertainty loop; принятие exact own poststate/полных receipt versions после confirmed replay; один launch вне owner ACK gate; старые callsites с default-null guard. Подробные ожидаемые исходы — staged-checks.json.

## Адресный runtime retest после применения

На изолированном T3 мире с новым QA персонажем и известными .308 UID выбрать Fire operation F вне safe zone и цель с предсказуемым попаданием. Однократно после **реального успешного** store.CommitWorldAsync(F), до получения ответа CommitWorldDurableAsync, выбросить IOException. Тот же immutable request повторяется и возвращает Replayed=true. Ожидание: расход1, Spent, износ1, launch1 с SourceOperation=F, Shots+1, максимум1 соответствующий damage receipt. После этого обычный повтор F/action/aim даёт свежий success1 без launch/расхода. Изменённый payload/чужой actor отвергаются.

Вариант lifetime: новый F-pre задержать QA await-барьером после подготовки immutable request, **перед preDispatchGuard**, отозвать/разорвать сессию, отпустить барьер. Ожидание: zero store commit attempts, zero bullet, неизменные ammo/H/M. Отдельный F-post: дать пройти guard и настоящий commit, разорвать связь до возврата lost-response retry. Ожидание: принятый F-post всё равно создаёт ровно1 bullet из исходного snapshot; старое continuation не отправляет ACK новому owner.

Same-pending: начать LoadFixedRound P, сразу повторить P с прежним payload при потенциально задержанном DB чтении; для этого retry lookup вообще не должен начаться. Движение отменяет исходный P с ACK2. После отмены и отпускания любого read barrier нет нового таймера/расхода от того retry. Изменённый payload P отклоняется, исходный pending остаётся; другой новый не-Fire Q при P не создаёт таймер после отмены P. Новый Fire Q сохраняет обычное прерывание; сохранённый старый receipt Q лишь возвращает прошлый ACK.

Saved-step: успешно сохранить LoadFixedRound L, проигнорировать первый ACK, затем сменить руки/уснуть/изменить позицию и повторить L. Свежий matching success1 после lookup, без ActionEnds/WeaponAction и без второго расхода. Новый L2 в тех же запрещающих условиях отказывает. Задержанный lookup + замена/revoke сессии не создаёт pending/commit/ACK новому owner.

Нужны версия client/server, F/P/L, traces commit attempts/guard/launch/свежего ACK и typed before/after ammo UID/H/M. Старое неизменное NV не считать новым ответом replay. Эти сценарии предложены, не запускались; текущий gate не закрыт.
