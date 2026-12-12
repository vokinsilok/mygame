using System;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

namespace DevGame.World.Server
{
    public sealed partial class PostgreSqlCharacterStore
    {
        // Только bootstrap после проверки legacy saves. Отсутствие Load не разрешает mint на игровом пути.
        public async Task<WorldResourceSnapshot> EnsureResourceAsync(Guid serverId, string key, CancellationToken token)
        {
            ValidateResource(serverId, key);
            using (var connection = connections())
            {
                await connection.OpenAsync(token).ConfigureAwait(false);
                using (var transaction = connection.BeginTransaction(IsolationLevel.ReadCommitted))
                {
                    using (var durability = Command(connection, transaction, "SET LOCAL synchronous_commit = on"))
                        await durability.ExecuteNonQueryAsync(token).ConfigureAwait(false);
                    using (var command = Command(connection, transaction,
                        "INSERT INTO devgame_world.resource_generations(server_id,resource_key,generation,item_id,state,is_current) VALUES(@server,@key,1,@item,'unclaimed',true) ON CONFLICT DO NOTHING"))
                    {
                        Add(command, "server", DbType.Guid, serverId); Add(command, "key", DbType.String, key);
                        Add(command, "item", DbType.Guid, Guid.NewGuid());
                        await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
                    }
                    transaction.Commit();
                }
            }
            var current = await LoadResourceAsync(serverId, key, token).ConfigureAwait(false);
            if (current == null) throw new InvalidOperationException("WORLD_RESOURCE_HISTORY_WITHOUT_CURRENT");
            return current;
        }

        public async Task<WorldResourceSnapshot> LoadResourceAsync(Guid serverId, string key, CancellationToken token)
        {
            ValidateResource(serverId, key);
            using (var connection = connections())
            {
                await connection.OpenAsync(token).ConfigureAwait(false);
                using (var command = Command(connection, null,
                    "SELECT generation,item_id,owner_character_id,state,formed_by_event_id FROM devgame_world.resource_generations WHERE server_id=@server AND resource_key=@key AND is_current"))
                {
                    Add(command, "server", DbType.Guid, serverId); Add(command, "key", DbType.String, key);
                    using (var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false))
                    {
                        if (!await reader.ReadAsync(token).ConfigureAwait(false)) return null;
                        string state = reader.GetString(3);
                        WorldResourceState status;
                        if (state == "unclaimed") status = WorldResourceState.Unclaimed;
                        else if (state == "owned") status = WorldResourceState.Owned;
                        else if (state == "consumed") status = WorldResourceState.Consumed;
                        else throw new InvalidOperationException("WORLD_RESOURCE_CURRENT_STATE_INVALID");
                        return new WorldResourceSnapshot(key, reader.GetInt64(0), reader.GetGuid(1),
                            reader.IsDBNull(2) ? (Guid?)null : reader.GetGuid(2), status,
                            reader.IsDBNull(4) ? (Guid?)null : reader.GetGuid(4));
                    }
                }
            }
        }

        private static void ValidateResource(Guid serverId, string key)
        {
            if (serverId == Guid.Empty) throw new ArgumentException("Требуется server_id.", nameof(serverId));
            WorldResourceMutation.ValidateKey(key);
        }

        private static async Task MutateResourceAsync(DbConnection connection, DbTransaction transaction,
            CharacterCommit request, CancellationToken token)
        {
            var resource = request.OptionalResourceMutation;
            bool claim = resource.Kind == WorldResourceMutationKind.Claim;
            string sql = claim
                ? "UPDATE devgame_world.resource_generations SET state='owned',owner_character_id=@owner WHERE server_id=@server AND resource_key=@key AND generation=@generation AND item_id=@item AND is_current AND state='unclaimed' AND owner_character_id IS NULL"
                : "UPDATE devgame_world.resource_generations SET state='consumed',is_current=false,prepared_event_id=@event,consumed_operation_id=@operation WHERE server_id=@server AND resource_key=@key AND generation=@generation AND item_id=@item AND is_current AND state='owned' AND owner_character_id=@owner";
            using (var command = Command(connection, transaction, sql))
            {
                ResourceIdentity(command, request);
                Add(command, "owner", DbType.Guid, request.CharacterId);
                if (!claim)
                {
                    Add(command, "event", DbType.Guid, resource.PreparedEventId);
                    Add(command, "operation", DbType.Guid, request.OperationId);
                }
                if (await command.ExecuteNonQueryAsync(token).ConfigureAwait(false) != 1)
                    throw new DBConcurrencyException("WORLD_RESOURCE_CONFLICT");
            }
            if (claim) return;
            using (var command = Command(connection, transaction,
                "INSERT INTO devgame_world.resource_generations(server_id,resource_key,generation,item_id,state,is_current,formed_by_event_id) VALUES(@server,@key,@next,@newitem,'unclaimed',true,@event)"))
            {
                Add(command, "server", DbType.Guid, request.ServerId);
                Add(command, "key", DbType.String, resource.Key);
                Add(command, "next", DbType.Int64, resource.ExpectedGeneration + 1);
                Add(command, "newitem", DbType.Guid, resource.NewItemId);
                Add(command, "event", DbType.Guid, resource.PreparedEventId);
                await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            }
        }

        private static void ResourceIdentity(DbCommand command, CharacterCommit request)
        {
            var resource = request.OptionalResourceMutation;
            Add(command, "server", DbType.Guid, request.ServerId); Add(command, "key", DbType.String, resource.Key);
            Add(command, "generation", DbType.Int64, resource.ExpectedGeneration);
            Add(command, "item", DbType.Guid, resource.ExpectedItemId);
        }
    }
}
