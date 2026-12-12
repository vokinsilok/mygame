BEGIN;
SET LOCAL lock_timeout = '5s';
SET LOCAL statement_timeout = '15s';

CREATE TABLE IF NOT EXISTS platform_accounts (
 id uuid PRIMARY KEY, login text NOT NULL UNIQUE, email text NOT NULL UNIQUE,
 password_hash text NOT NULL, generation bigint NOT NULL DEFAULT 0
);
CREATE TABLE IF NOT EXISTS platform_access (
 token_hash text PRIMARY KEY, account_id uuid NOT NULL REFERENCES platform_accounts(id), expires_at timestamptz NOT NULL
);
CREATE TABLE IF NOT EXISTS platform_leases (
 account_id uuid PRIMARY KEY REFERENCES platform_accounts(id), server_id text NOT NULL,
 session_id uuid NOT NULL UNIQUE, generation bigint NOT NULL, token_hash text NOT NULL,
 expires_at timestamptz NOT NULL, state text NOT NULL CHECK(state IN ('active','revoking','stopped'))
);
CREATE TABLE IF NOT EXISTS platform_snapshots (
 server_id text NOT NULL, account_id uuid NOT NULL REFERENCES platform_accounts(id),
 character_id uuid NOT NULL, revision bigint NOT NULL CHECK(revision>0),
 captured_at timestamptz NOT NULL, payload jsonb NOT NULL,
 PRIMARY KEY(server_id,account_id)
);
CREATE TABLE IF NOT EXISTS platform_world_heartbeats (
 server_id text PRIMARY KEY, online integer NOT NULL CHECK(online>=0),
 capacity integer NOT NULL CHECK(capacity BETWEEN 1 AND 1000 AND online<=capacity),
 profile_version text NOT NULL, protocol_version text NOT NULL,
 received_at timestamptz NOT NULL, expires_at timestamptz NOT NULL
);

-- Общая граница схемы для S1–S5; API дополнительно проверяет предел активного профиля.
ALTER TABLE platform_world_heartbeats DROP CONSTRAINT IF EXISTS platform_world_heartbeats_capacity_check;
ALTER TABLE platform_world_heartbeats ADD CONSTRAINT platform_world_heartbeats_capacity_check CHECK(capacity BETWEEN 1 AND 1000 AND online<=capacity);

-- Старый S1 compound CHECK был назван PostgreSQL автоматически.
ALTER TABLE platform_world_heartbeats DROP CONSTRAINT IF EXISTS platform_world_heartbeats_check;

COMMIT;
