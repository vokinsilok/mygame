# AIM после Mac28: причина промахов ещё не установлена

Только source/offline analysis. Старые V4/V6/V7 и исчерпанный cap **6 выстрелов** остаются FAILED; новых выстрелов, V8, native/HTTP/SQL/сервисов/тестов здесь нет. Actor49 остаётся offline. Числа и SHA входов — в [analysis.json](analysis.json).

Mac28 no-fire `native-5274e462c77d4b78b05557538c448257` (summary `212ec45f…`) подтвердил на клиенте P=(.209183291,.029999733,−.508737), eye=P+(0,1.6,0), yaw180/Standing/lean0/scale1, capsule centerY=.9/height1.8. Оба snapshot 4/6 согласованы. Название поля `server_eye_position` не делает его серверным замером: payload прямо помечен `client_derived_own_avatar_pose`, `remote_authoritative=false`.

Root readonly-capture `accepted-six-fire-receipts.json` (`a2a499b8…`) содержит 6 разных accepted Fire операций. У первых двух одинаковый aim (.0541420579,−.0283709988,−.9981301427); у четырёх V7 — (.05674909055,−.03042137809,−.99792486429), совпадающий с прежней реконструкцией до float32. Ветка потери supplied aim/использования camera-forward **не объясняет эти receipts**. Receipt фиксирует accepted request aim, не фактическую origin/shotAim после spread, попадание или сохранение damage.

В `S1Dedicated.cs:552–588` Rifle стартует из `eye−up*.205+Right(yaw)*.22+aim*1.37`; скорость750, drag=.0006/м, sphere мутанта имеет radius **.65м**, центр `mutantPosition+up*.65`. `Round` — ссылочный `sealed class`; изменение Position/Velocity не теряется как копия struct. Отдельного `RaySphereDistance` в этом пути нет: near-root вычисляется непосредственно в строках578–581.

Для наблюдённого **исправленного** client-ray длина до центра30.194427м, вход в sphere29.544427м. Source arithmetic с gravity(0,−9.81,0), без world blockers/spread, даёт:

| dt | длина первого segment | near первого segment | segment пересечения |
|---:|---:|---:|---:|
|1/60|12.500033м|29.544435м|3; near4.637746≤length12.314753|
|.02|15.000047м|29.544439м|2; near14.544427≤length14.865747|
|1/30|25.000131м|29.544460м|2; near4.544353≤length24.628193|
|.05|37.500295м|29.544500м|1|

`near>length` в первом segment законно откладывает пересечение: следующий segment начинается в прежнем конце. Проверяется весь отрезок, поэтому большой шаг сам по себе здесь не даёт tunneling. `disc` остаётся около .4224; это не пограничный float32 discriminant. Таблица — арифметическая модель формул, **не запуск Unity/проверка actual dt**. Runtime dt≤.05, но фактический sequence dt неизвестен; source отдельно удаляет round при длине≤.00001 или Age>2.

Для **реально принятого V7 eye-only aim**, без world blockers, yaw180 даёт miss-distance≈.300643м < .65м. Максимальный offset от бокового/вертикального muzzle (.22,−.205) — .3007075м при любом yaw. Падение за≈.040с полёта —≈.008м; здоровые руки и WeaponInstabilityMultiplier≤1 ограничивают source spread величиной .03° (≈.0165м на31.6м). Эти эффекты при совпадающих authoritative pose/aim не объясняют пять последовательных miss. Исправленный Mac28 ray не был одним из шести старых выстрелов и не доказывает их server LOS.

`StepProjectiles` отдаёт приоритет world-hit перед входом в sphere (`bodyDistance<hit.distance`); raycast проверяет **server** physics scene. Near-muzzle Linecast перед commit покрывает только короткий участок до muzzle. Клиентский clear-ray исключает blocker лишь в текущей клиентской сцене. Saved Linux13 source pin связывает старый builder с VIS_v1; Mac28 — новый builder с S3_Meshy. Editor SCENE_CONTRACT (`6f6ac2f3…`) сравнивает все340 collider-records и6 anchors как exact equal, однако не является снимком загруженных collider/pose Linux13. Server build marker не содержит sourceScene/sceneSHA, source88 map не пинует scene-файлы. Различие названий сцен подтверждено, различие runtime blocker пока **не подтверждено**.

`S2CombatServer.cs:154–157` выбирает shooter по Character через FirstOrDefault, без Closing-фильтра. При штатном reconnect `Admit:180–184` ждёт Busy/queuedCombat старого detached session, переносит State/Player, затем удаляет старую запись; `Close:644` сам по себе оставляет тело120с, `FreezeDetached` затем удаляет запись. Поэтому длительность detached не доказывает duplicate Session; actual таблица sessions во время shot не сохранена. У мутанта нет shooterProtected gate, в отличие от player damage. Все6 source-derived impact IDs уникальны; алгоритм — SHA256 первых16bytes с .NET Guid little-endian, **не UUID5**.

Следующий разделитель без нового выстрела — root readonly lookup шести `mutant-impact` IDs из JSON. Наличие/receipt существующей impact-операции означает путь enqueue/persistence и требует точной классификации. Отсутствие строки само по себе ещё не доказывает геометрический miss: остаются launch/physics/queue/exception до durable commit. В source ожидаемые ошибки: `S2_COMBAT_COMMIT_PENDING`, `S2_COMBAT_OPERATION_REJECTED`, `S2_COMBAT_PERSISTENCE_FAILED`; последние256KiB world-log не заменяют исторический интервал. Для окончательного вывода нужны authentic impact records и/или authoritative launch/segment/world-hit/target-pose evidence; их здесь не выдумывали. Новая стрельба этим документом не разрешается.
