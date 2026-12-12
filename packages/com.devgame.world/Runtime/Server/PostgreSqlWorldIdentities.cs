using System;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

namespace DevGame.World.Server
{
    public sealed partial class PostgreSqlCharacterStore
    {
        public Task<WorldIdentityRecord> ReadIdentityByCharacterAsync(Guid serverId, Guid characterId, CancellationToken token)
        {
            if (characterId == Guid.Empty) throw new ArgumentException("Требуется character ID.");
            return ReadIdentityAsync(serverId, characterId, null, token);
        }
        public Task<WorldIdentityRecord> ReadIdentityByPublicIdAsync(Guid serverId, string publicId, CancellationToken token)
        {
            WorldIdentityWrite.ValidatePublicId(publicId);
            return ReadIdentityAsync(serverId, null, publicId, token);
        }
        private async Task<WorldIdentityRecord> ReadIdentityAsync(Guid serverId, Guid? characterId, string publicId, CancellationToken token)
        {
            if (serverId == Guid.Empty) throw new ArgumentException("Требуется server ID.");
            using (var connection = connections())
            {
                await connection.OpenAsync(token).ConfigureAwait(false);
                using (var command = Command(connection, null, "SELECT character_id,callsign,public_id FROM devgame_world.identities WHERE server_id=@server AND " + (characterId.HasValue ? "character_id=@id" : "public_id=@public")))
                {
                    Add(command, "server", DbType.Guid, serverId);
                    if (characterId.HasValue) Add(command, "id", DbType.Guid, characterId.Value);
                    else Add(command, "public", DbType.String, publicId);
                    using (var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false))
                        return await reader.ReadAsync(token).ConfigureAwait(false) ? new WorldIdentityRecord(reader.GetGuid(0), reader.GetString(1), reader.GetString(2)) : null;
                }
            }
        }
        private static async Task BindIdentityAsync(DbConnection connection, DbTransaction tx, Guid serverId, WorldIdentityWrite identity, CancellationToken token)
        {
            // Все directory writes берут один lock до characters/entities/resources: swap не образует цикл.
            using (var command = Command(connection, tx, "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))"))
            {
                Add(command, "key", DbType.String, "devgame-world-identity:" + serverId.ToString("N"));
                await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            }
            using (var command = Command(connection, tx, "SELECT character_id,callsign,public_id FROM devgame_world.identities WHERE server_id=@server AND (character_id=@character OR normalized_name=@normalized OR public_id=@public)"))
            {
                IdentityParameters(command, serverId, identity);
                using (var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false))
                    while (await reader.ReadAsync(token).ConfigureAwait(false))
                    {
                        var id = reader.GetGuid(0);
                        if (id == identity.CharacterId && reader.GetString(2) != identity.PublicId) throw new DBConcurrencyException("WORLD_PUBLIC_ID_IMMUTABLE");
                        if (id != identity.CharacterId && reader.GetString(1).ToUpperInvariant() == identity.NormalizedName) throw new DBConcurrencyException("WORLD_CALLSIGN_TAKEN");
                        if (id != identity.CharacterId && reader.GetString(2) == identity.PublicId) throw new DBConcurrencyException("WORLD_PUBLIC_ID_TAKEN");
                    }
            }
            using (var command = Command(connection, tx, "INSERT INTO devgame_world.identities(server_id,character_id,callsign,normalized_name,public_id) VALUES(@server,@character,@name,@normalized,@public) ON CONFLICT(server_id,character_id) DO UPDATE SET callsign=EXCLUDED.callsign,normalized_name=EXCLUDED.normalized_name"))
            {
                IdentityParameters(command, serverId, identity);
                await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            }
        }
        private static void IdentityParameters(DbCommand command, Guid serverId, WorldIdentityWrite identity)
        {
            Add(command, "server", DbType.Guid, serverId); Add(command, "character", DbType.Guid, identity.CharacterId);
            Add(command, "normalized", DbType.String, identity.NormalizedName);
            Add(command, "name", DbType.String, identity.Callsign); Add(command, "public", DbType.String, identity.PublicId);
        }
    }
}
