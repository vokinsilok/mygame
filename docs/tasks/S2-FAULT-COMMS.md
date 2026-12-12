# S2 — native communication и fault-пакет

30.10.2026. **Написано; Unity compilation и native runtime этим исполнителем не запускались.** Пакет не закрывает полный T2. Координатор владеет Editor, сборками, default route/common/dedicated и игровыми сохранениями. Новых аккаунтов/БД, CREATE/refill, правки персонажей и микрофона здесь нет.

## Вход и границы

Профиль `s2.0.1-dev`, общий сервер по умолчанию `http://127.0.0.1:5080`. Нужна новая **development** macOS-сборка с `S2CommsProbe`, hook в `S2Communication` и допуском `--s2-comms-probe` в root-owned `S1Game.TrySelectSyntheticWorld`. Linux ARM64 r15 совместим: серверный протокол/authority/хранилище не менялись. Предыдущая macOS r24 без probe не подходит.

`--private` — существующий закрытый каталог0700 с прежними `client-NN.json`0600 формата `load-clients.py`. Пакет читает их только для обычного login; пароли/токены/PM/ID/хеш инвентаря не попадают в summary. При старте каталог мира должен показывать online0: другого живого игрока/GUI предварительно штатно вывести. Предыдущие detached тела могут оставаться по обычным правилам. Пробы не перемещают/лечат/оснащают персонажей, не выдают предметов. Использовать уже существующих Conscious/bleed0 synthetic; включённая рация/естественная поломка снаряжения может законно изменить digest и сорвать строгую проверку conservation.

## Контракт native probe

Флаги `--s1-client --s2-comms-probe --s2-comms-control <private.json> -batchmode -nographics`, env `DEVGAME_SYNTHETIC_TEST=1`. Всё скомпилировано только для `UNITY_EDITOR || DEVELOPMENT_BUILD`. Нет `--s2-synthetic-driver`, чтобы обычный маршрут/Act не выполнял предметных операций.

Необязательный `--s2-comms-allow-ack-hold` удерживает ACK с самого Bind, снимается командой `release_ack`; `--s2-comms-drop-first-confirm` отбрасывает один полученный корректный confirm. Это реальная локальная потеря на границе обработчика named message: без замены сети, store callback или серверного результата. Потеря ACK/confirm не доказывает произвольные packet loss/jitter/partition. Обычные сборки/запуски этих fault-ветвей не используют.

КонтрольJSON<=4096: `{"command":"observe|send_private|hold_ack|release_ack","marker":"S2QA-<32hex>","recipient_public_id":"..."}`. Адресат нужен только `send_private`; клиент отправляет единственный обычный PM через `SendText`. Probe пишет `S2COMMS` sample каждые200мс: readiness, owner projection, счётчики и служебную identity/digest для внутренних сравнений helper. Raw stdout **не сохранять/не печатать**. Summary содержит только ограниченные счётчики/booleans и диагностический код.

Публичный `S2Communication.Verification` содержит `deliveries`, `duplicates`, `displayed`, `acks_sent`, `acks_held`, `confirms_received`, `confirms_dropped`, `confirms_accepted`, `pending_acks`. `VerificationSetAckHold(bool)` действует только при всех трёх runtime-флагах и отдельном разрешающем CLI. Microphone/Voice код не меняется, в batchmode захват запрещён. PCM/voice тесты этим пакетом не выполняются.

## Запуск координатором

Все команды — из корня проекта. Подставить точный native development executable и каталог прежних credentials; новые accounts не создаются.

```sh
python3 tools/s2/fault-comms.py --mode pm \
  --client /absolute/path/DevGameS1.app/Contents/MacOS/DevGameS1 \
  --private /absolute/private/directory --sender-index 0 --recipient-index 1 \
  --summary /absolute/output/pm.json
```

`pm`: краткий обычный вход адресата для его publicID → штатный выход → offlinePM от второго прежнего аккаунта → серверное сообщение о durable storage → выход отправителя → вход адресата с ACKhold2,5с → delivery/pending1 без отправкиACK → release и потеря первогоconfirm → настоящий повторACK через2с → confirm/pending0 → новый процесс адресата без повторной доставки. `--restart --phases <directory0700>` добавляет root-controlled restart между durable storage и первым получением. Это проверяет persistent offlinePM и удаление inbox после ACK; отдельно нужен реальный crash непосредственно после committedACK для более узкого окна. Exactly-once display после аварии процесса не обещается: клиентский dedup в памяти.

```sh
python3 tools/s2/fault-comms.py --mode session --client /absolute/native \
  --private /absolute/private --summary /absolute/output/session.json
python3 tools/s2/fault-comms.py --mode common-unavailable --client /absolute/native \
  --private /absolute/private --phases /absolute/private/phases \
  --summary /absolute/output/common-unavailable.json
python3 tools/s2/fault-comms.py --mode owner-snapshot --client /absolute/native \
  --private /absolute/private --phases /absolute/private/phases \
  --summary /absolute/output/owner-snapshot.json
```

`session`: второй независимый login/snapshot read не вытесняет native; одновременный issue даёт409 `SESSION_ACTIVE`; явный revoke прекращает первый native в пределах36с; замена только после подтверждения stopped, с той же identity и новым generation. Это один реальный мир/компьютер, не сетевое разделение между двумя мирами.

`common-unavailable`: root останавливает только common, сохраняя dedicated/клиента/IPC ping; helper видит HTTP недоступность при ещё живой сессии, затем native disconnect<=36с. Root возвращает common; обычный reconnect сравнивает inventory digest, деньги и ammo. Нужен быстрый ACK root после остановки common: если lease успел истечь до подтверждения, grace считается не проверенным. Нельзя заменить это отключением launcher IPC/heartbeat.

`owner-snapshot`: второй login получает настоящий датированный snapshot; клиент выходит; root останавливает только мир, оставляя common; через16с catalog обязан дать offline, сохранённая собственная копия/identity/revision остаются; root возвращает мир. Проверяется API/allowlist, не окно launcher на другом физическом компьютере.

Общий deadline120..600с (`--timeout`, default300), admission45с, ACK/PM12с, phase90с. Cleanup штатно закрывает каждый запущенный клиент, отзывает именно его lease, ждёт stopped/expiry и logout. Helper никогда не останавливает common/dedicated/PostgreSQL. Если fault-сервис остался выключен из-за аварии сценария, восстановление остаётся обязанностью root; отсутствие cleanup делает summary failed.

Любой успешный wait проверяет живой native process/reader, errors0 и свежесть последнего sample<=1,5с. После admission ожидается непрерывное подключение; исключение разрешается явно только для revoke/common outage. Окно отсутствия PM проверяет delivery0 на каждом наблюдении и требует новый sample после окончания3с. Зависание/обрыв/выход процесса не засчитываются как отсутствие доставки. Итоговый passed выставляется только после cleanup: каждый native обязан завершиться с exit0, lease cleanup подтверждён, ошибок/исключений cleanup нет.

## Root phase handshake

Helper создаёт `<phases>/request.json`0600 `{phase,nonce,number}` и печатает только `phase_ready`/номер. Root читает запрос и выполняет **только** соответствующую остановку/перезапуск своих процессов, не затрагивая сохранения. Фазы: `world-restart`, `common-stop`, `common-start`, `world-stop`, `world-start`. После фактического состояния root записывает `<phases>/response.json`0600 с теми же `phase`/`nonce` и `completed:true`. Пример подтверждения, не выполняющий саму остановку:

```python
from pathlib import Path
import json, os
directory=Path('/absolute/private/phases')
request=json.loads((directory/'request.json').read_text())
descriptor=os.open(directory/'response.json',os.O_WRONLY|os.O_CREAT|os.O_TRUNC|os.O_NOFOLLOW,0o600)
with os.fdopen(descriptor,'w') as stream:
    json.dump({'phase':request['phase'],'nonce':request['nonce'],'completed':True},stream)
```

Не подтверждать фазу до действия. Для `world-restart`/`world-start` дождаться настоящего `S1_SERVER_READY`, для stop — завершения процесса. Для common-start дождаться доступности API. Диагностические request/control-файлы остаются private; в публичный evidence переносить только summary.

## Что ещё остаётся T2

Use/craft/aid disconnect/restart conservation этим helper не выполняются: адресный root driver/новый изолированный QA-мир нужны отдельно. Код по inspect: Use/Aid эффект только при Finish/atomiccommit, craft reserve устойчив и отменяется Close/PrepareCharacter после restart; uncertain commit держит Busy и повторяет тот же request. Это не native доказательство. Запас ткани/металла default characters этим исполнителем не читался, CREATE/refill не делался. Также открыты реальные Windows/смешанный сеанс/второй компьютер/микрофоны и полный T2.
