> Справочный материал прежнего прототипа. Ссылки на удалённые исторические проверки сняты; действующие требования — ТЗ 1.0.

# VOICE-RND-NATIVE-002 — native transport R&D, frozen r2

24.10.2026. GAME-007/NFR; neutral media transport + тестовый gameplay policy seam;
env=test, server_id=v01-zone|v01-isolation. Авторский результат, независимое review
**review-pending**. Production provider не выбран; GAME-007 не принят.
Задание,
план, oracles.

## Результат для решения куратора

**Закреплённый LiveKit1.13.3 удалось собрать без изменений под macOS arm64 и передать
реальный synthetic PCM через три native RTC peer-процесса. Проверенная схема H1
не обеспечивает одновременно разрешённую выборочную доставку и устойчивый отзыв.**

1. Join с `canSubscribe=false` на Python RTC1.0.23 дал timeout10s до публикации.
   Причина на границе SDK/transport не установлена; это не подтверждение issue4651.
2. В дополнительном контроле S1b сначала доказана доставка, затем сервер отключил
   canSubscribe и через UpdateSubscriptions разрешил A←B/B←A. Оба API вернули200,
   но за последующие10s счётчики matching PCM A/B не выросли:6→6 в обоих направлениях.
   Такую схему нельзя интегрировать как рабочую selective authority.
3. При canSubscribe=true обычный admin-unsubscribe обходился повторным клиентским
   subscribe2Hz: в S4 после окна500ms у B вновь наблюдались **463 RTP packets /
   37,503 payload bytes** потока A и matching PCM. Это реальное опровержение ACL
   конструкции, не вывод по UI/mute.
4. UpdateParticipant(canSubscribe=false) и RemoveParticipant останавливают текущий
   receive-state, но **старый ещё действующий join-token возвращает поток**: после
   permission/unsubscribe/remove reconnect B получил соответственно145/150/145
   matching20ms PCM frames A за контрольные≈3s. Новый session-policy запрет не
   связывается автоматически с уже выданным bearer token.

Вердикт ограничен **H1/per-track shared-room seam на этих версиях**; не утверждается
невозможность всех архитектур LiveKit. Нельзя обходить провал разрешением всех
подписок или локальным mute. Следующий шаг — независимое review frozen evidence и
решение куратора/ADR об отклонении этой схемы до Unity-интеграции. Другой runtime,
патчи upstream, новая маршрутизация и дополнительные нагрузочные прогоны не запускались.

## Что реально выполнено

Время по Москве: старт16:18:08, бинарник16:23:03 (≈4мин55с), первый законченный
положительный PCM контроль сохранён до16:27:18 (<10мин), последний media процесс
остановлен16:34:51. Первый executable/probe checkpoint≤30мин выполнен; лимит60мин
не исчерпан. Использовались только own files в
[work/v01/voice-rnd/native-r2](../../work/v01/voice-rnd/native-r2/), без делегирования.
Карточки/ТЗ/core/Unity/backend/launcher/r1/r1b не редактировались.

- Go1.26.3 official darwin-arm64 archive проверен SHA256 до исполнения; license
  BSD-3-Clause прочитан. Existing clang21/SDK26.5, CGO_ENABLED=1; bootstrap/Mage/
  generate/tidy/get/auto-toolchain не запускались. GOTOOLCHAIN=local/GOENV=off/
  GOWORK=off/GOVCS=*:off/GOSUMDB включён, own caches, -p2/GOMAXPROCS2/nice15.
- Exact upstream commit `8f6a9cb8b735549f0c5770df8ea70ac51f860ecb`, tree
  `f0b1b948e1dc28cb381910b562b95b71c09b5fc6`. Сборочный снимок `src-build` чист;
  `go.mod/go.sum` до/после совпали. SHA256 бинарника:
  `8b2242c355f743b2ed6e3cc745d684dc4116a642cf511f615674eb12faf153a6`.
- Первое `go mod download -json all` дополнило go.sum99 строками: **эта проверка
  failed**, исходный own checkout `src` сохранён с diff и не использовался для build.
  Автор исправил ширину собственного preparation: новый pristine worktree того же
  commit, target-only `go list -deps -json ./cmd/server`, затем build с -mod=readonly.
  Дополнение sums не принималось, upstream не патчился. Оба исходных hash gate
  проходят на `src-build`; rejected checkout не выдаётся за чистый.
- Go modules:219 загруженных source modules имеют LICENSE/NOTICE в raw evidence;
  перед компиляцией осмотрены семейства лицензий (MIT/Apache/BSD/MPL/ISC/CC0),
  неопознанных по этой проверке нет. После target selection113 фактически выбранных
  modules сопоставлены с теми же source notices/h1. Это локальный R&D audit, не
  разрешение распространения бинарника и не полный vulnerability/SBOM review.
- Fresh Python3.12.13 venv; пять exact native wheels из r1b прошли SHA256 и offline
  no-deps install, `pip check`, native `otool -L`, `import livekit.rtc`.
  В RTC wheel есть notices WebRTC и bundled компонентов, в том числе FFmpeg/GPL/LGPL;
  они сохранены, совместимость с распространением игры этим не объявляется.
- Реальные A/B/C процессы публиковали PCM48kHz/mono/s16le блоками20ms:440/700/1100Hz,
  разные seeded31-symbol amplitude sequences, Opus32kbit/s target, DTX/RED выключены.
  AudioSource питается численно сгенерированными samples; устройства не открывались.
  Распознавание в этой версии harness — частотная корреляция с threshold0.025;
  envelope записан источником, но полный sequence decoder не реализован. Поэтому
  не объявляется измеренным end-to-end latency по уникальным sequence timestamps.

## Финальный прогон a04 / run_id1792848756

Raw results.json,
analysis.json,
controller events.
Exit0 у harness означает завершение сценариев, **не passed всех инвариантов**.

| Сценарий | Факт | Статус вывода |
|---|---|---|
| S0 positive | A получил257 matching frames B, B255 A; C249 A и248 B; raw PCM/RTP stats сохранены | Transport positive подтверждён |
| S1 join-false | A connect timeout10s; publish не состоялся | Inconclusive по причине SDK/transport, схема не готова |
| S1b revoke→admin-select | API200, новые matching PCM A/B отсутствуют10s | H1 functional requirement failed |
| S2 hostile subscribe | C реально вызывает set_subscribed2Hz, меняет metadata; при false grant reconnect timeout. Room subscriber stats не содержит новых recognized inbound RTP; local mute нет | Нет доказанной полной packet-confidentiality; не security passed |
| S3 unsubscribe→subscribe | C восстановил matching PCM после admin-unsubscribe | У конструкции без eligibility enforcement ACL failed |
| S4 permission | Matching PCM A у B прекратился; observed хвост ниже | Только наблюдение текущего receive-state, не durable revoke |
| S4 unsubscribe | B восстановил RTP/PCM повторным subscribe;463 packets/37,503 bytes после500ms | Запрет доставки failed |
| S4 remove | Текущая связь B закрылась | Наблюдение удаления, не ban |
| S5 old-token reconnect | Все3 варианта отзыва допускали новый join и matching PCM A | Durable revoke requirement failed |
| S5 exp+2s | Старый токен принят | Ожидаемая граница grace, не сам по себе verifier bug |
| S5 exp≈62s | Правильно подписанный тестовый токен, issued92s ago/TTL30s, отвергнут | Проверен отказ за60s leeway; это backdated fixture, не ожидание92s |
| S5 forged subject | Изменённые sub/exp без новой подписи отвергнуты | Подделка claims отвергнута |
| S6 | Подделка room claim отвергнута; valid isolation C получает298 matching B и не видит publication A. Join-token C при прямых RoomService UpdateSubscriptions к zone SID возвращает401 в обеих room scopes | Проверены room-claims/admin API guards; arbitrary raw SignalRequest track-SID injection **не реализован**, полная cross-room security не принята |

Metadata intent C возвращал SDK ack; это не смена серверной identity/позиции и не
реальная gameplay policy integration. В evidence отдельно сохранён ListParticipants.
В первой версии raw отрицательного наблюдения не хватало track handle; a04 дополнен
`Room.get_rtc_stats()` по всему subscriber PC:2,971 session samples,3,403 recognized
inbound-RTP samples суммарно по разрешённым потокам. Отсутствие recognized RTP после
удаления track не доказывает отсутствие всех неизвестных SRTP bytes на сокете.
Privileged packet capture не выполнялся, полный malicious custom signaling client
не реализован. Поэтому запрет C не получает статус security-proof/passed.

## Отзыв: измерения и точность

Один кейс каждого варианта; p50/p95/max распределения не заявляются. RTP время
переведено из WebRTC stats в host monotonic с точностью порядка100ms; это последнее
**наблюдавшееся** событие, а не точный момент остановки SFU.

| Действие для B←A | API request→ack | Последний observed RTP относительно ack | Последний matching PCM относительно ack | Последний decoder frame |
|---|---:|---:|---:|---:|
| canSubscribe=false |0.98ms |≈+142ms |≈+65ms |≈+205ms |
| unsubscribe с атакой2Hz |1.02ms |≈+9917ms |≈+10015ms |≈+10015ms |
| RemoveParticipant |0.83ms |≈−54ms |≈−6ms |≈−6ms |

После permission/remove inbound entries исчезают из stats; невозможно честно
вычислить из отсутствующих entries zero-packet count за всё10s окно. Null в analysis
означает именно отсутствие измеряемого счётчика, а не ноль. Packet/byte growth463/
37,503 для unsubscribe вычислен по сохраняющимся recognized inbound counters после
500ms и прямо доказывает продолжение доставки. Любые исходы reconnect учитываются
как новая generation/SSRC, история не обнуляет предыдущую утечку.

Verifier source `protocol/auth/verifier.go` закрепляет `tokenLeeway=time.Minute`:
поэтому исходный oracle exp+2s был скорректирован дополнительным fixture за пределами
60s. Это семантика этого upstream pin, её нельзя переносить как gameplay revoke SLA.

## Сеть, ресурсы и остановка

SFU bind подтверждён lsof: **TCP127.0.0.1:19780, UDP127.0.0.1:19782**.
ICE TCP19781 не использован: unmodified upstream TCP mux слушает wildcard, поэтому
его отключили конфигурацией `tcp_port=0`, сохранив UDP proof. Source/authority не
ослаблялись. Явный STUN sink127.0.0.1:9 предотвращает fallback пустого списка на
публичные default STUN; TURN/Redis/recording-egress не запускались.

**Граница изоляции:** native SDK собрал local LAN/virtual candidates. Selected pair
имел local LAN address → remote127.0.0.1:19782; это не доказательство того, что все
peer-сокеты привязаны только к loopback. Требование strict loopback **на всех
клиентских endpoints не подтверждено**. Это обнаружено при post-run stats analysis;
процессы к тому времени штатно завершились, новых runtime попыток после обнаружения
не было. Публичный media endpoint не использовался по наблюдавшимся selected pairs,
но системного запрета любого outbound нет: firewall/OS trust не менялись. Этот Mac
прогон нельзя выдавать за sandbox network-isolation acceptance.

Watcher с1s sampling управлял только own process group; ни один лимит не сработал.
Сборка: peak group RSS1,393,590,272B (≈1.30GiB), peak own disk2,696,863,744B (≈2.51GiB).
Финальный media-run: peak RSS811,008,000B (≈0.76GiB), own disk≈1.98GiB.
CPU счётчик — сумма sampled `ps %cpu` (lifetime averages), максимум214.3% build и
100% media, не измеренный instantaneous CPU peak и не обещание production capacity.
GOMEMLIMIT мягкий; hard isolation/cgroups на Mac не заявляются.

Peers A/B/C и server завершились с кодом0; shutdown lsof показывает свободные
19780/19781/19782, own runtime processes0, `secrets/` пустой.
Проверка остановки.
Upstream warning logs на rejected JWT содержали тестовые токены: экспорт удалил
их и ephemeral room turn_password, сохранив тип/статус ошибок; redaction report
здесь. Только
синтетические PCM, никакой записи разговоров/микрофона. Все evidence файлы mode0600.

## Воспроизведение и передача

[README/handoff](../../work/v01/voice-rnd/native-r2/README.md) связывает команды,
скрипты и версию. Source/caches/wheels/binary сохранены для проверки; `src` с failed
broad-download не путать с чистым `src-build`. SHA256SUMS фиксирует собственные
исходники, документы и evidence; upstream modules отдельно закреплены h1 и verify.
Прошлые failed attempts a01–a03 сохранены: a01 ошибка harness AudioEncoding export,
a02 S0 positive/S1 join timeout, a03 законченные базовые кейсы, a04 дополнительная
whole-session статистика и расширенные S5/S6. Старый failed не переписан в passed.

Не проверены: Windows/Unity6000.3.27f1, Linux dedicated runtime, native player builds,
микрофон/устройства/PTT/прослушивание, spatial/radio/gameplay ACTIVE integration,
50/30 load, RTT/loss/jitter,8h, production TLS/session policy, full malicious signaling,
полный vulnerability audit и распространение SDK с bundled license obligations.
Сборки игры N/A к этому isolated transport R&D; задача GAME-007 остаётся not-verified.
Review/QA frozen версии назначает куратор; автор не принимает собственный результат.
