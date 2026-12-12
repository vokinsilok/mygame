# Calendar retest — staged r2 allowlist и legal auction approach

**SOURCE-READY к тому же независимому review; runtime НЕ ПРОВЕРЕН.** Все записи только здесь. Active source/сцены/Unity/native/PG/SQL/сервисы/tests/dump не запускались и не менялись. Существующие calendar-r1 данные и старые failed evidence не сбрасываются. Отдельный ordinary movement-only followup actor3 разрешён root; готовый JSON/команда и границы проверки в `MOVEMENT.md`, immutable handoff — `movement-manifest.json`.

Причина actual r1 failure разобрана в `movement-diagnosis.json`: прямой auction-walk прошёл в правую стену гаража,442 input приняты/0 отклонено, затем expiredcontrol; Collect RPC не отправлен. Старый общий summary SHA `7e46cb953bc3d6f2bcc01be079db7954701cf1add040aac174a5598adecab993`. Старый firstpaint receipt/PNG остаётся: product R9/P1 arrival overlap исправляет root отдельно двумя GUI файлами. Этот пакет не меняет эти product файлы и не объявляет старую картинку визуальным PASS.

## Ровно6 source targets

До правки root одобрил шестой Fixture target; один writer/root применяет позже. Все `before/` взяты с currentcandidate24; source drift требует адресного rebase/review.

- `tools/s3/isolated-world.py`: только3 exactname guards calendar load/create/population принимают явный allowlist `('t3-calendar-r1','t3-calendar-r2')`.
- `tools/s3/run-isolated.py`: тот же allowlist в firstprepare guard/сообщении.
- `tools/s3/calendar-route.py` и `calendar-native.py`: только CLI choices того же allowlist.
- `tools/s3/calendar-materialize.py`: CLI allowlist и замена прямого auction-walk на9 legal approach waypoints. Исходные Collect/saved replay/newoperation-negative/все остальные business statements сохранены.
- `tests/s3/ScenarioFixture/Program.cs`: exact allowlist env runname и **равенство** `population.run` этому env name. Смешать envr1/popr2 нельзя. Никаких других fixture bodies/C# gameplay изменений.

`isolated` before7dd17f… /controller871295… /Program331628… совпали с назначенными pins. `before-sha256.json` и `manifest.json` дают полные SHA. `changes.patch` включает только эти6 файлов. Self-apply helper не добавлен.

Существующие first-create/no overwrite/no reset/firstprepare/пустой новый namespace/owner/population/sustain/profile/locks/one-run marker остаются. Разрешениеr2 не создаёт семействоr3/r4 и не переоткрываетr1. RealN/D=N+180/outageD+150/900с и command timing не меняются. Целиком AST класса `CalendarRun` совпадает с before. Legacy operation label `calendar-r1:` намеренно сохранён: UUIDv5 уже использует **новый config.run_id**, поэтому r2 операции отдельны, а старое derivation r1 не меняется.

## Legal path в materialize

Первый target — X.625 с **реальным before.current_position.z**, чтобы не прорезать диагональ угла workbench после ordinary arrival. Затем(.625,5.2)→(.5,3.25)→(7.75,3.25)→(7.75,4)→(9.5,5.75)→(9.5,7.75)→(8.5,8.75)→stance(8.5,9). Tolerance.15/walking, прежний25с command deadline; production RequireS3Auction остаётся radius3.5 от(10,0,10). Это не NPC body/прилавок, не teleport и не подмена proximity.

Внутренняя часть опирается на actual200 bounds; наружная — на authentic actual ECON R2 waypoints. `load-sites.json` certifies только локальную load-сетку, не этот новый проход. Actor3 r1 followup должен доказать фактический новый проход/полные core до retake. Actor1 r2 starting pose и его actual проход остаются runtime gap; сохранение observedZ предотвращает известную слепую диагональ, но не выдаётся за проверенную навигацию любого тела.

## Порядок root после review

1. Выполнить targeted r1/actor3 movement-only на Mac24; старые failed файлы сохраняются, новая обычная поза разрешена. Проверить native cleanup/exit0,18UID/core/money99850 и actual final3D radius≤3.5.
2. Применить reviewed6QA-source delta и отдельный reviewed GUI fix root. Пересобрать ScenarioFixture (Program меняется) и coherent новый клиент для firstpaint. Здесь C# compilation не выполнялась.
3. **Только после готовности сборок** создать первый новый `t3-calendar-r2` с `calendar-offline-v1`; затем firstprepare. Не переиспользовать/rerun/reseed r1 и не переносить его firstpaint receipt. N берётся новым realUTC при actualprepare, без clock override.
4. Полный новый r2 driver запускается доD−65; warning ordinal7 до полного retake не admit. Root задаёт `--label calendar-r2`, `--run t3-calendar-r2`, правильный fresh private phase directory и фактический новый client SHA. Прежний900с gate/real boundaries/firstRepaint evidence/бизнес-проверки сохраняются.

Пример будущих root команд (не выполнены; запускать после actual review/build, не готовить N заранее):

```sh
python3 -B tools/s3/isolated-world.py create --run t3-calendar-r2 --initial-profile calendar-offline-v1
mkdir -m 700 /Users/vokinsilok/DevGame/work/s3-t3-stand/stands/t3-calendar-r2/private/calendar-phases-r2
python3 -B tools/s3/run-isolated.py up --run t3-calendar-r2 \
  --prepare-population --initial-profile calendar-offline-v1 \
  --phases /Users/vokinsilok/DevGame/work/s3-t3-stand/stands/t3-calendar-r2/private/calendar-phases-r2
```

Driver — в отдельном разрешённом root процессе после READY:

```sh
python3 -B tools/s3/calendar-route.py --run t3-calendar-r2 --label calendar-r2 \
  --client "$S3_CALENDAR_CLIENT" --client-sha256 "$S3_CALENDAR_CLIENT_SHA256" \
  --phases /Users/vokinsilok/DevGame/work/s3-t3-stand/stands/t3-calendar-r2/private/calendar-phases-r2
```

`S3_CALENDAR_CLIENT`/SHA задаёт root по фактическому новому manifest. Это параметры команд, не разрешение исполнять их из данного staged пакета.

## Адресная source inspection

`source-review.json` — только Python AST/файловая проверка: обратная замена ровно объявленных дельт возвращает byte-exact6 before; никаких лишних изменений business/guard/timer blocks. Класс `CalendarRun` целиком неизменён. Runtime imports/helpers/тесты/приложения не исполнялись. C# компиляция, новые actual paths, сборка GUI fix, firstpaint visual retake, r2 full sequence и все закрывающие T3 gates остаются непроверенными.
