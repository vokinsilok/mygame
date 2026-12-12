# S3/T3 — staged handoff load-sites и минимальный move tolerance

**Только STAGED: два target, active не менялись.** Controller before `0f0a728580a25e6595bc67704808cc30aaadc748fb772efa7acffac84447fd2a`; QA helper before `a62f6d7f8e8da207e3a22c33746f7f106ca179780bc3893e241ea766ac091a0c`. Полные before/after, `manifest.json` и `changes.patch` рядом. Typed profile Program/runner, frozen comms/owner-profile/paint/fire, runtime/source pins и живой ECON controller не меняются этим пакетом.

## Controller

Новый optional `up --load-sites PATH` принимается только при первом новом `--prepare-population --sustain-supplies`, baseline initial profile и namespace `t3-load-*`/`t3-soak-*`. Нельзя применять к t3-r1/calendar/weapon-fault/QA WrongWorld trace. При отсутствии `--load-sites` обычные baseline и trace controller проходят прежним путём. Sustain без actual report отвергается до services: новая layout population API всё равно требует этот report, поздний отказ после запуска common не нужен.

Существующий first-prepare guard (нет owner_account, sustain и population) остаётся до Route. Затем до Route/Docker/common вызывается только readonly `isolated.load_sites_report(PATH)` из **reviewed layout-staged**: owned report, actual header/supported50 и current three-scene SHA. Если нового интерфейса нет либо report не подтверждён — отказ до services. Сам controller не разбирает/не угадывает poses, не меняет отчёт и не seed/reset существующее состояние.

Проверена точная зависимость `work/s3-t3-load/layout-staged/after/tools/s3/isolated-world.py`, SHA `7dd17f547b330eb6f20583b4aa1ba8f68ed67b14200a611d8d4dc27dc79b3087`: `population(values,sustain_supplies=False,prepare_population=False,initial_profile='baseline',load_sites=None)` и CLI `population --load-sites PATH`. После preflight путь передаётся **тем же аргументом** в существующий population subprocess list; никаких shell interpolation. Все оставшиеся account/empty-world/namespace/immutable-copy guards принадлежат layout dependency и не переписываются здесь.

`--common-only` сохраняет прежнюю семантику: допустим для первого prepare нового load/soak с accepted report, просто не запускает world. Ни baseline/trace, ни последующий restart не получают `--load-sites` автоматически. Runtime env/restart/ownership/default/fault bodies сохранены.

Пример **только root позже**, после review/apply обоих пакетов, actual accepted Editor report и отдельного создания нового namespace:

```sh
cd /Users/vokinsilok/DevGame
python3 -B tools/s3/run-isolated.py up --run t3-load-r1 \
  --prepare-population --sustain-supplies \
  --load-sites /Users/vokinsilok/DevGame/work/s3-t3-load/load-sites.json
```

Команда здесь не выполнялась; новый stand/report не создавались. Текущий t3-r1/ECON не является входом этого prepare.

## QA helper — ровно одна граница

Единственная замена: `tolerance<.15f` → `tolerance<.05f` в ветке diagnostic move. Upper limit2, finite/XZ bounds, position/input/server-authority/rate/owner/life/capture/menu guards и фактический input dispatch не меняются. Весь файл остаётся под `(DEVELOPMENT_BUILD || UNITY_EDITOR) && !UNITY_SERVER`: dedicated Linux ABI/NV/protocol не меняются. Остальные строки helper побайтно сохранены.

Нужны новые coherent Mac24/Win5 client builds после review/apply; **Mac23 не load-ready**. Более низкая разрешённая diagnostic tolerance не доказывает real movement/separation или готовность business подходов. Layout smoke/load/soak и обмер actual Editor поддержанных точек остаются отдельными ещё не выполненными проверками.

## Выполнено и границы

AST controller, safe help/source guards, точные before/after SHA и source comparison. Для staged help использован target `__file__`, чтобы прежний ROOT вычислялся без копии зависимостей; Route/services не вызывались. Controller diff состоит только из добавлений; helper diff — одна указанная замена. Active before SHA проверены и совпадают. **Не выполнялись** Unity, native/apps, C# compile, сеть, SQL, services, seed/reset или тестовые suites. Current PTY51900 не тронут. Тот же reviewer должен проверить пакет перед root apply; source drift требует адресного merge/review, не перезаписи WIP.
