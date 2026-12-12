# DevGame Item Protocol

Отдельный neutral C# пакет. Scope задаётся trusted configuration; текущий producer
проверяется в gameplay/test, v01-zone|v01-isolation. Точные DTO
item-loop v1/v2 и item-use v1. Пакет пока не импортирован в Unity project.
.NET/Mono probes не означают проверку в игре или готовый сетевой SDK.

`PreparedItemRequest.GetBytes()` возвращает копию; retry использует исходные bytes,
маршрут и ID. Ожидаемый scope/character — binding private server transport, а не
подтверждение прав. Player bearer сюда не передаётся. Backend повторно проверяет
mTLS/runtime authority/life/CAS, дистанцию и доступ; DTO не заменяет эти проверки.

Страницы содержат только разрешённый root/body; весь graph не запрашивается.
V2 `EscrowEmpty` сохраняет UID/quantity0/escrow/массу и не считается доступным.
Проверка локальной цепочки страницы не доказывает целостность всего graph между
страницами; это ответственность Inventory. Cursor привязан к root revision.

Newtonsoft.Json закреплён существующей версией3.2.2, новых зависимостей нет.
Пределы: request16KiB, response32KiB, complete64KiB/original SAVE32KiB, depth24,
8192 JSON tokens, страницы64/body32, локальный graph depth8.

План и ограничения: `work/v01/item-protocol/r1/SEAM_PLAN.md`.

Complete возвращает `character_checkpoint_saved` v2: используйте DecodeComplete.
Historical register/observe/fence возвращают cause: используйте DecodeCause; при
наличии retained original SAVE передайте expectedSave для проверки receipt digest.
Зависимость CheckpointCodec0.1.0 используется только через public capture API.
