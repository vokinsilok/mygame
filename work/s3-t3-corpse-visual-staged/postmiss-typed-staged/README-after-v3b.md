# AFTER v3b — только финальный phase pin

Использовать неизменённый read-postmiss-v3a.py bb224d… с новым manifest-after-v3b.json. Все правила split START/INTENT из README-after-v3a.md сохраняются.

Native writer до собственного release добавил только обработку newline-complete diagnostic log rows: final phase SHA4dc0b9d52e25e7e42d2af8d9870f71e94c756ba93d28c59ff54bfe884304d149 вместо checkpointc763. Runner32532 не менялся. V3b меняет только три согласованных phase-pin значения; wrapper/C#/binary13/BEFOREf8/e838/actual531cf19 прежние. Frozen manifest-after-v3a2245 сохранён; его checkpoint pin более не соответствует final phase и не использовать для actual readback.

Source-ready, after_cap_plan_ready=false и actual binding refs pending. Один coherent Native/Controller/AFTER review, не новый intent permit. Никаких compilation/SQL/tests/import/apps/native/services здесь не было. Для будущего AFTER те же args, --manifest new reviewed successor of manifest-after-v3b.json и его SHA; повторный BEFORE запрещён этим wrapper.
