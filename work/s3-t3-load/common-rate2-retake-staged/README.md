# Common R2 — один retake50/600 на candidate40

**SOURCE-ONLY, ожидает отдельного source-review.** Файлы созданы только в этой новой папке. Никакие proof/runtime/bindings/SQL/tests/services не выполнялись и не менялись. Предыдущие V8/V9 FAIL и once сохранены.

Основа: pinned G40 outer0c911737…/guard3c64f002…/ready-manifest77c009cb…/phasee6177105…. Unity40/18/25 и current40 source/build/witness неизменны. Approved V9 SDKd1fc…/route5155…/driverd481… не менялись; трафик,14storage roles,FIFO,precision0.08,50/30/600 и все сроки/лимиты сохраняются. Phase1380 прежний.

Root-live-common-rate2-proof.py — read-only утилита будущего явного Root-запуска. Она принимает --execute-owned-readonly, --world-preflight/--world-preflight-sha256, --runtime/--runtime-sha256, --config/--config-sha256, --common-freeze/--common-freeze-sha256 и --output. Config строго stand/private/config.json,0600; содержимое не сериализуется. Output строго новый0600 stand/private/common-rate2-live-<32hex>.json. Common freeze строго Root-common-build-r2/FROZEN_COMMON_HASHES.json236ee90e…; expectedDLL45592a1c…. Все refs Root заполняет фактическими значениями.

Reader проверяет common6 source + active9/frozen9 на диске, source manifest649c8aa0…, reviewed route5155, isolated contract и world preflight reader9e56bc0d…. CommonPID берётся только из strong world preflight и совпадает с runtime. ps подтверждает own UID/lstart и ровно2 argv dotnet+activeCommonServer.dll; lsof подтверждает listener127.0.0.1:5280 и FD1 в том же owned logdir. Числовые f-поля игнорируются; env и raw argv/log contents не читаются/не выводятся. Проверки повторяются до/после, PID/lstart/log/listener/DLL должны остаться прежними. SQL и импортов project tools нет.

Проверка роли/namespace основана на pinned private config + reviewed route + соответствующем runtime/launch identity. Environment процесса и соединение с БД не исследуются. SHA загруженного в память кода **не заявляется**: process_memory_hash_verified=false. Это ограничение входит в proof и проверяется outer.

New outer требует b.live_common_preflight:0600 proof связывает ровно b.runtime, b.live_outer_preflight, commonPID, CommonFreeze236…/DLL4559… и новый reader SHA. m.source_inputs содержит common6,active9,frozen9,freeze/source manifest и helper pins, поэтому штатный candidate(m) до/после нагрузки проверяет backend drift. New guard добавляет эти pins и new outer/proof/phase, сохраняя исторические.

Новый once: load-material-r4-v9-common-rate2-candidate40-started.once.json. Новый phase purpose ROOT40_ONE_COMMON_RATE2_AWAKE_AND_RESOURCE_FINALS; records Root40-common-rate2-awake-owned-process.json и Root40-common-rate2-awake-phase-complete.json.

Static manifest execution_ready=false; actual runtime/PID/baseline/once/common proof refs=null. После source-review Root создаёт отдельный READY manifest в ЭТОЙ папке (outer HERE), preliminary binding с новым guard SHA, material binding с live_common_preflight и прежними обязательными refs, затем phase config/collector bindings с новым purpose/record names. Текущий baseline должен быть после обычного возврата0..23 и typed50. Reset/reseed/patch сохранений не предусмотрены.

Root сообщил common API R2 actual PASS:14checks4.026s,50boot250+cleanup150,aliases/account/coarse/world2200/stamina125. Это carry от отдельного принятого теста, не результат этой source-поставки и не50load PASS/T3.
