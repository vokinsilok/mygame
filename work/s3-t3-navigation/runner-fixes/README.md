# Исправление физических QA-маршрутов S3/T3

Статус: SOURCE-READY, только статическая проверка. Изменены ровно `tools/s3/economic-route.py` и `tools/s3/provenance-route.py`. C#, сцены, helper, БД, native и сервисы не изменялись/не запускались. Бизнес-проверки и стабильные operation UUID сохранены. Это не новый runtime PASS и не T3 GO.

До/после: `before/`, `after/`, единый `runner.patch`, SHA в `manifest.json`. Пакет подготовлен 31.10.2026 по collider export157 и переданным координатором результатам v3/v4. Завершённый v4 показал 62 шага, 46,282с, 759 accepted/0 rejected; этот пакет функционального прогона ещё не проходил. Метаданные `native_verified:false` у offline plans не переписывались.

| Участок | Применённый путь/стойка |
| --- | --- |
| NPC | Вход `(0,2.4) → (0,5.2)` сохранён. Actor1 сначала выходит из текущей стойки trader по обратной проверенной ломаной к garage front `(.5,3.25)`. |
| Группа | Trader → garage front → восточный проход → registrar `(7.5,9)`; обратно теми же точками. |
| Storage | Подход через registrar к `(6,6)`; обратный восточный выход к garage front. |
| Shared | Garage front → workbench-aisle → фронт портала `(-5.5,5.5)`; member2 `(-4,5.5)`, интервал 1,5м. Старый путь под перемычкой `(-6,6)` исключён. |
| Виртуальные комнаты | Наземные пути не применяются. Перед выходом добавлен центральный фронт `(origin.X ±1.5, origin.Z+2)`. Member cupboard/rejoin `(-5.2,+5)`; прежняя точность 0,45 сохранена. |
| Auction/R2 | Все спереди: seller `(8.5,9)`, bidder2 `(10,9)`, bidder3 `(11.5,9)`. Занимаются дальние места первыми, чтобы предыдущий клиент не перекрывал подход следующему. |
| R4 | Peers уходят сетевым движением в южный двор `(-2,2.4)/(2,2.4)`. Actor3 идёт от auction по v4 к `(8,4)`, затем коротко на восток к `(8.75,4)` для aim. Возврат от main destination `(0,6)` проходит через дверь/garage front, без старого pallet `(6,4)`. |
| Provenance | Только trader/bench и выходы: workbench stance `(-2.5,6.5)` вместо центра занятого стола `(-4,8)`, возврат crafted sale по обратной короткой ломаной. Gather/source/qty/intents/ACK/replay/XP не изменялись. |

`Actor.move` имеет точность 0,15 по умолчанию; `Actor.walk` — последовательный обход фиксированных точек с этой точностью, без планировщика/teleport. Действующие проверки authoritative position, accepted input, owner/replay/receipt/UID/money не ослаблены. Виртуальные движения явно используют 0,45. Deadline 1200/900с, command limit 600/360 и command timeout ≤30с сохранены.

Проверка без импорта runner'ов:

```sh
python3 work/s3-t3-navigation/runner-fixes/inspect.py
```

Результат в `static-checks.json`: AST обоих файлов корректен; упорядоченные AST 153 `require/check` и 101 `request/paid/operation/intent/admin_change` полностью совпадают с preimage. Сохранены все 14 non-navigation network command trees, CLI/бюджеты и namespace operation. Все три scene SHA совпали с переданным исходным снимком. Это AST/diff inspection, без запуска Python runner, test suite, приложений или подключения к БД.

Проверены текущий `provenance-readback/build-manifest.json` и сохранённый `before-*/source-build-manifest.json`: по 49 source pins, пересечение с двумя изменёнными QA runner'ами пустое. Helper и before не изменялись; ранее полученные координатором before44PASS этим изменением не затронуты. Новый functional run должен записать свежие `sources-before/after.json`; координатор отдельно заморозит source/evidence перед запуском.

Остаются runtime-границы: обратные/составные пути и расстановка трёх клиентов целиком ещё не проверены; виртуальные комнаты, server-reserved выходы и дальний backup guide требуют настоящего функционального run. SouthGather/provenance путь за пределами trader/bench не входил в эту правку и проверяется координатором отдельно. Этот пакет не доказывает quest/economy/R1/R2/R4 outcome, typed after-readback, recovery/load/soak или Windows runtime. Новых процессов не оставлено.
