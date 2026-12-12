-- Additive: существующие персонажи/операции не меняются. Один current на поле, вся история UID сохраняется.
CREATE TABLE IF NOT EXISTS devgame_world.resource_generations (
    server_id uuid NOT NULL,
    resource_key text NOT NULL CHECK (length(resource_key) BETWEEN 1 AND 128 AND resource_key ~ '^[a-z0-9._-]+$'),
    generation bigint NOT NULL CHECK (generation > 0),
    item_id uuid NOT NULL,
    owner_character_id uuid,
    state text NOT NULL CHECK (state IN ('unclaimed','owned','consumed')),
    is_current boolean NOT NULL,
    formed_by_event_id uuid,
    prepared_event_id uuid,
    consumed_operation_id uuid,
    PRIMARY KEY(server_id,resource_key,generation),
    UNIQUE(server_id,item_id),
    UNIQUE(server_id,prepared_event_id),
    FOREIGN KEY(server_id,owner_character_id) REFERENCES devgame_world.characters(server_id,character_id),
    FOREIGN KEY(server_id,formed_by_event_id) REFERENCES devgame_world.resource_generations(server_id,prepared_event_id),
    FOREIGN KEY(server_id,consumed_operation_id) REFERENCES devgame_world.operations(server_id,operation_id) DEFERRABLE INITIALLY DEFERRED,
    CHECK (
      (state='unclaimed' AND is_current AND owner_character_id IS NULL AND prepared_event_id IS NULL AND consumed_operation_id IS NULL) OR
      (state='owned' AND is_current AND owner_character_id IS NOT NULL AND prepared_event_id IS NULL AND consumed_operation_id IS NULL) OR
      (state='consumed' AND NOT is_current AND owner_character_id IS NOT NULL AND prepared_event_id IS NOT NULL AND consumed_operation_id IS NOT NULL)
    )
);
CREATE UNIQUE INDEX IF NOT EXISTS resource_one_current ON devgame_world.resource_generations(server_id,resource_key) WHERE is_current;
