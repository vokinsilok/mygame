# S2/T2 — защищённый direct UDP transport

28.10.2026. Написано, не проверено native handshake. Генератор не запускался; CA/ключи не созданы. Существующие loopback ограничения и HTTP Docker exception не изменены.

## Контракт интеграции

`DevGame.S1.S2TransportSecurity.ConfigureClient(UnityTransport)` вызывается до `NetworkManager.StartClient()`. Загружает публичный CA `Resources.Load<TextAsset>("DevGameS2CA")`, требует непустой PEM, задаёт ожидаемое имя `devgame-world-s2.local`, `UseWebSockets=false`, `UseEncryption=true`, `SetClientSecrets(name, ca)`. Отсутствие CA завершает настройку ошибкой; доверие из каталога не подхватывается.

`ConfigureServer(UnityTransport)` доступен только `UNITY_SERVER || UNITY_EDITOR`; вызвать до `StartServer()`. Получает UTF-8 PEM через base64 env `DEVGAME_S2_TLS_CERTIFICATE_BASE64` и `DEVGAME_S2_TLS_PRIVATE_KEY_BASE64`. Ключ PKCS8, маркеры `BEGIN PRIVATE KEY`. Не пишет PEM в журнал, не отключает шифрование при ошибке. В обычном клиентском binary нет server env loader; сами секреты никогда не являются исходниками/Assets. Проверка маркеров не заменяет криптографическую проверку UnityTLS.

## Локальный TEST_ONLY комплект

Координатор отдельно запускает `tools/s2/transport.py` доступным bundled Python с cryptography50, без установки зависимостей. Аргументы: `--private-dir /Users/vokinsilok/DevGame-local-s2/transport --public-out /Users/vokinsilok/DevGame/apps/unity/DevGame/Assets/DevGame/S2/Resources/DevGameS2CA.txt`. Генерация публичного asset и его meta/директорий принадлежит координатору.

Приватные имена: `ca-key.pem`, `ca-cert.pem`, `server-key.pem`, `server-cert.pem`; каталог0700, файлы0600. CA RSA3072/SHA256 действует30дней, leaf RSA2048/SHA256 семь дней, notBefore с допуском5минут; CN=SAN DNS ожидаемому имени, basic/key usage и serverAuth. Приватный каталог внутри проекта запрещён. Существующий полный комплект переиспользуется после проверки chain/name/срока/key matching; неполный/некорректный комплект отвергается. Только явный `--rotate` заменяет ключи; частичный сбой генерации не маскируется автопочинкой. stdout содержит только публичные сроки/fingerprint/имя.

Координатор читает server-cert/server-key и расширяет временный server env файл base64. Docker получает только сертификат/серверный ключ; CA signing key контейнеру не нужен. Публичный CA включается в подписанный TEST_ONLY release. Текущий helper не реализует SPKI/leaf callback pinning: это частный CA trust anchor одного мира. Изменение каталога для одного мира не требуется.

## Основания и границы

Установленный исходник NGO2.13.3 `Runtime/Transports/UTP/UnityTransport.cs` подтвердил `public bool UseEncryption { get; set; }`, `SetClientSecrets(string serverCommonName, string caCertificate = null)`, `SetServerSecrets(string serverCertificate, string serverPrivateKey)`; [официальный API2.13](https://docs.unity.cn/Packages/com.unity.netcode.gameobjects%402.13/api/Unity.Netcode.Transports.UTP.UnityTransport.html). [Unity6000.3 поставляет UTP2.7.4](https://docs.unity.com/en-us/engine/6000.3/manual/packages-list/packages-all/pack-safe/com-unity-transport). [Официальный certificate workflow](https://docs.unity.cn/Packages/com.unity.transport%402.1/manual/client-server-secure.html) показывает RSA и отдельный CA; серверные ключи должны быть отделены от клиентской сборки.

CN и SAN намеренно одинаковы; endpoint IPv4 не заменяет ожидаемое имя. Точные native SAN/CN precedence, поддержка ECDSA, RSA handshake Linux ARM64 IL2CPP, overhead/MTU и реальные packet-loss/reconnect здесь не проверены. Не применять UNet InitializeSecurity. Нужны native UnityTLS, UDP порт, действующее системное время, dedicated UNITY_SERVER; DTLS не подтверждается самим build success.

Проверено только `python3 -m py_compile tools/s2/transport.py` (успешно). Unity helper компиляция передана координатору. Следующее в T2: правильные CA/name дают native handshake, неверные CA/name и истёкший сертификат отвергаются, затем gameplay reconnect/pair/нагрузка. Loopback guard снимать только после подтверждённого handshake. Ни generation, ни сервисы, ни private-file reads в этом шаге не выполнялись.

## TEST_ONLY negative fixtures, следующий адресный шаг

По сообщению координатора положительный launcher macOS → native ARM64 DTLS уже прошёл; online10 проверяется отдельно. Этот факт не является результатом negative probes.

`tools/s2/transport-probes.py` запущен bundled Python, повторный запуск дал те же три fingerprint. Вход trusted CA/ключ прочитан только для подписи leaf; default файлы и Assets не менялись. Выход строго `work/s1-local/s2-transport-probes/`, directory0700/files0600:

- `unknown-ca/server-cert.pem`, `server-key.pem`: правильные CN/SAN, неизвестный issuer. Дополнительный публичный `fixture-ca.pem` нужен только проверке идемпотентности, не клиенту. Unknown issuer private key не сохраняется.
- `wrong-san/server-cert.pem`, `server-key.pem`: trusted CA, CN=SAN=`wrong-world-s2.local`; ожидаемое имя клиента остаётся прежним. Этот тест проверяет mismatch имени, а не различие CN/SAN precedence.
- `expired-leaf/server-cert.pem`, `server-key.pem`: trusted CA, правильные CN/SAN, срок истёк27.10.2026 16:50:13UTC.

CLI: `/Users/vokinsilok/.cache/codex-runtimes/codex-primary-runtime/dependencies/python/bin/python3 tools/s2/transport-probes.py`. По умолчанию trusted-dir `/Users/vokinsilok/DevGame-local-s2/transport`; `--trusted-dir` можно задать явно. Частичный комплект/несоответствие подписи, имени, срока или ключа отклоняется без автоматической перезаписи.

Публичные SHA256: unknown-ca `540f7878452d7bf574bb3063c76910d6741b0f9a229d4f8cb083ff213c4db64d`; wrong-san `8689a2cab4bb56ae7d6329addfc8cff62cce76f6a5967795d2e578d097870837`; expired-leaf `03f5d5f79b868bd5febaea396bb9236d8332cba9ea035aacf3b8f7868b494132`.

Установленный UTP2.7.4 `Runtime/Layers/DTLSLayer.cs:352` печатает только `DTLS handshake failed at step {step} ({description}). Closing connection.` Затем назначает `Error.DisconnectReason.AuthenticationFailure` (`Runtime/NetworkConnection.cs:41`, код6). Достаточный bounded extractor: `DTLS handshake failed at step ([0-9]{1,3}) \([^\r\n]{0,256}\)\. Closing connection\.`; сохранять только фиксированный label `dtls_handshake_failed` и числовой step. Description не сохранять. Для structured UTP event сохранять только `AuthenticationFailure`/6. Клиентский fail может быть без указанной строки, если UnityTLS errorState уже ошибочен, но clientState ещё не Fail. Один timeout не доказывает сертификатную проверку. Шаг3/8 является подсказкой SDK, не обязательным критерием конкретного fixture. Не использовать `Failed to encrypt packet` как подтверждение отказа сертификату. Native negative runtime ещё не выполнялся этим исполнителем; сервисы/клиенты не запускались.

### Уточнение наблюдаемости после unknown-ca runtime

Координатор сообщил: unknown-ca не допустил игрока/replication, online0, но sanitized handshake pattern отсутствовал, stderr был DEVNULL. Это остаётся неполным доказательством сертификатного отказа.

Адресное чтение установленного SDK даёт путь без текстовых TLS логов:

- UTP `DTLSLayer.cs:337–357`, `CheckForFailedClient`: при `unitytls_client_get_errorsState()!=UNITYTLS_SUCCESS` **или** `UnityTLSClientState_Fail` назначается `Error.DisconnectReason.AuthenticationFailure`=6. Строка handshake error печатается только во втором случае. Полученный дополнительный `ulong` errorsState SDK не выводит. Таблицы публично наблюдаемых certificate-verify bits для данного пути здесь нет.
- NGO2.13.3 `UnityTransport.cs:1151–1161`: reader byte переводится в `NetworkTransport.DisconnectEvents`, вызывается `SetDisconnectEvent`, затем `InvokeOnTransportEvent(NetworkEvent.Disconnect, ...)`. В публичном `transport.OnTransportEvent` callback для Disconnect можно прочитать `transport.DisconnectEvent` и сравнить с `NetworkTransport.DisconnectEvents.AuthenticationFailure`. В этом NGO enum тоже6 (`NetworkTransport.cs:171–205`), но код следует сравнивать по имени, а не полагаться на совпадение разных enum.
- `transport.DisconnectEventMessage` — публичное свойство; fixed message для этой категории `Connection closed due to authentication failure.` (`UnityTransport.cs:1994,2036`). Это **не автоматически печатаемая** SDK строка, поэтому перенос stderr в STDOUT сам по себе не гарантирует её появления.
- `UnityTLSConfiguration.cs:112`: `ConfigPtr->logCallback = UnityTLSCallbacks.GetLogCallbackPtr()` закомментирован. Реализация `UnityTLSCallbacks.LogCallback` умеет печатать `[UnityTLS:...]`, но стандартная конфигурация его не назначает. Не выдумывать regex `CERTIFICATE_VERIFY_FAILED`, numeric mbedTLS verify bits или stderr сообщения в качестве гарантированного API.

Рекомендуемый bounded harness event: внутри OnTransportEvent(Disconnect) записывать только `S2_TLS_PROBE_DISCONNECT=AuthenticationFailure;CODE=6` при указанном enum. Остальные enum — отдельные фиксированные labels без payload, clientId, адреса, ticket, nonce, message. Regex для собственного harness: `\bS2_TLS_PROBE_DISCONNECT=AuthenticationFailure;CODE=6\b`. Regex для фиксированного SDK message, если он явно напечатан безопасным harness: `\bConnection closed due to authentication failure\.`. Нельзя считать отсутствие строки отсутствием ошибки; нужно событие до shutdown, которое позднее перезаписывает DisconnectEvent.

Категория6 доказывает отказ аутентификации транспорта, а не различает unknown CA/name/expiry внутри UnityTLS. При начальном соединении с положительным контрольным запуском того же endpoint и единственным заменённым fixture это достаточное наблюдение negative transport gate вместе с отсутствием admission; не объявлять отдельный UnityTLS X509 reason. Для reconnect в `DTLSLayer.cs:275–279` код6 также используется при alert, с комментарием SDK «Authentication failure is not really correct»; этот путь не применять как certificate proof. `Failed to connect to server.` (`UnityTransport.cs:1147`), timeout и online0 — лишь вспомогательные признаки. Потоки stdout/stderr можно объединять только в RAM extractor с ограниченными строками; сохранять исключительно перечисленные фиксированные labels/числа, не весь вывод.

В этом уточнении исполнены только SDK reads и дополнение документа; product/harness/services не менялись, runtime не запускался.

### Loopback DTLS observer proxy

Добавлен `tools/s2/dtls-proxy.py`: CLI `python3 tools/s2/dtls-proxy.py --seconds 90 --summary work/s1-local/s2-transport-probes/proxy-summary.json`. Порт фиксирован: bind127.0.0.1:7777 → separate UDP socket127.0.0.1:ephemeral → backend127.0.0.1:7778. Первый loopback client endpoint фиксируется до конца запуска; другие клиенты отвергаются, backend datagram принимается только от точного127.0.0.1:7778. Не поддерживает remote, несколько клиентов и автоматическое освобождение первого endpoint. Root отдельно переназначает native backend host port7778; proxy не меняет common catalog/server config/сохранения.

Все принятые datagrams пересылаются без изменения, включая non-DTLS: parser только наблюдает. Один datagram не более65535bytes, duration >0 и <=120секунд, SIGINT/SIGTERM штатно закрывают сокеты и пишут summary0600. Нет raw dump/stdout packet log. Метаданные ограничены4096counter keys (+overflow),128unique alert tuples,4certificate messages по16KiB (+seen masks; максимум128KiB буферов). До reassembly хранятся только публичные Certificate handshake fragments; прочие packet bytes существуют лишь в текущем forwarding call.

Parser распознаёт record header13bytes, type20/21/22/23, version FEFD, epoch; считает records по direction/type/epoch, handshake fragment types только epoch0. Plaintext alert21/epoch0/length2 даёт только direction/numeric level/description/count. Certificate handshake11 собирается по message_seq/offset/length с проверкой overlap; summary содержит только SHA256firstDERleaf, без DER/PEM. Certificate более16KiB, более4messages и иные версии не анализируются. Retransmits учитываются в счётчиках, не означают новых уникальных сеансов. Неполный DTLS/другая версия повышает unparsed_datagrams, но forwarding продолжается.

Основание: [RFC6347§4.1](https://www.rfc-editor.org/rfc/rfc6347#section-4.1) определяет FEFD и epoch/sequence/length; [§4.2.2–4.2.3](https://www.rfc-editor.org/rfc/rfc6347#section-4.2.2) — handshake fragmentation. [RFC5246§6.2.1](https://www.rfc-editor.org/rfc/rfc5246#section-6.2.1) задаёт content types20–23; [§7.2](https://www.rfc-editor.org/rfc/rfc5246#section-7.2) — warning1/fatal2, bad_certificate42, certificate_expired45, certificate_unknown46, unknown_ca48. Name mismatch не имеет гарантированного отдельного alert code; нельзя обещать46 конкретно для UnityTLS.

Offline parser проверен синтетическими bytes без сокетов: out-of-order fragmented public Certificate → expected hash; fatal unknown_ca48; epoch1application record23; non-DTLS accounting. Сам proxy/native/service не запускался. Реальные alerts могут быть encrypted/отсутствовать; proxy их не расшифровывает. Summary не доказывает client pinning без positive control и сверки фактического server leaf fingerprint. Timeout/нет application records остаются недостаточным сертификатным доказательством. Подтверждённый client→server fatal certificate alert после наблюдаемого ожидаемого fixture leaf даёт протокольное evidence; если его нет, gate остаётся непроверенным.
