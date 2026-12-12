V2a — только исходники адресного маршрута после V1 quote-only FAIL. V1 и неисполненный V2 сохранены неизменными.

Единственные изменения Python: armor-phase-v2a.py убирает первый waypoint (8,2.5) из начального подхода к торговцу; остаются (1,2.5) → (1,5.8). Это путь от фактического sealed47CP (1.0669937,.3199997,6.313374) через frontdoor. Новая геометрия/clearance не заявлены. Последующий return и optional observer routes неизменны. armor-two-v2a.py меняет ровно literal phase-v2.py → phase-v2a.py.

Сохранены privacy quote predicate без ActorId с reply.self.publicId==buyer.owner, все token/trader/catalog/qty/total/carry/cap350 проверки, strict pinned V1 no-buy gate, прежний новый marker armor-two-buyer47-v2-one-attempt.json (по Root ещё отсутствует), все caps/ACK/UI/restore/cleanup. Никаких новых покупок, retry, first-marker bypass или удаления прежних evidence.

Root actual v1-no-buy-typed-link.json SHA9f05dbc239da4a16e3bc897a4640ab20bb6edf4ac8826e7b34c381c386fe35cc соответствует gate. В manifest-v2a.json pinned оба exact after-V1 CP:47 beca7600… и48 8c8775bd…, а также исходные before/after ссылки proof. Root подтвердил same body/full18+17items/wallet10000+9985/health100/blood5000/ammo60+53/XPskills; естественные pose/nutrition отдельно сохранены в proof. Это actual Root read-only доказательство, не запуск этим packet.

manifest-v2a.json по-прежнему execution_ready=false/runtime_rebind_pending=true/server_preflight=null/before_progress_world=null. Root вручную создаёт новый reviewed executable sibling binding со свежим outer online0/defaultfaultoff и V2 world-before; актуальные canonical32/source459/runtime факты подтверждает целиком. В CLI из README-v2 заменить только script на armor-two-v2a.py и explicit driver/binding path/SHA. Не редактировать старые manifests/marker и не выбирать latest автоматически.

Здесь выполнены только AST/чтение immutable JSON/проверка SHA и exact two-literal diff; без импорта SDK, CLI harness, приложений, тестов, HTTP, SQL, Unity, native и сервисов. Source459/builds/runtime не менялись. Actual Armor/Helmet/frames/durable PASS не заявлены.
