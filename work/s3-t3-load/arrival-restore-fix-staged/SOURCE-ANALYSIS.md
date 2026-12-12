# Continue после неудачного restore — минимальная production-правка

Написано, не собрано и не проверено в игре. Единственный активный изменённый файл — S3WorldServer.cs. До правки SHA084309a9… точно совпал с canonical39 source-pins.json316ecbf6…; preimage сохранён без изменений. После правки SHA519ba61b…. Две буквальные замены, byte-inverse точен.

После успешного CommitWorldDurableAsync вводится actorSpawnSelection для текущего участника spawn-select. Существующий SetServerState вызывается при прежнем moved либо при actorSpawnSelection и Avatar.Ready=false. Actor с Ready=true и малым смещением, другие операции с малым смещением, view, ранний replay и неуспешный commit не получают новой ветки rearm. Прежний moved>.1 по каждой оси сохраняет поведение остальных случаев.

Причина: Avatar при ошибке TryEnableRestoredPose оставляет Ready=false и restorePending=false, следующий FixedUpdate выходит без новой попытки. Continue через ReserveS3Point может подтвердить свободную точку и снять arrival, но прежний moved-порог не запускал восстановление повторно при малом изменении. Probe.ready означает доступную клиентскую сессию, а не Avatar.Ready.

Поза берётся только из validated next.X/Y/Z после обычного Reserve/NLR и атомарного commit. Нет ручного Y, forcepose, QA-обхода, нового таймера или снижения порога. Reserve использует ground+.09 и фиксированную капсулу; Avatar проверяет фактическую капсулу/skin. Это разные проверки, поэтому новый rearm не доказывает устранение любой геометрической причины первоначального отказа.

Факты Root: у actor7 все старые шаги0..5 были Avatar.Ready=false; новая сессия без arrival/business уже в первом snapshot имела Ready=true в той же точной позе. Это не15-секундное доказательство постоянной неготовности; причина первого restore failure неизвестна, включая возможную гонку. Latest typed assessment7328fc91… сохраняет2200UID/50 персонажей; в этом source-пакете runtime/данные не читались и не менялись.

Далее: независимый source review, coherent build40 и адресный runtime7. Physics-fixture будет отдельным новым source-пакетом и не задерживает review этой правки. Полный successful-commit→Ready→обычный native movement и отрицательные controls требуют интеграционной проверки.
