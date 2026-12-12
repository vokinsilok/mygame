# Точное связывание basis в Ready FirstPerson

30.10.2026. Адресный разбор исходной математики и существующего YAML; Unity и новые тесты не запускались. Стабильный `FP_M700_ACTIONS.json` не изменён.

**Выбор: spaceRoot=outer FirstPerson identity, lookupRoot=inner FirstPerson Y180.**

```csharp
var outer = firstPersonInstance.transform;
var inner = outer.Find("FirstPerson");
var visual = new M700SourceActionPlayer(outer, inner, jsonText, roundVisualWrapper);
```

Paths в JSON начинаются с `FP_ArmsRig/...` и `WeaponRoot/...`; от inner они находятся без prefix. При поиске от outer эквивалентный полный путь — `FirstPerson/` + JSON path. Пространство данных при обоих способах поиска всегда остаётся outer.

Exporter `build_animation.py` вычисляет `D_B = worldPoseBone · worldBindBone⁻¹`, затем `D_JSON = S · D_B · S`, где `S(x,y,z)=(x,z,y)` и `S⁻¹=S`. Это физическое пространство камеры **+X right/+Y up/+Z forward**, а не сырые оси импортированного inner FBX. Смещения visual prop проходят через тот же `U(x,y,z)=(x,z,y)`.

В текущем prefab inner имеет Y180/scale1, а его WeaponRoot — position(−.16,−.17,−.42)/X−90. После inner Y180 WeaponRoot находится в outer(+.16,−.17,+.42), как в source-контракте. Muzzle local(0,.7372992,.03057456) после X−90 и Y180 даёт weapon-local outer(0,+.03057456,+.7372992). Эти численные значения подтверждают нужный outer basis без предположения по имени файла.

Helper захватывает `bindOuter = outer.worldToLocalMatrix · bone.localToWorldMatrix`; при каждом sample применяет `desiredOuter = D_JSON · bindOuter`, затем `local = (outer.worldToLocalMatrix · parent.localToWorldMatrix)⁻¹ · desiredOuter`. Inner Y180, armature X−90 и прочие FBX bone rest rotations уже включены в эти matrices. **Дополнительной Y180 коррекции delta/quaternion/prop нет.**

Передача прежнему однокорневому helper `wrapper=inner` была ошибочной: поиск работал бы, а basis данных — нет. Если когда-либо намеренно считать всё в inner, требуется сопряжение `D_inner = C⁻¹ · D_JSON · C`, где `C=outer.worldToLocalMatrix · inner.localToWorldMatrix` (здесь Y180), и `p_inner=C⁻¹·p_outer` для prop. В данном исправлении этот альтернативный путь не используется; пространством остаётся outer.

`roundVisualWrapper` — identity-обёртка, прямой ребёнок outer. Она получает camera-space position и rotation из JSON. У всех171 clip samples и двух rest samples текущая rotation — XYZW(0,0,0,1). Helper теперь явно интерполирует валидный Quaternion, поэтому возможная будущая nonidentity rotation тоже не потеряется. По подтверждению интегратора текущая prop FBX mesh base уже Unity+Z и совпадает с source: **никакого дополнительного Y180 для патрона нет**. Нельзя прикрепить visual wrapper к inner и оставить исходные camera-space координаты.

Изменены только source helper и поясняющий контракт; overlay/source actions/prop FBX не пересоздавались. Компиляция helper и native показ остаются у игрового интегратора.
