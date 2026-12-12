-- Применяется оператором к приватной БД мира до открытия входов.
CREATE SCHEMA IF NOT EXISTS devgame_world;
CREATE TABLE IF NOT EXISTS devgame_world.characters (
    server_id uuid NOT NULL,
    character_id uuid NOT NULL,
    version bigint NOT NULL CHECK (version > 0),
    format_version integer NOT NULL CHECK (format_version > 0),
    state bytea NOT NULL,
    PRIMARY KEY (server_id, character_id)
);
CREATE TABLE IF NOT EXISTS devgame_world.operations (
    server_id uuid NOT NULL,
    operation_id uuid NOT NULL,
    fingerprint bytea NOT NULL,
    character_id uuid NOT NULL,
    version bigint NOT NULL,
    result bytea NOT NULL,
    committed_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    PRIMARY KEY (server_id, operation_id)
);
