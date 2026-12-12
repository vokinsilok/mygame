# Vehicle motor78/r2 — исправление диагностического platform guard

**RELEASED / SOURCE_ONLY.** Изменения пакета находятся только в `r2/**`. Root ещё должен применить переход и выполнить новую минимальную native сборку. Product motor, prefab, авторская сцена, 46 исходных input pins и protected guards не меняются этим пакетом.

Actual-001 сохранил BUILD0/76.892с и native exit1/2.074с, PROOF diagnosticValid=false/vehicles0: dedicated Unity сообщает `Application.platform=LinuxServer`, `unityServer=true`, а helper ошибочно требовал LinuxPlayer. Этот ранний отказ диагностического helper ничего не устанавливает о `S4_MOTOR_AUTHORED_EQUIPMENT`. Старые001 BUILD/PROOF/FAIL/логи не переписываются. Root уже выполнил exact retirement старого link.xml; transition проверяет фактические сохранённые XML/.meta SHA из BUILD и отсутствие originals.

Ровно два C# hunk в `TWO-HUNKS.patch`:

- Runtime guard: `RuntimePlatform.LinuxPlayer` → **ровно** `RuntimePlatform.LinuxServer`; обязательный UNITY_SERVER=true, все9 prefab, private reflection, profile.Validate, EquipmentIntact, ValidateEquipment, stages и enabled-toggle остаются прежними. Обобщённого OR/bypass нет.
- Editor Folder: `vehicle-motor-078` → `vehicle-motor-078-r2`; новая сцена/linker/census создаются отдельно. Авторские сцены не загружаются/не сохраняются builder.

`root-apply-transition.py` допускает только эти два точных replacements из старых pinned helper bytes. Он проверяет SHA прежнего PINS, неизменность всех46 входов/protected guards и остальных4 source/meta targets, отсутствие Unity Editor, новые r2 paths и старый exact linker retirement. Сохраняет helper preimages в r2/execution, затем применяет только два файла, оставляя их Unity .meta прежними. Все receipts create-only. Старыe source packet/PINS/scripts не изменяются.

Новые r2 wrappers используют old base production location, но только **actual-002**: `production/actual-002-logs`, `production/actual-002-linux-arm64`, `production/actual-002-native`, `production/actual-002-retired-linker`. В root-build сохранён полный runtime-file witness в ROOT-COMPLETE.json, а stdout показывает только `runtimeFilesCount`. Никакого вывода всехruntimeFiles hashes. Source/build/runtime guards, bounded deadlines, exact settings finally restore, JSON/.meta preservation перед debug-dir retirement и network-none native runner сохранены.

Маршрут Root после окончания принадлежащего Root Editor:

```sh
python3 work/s4-integration/vehicle-motor-native78/r2/root-apply-transition.py
python3 work/s4-integration/vehicle-motor-native78/r2/root-apply-transition.py --execute
python3 work/s4-integration/vehicle-motor-native78/r2/root-build-linux.py --attempt actual-002
python3 work/s4-integration/vehicle-motor-native78/r2/root-run-native.py --attempt actual-002
python3 work/s4-integration/vehicle-motor-native78/r2/root-cleanup-link.py --attempt actual-002
python3 work/s4-integration/vehicle-motor-native78/r2/root-cleanup-link.py --attempt actual-002 --execute
```

Требуется заново собрать минимальный IL2CPP Linux ARM64 diagnostic целиком: замена managed файла внутри001 не допускается. Выходной бинарник `production/actual-002-linux-arm64/VehicleMotorAPI78`. Новая собственная сцена — `Assets/DevGame/S4/Diagnostics/vehicle-motor-078-r2/VehicleMotorNativeProbe78.unity`. Новый r2 link.xml обязательно retire exact с evidence до последующей продуктовой сборки78; старый retirement не снимает новый linker.

Ожидаемый успешный diagnostic:90 observed samples/9prefabs и `diagnosticValid=true/exit0`, при этом `gamePass=false`; фактический product validation failure в sample допускается и является целью наблюдения. Измерить normal-immediate attachedRigidbody/wheel predicates против enable/restored toggle/frame/Sync. Диагностический false predicate ещё **не установлен**. DB/world/fleet/recovery/same-op replay не выполняются helper и этим исправлением не затрагиваются.

Проверено здесь только статически: exact2 diff, Python syntax parse, byte equality INPUTS со старым packet, прежние pinned source/protected файлы, отсутствие product writes. Новая C# компиляция/native исполнителем не запускались. Все дальнейшие результаты требуют actual Root run.
