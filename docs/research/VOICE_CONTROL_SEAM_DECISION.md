> Справочный материал прежнего прототипа. Ссылки на удалённые исторические проверки сняты; действующие требования — ТЗ 1.0.

# Следующий voice control seam — решение куратора для R&D

24.10.2026. GAME007/NFR, gameplay/server-scoped voice; platform/launcher/ServerAgent
не получают доменных прав. Отрицательный R2 принят.
Production provider пока не выбран. Это решение следующего эксперимента,
не новая обязательная инфраструктура/production ADR и не приёмка игры.

H1 нельзя интегрировать: globalcanSubscribe=false блокирует и разрешённую доставку,
обычный unsubscribe клиент обходит, старыйtoken восстанавливает media. Первичные
[token docs](https://docs.livekit.io/frontends/reference/tokens-grants/) прямо
описывают отсутствие автоматического token revocation в selfhosted; короткийTTL
сам по себе не доказывает нужный отзыв. [PR4701](https://github.com/livekit/livekit/pull/4701)
при проверке всё ещё open. Это не причина произвольно ослабить права или брать
непринятый сторонний patch.

## Решение следующего bounded эксперимента

Проверить **серверный signaling gate** перед unmodified SFU: gameplay определяет
eligibility, gate допускает только текущую сессию и разрешённые subscription intents,
media RTP/Opus идёт напрямую через native SFU. Python не пересылает audio packets
и не вызывает БД/брокер на каждом packet. Подключение control-plane остаётся Python.

В отличие от простой token выдачи, gate должен закрыть все фактические client
пути: initial auto_subscribe, прямую subscription, sync_state/reconnect,
смену room/identity, refreshed credentials и неизвестные поля/новые signal routes.
Нужны read-only route/protobuf inventory и конкретный fail-closed seam до кода.
Изолированный raw SignalRequest attacker обязателен: SDK-флаги не security oracle.
Обычный transparent WebSocket proxy без этих правил недостаточен.

Проверить вариант раздельного client join capability и private provider credential;
provider credential/refresh не должен дать обход gate. Возможность неизменённого
SDK работать с таким обменом — **гипотеза**, не обещание. При невозможности показать
точный несовместимый protocol path, не писать новый универсальный RTC framework.

Только gate видит client signaling; native SFU signaling/admin origin внутренний.
Network topology/прямой ingress bypass проверяются отдельно от валидности JWT.
На native Mac не заявлять OS isolation отсутствующим firewall/cgroup. В R2 клиент
собирал LAN candidates. Root для следующего **локального R&D** разрешает native SDK
собирать local LAN/virtual candidates и открывать собственные native peer sockets,
при SFU/signaling/admin bind127 и selected remote media destination127.0.0.1.
Это явное изменение прежнего собственного ограничения root, не прошедшая strict
peerloopback isolation и не разрешение внешнего SFU/STUN/TURN. До старта inventory
собственных binds/после connect selected pairs, при nonlocalremote остановить own
процессы. Нельзя менять OS firewall/trust или брать внешний TURN. NativeMac тест
не доказывает production ingress isolation Linux; полный network gate остаётся.

Policy snapshot содержит test server/session/boot+epoch, разрешённые пары источников,
deadline и monotonic revision. Клиент не сообщает authority position/radio ownership.
В R&D это реальная controller-owned матрица A↔B/C denied; production adapter к
Unity ACTIVE/radio/inventory следует после принятия transport seam.

Отзыв gate обязан проверяться на **новом подключении и уже идущем media**. Отдельно
SIGKILL gate/потеря policy heartbeat/новый gate-process: WebSocket disconnect сам
по себе не доказывает остановку SRTP. Измерить поток и хвост, предложить конкретный
fail-closed lifecycle/SFU supervisor, если vendor продолжает media. Этот отказ
нельзя скрыть успешным normal-path ACL. Без доказанного failure behavior provider
не продвигается в production. Deadline/SLA — инженерная гипотеза с измерением,
не новый игровой баланс.

## Версии и инструменты

Повторно использовать immutable native server8b2242…153a6, не rebuild ради control-plane.
R2/venv/source/evidence readonly. Новый own work/venv, existing Python3.12.13 и
проверенные R2wheels. Для Python signaling отсутствуют websockets/protocol packages;
root получил official PyPI metadata в
work/v01/curator-evidence/voice-control-source-packet-20261024/selected-metadata.json.

- websockets17.3 py3-none-any, BSD-3-Clause, no runtime dependencies,
  SHA256dc2b495a92b3971966bf102e73589f950db3ec1ca6713265355ce7771d97b199.
- livekit-protocol1.1.28 py3-none-any, Apache-2.0,
  SHA25607298358ccb342ab588c4b445e3bfed22659b4b03e9da035627358a31496c56a;
  требуетprotobuf>=5/types-protobuf>=5, оба R2pins имеются. Schema version отличается
  от Go1.48.2: соответствие полей/unknown failclosed надо проверить до исполнения.
- Современный RTC1.1.21 nativearm64, Apache-2.0,
  SHA256b08c79ceaa5724a8a3d115c66f448fdc33a31c4cda883110d742209ec98a777c,
  зависимости удовлетворяются имеющимися четырьмя ancillarypins по metadata.
  Это возможный второй client compatibility probe, не скрытое обновление R2.

Exact wheel URLs/sizes/yanked=false и metadatahash сохранены. До install — download
по этим URL, hash/license/notices/source inspection; не resolver latest/upgrade.
Wheellicense/FFI distribution acceptance остаётся отдельным gate. Существующий SDK
старый: [current PyPI](https://pypi.org/project/livekit/) и exact metadata показывают
новые версии; старый connecttimeout нельзя объявить дефектом всехSDK. Serverlatest
[1.13.10](https://github.com/livekit/livekit/releases/tag/v1.13.10) требует другого
toolchain; blind upgrade не назначается и R2source не заменяется.

Следующее назначение сначала ≤10мин route/protobuf/network/dependency packet,
затем по явному root назначению bounded actual experiment. Никаких аккаунтов,
покупок/VM/Docker/Editor/UI/микрофона/production изменений. До успешного gate —
не устанавливать SDK в Unity и не начинать50/30voice load. Полный GAME007 сохраняется.
