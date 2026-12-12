# R8/P1 — biography перед сохранением профиля

**Написано только STAGED. Не собрано, не проверено native/БД, R8 runtime не закрыт, T3 GO отсутствует.** Профиль `agents/game/AGENTS.md`. Active, frozen documents/NAV v1/v2, приложения, процессы, Unity, SQL и сеть этим исполнителем не изменялись/не запускались.

Подтверждённый source-дефект: свежий `S2Hud` инициализировал `biography=""`, устанавливал `profileLoaded=true` по публичным NV callsign/appearance/skin/hair, не получая biography. Прежний Save передавал пустую строку в настоящий `ProfileRpc`, а `SaveProfile` устойчиво заменял сохранённую непустую biography. Этот пакет не пытается восстановить уже ранее стёртый текст.

## Файлы и baseline

Ровно три after: `Runtime/S2Hud.cs`, `Runtime/S3Hud.cs`, `Server/S3ProjectionServer.cs` в `apps/unity/DevGame/Assets/DevGame/S1/`.

- `S2Hud.cs` before — active исходник при назначении.
- Overlap `S3Hud.cs`/`S3ProjectionServer.cs` before — exact frozen `work/s3-documents-nav-fix/v2/after/`, manifest SHA `d7d4f83d121d94eaa23f6a7882b1aa44eb7cd93ee817b16882390dc5e687d1bc`. Root сообщил, что эти after уже применены; all-preimage guard сверяет их перед R8.
- Все before/after SHA, зависимости и patch — `manifest.json`, `before-sha256.json`, `changes.patch`. Остальные три documents/NAV v2 файла — проверяемые зависимости, не переписываются.

Новых NetworkVariable, RPC, протокола, save format, схемы БД, `.meta` или Unity asset нет. `S1Player.RequestProfile/ProfileRpc`, `ConfigureProfile/SaveProfile`, `S2Rules.ProposeIdentityChange`, receipt/codec и игровые цены/сроки не меняются.

## Owner-only snapshot и API

`ProjectS3` добавляет **только в собственный** `reply.self.profile` authenticated actor полный согласованный снимок из одной копии его `Identity`, при наличии текущего `S3ClientProjectionContext(actor)`:

```text
clientContext: string собственного transport nonce
callsign: string (3..24)
biography: string (0..256; пустая строка — допустимое намеренное значение)
appearance: integer 0..7
skin: integer 0..7
hair: integer 0..15
```

Привязки — outer `server`, `self.publicId`, собственный `clientContext`; account/body/session IDs и поля других персонажей не добавляются. Foreign map/nearby/roster/contact projection paths побайтно сохранены. Единственный чужой показ biography остаётся ранее согласованным добровольным documents intent, этот путь здесь не меняется.

`S3Hud.ReceiveS3OwnerProfile` требует текущие server/owner object/publicId/clientContext, string/int types и полную bounded схему. Bio извлекается в отдельный private owner cache, а `self.profile` удаляется **до** generic view/`ResponseReceived` merge: stale self не сохраняет чужую biography в общем `ReadSection("self")`. При Bind/disconnect/owner-object/publicId rebind cache обнуляется через уже существующий private-view reset.

Легальные readonly product методы для редактора:

- `string S3Hud.OwnerProfileScope(S1Player owner)` — текущий `serverId:clientContext:publicId` либо `""`, если это не текущий owned/spawned local player/connection. Непустой scope **не означает**, что snapshot уже получен.
- `JObject S3Hud.ReadOwnerProfile(S1Player owner, string expectedScope)` — `null` при missing/stale scope/cache, иначе deep copy ровно шести полей выше. Данные другого owner не возвращаются.

Методы не выполняют запросы/записи/Save. Scope — собственная транспортная привязка, не durable intent и не новый идентификатор тела. Generic gameplay request args/Make/Wire остаются прежними.

## Настоящий редактор и Save

`S2Hud.TrackProfileOwner` вызывается в Update, OnGUI и непосредственно перед существующим Save callsite. Сравниваются owner object, publicId, S3Hud instance и bound scope. При любой смене сбрасываются `profileLoaded`, `profileConfirm`, текстовые/числовые buffers.

На настоящей вкладке5 `HydrateProfile(S1Player)` заполняет **все** buffers из полного readonly snapshot один раз за scope, затем выставляет `profileLoaded=true`. До этого поля/подтверждение/Save disabled, preview не выдаёт дефолтную внешность за загруженную. Никакой biography fallback из NV/пустой строки нет. В самом Save остаётся прежний единственный `p.RequestProfile(callsign,biography,appearance,skin,hair)`, дополнительно ограждённый свежей проверкой binding+loaded+confirm. Shared Save wrapper и QA-specific product методы не добавлены.

Периодический own snapshot может обновить cache, но не меняет уже загруженные buffers редактора. Пользовательские правки не перетираются. Явное очищение biography не вызывает fallback/повторную гидратацию: `profileLoaded` остаётся true, существующий RPC отправляет намеренный `""`. После reconnect новый scope снова ожидает полноценный snapshot и допускает authoritative empty.

## Граница S2 совместимости

Текущий клиент уже `s3.0.0-dev` и принимает admission только с этим profile version; используется существующий S3 reply, без изменения NV/старого ProfileRpc. Frozen принятый S2 binary/normal release/сохранения не меняются. Если новый editor используется без работающего S3 owner snapshot (отсутствующий provider, старый server или ещё не завершённый bind), **Save остаётся заблокирован**. Это согласованный safe fallback; полной hydration для старого S2 transport здесь нет, он не объявлен проверенным/исправленным. Выдуманный пустой bio ради совместимости не отправляется.

## Проверка источников и применение

В этой подготовке выполняются только source/diff/SHA и AST служебных Python файлов, затем dry guard:

```sh
python3 -B work/s3-biography-fix/freeze.py
python3 -B work/s3-biography-fix/apply-staged.py
```

`source-integrity.json` подтверждает побайтно прежние S3 Request/Make/Send bodies и неизменность всех projection paths за пределами добавленного own self.profile, а также прежний единственный ProfileRpc callsite/args. Это source comparison, не C# compile, не async stub и не runtime proof. Хэши неизменённых `S1Player`, `S2Identity`, `S2PersistenceServer` и обязательного documents/NAV контракта сохранены.

После того же независимого review и разрешённого active окна только root может добавить `--apply`. Все три preimage и обязательные context dependencies проверяются **до первой записи**. При drift — остановиться и сделать адресный merge/review; after не копировать поверх чужой работы. Нужен новый coherent client+dedicated build; существующий Mac22/Linux9 этого fix не содержит. Зависимые QA/source manifests обновляются root после review, не ради обхода guard.

## Непройденный настоящий R8 retest

На принадлежащем root ordinary synthetic owner с **непустой реально сохранённой** biography, без seed/SQL/reset:

1. Fresh native/reconnect → открыть настоящий profile menu `OpenTab(5)`; до authoritative snapshot `profileLoaded=false`, Save blocked. Через actual editor hydrate все пять buffers равны own snapshot, biography непустая. Авторитетное получение snapshot само по себе не доказывает выполнение editor hydration — сравнить оба состояния отдельно.
2. Без изменений подтвердить и выполнить настоящий Save у оператора. Native/последующий production typed readback сохраняют исходный bio/callsign/appearance/skin/hair; деньги/сроки оцениваются по существующим rules, без выдуманного нулевого списания.
3. Начать редактирование biography и дождаться следующего настоящего view. Buffer остаётся пользовательским, authoritative cache может оставаться прежним. Затем явно очистить biography, подтвердить и Save: после readback/reconnect authoritative bio и editor buffer действительно пустые.
4. При смене owner/admission/server или same-publicId actor-object rebind loaded/confirm/buffers сброшены. Старый scope/поздний snapshot не гидратирует нового owner. Чужой self/map/nearby/roster по-прежнему не выдаёт biography.

Для QA допустимы отдельные readonly hooks/reflection в helper: product здесь их не добавляет. Private editor fields: `profileLoaded/profileConfirm`, `callsign/biography`, `appearance/skin/hair`, `profileScope/profilePublicId`, owner/source reference match booleans. Реальная вкладка вызывает private `HydrateProfile`; readonly observer сам не должен менять buffers/loaded или отправлять RPC. Полный scope/профильный текст сохранять только private0600/dir0700, в публичную сводку — счётчики/равенства/хэши.

**Здесь runtime/Save/SQL/Unity/apps/сеть/tests/C# build не выполнялись.** Сценарии, typed after-readback и умышленное очищение остаются за root; процессов исполнителя не оставлено.
