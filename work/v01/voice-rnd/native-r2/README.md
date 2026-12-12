# Native voice R&D — handoff frozen native-r2

24.10.2026; TASK-V01-VOICE-RND-NATIVE-002, GAME-007/NFR, env=test,
server_id=v01-zone|v01-isolation. Без делегирования. Компонент neutral transport /
тестовый gameplay policy seam. Полный результат: docs/research/VOICE_RND_NATIVE_RESULT.md.

## Важный вывод

Есть unmodified native build и настоящие RTP/PCM между3 процессами. H1 selective
admin-subscription при canSubscribe=false не обеспечивает разрешённую доставку;
unsubscribe обходится клиентом, а старый bearer token возвращает PCM после revoke.
Provider не выбран, игра/микрофон не проверены. Strict loopback peer isolation не
подтверждён: SFU слушает127, SDK selected local LAN→127. Raw signal arbitrary SID
injection не реализован; запрет C не выдаётся за полную packet-confidentiality proof.

## Файлы и реальные команды

Все команды ниже уже выполнялись в этой ревизии; это отчёт, не autorun-инструкция.
Повторный media запуск требует нового root назначения/новой own ревизии и исправления
границ network isolation; старый START.json имеет конечный deadline.

- `watch_run.py` — process-group watcher, RSS4GiB/disk6GiB/1s/общие60мин,
  SIGTERM→10s→SIGKILL. Результаты каждой команды в evidence/*.summary.json/jsonl.
- `go_env.py` — own env/cache, exact toolchain, CGO, clang, SDK, readonly modules.
- `/opt/homebrew/bin/python3.12 watch_run.py prepare-modules 600 /opt/homebrew/bin/python3.12 prepare_modules.py`
  скачал/проверил modules, но hash gate **failed**: go.sum расширился99строками.
  Это сохранённый исход `src`, сборки из него не было.
- `audit_modules.py` —219 exact downloaded source notices осмотрены до компиляции;
  evidence/modules-license-inspection.json. Позже113 target modules сопоставлены
  в build-target-license-gate.json. Никаких обращений к rate-limited license index.
- `src-build` — новый clean worktree того же commit, не исправление upstream.
- `/opt/homebrew/bin/python3.12 watch_run.py native-build 1200 /opt/homebrew/bin/python3.12 build_server.py`
  выполнил target-only deps и unmodified -mod=readonly build; go.mod/go.sum неизменны.
- `/opt/homebrew/bin/python3.12 watch_run.py python-prepare 180 /opt/homebrew/bin/python3.12 prepare_python.py`
  проверил wheels SHA256/notices/otool до load, fresh venv, offline pip, pip check,
  import smoke. requirements.lock содержит exact local wheel files/hashes.
- `/opt/homebrew/bin/python3.12 watch_run.py media-probes 900 venv/bin/python experiment.py`
  запускал SFU и peers A/B/C, S0–S6. Final a04 run_id1792848756, exit0 означает
  завершение прогона, а не прошедшие privacy/authority требования.
- `/opt/homebrew/bin/python3.12 analyze.py` — recognized RTP counters/cutoffs,
  same-host monotonic estimate100ms, PCM summary и candidate pairs.
- `/opt/homebrew/bin/python3.12 freeze.py` — удаление test JWT/room secrets из
  экспортируемых логов. Прочие исходные notices/hash evidence сохраняются.

Запуски выполнялись из корня проекта с полными путями к этим own scripts;
команды в списке сокращены до имён для читаемости. Точная build-команда в
build_server.py, exact env в go_env.py. CPU/disk/RSS, returncodes, source hash
и toolchain/module/wheel pins находятся рядом, никаких mock media результатов.

## Данные и безопасность передачи

`evidence/results.json`/`analysis.json` — final; attempts/a01–a03 — прошлые факты,
не выдавать их за final snapshot. `peers/*/*.s16le` содержит только генерированные
тоны. Контроллер не пишет JWT в команды/argv; upstream warning logs с test JWT
отредактированы перед export, sanitization.json фиксирует количество redactions.
secrets/ пуст, все runtime процессы завершены; shutdown-check.json + shutdown-lsof.txt.
Source/caches/toolchain/wheels/binary остаются только в own scope; ничего не установлено
системно. Не удалять upstream LICENSE/NOTICE и не распространять binary/SDK на
основании этого локального R&D. Full license/SBOM/vulnerability/distribution gate
остаётся будущим этапом, не passed.

## Приёмка и следующий шаг

Авторские JSON/link/hash/source-clean проверки выполнены; независимое review-pending.
Root получает snapshot SHA256SUMS и назначает reviewer/дальнейший ADR. Не повторять
тот же H1 с разрешением всех подписок/локальным mute и не внедрять до решения.
Windows/Unity/Linux, devices/PTT,50/30load,8h, реальная gameplay session-policy,
privileged network capture и arbitrary raw signaling остаются not-verified/not-run.
