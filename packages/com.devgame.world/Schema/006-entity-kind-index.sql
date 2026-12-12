-- Оперативное восстановление не читает архивные payload и event receipts.
CREATE INDEX IF NOT EXISTS entities_server_kind_id
    ON devgame_world.entities(server_id, kind, entity_id);
