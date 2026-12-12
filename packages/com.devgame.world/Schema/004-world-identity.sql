CREATE TABLE IF NOT EXISTS devgame_world.identities (
    server_id uuid NOT NULL,
    character_id uuid NOT NULL,
    callsign varchar(24) COLLATE "C" NOT NULL CHECK (char_length(callsign) BETWEEN 3 AND 24),
    normalized_name varchar(24) COLLATE "C" NOT NULL CHECK (char_length(normalized_name) BETWEEN 3 AND 24),
    public_id varchar(35) COLLATE "C" NOT NULL CHECK (public_id ~ '^DG-[0-9a-f]{32}$'),
    PRIMARY KEY (server_id, character_id),
    UNIQUE (server_id, normalized_name),
    UNIQUE (server_id, public_id)
);

-- SQL002 оставлен неизменным: retired generation сохраняет current без автоматического respawn.
ALTER TABLE devgame_world.resource_generations DROP CONSTRAINT IF EXISTS resource_generations_check;
ALTER TABLE devgame_world.resource_generations DROP CONSTRAINT IF EXISTS resource_generation_lifecycle_v2;
ALTER TABLE devgame_world.resource_generations ADD CONSTRAINT resource_generation_lifecycle_v2 CHECK (
    (state='unclaimed' AND is_current AND owner_character_id IS NULL AND prepared_event_id IS NULL AND consumed_operation_id IS NULL) OR
    (state='owned' AND is_current AND owner_character_id IS NOT NULL AND prepared_event_id IS NULL AND consumed_operation_id IS NULL) OR
    (state='consumed' AND owner_character_id IS NOT NULL AND prepared_event_id IS NOT NULL AND consumed_operation_id IS NOT NULL)
);
