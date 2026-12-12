# DevGame Checkpoint Recovery

Pure C# journal для neutral dedicated / gameplay Character API. Phase A;
пакет пока не подключён к Unity manifest. Никаких Unity API/import side effects.

Порядок integration: `OpenAsync` → свежий admission snapshot → immutable prepared
request → **await PersistAsync до first send** → reconciliation через текущий
runtime → `RecordProofAsync` → только validated terminal → `CleanupAsync` →
обычный canonical load/life/terrain/authority gates. UNKNOWN сохраняет запись.
На shutdown вызвать `ShutdownAsync`; при timeout worker сохраняет владение до
окончания I/O. Не очищать повреждённый/полный каталог ради readiness.

`FromPrepared` использует public v1 CheckpointRequest.GetBytes. Для
`FromValidatedBytes` caller предварительно валидирует полный capture/checksum/
map/vitals и path character. Reconciliation codec проверяет envelope/bindings,
не заменяет transport/runtime trust и не выдаёт mutation permission.

Root — private absolute directory0700, regular files0600 без credentials.
По умолчанию256 entries/64MiB/1025 files, один I/O worker, queue8, timeout≤30s.
macOS ARM64 runtime проверен .NET/installed Unity Mono; Linux x64 native и Unity
builds не проверены, Windows/Linux ARM64 сейчас fail-closed.

Точный контракт, ограничения, воспроизведение и фактические доказательства:
[CHECKPOINT_JOURNAL_R1](../../docs/v01/CHECKPOINT_JOURNAL_R1.md).
