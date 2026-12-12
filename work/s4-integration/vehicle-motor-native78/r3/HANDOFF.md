# Vehicle motor78/r3 — retest точного Root fix

**RELEASED / SOURCE_ONLY.** Все записи исполнителя — только `r3/**`. Продукт, Editor, prefab и стенд не менялись; сборка/native не запускались. Применение product fix остаётся за Root после отдельного review.

R2 actual: BUILD0/36.297с; native0/1.971с,9models/90samples, owned destroyed/network none. PROOF SHA `c7d178d07f96d7b873654adff46de3e781f28324449f2cf79fa8d4f537a2043c`: на7ground normal validation отказывает при disabled wheels; frame/Sync не помогают; enable на том же instance без кадра даёт ACCEPTED, restore disabled даёт FAIL. Boat/Helicopter проходят. Это подтверждённая улика к предложению Root, не gameplay acceptance. Старые001/002 evidence сохраняются.

R3 требует **отдельно применённый Root motor fix SHA `281c2a7c7ba4b61a6f00f41f99e1a8a2bddf32ad8e331452b8cee59263b3533a`**, исходный SHA `284250eb483906c1fbb37c68972281f08f6aae3057dd43e5329bf645ec6282dd`. Сам пакет motor не применяет. Fresh `VehicleMotorNative78R3Inputs.json` и его новый GUID/.meta содержат те же46 input rows с одним явным изменением motor SHA; остальные45 rows, prefab refs, protected guards и old source/meta не меняются. Новый builder pin относится к fresh JSON, новый own folder — `vehicle-motor-078-r3`.

Probe продолжает вызывать actual private `EquipmentIntact`/`ValidateEquipment` и authored profile.Validate. На wheel пишется `nearestRigidbodyMatchesBody`; старое поле `wheelsIntact` удалено. Новое объясняющее поле отражает новую ветку, actual method verdict остаётся основным результатом. Обычные instantiate/Awake/frame/Sync и enable/restore controls сохранены.

Добавлено23 meaningful negative controls на том же owned instance, без кадра/симуляции/Bind/network/UID/DB: на7ground disabled wheel временно переподчиняется новому foreign nearest Rigidbody, затем отдельно выключается wheel GameObject; на всех9 выключается hull. Foreign body kinematic/gravity off/collisions off и используется только как ancestry sentinel. Каждый контроль снимает before/mutated/restored и требует actual EquipmentIntact=false плюс именно authored-equipment rejection при мутации. Parent, localPosition/localRotation/localScale, enabled и activeSelf восстанавливаются в finally и сравниваются точно через Equals/boolean equality; после восстановления actual validation обязана снова принять instance. Foreign node уничтожается. Итого23 controls/69 дополнительных samples к исходным90.

`regressionAccepted` требует принятия всех normal/toggle/активированных lifecycle стадий, ожидаемого отказа до activation/Awake, всех23 отрицательных контрактов и exact restore. Только полный успешный diagnostic contract даёт exit0; `gamePass=false` всегда. Gameplay/физическое движение этим не проверяются.

Root маршрут после отдельного review/apply motor SHA и при OFF Unity Editor:

```sh
python3 work/s4-integration/vehicle-motor-native78/r3/root-apply-transition.py
python3 work/s4-integration/vehicle-motor-native78/r3/root-apply-transition.py --execute
python3 work/s4-integration/vehicle-motor-native78/r3/root-build-linux.py --attempt actual-003
python3 work/s4-integration/vehicle-motor-native78/r3/root-run-native.py --attempt actual-003
python3 work/s4-integration/vehicle-motor-native78/r3/root-cleanup-link.py --attempt actual-003
python3 work/s4-integration/vehicle-motor-native78/r3/root-cleanup-link.py --attempt actual-003 --execute
```

Apply допускает ровно два диагностических C# transitions и создание fresh InputsR3/.meta. Проверяет r2 PINS/active bytes, exact approved motor SHA, единственный input delta, остальные45inputs/protected pins, отсутствие новых paths и уже выполненный exact retirement r2 linker. Helper preimages и receipt create-only вr3; product motor не пишется. Остальные6 старых diagnostic files сохраняются.

Build/run/cleanup — прежние bounded минимальные IL2CPP ARM64 wrappers с **actual-003**, отдельными production logs/build/native/evidence. Полный runtime witness остаётся в JSON; stdout содержит только count. Новый `PREDICATES-SUMMARY.json` даёт90 ordinary lifecycle samples, `NEGATIVE-CONTROLS-SUMMARY.json` —23 control verdicts; полные159 samples находятся в PROOF. Новый r3 link.xml/.meta обязательно retire exact в work evidence до продуктовой сборки. Старые linker retirement не заменяют retirement r3.

Проверено статически: Python syntax,2helper deltas, новыйGUID/Inputs pin,45 неизменных source inputs/protected guards и root-proposal motor SHA. На момент подготовки product motor ещё старый; его будущий approved SHA — явная предпосылка wrapper. C# компиляция, native regression и восстановление того же мира/same-op replay здесь **не проверены**.
