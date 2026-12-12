# AFTER v3a: controller-start plan отдельно от Intent plan

Новый AFTER-only read-postmiss-v3a.py. Original BEFORE read-postmiss-v3.py f8a8… /manifest e838… /actual531 capture cf19… неизменны. Program-v3.cs01b970… и те же13 compiled bin-v3 файлов (DLLff7d…) используются без пересборки; wrapper требует exact frozen binary map.

Binding: controller_plan — immutable START plan с controllerReady=true/fireReady=false. future_intent_plan — approved additional INTENT plan с обоими ready=true. INTENT.controller_plan равен START ref; INTENT.future_actual_runtime равен actual runtime ref. Оба plan связывают те же4d19 operation, own run/world, BEFOREcf19, temporary server manifest/d2ea overlay, caps prior1/new1/global≤2/faultoff. runtime.qa_physics_diagnostic.plan_sha256 обязан равняться controller_plan SHA, никогда Intent SHA. Остальные truthy qa flags запрещены. Так runtime не ссылается на план, содержащий его собственный SHA.

Точный BEFORE ref в manifest actual_before — before-ad1…/helper-output.json cf19c0e…; повторный BEFORE через этот sibling запрещён. Новые native paths: postmiss-native-staged/runs/corpse-two-32hex. Native binding обязан связать controller_plan/additional_intent_plan/postmiss_typed_before/phase_ref/runtime/source459/app311/tempserver/operation. Source runner32532… и phasec763… pinned; statuses/3 frames/ownerNV/stow/dead/read-only production receipt/UID/XP проверки прежние.

Новый manifest-after-v3a.json — source-ready, after_cap_plan_ready=false, actual runtime/START/INTENT/native-case bindings null до Root handoff. Один coherent Native/Controller/AFTER review; это не новая авторизация намерения. Root делает новый actual AFTER binding и reviewed ready-manifest с теми же source pins. Новые обязательные binding keys: controller_plan,future_intent_plan,server_build_manifest; before только actual cf19. Runtime/source/build/witness/population/accounts/bodies/native_* и3 native_steps остаются обязательными.

Будущая Root readonly команда сохраняет прежние args, но script=read-postmiss-v3a.py, --mode after, manifest=new reviewed manifest-after-v3a (егоSHA), binding=new actual AFTER (егоSHA), output=fresh private runs/after-32hex. Никаких compile команд: старые C#/DLL неизменны. До actual native completion этот reader PASS не даёт. Ни fire/RPC, ни SQL writes/services/native/UI не запускает.

Здесь только AST/hash/source diff. SQL/build/tests/imports/apps/native/services не выполнялись; новые файлы только в этой папке. Старый MISS/отказы/квота/BEFORE531 и доказательства сохраняются, uninterrupted/global-one-shot PASS не заявляется.
