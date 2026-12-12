> Сохранённый TEST_ONLY формат прежнего прототипа. Production-протокол и доверие нового выпуска закрепляются по ТЗ 1.0 в S1/T1; тестовые ключи не переиспользуются.

# release-delivery/v1

Root-approved implementation seam: [ADR-0016](../../../../docs/architecture/ADR-0016-RELEASE-DELIVERY-V1.md).
Владелец platform release-distribution, server_id=N/A для runtime. TEST_ONLY producer;
независимый review/QA pending. Identity/admission keys не используются.

## Wire и подпись

Envelope: ровно `format`, `key_id`, `payload`, `signature`.
`format=devgame.release.v1`, key_id ASCII ID `[A-Za-z0-9][A-Za-z0-9._-]{0,79}`.
Payload/signature строго canonical base64url без padding. Алгоритм фиксирован v1:
**RSA-PSS SHA256 / RSA3072 / exponent65537 / MGF1-SHA256 / salt32**.
Signature bytes384, base64url512. Никакой negotiation из envelope.
Подписывается `ASCII("devgame.release.v1") || LF || ASCII(key_id) || LF || payload_bytes`.
Ключ не передаётся в manifest; только локальная pinned PEM SubjectPublicKeyInfo map.

Payload JSON: ensure_ascii=true, sort_keys=true, separators comma/colon, без
float/duplicate/nonfinite; UTF-8 bytes совпадают с ASCII. `runtime_release_sha256`
**SHA256 точных canonical payload bytes**, не envelope и не artifact. В signed payload
это поле не включается, чтобы исключить рекурсию. Signature проверяется до semantics.

Один release_id/sequence/issued_at/expires_at/channel/compatibility/provenance и
`variants`. Каждый variant имеет target/entrypoint/artifact/files. Variants sorted
по artifact.name; duplicate targets запрещены. Mac universal2 не может соседствовать
с arm64/x86_64 того же role. Consumer выбирает ровно один variant; universal2 подходит
Mac arm64 или x86_64. Клиент не выбирает server role.

Статическая структура: [envelope.schema.json](envelope.schema.json) и
[payload.schema.json](payload.schema.json). Cross-field/path/canonical/trust/limits
обязательно дополнены Python verifier; JSON Schema не заменяет эти проверки.
Полный реальный пример — approved/payload.json и approved/releases/*/manifest.json
в `work/v01/release-delivery/r1`.

Compatibility: protocol/profile_id/profile_revision ASCII ID и profile_sha256/
content_sha256 lower hex SHA256. Provenance: source_sha256/deps_sha256/evidence_sha256.
Artifact.name: `{os}-{arch}-{role}.tar`; hash/size относятся к точным tar bytes.
Target os=macos|windows|linux, arch=x86_64|arm64|universal2, role=client|server.
Entrypoint входит в complete files. File mode decimal420/493, Mac/Linux entrypoint493;
Windows executable может иметь frozen mode420. Не включает commands/URLs.

## Упаковка и ограничения

Regular files deterministic uncompressed USTAR, uid/gid/mtime0, uname/gname пустые;
заголовки/нулевые padding и trailer проверяются. Без symlinks/hardlinks/PAX/dirs.
Каталоги installer восстанавливает из paths. Paths ASCII printable≤240bytes, без
absolute/dot/traversal/backslash/colon и Windows `? * " < > |`, trailing dot/space, Windows device names,
casefold collision/file-directory prefix conflict. Files sorted по path.
Mac `.app` hierarchy/executable mode сохраняются. Unicode имена не поддерживаются
этим v1; фактические три frozen inputs проходят. Без автоматического переименования.

Manifest≤16MiB, variants≤12, суммарно files≤100000/data≤32GiB, file≤8GiB,
deadline300s, последовательный bounded I/O. Client explicit whitelist дополнительно
запрещает private/pki/secrets/server/dedicated components, key/pem/pfx/p12,
`.server.`/`.dedicated.` assemblies. Наличие слова в denylist не является универсальным
secret scanner: publisher отвечает за reviewed whitelist и provenance.

## Неизменность и trust policy

Publish принимает полный exact payload и map artifact.name→local path. Staging,
проверка всех artifact/files, fsync и atomic directory rename; `.staging-*`/`.lock-*`
не являются releases. Exact repeat с тем же key_id/payload возвращает исходные
manifest/signature/issued_at, PSS не подписывается заново. Другой payload/key_id
под тем же ID — conflict. Существующий набор также перепроверяется.

Verifier получает trusted now, minimum_sequence, revoked key IDs и exact expected
release_id/compatibility/variant_target. issued_at≤now<expires_at, lifetime≤7суток,
целые≤2^53−1. Sequence floor consumer хранит устойчиво вне manifest; повтор того же
immutable release разрешён. Ротация/revocation только доверенным обновлением pins;
rollback — новая sequence и отдельное внешнее разрешение. Stale trust нельзя продлить
данными manifest. Этот offline инструмент не хранит floor и не делает rollout.
