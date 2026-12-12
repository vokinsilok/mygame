# S2 — native COM-001: PCM и отдельный разрешённый микрофон

30.10.2026. **Пакет написан, runtime этим исполнителем не запускался. Микрофон не включался.** Root владеет scene/Editor/build/services и запуском. Нужны новая development macOS-сборка с `S2VoiceProbe`, `S1Game`-допуском `--s2-voice-probe`, owner-only `RadioActive`/`RadioFrequencyKhz`; профиль `s2.0.2-dev`, NGO202. `UNITY_SERVER` исключает probe из dedicated. Linux/world обычные; product Communication/Microphone/Playback этим пакетом не менялись.

## Обычный generated PCM

`tools/s2/voice-probe.py` использует только изолированный loopback common5180 с catalog online0 и два **существующих** strict synthetic credentials из каталога0700 (`client-NN.json`0600). Аккаунты/БД/серверные fixtures создаёт root отдельно; helper не вызывает accounts/CREATE, не выдаёт/сбрасывает предметы и не правит сохранения. Персонажи Conscious/bleed0/суммарным HP≥499,9, без своей рации и с120₽. Оба обычным input подходят к торговцу и покупают ровно одну Radio120₽; проверяется inventory/projection и фактическое уменьшение денег. Нехватка stock/денег срывает прогон, refill нет.

```sh
python3 tools/s2/voice-probe.py \
  --client /absolute/DevGameS1.app/Contents/MacOS/DevGameS2 \
  --common http://127.0.0.1:5180 --private /absolute/private700 \
  --summary /absolute/output/voice-generated.json --timeout 600
```

Default native batchmode проверяет relay/gain/playback initialization. `--window` запускает обычные окна и дополнительно требует положительный `AudioSource.GetOutputData` RMS у настоящего playback. Это измерение Unity audio output, **не** проверка физического слуха/динамиков/микрофона. Источник — short[320], mono16kHz, tone440Hz, до30 обычных `Communication.SendVoice` вызовов/с. Данные PCM нигде не записываются/печатаются. Generated mode принудительно держит public microphone `UserEnabled=false`, `GameplayInputAllowed=false` и `StopCapture`; RequestAuthorization не вызывается.

Этапы идут с настоящими owner positions и неподвижным sender во время измерения:

| Этап | Расстояние | Ожидание |
|---|---:|---|
| open_whisper/open_normal | 3м | Локальный пространственный playback |
| near_whisper / near_normal | 10м | Шёпот не доставляется; normal доставляется |
| normal_outside / shout_inside | 30м | Normal не доставляется; shout доставляется |
| shout_outside | 65м | Shout не доставляется |
| wall_normal | 3м | Gain относительно open_normal≈0,126, около−18dB |
| radio_match | 3м за той же стеной | Отдельный 2D playback; расход TX>RX |
| radio_mismatch | Частоты30000/30010кГц | Доставки нет |
| radio_restore | Обе30000кГц | Доставка возобновляется |
| radio_off | Обе выключены | Батарея сохраняется3с |

Root ставит solid panel center(-9.5,1.5,8), size(.25,3,5). Open positions(-11,.03,4)/(-8,.03,4), wall positions(-11,.03,8)/(-8,.03,8). Sender обходит panel черезz2; дальний маршрут receiver уходит черезx−14/z2, завершается снаружи и не идёт сквозь sender/стену. Все перемещения — обычные диагностические input, без transform/authority bypass. Дальний маршрут receiver до(-11,.03,69) требует доступной коллизии; неожиданная травма/посторонний peer останавливают прогон. NPC не атакуются. При включённой рации смена частоты проходит штатными выключением/включением и ждёт owner projection.

Playback наблюдается через существующие `LastReceived`, `AudioSource.volume`, `spatialBlend` (local≈1/radio≈0), `isPlaying` и, только в оконном режиме, `GetOutputData`. `delivery_updates` — число замеченных изменений `LastReceived`, не число UDP-пакетов. Sender counts — фактические public SendVoice calls; receiver delivery подтверждается отдельно. При30×20мс/с передатчик занят около60% времени, поэтому не требовать ровно4× расхода батареи: проверяется фактический TX>RX и положительный расход обоих.

Все wait/окна требуют живой native/reader, errors0, свежие sample<=1,5с, connected/strict identity pair, без травм. Негативный этап должен сохранять delivery counters на протяжении окна; stale/hang/exit не дают passed. Итог — только после штатного exit0 и подтверждения lease cleanup обоих процессов. Raw stdout, IDs, credentials, имена устройств, текст/PCM не сохраняются; summary содержит ограниченные метрики и actual booleans `permissionRequested:false`, `microphoneEnabled:false`, `nativePCMdelivery` согласно наблюдению. Default/`--window` не являются real microphone proof.

## Устройства без захвата

```sh
python3 tools/s2/voice-probe.py --devices-only --window \
  --client /absolute/native --private /absolute/private700 \
  --summary /absolute/output/microphone-devices.json
```

Обычная пара входит в изолированный мир; только `S2Microphone.Devices.Length` (max64), без имён, включения capture и запросов доступа. Уже купленные рации допустимы, предметные операции не выполняются. Это отдельная подготовка перед вопросом владельцу о реальном включении.

## Подготовленный real microphone: запуск пока запрещён

Реальный код подготовлен **до** общего build. Root должен получить явный ответ владельца непосредственно перед фактическим запуском. Наличие этого документа, старое разрешение на разработку/прогоны и сам env не заменяют ответ владельца. Исполнитель этого пакета не имеет runtime GO и не запускает этот маршрут.

После разрешения root запускает отдельную сессию: одновременно `--real-microphone --s2-real-microphone --window` и env `DEVGAME_MIC_CONSENT=1`; helper передаёт native `--s2-real-microphone` **только sender**. Без любого из четырёх условий запуск отвергается/захват не включается. `--microphone-device-index 0..63` выбирает устройство по индексу без публикации имени. macOS app уже содержит `NSMicrophoneUsageDescription`: root подтвердил r25, менять PlayerSettings не требуется.

В этом режиме synthetic Tone вообще не выполняется. Receiver создаётся первым, sender последним для фокуса его обычного окна. Оба обычным input занимают открытые позиции3м и выключают радио обычным intent. После strict-pair/health/position/focus проверки own sender включает только public `S2Microphone.Device`, `Vox`, `UserEnabled`; существующий callback `Frame=SendVoice` сохраняется, к нему добавлен bounded counter/RMS observer через `+=`. Произнесённая владельцем фраза должна пройти реальный capture→ordinary SendVoice→receiver playback/output RMS. Сохраняются лишь count/RMS/peak, PCM не хранится.

Capture ограничен15с от первого включения. Потеря фокуса, strict peer/health, окончание15с, фаза завершения/выход вызывают `UserEnabled=false`, `Vox=false`, `GameplayInputAllowed=false`, `StopCapture`. Повторное включение в том же процессе после завершения запрещено. При отсутствии устройства/голоса/разрешения/положительного output результат failed, без подмены tone. Первый OS permission prompt может остановить попытку из-за потери фокуса; root не считает это успешным голосом. Сценарий требует отдельно увидеть отключение до cleanup. Summary real mode явно помечен `real_microphone:true` и не смешивается с generated evidence.

Пакет сам не подтверждает реальный слух, два компьютера/разные устройства, mixed OS или полный T2. Native evidence/приёмку фиксирует root после actual runs.


Generated режим `--existing-radios` использует сохранённые обычные Radio1 с положительным зарядом. Новых покупок/выдачи нет; итог отдельно проверяет сохранение количества раций и денег и не заявляет покупку в этом запуске. Это позволяет отдельно завершить проверку канала на паре, чья обычная покупка уже доказана предыдущим evidence. Privacy/healthy/pair/geometry/output guards прежние.

Дальний выход теперь завершает generated маршрут: camp wall/radio выполняются до30/65м. Западный выход проходит поx−14; пеший обратный переход через terrain edge z22 не заявляется. Для последующего real-microphone используются отдельные новые обычные QA accounts у заставы, без reset/переноса прежних персонажей.
