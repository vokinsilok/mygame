# OwnerKolyaJogV2: происхождение и изменение

Заказная мужская OwnerKolya-модель с ранее подтверждёнными правами. Собственные motion curves; сторонний mocap/чужие clips/новые зависимости не использовались. Прежние mesh/skeleton/bind/weights/materials, Generic Idle/Walk/Run неизменны. Оружие и женский персонаж исключены из V0.1.

V1 source и импортная неудача сохранены. V2 исправляет протокол внешнего frame по точному принятому RunSample.prefab; новая калибровка rig не создавалась. Сохранены speed3.5/cycle0.7/duty0.28/stride2.45/171.43steps/min/height0.27. Единственный motion delta — pitch toe-off32→40 после native reach23.47мм. Координаты/локальные единицы/совместимость и повторный импорт — IMPORT_CONTRACT.md.

AUTHORING.json редактируемый config; Jog-targets.json конкретные43targets с rig metadata; RIG_CONTRACT.json закрепляет originalFBX/calibration hash и фактический метрический frame. Namespaced helper/source/runtime/sample tools в tools/v01/character-jog-v2, exact copies импортируются в собственную OwnerKolyaJogV2 область. Готовый отдельный Jog.anim реально создан/проверен в sample, но пока не принят владельцем и не является завершённой сетевой интеграцией.

Source/native evidence/manifests и команды: work/model-porting/owner-kolya-jog-v2/HANDOFF.md. Старый генератор Run не запускался; source/checks не переписывают старые output.
