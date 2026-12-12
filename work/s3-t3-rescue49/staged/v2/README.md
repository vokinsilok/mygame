V2 — только if(full) вокруг трёх новых readonly полей owner_client_id/medical/mutant_projection. Metrics-only wire сохраняет прежний состав; обычные явные snapshot/NativeActor full samples сохраняют medical/NPC observations. ACK/target/bodyPart/defaultChest/target_boot.py неизменны.

V1 source2896b2cf…/manifestb9ca8f34… immutable. `before` — предложенный v1, `after` — v2; helper.patch показывает только эту delta. combined-from-active.patch идёт от active57174c3… к итоговому v2 для root all-preimage apply после того же review. Активный helper здесь не менялся. Новая canonical client compile/SHA binding и actual rescue остаются у root; compile/SQL/native/services не запускались.

Source checks подтверждают: удаление v2 if(full) блока даёт metrics-only часть baseline; v1→v2 отличается только wrapper/indentation; whole-file DEVELOPMENT&&!UNITY_SERVER guard и строгий boot49 сохранены. Полный orchestrator не входит в эту поставку.
