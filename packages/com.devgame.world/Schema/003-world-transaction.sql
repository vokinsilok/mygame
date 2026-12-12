-- Добавочная миграция: прежние операции и их fingerprint остаются неизменными.
ALTER TABLE devgame_world.operations ADD COLUMN IF NOT EXISTS world_receipt bytea NULL;
CREATE TABLE IF NOT EXISTS devgame_world.entities (
    server_id uuid NOT NULL,
    entity_id uuid NOT NULL,
    kind varchar(64) COLLATE "C" NOT NULL CHECK (kind ~ '^[!-~]{1,64}$'),
    version bigint NOT NULL CHECK (version > 0),
    format_version integer NOT NULL CHECK (format_version > 0),
    payload bytea NOT NULL CHECK (octet_length(payload) BETWEEN 1 AND 4194304),
    tombstone boolean NOT NULL DEFAULT false,
    expires_at timestamptz NULL,
    PRIMARY KEY (server_id, entity_id)
);
