"""Строит статические JSON Schema wire v1; cross-field правила проверяет verifier."""

import json
from pathlib import Path
from typing import Any


def obj(properties: dict[str, Any], **extra: Any) -> dict[str, Any]:
    return {
        "type": "object",
        "additionalProperties": False,
        "required": list(properties),
        "properties": properties,
        **extra,
    }


def main() -> None:
    root = (
        Path(__file__).resolve().parents[2] / "contracts/platform/release-delivery/v1"
    )
    identifier = {"type": "string", "pattern": "^[A-Za-z0-9][A-Za-z0-9._-]{0,79}$"}
    digest = {"type": "string", "pattern": "^[0-9a-f]{64}$"}
    integer = {"type": "integer", "minimum": 0, "maximum": 9007199254740991}
    path = {"type": "string", "minLength": 1, "maxLength": 240, "pattern": "^[ -~]+$"}
    target = obj(
        {
            "os": {"enum": ["macos", "windows", "linux"]},
            "arch": {"enum": ["x86_64", "arm64", "universal2"]},
            "role": {"enum": ["client", "server"]},
        }
    )
    compatibility = obj(
        {
            "protocol": identifier,
            "profile_id": identifier,
            "profile_revision": identifier,
            "profile_sha256": digest,
            "content_sha256": digest,
        }
    )
    payload = obj(
        {
            "release_id": identifier,
            "sequence": integer,
            "issued_at": integer,
            "expires_at": integer,
            "channel": {"const": "TEST_ONLY"},
            "compatibility": compatibility,
            "provenance": obj(
                {k: digest for k in ("source_sha256", "deps_sha256", "evidence_sha256")}
            ),
            "variants": {
                "type": "array",
                "minItems": 1,
                "maxItems": 12,
                "items": obj(
                    {
                        "target": target,
                        "entrypoint": path,
                        "artifact": obj(
                            {
                                "name": {
                                    "type": "string",
                                    "pattern": "^(macos|windows|linux)-(x86_64|arm64|universal2)-(client|server)\\.tar$",
                                },
                                "sha256": digest,
                                "size": {
                                    "type": "integer",
                                    "minimum": 1,
                                    "maximum": 32 * 1024**3 + 100000 * 1024,
                                },
                            }
                        ),
                        "files": {
                            "type": "array",
                            "minItems": 1,
                            "maxItems": 100000,
                            "items": obj(
                                {
                                    "path": path,
                                    "size": {
                                        "type": "integer",
                                        "minimum": 0,
                                        "maximum": 8 * 1024**3,
                                    },
                                    "sha256": digest,
                                    "mode": {"enum": [420, 493]},
                                }
                            ),
                        },
                    }
                ),
            },
        }
    )

    envelope = obj(
        {
            "format": {"const": "devgame.release.v1"},
            "key_id": identifier,
            "payload": {
                "type": "string",
                "pattern": "^[A-Za-z0-9_-]+$",
                "maxLength": 16 * 1024 * 1024,
            },
            "signature": {"type": "string", "pattern": "^[A-Za-z0-9_-]{512}$"},
        }
    )
    for name, schema in (("payload", payload), ("envelope", envelope)):
        schema["$schema"] = "https://json-schema.org/draft/2020-12/schema"
        schema["$id"] = f"urn:devgame:release-delivery:v1:{name}"
        (root / f"{name}.schema.json").write_text(json.dumps(schema, indent=2) + "\n")


if __name__ == "__main__":
    main()
