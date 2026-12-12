Adapter V2 — ТОЛЬКО3 source guard fixes из полного review batch. Old V1 source1176/manifest8e765, manifest-sourcef457, compileproof9a6, activeALL459/669a/debaf6 и старые packets immutable. Никаких CLI/import/tests/SQL/apps/native/services здесь не выполнялось.

1. Whole budget mode-specific: readonly-preflight60s, first-seed-existing180s. Sanitized timeoutcode READONLY_PREFLIGHT60_TIMEOUT / FIRST_SEED180_TIMEOUT сохраняется без exceptionmessages. SQLstatement5/subprocess15/fixture120 прежние; RO ветка возвращает ДО fixtureinvoke.
2. Cache — actual whole tree, РОВНО11 плоских regularfiles с exact map/SHA из Rootcompileproof. Любой extra file (включая runtimeconfig.dev/probingDLL), directory, missing/unpinned file/symlink/ancestor symlink отвергается. Теже actual d31/cache11 hashes; ничего не rebuild/re-sign/rebindactive.
3. Output только HERE/private/mode-UUID. Все существующие ancestors real/nonSymlink; HERE ownercurrentuid. Existing privateparent ОБЯЗАН realdirectory/currentUID/0700; никаких chmod/repairexisting. Missing parent создаётся0700 и проверяется. Output freshmkdir0700/noexisting/brokenSymlink; privatefiles прежниеCreateNew/O_NOFOLLOW0600. Не исправляет права чужих путей.

ReadonlySQL/source/fixturelock/once-marker/directinvoke/reviewproof/report/postproof/seededtrue/publicmanifest body после lock возвращается к V1 byte-exact — firstseed semantics не менялись. Actual seedproof неизвестен, firstseedauthorizationfalse/proofNULL. Root может отдельноreview/исполнить ТОЛЬКО RObranch сначала; никакого seedGO от sourceготовности.

Новый loader фиксированно читает manifest-adapter-v2.json. Root после same-review создаёт НОВЫЙ binding из binding-readonly-v2.pending.json: modeRO/execution_ready/cache_compile_reviewed/root_no_services_or_native_reviewed=true; остальные seedflagsfalse/proofNULL. Future command (НЕ выполнялась):
```sh
python3 -B /Users/vokinsilok/DevGame/work/s3-t3-load/fixture-scene-fix-staged/continue-first-seed-v2.py readonly-preflight --execute-owned-qa --manifest-sha256 <manifest-adapter-v2-SHA> --binding <NEW-reviewed-readonly-v2.json> --binding-sha256 <SHA> --output /Users/vokinsilok/DevGame/work/s3-t3-load/fixture-scene-fix-staged/private/readonly-preflight-<32hex>
```
После actualproof+review отдельный firstseedbinding из V2pending/другаяmode/новыйoutput; доэтого ЗАПРЕЩЕНО. Использовать V2 filenames/SHA, остальные условия README-continuation.md неизменны. Failed V1 и всеpartialdata сохраняются, nosecondseed/reset/reseed/API/accounts/services. Источникиоднойsceneправки и внешнийcompiledcache не менялись.

Выполнены AST/hash/staticdiff проверки: lock→RO→seed→metadata fragment byte-exact; source содержит60/180modecodes/exactcachetree/nochmodexisting. Никакого FS/DB/runtime semantic test или actualROresult не заявлено.
