using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace DevGame.World.Server
{
    public sealed partial class PostgreSqlCharacterStore
    {
        public async Task<WorldTransactionResult> CommitWorldAsync(WorldTransaction request, CancellationToken token)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            byte[] fingerprint;
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write("devgame-world-transaction-v1"); writer.Write(request.ServerId.ToByteArray());
                writer.Write(request.ActorCharacterId.ToByteArray()); writer.Write(request.Characters.Count);
                foreach (var c in request.Characters)
                { writer.Write(c.CharacterId.ToByteArray()); writer.Write(c.ExpectedVersion); writer.Write(c.FormatVersion); WriteBytes(writer, c.State); }
                writer.Write(request.Entities.Count);
                foreach (var e in request.Entities)
                {
                    writer.Write(e.EntityId.ToByteArray()); writer.Write(e.Kind); writer.Write(e.ExpectedVersion); writer.Write(e.FormatVersion);
                    WriteBytes(writer, e.Payload); writer.Write(e.Tombstone); writer.Write(e.ExpiresAt.HasValue);
                    if (e.ExpiresAt.HasValue) writer.Write(e.ExpiresAt.Value.UtcTicks);
                }
                WriteBytes(writer, request.Result);
                // Null сохраняет fingerprint уже созданных multiaggregate операций.
                if (request.OptionalResourceMutation != null)
                {
                    var r = request.OptionalResourceMutation;
                    if (r.Kind == WorldResourceMutationKind.Claim || r.Kind == WorldResourceMutationKind.ConsumeAndReform)
                    {
                        writer.Write("devgame-world-resource-v1"); writer.Write((int)r.Kind); writer.Write(r.Key);
                        writer.Write(r.ExpectedGeneration); writer.Write(r.ExpectedItemId.ToByteArray());
                        writer.Write(r.PreparedEventId.ToByteArray()); writer.Write(r.NewItemId.ToByteArray());
                    }
                    else
                    {
                        writer.Write(r.Kind == WorldResourceMutationKind.TransferOwnership ? "devgame-world-transfer-v1" : "devgame-world-retire-v1"); writer.Write((int)r.Kind); writer.Write(r.Key);
                        writer.Write(r.ExpectedGeneration); writer.Write(r.ExpectedItemId.ToByteArray());
                        writer.Write(r.ExpectedOwnerCharacterId.ToByteArray()); writer.Write(r.NewOwnerCharacterId.ToByteArray());
                        if (r.Kind == WorldResourceMutationKind.RetireOwned) writer.Write(r.PreparedEventId.ToByteArray());
                    }
                }
                if (request.OptionalIdentityWrite != null)
                {
                    var identity = request.OptionalIdentityWrite;
                    writer.Write("devgame-world-identity-v1"); writer.Write(identity.CharacterId.ToByteArray());
                    writer.Write(identity.Callsign); writer.Write(identity.NormalizedName); writer.Write(identity.PublicId);
                }
                writer.Flush();
                using (var hash = SHA256.Create()) fingerprint = hash.ComputeHash(stream.ToArray());
            }
            var receipt = EncodeReceipt(request);
            using (var connection = connections())
            {
                await connection.OpenAsync(token).ConfigureAwait(false);
                using (var tx = connection.BeginTransaction(IsolationLevel.ReadCommitted))
                {
                    using (var command = Command(connection, tx, "SET LOCAL synchronous_commit = on"))
                        await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
                    using (var command = Command(connection, tx, "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))"))
                    {
                        Add(command, "key", DbType.String, request.ServerId.ToString("N") + request.OperationId.ToString("N"));
                        await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
                    }
                    using (var command = Command(connection, tx, "SELECT fingerprint,character_id,result,world_receipt FROM devgame_world.operations WHERE server_id=@server AND operation_id=@op"))
                    {
                        Add(command, "server", DbType.Guid, request.ServerId); Add(command, "op", DbType.Guid, request.OperationId);
                        using (var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false))
                            if (await reader.ReadAsync(token).ConfigureAwait(false))
                            {
                                if (reader.GetGuid(1) != request.ActorCharacterId || !Equal((byte[])reader.GetValue(0), fingerprint) || reader.IsDBNull(3))
                                    throw new InvalidOperationException("operation_id уже использован с другими данными.");
                                return DecodeReceipt(reader.GetGuid(1), (byte[])reader.GetValue(3), (byte[])reader.GetValue(2), true);
                            }
                    }
                    if (request.OptionalIdentityWrite != null)
                        await BindIdentityAsync(connection, tx, request.ServerId, request.OptionalIdentityWrite, token).ConfigureAwait(false);
                    // Фиксированный порядок: characters UUID ASC, затем entities UUID ASC. INSERT тоже берёт row lock.
                    foreach (var c in request.Characters)
                    {
                        string sql = c.ExpectedVersion == 0
                            ? "INSERT INTO devgame_world.characters(server_id,character_id,version,format_version,state) VALUES(@server,@id,@next,@format,@payload) ON CONFLICT DO NOTHING"
                            : "UPDATE devgame_world.characters SET version=@next,format_version=@format,state=@payload WHERE server_id=@server AND character_id=@id AND version=@expected";
                        using (var command = Command(connection, tx, sql))
                        {
                            WriteParameters(command, request.ServerId, c.CharacterId, c.ExpectedVersion, c.FormatVersion, c.State);
                            if (await command.ExecuteNonQueryAsync(token).ConfigureAwait(false) != 1) throw new DBConcurrencyException("Версия персонажа изменилась; вся транзакция отменена.");
                        }
                    }
                    foreach (var e in request.Entities)
                    {
                        string sql = e.ExpectedVersion == 0
                            ? "INSERT INTO devgame_world.entities(server_id,entity_id,kind,version,format_version,payload,tombstone,expires_at) VALUES(@server,@id,@kind,@next,@format,@payload,@dead,@expires) ON CONFLICT DO NOTHING"
                            : "UPDATE devgame_world.entities SET version=@next,format_version=@format,payload=@payload,tombstone=@dead,expires_at=@expires WHERE server_id=@server AND entity_id=@id AND version=@expected AND kind=@kind";
                        using (var command = Command(connection, tx, sql))
                        {
                            WriteParameters(command, request.ServerId, e.EntityId, e.ExpectedVersion, e.FormatVersion, e.Payload);
                            Add(command, "kind", DbType.String, e.Kind); Add(command, "dead", DbType.Boolean, e.Tombstone);
                            Add(command, "expires", DbType.DateTimeOffset, e.ExpiresAt.HasValue ? (object)e.ExpiresAt.Value : DBNull.Value);
                            if (await command.ExecuteNonQueryAsync(token).ConfigureAwait(false) != 1) throw new DBConcurrencyException("Версия или вид сущности изменились; вся транзакция отменена.");
                        }
                    }
                    if (request.OptionalResourceMutation != null)
                    {
                        var mutation = request.OptionalResourceMutation;
                        if (mutation.Kind == WorldResourceMutationKind.Claim || mutation.Kind == WorldResourceMutationKind.ConsumeAndReform)
                        {
                            var actor = request.Characters.Single(c => c.CharacterId == request.ActorCharacterId);
                            var resourceRequest = new CharacterCommit(request.ServerId, actor.CharacterId, request.OperationId,
                                actor.ExpectedVersion, actor.FormatVersion, actor.State, request.Result, mutation);
                            await MutateResourceAsync(connection, tx, resourceRequest, token).ConfigureAwait(false);
                        }
                        else await TransferResourceAsync(connection, tx, request.ServerId, mutation, request.OperationId, token).ConfigureAwait(false);
                    }
                    using (var command = Command(connection, tx, "INSERT INTO devgame_world.operations(server_id,operation_id,fingerprint,character_id,version,result,world_receipt) VALUES(@server,@op,@hash,@actor,@version,@result,@receipt)"))
                    {
                        Add(command, "server", DbType.Guid, request.ServerId); Add(command, "op", DbType.Guid, request.OperationId);
                        Add(command, "hash", DbType.Binary, fingerprint); Add(command, "actor", DbType.Guid, request.ActorCharacterId);
                        Add(command, "version", DbType.Int64, request.Characters.Single(c => c.CharacterId == request.ActorCharacterId).ExpectedVersion + 1);
                        Add(command, "result", DbType.Binary, request.Result); Add(command, "receipt", DbType.Binary, receipt);
                        await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
                    }
                    tx.Commit();
                    return DecodeReceipt(request.ActorCharacterId, receipt, request.Result, false);
                }
            }
        }
        public async Task<WorldTransactionResult> LoadWorldOperationAsync(Guid serverId, Guid operationId, CancellationToken token)
        {
            using (var connection = connections())
            {
                await connection.OpenAsync(token).ConfigureAwait(false);
                using (var command = Command(connection, null, "SELECT character_id,result,world_receipt FROM devgame_world.operations WHERE server_id=@server AND operation_id=@op"))
                {
                    Add(command, "server", DbType.Guid, serverId); Add(command, "op", DbType.Guid, operationId);
                    using (var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false))
                    {
                        if (!await reader.ReadAsync(token).ConfigureAwait(false)) return null;
                        if (reader.IsDBNull(2)) throw new InvalidOperationException("operation_id принадлежит прежнему одиночному commit.");
                        return DecodeReceipt(reader.GetGuid(0), (byte[])reader.GetValue(2), (byte[])reader.GetValue(1), true);
                    }
                }
            }
        }
        public async Task<WorldEntityRecord> ReadEntityAsync(Guid serverId, Guid entityId, CancellationToken token)
        {
            var page = await ReadEntitiesAsync(serverId, entityId, null, 1, token).ConfigureAwait(false);
            return page.Count == 0 ? null : page[0];
        }
        // Expiry и tombstone возвращаются как есть: домен обрабатывает истечение до admission.
        public Task<IReadOnlyList<WorldEntityRecord>> ReadEntitiesPageAsync(Guid serverId, Guid? afterEntityId, int limit, CancellationToken token)
            => ReadEntitiesAsync(serverId, null, afterEntityId, limit, token);
        public Task<IReadOnlyList<WorldEntityRecord>> ReadEntitiesPageByKindAsync(Guid serverId, IReadOnlyList<string> kinds, Guid? afterEntityId, int limit, CancellationToken token)
        {
            if (kinds == null || kinds.Count < 1 || kinds.Count > 32 || kinds.Any(k => string.IsNullOrEmpty(k) || k.Length > 64 || k.Any(c => c < 33 || c > 126)))
                throw new ArgumentException("Нужен ограниченный набор типов сущностей.", nameof(kinds));
            return ReadEntitiesAsync(serverId, null, afterEntityId, limit, token, kinds.ToArray());
        }
        private async Task<IReadOnlyList<WorldEntityRecord>> ReadEntitiesAsync(Guid serverId, Guid? exact, Guid? after, int limit, CancellationToken token, IReadOnlyList<string> kinds = null)
        {
            if (serverId == Guid.Empty || exact == Guid.Empty) throw new ArgumentException("Требуется постоянный ID.");
            if (limit < 1 || limit > 256) throw new ArgumentOutOfRangeException(nameof(limit));
            var result = new List<WorldEntityRecord>();
            using (var connection = connections())
            {
                await connection.OpenAsync(token).ConfigureAwait(false);
                string sql = "SELECT entity_id,kind,version,format_version,payload,tombstone,expires_at FROM devgame_world.entities WHERE server_id=@server";
                if (exact.HasValue) sql += " AND entity_id=@exact";
                if (after.HasValue) sql += " AND entity_id>@after";
                if (kinds != null) sql += " AND kind IN (" + string.Join(",", Enumerable.Range(0, kinds.Count).Select(i => "@kind" + i)) + ")";
                using (var command = Command(connection, null, sql + " ORDER BY entity_id LIMIT @limit"))
                {
                    Add(command, "server", DbType.Guid, serverId); Add(command, "limit", DbType.Int32, limit);
                    if (exact.HasValue) Add(command, "exact", DbType.Guid, exact.Value);
                    if (after.HasValue) Add(command, "after", DbType.Guid, after.Value);
                    if (kinds != null) for (int i = 0; i < kinds.Count; i++) Add(command, "kind" + i, DbType.String, kinds[i]);
                    using (var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false))
                        while (await reader.ReadAsync(token).ConfigureAwait(false))
                            result.Add(new WorldEntityRecord(reader.GetGuid(0), reader.GetString(1), reader.GetInt64(2), reader.GetInt32(3), (byte[])reader.GetValue(4), reader.GetBoolean(5),
                                reader.IsDBNull(6) ? (DateTimeOffset?)null : new DateTimeOffset(DateTime.SpecifyKind(reader.GetDateTime(6), DateTimeKind.Utc))));
                }
            }
            return result.AsReadOnly();
        }
        private static async Task TransferResourceAsync(DbConnection connection, DbTransaction tx, Guid serverId,
            WorldResourceMutation resource, Guid operationId, CancellationToken token)
        {
            // Текущая строка одновременно является исторической записью поколения: owner один.
            bool retire = resource.Kind == WorldResourceMutationKind.RetireOwned;
            string update = retire
                ? "UPDATE devgame_world.resource_generations SET state='consumed',prepared_event_id=@event,consumed_operation_id=@operation"
                : "UPDATE devgame_world.resource_generations SET owner_character_id=@newowner";
            using (var command = Command(connection, tx, update + " WHERE server_id=@server AND resource_key=@key AND generation=@generation AND item_id=@item AND is_current AND state='owned' AND owner_character_id=@oldowner"))
            {
                Add(command, "server", DbType.Guid, serverId); Add(command, "key", DbType.String, resource.Key);
                Add(command, "generation", DbType.Int64, resource.ExpectedGeneration); Add(command, "item", DbType.Guid, resource.ExpectedItemId);
                Add(command, "oldowner", DbType.Guid, resource.ExpectedOwnerCharacterId);
                if (retire) { Add(command, "event", DbType.Guid, resource.PreparedEventId); Add(command, "operation", DbType.Guid, operationId); }
                else Add(command, "newowner", DbType.Guid, resource.NewOwnerCharacterId);
                if (await command.ExecuteNonQueryAsync(token).ConfigureAwait(false) != 1)
                    throw new DBConcurrencyException("WORLD_RESOURCE_TRANSFER_CONFLICT");
            }
        }
        private static void WriteParameters(DbCommand command, Guid server, Guid id, long expected, int format, byte[] payload)
        {
            Add(command, "server", DbType.Guid, server); Add(command, "id", DbType.Guid, id);
            Add(command, "next", DbType.Int64, expected + 1); Add(command, "expected", DbType.Int64, expected);
            Add(command, "format", DbType.Int32, format); Add(command, "payload", DbType.Binary, payload);
        }
        private static void WriteBytes(BinaryWriter writer, byte[] bytes) { writer.Write(bytes.Length); writer.Write(bytes); }
        private static byte[] EncodeReceipt(WorldTransaction request)
        {
            using (var stream = new MemoryStream()) using (var writer = new BinaryWriter(stream))
            {
                writer.Write(1); writer.Write(request.Characters.Count);
                foreach (var c in request.Characters) { writer.Write(c.CharacterId.ToByteArray()); writer.Write(c.ExpectedVersion + 1); }
                writer.Write(request.Entities.Count);
                foreach (var e in request.Entities) { writer.Write(e.EntityId.ToByteArray()); writer.Write(e.ExpectedVersion + 1); }
                writer.Flush(); return stream.ToArray();
            }
        }
        private static WorldTransactionResult DecodeReceipt(Guid actor, byte[] receipt, byte[] result, bool replayed)
        {
            using (var stream = new MemoryStream(receipt, false)) using (var reader = new BinaryReader(stream))
            {
                if (reader.ReadInt32() != 1) throw new InvalidDataException("Неизвестный формат receipt.");
                var characters = ReadVersions(reader, 1, WorldTransaction.MaximumCharacters); var entities = ReadVersions(reader, 0, WorldTransaction.MaximumEntities);
                if (stream.Position != stream.Length || !characters.Any(c => c.Id == actor)) throw new InvalidDataException("Повреждён receipt.");
                return new WorldTransactionResult(actor, characters, entities, result, replayed);
            }
        }
        private static CommittedWorldVersion[] ReadVersions(BinaryReader reader, int minimum, int maximum)
        {
            int count = reader.ReadInt32(); if (count < minimum || count > maximum) throw new InvalidDataException("Повреждён receipt.");
            var versions = new CommittedWorldVersion[count];
            for (int i = 0; i < count; i++) versions[i] = new CommittedWorldVersion(new Guid(reader.ReadBytes(16)), reader.ReadInt64());
            return versions;
        }
    }
}
