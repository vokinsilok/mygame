using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace DevGame.World.Server
{
    // Factory возвращает новое закрытое подключение PostgreSQL; строка подключения остаётся у dedicated.
    public sealed partial class PostgreSqlCharacterStore
    {
        private readonly Func<DbConnection> connections;
        public PostgreSqlCharacterStore(Func<DbConnection> connections)
        { this.connections = connections ?? throw new ArgumentNullException(nameof(connections)); }

        public async Task<CharacterSnapshot> LoadAsync(Guid serverId, Guid characterId, CancellationToken token)
        {
            using (var connection = connections())
            {
                await connection.OpenAsync(token).ConfigureAwait(false);
                using (var command = Command(connection, null,
                    "SELECT version, format_version, state FROM devgame_world.characters WHERE server_id=@server AND character_id=@character"))
                {
                    Add(command, "server", DbType.Guid, serverId);
                    Add(command, "character", DbType.Guid, characterId);
                    using (var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false))
                        return await reader.ReadAsync(token).ConfigureAwait(false)
                            ? new CharacterSnapshot(reader.GetInt64(0), reader.GetInt32(1), (byte[])reader.GetValue(2)) : null;
                }
            }
        }

        // Только bootstrap/invariant check при закрытом admission. Порядок UUID задаёт PostgreSQL.
        public async Task<IReadOnlyList<WorldCharacterRecord>> ReadCharactersPageAsync(Guid serverId,
            Guid? afterCharacterId, int limit, CancellationToken token)
        {
            if (serverId == Guid.Empty) throw new ArgumentException("Требуется server_id.", nameof(serverId));
            if (limit < 1 || limit > 256) throw new ArgumentOutOfRangeException(nameof(limit));
            var page = new List<WorldCharacterRecord>(limit);
            using (var connection = connections())
            {
                await connection.OpenAsync(token).ConfigureAwait(false);
                string sql = "SELECT character_id,version,format_version,state FROM devgame_world.characters WHERE server_id=@server";
                if (afterCharacterId.HasValue) sql += " AND character_id>@after";
                sql += " ORDER BY character_id LIMIT @limit";
                using (var command = Command(connection, null, sql))
                {
                    Add(command, "server", DbType.Guid, serverId);
                    if (afterCharacterId.HasValue) Add(command, "after", DbType.Guid, afterCharacterId.Value);
                    Add(command, "limit", DbType.Int32, limit);
                    using (var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false))
                    {
                        while (await reader.ReadAsync(token).ConfigureAwait(false))
                            page.Add(new WorldCharacterRecord(reader.GetGuid(0),
                                new CharacterSnapshot(reader.GetInt64(1), reader.GetInt32(2), (byte[])reader.GetValue(3))));
                    }
                }
            }
            return page.AsReadOnly();
        }

        // До вычисления нового transition: вызывающий проверяет CharacterId и исходный intent в Result.
        // Между этим чтением и Commit возможна гонка; durable Commit по-прежнему обязателен.
        public async Task<PersistedOperation> LoadOperationAsync(Guid serverId, Guid operationId, CancellationToken token)
        {
            using (var connection = connections())
            {
                await connection.OpenAsync(token).ConfigureAwait(false);
                using (var command = Command(connection, null,
                    "SELECT character_id, version, result FROM devgame_world.operations WHERE server_id=@server AND operation_id=@operation"))
                {
                    Add(command, "server", DbType.Guid, serverId);
                    Add(command, "operation", DbType.Guid, operationId);
                    using (var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false))
                        return await reader.ReadAsync(token).ConfigureAwait(false)
                            ? new PersistedOperation(reader.GetGuid(0), reader.GetInt64(1), (byte[])reader.GetValue(2)) : null;
                }
            }
        }

        public async Task<CommitResult> CommitAsync(CharacterCommit request, CancellationToken token)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            var state = request.State;
            var result = request.Result;
            byte[] fingerprint;
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(request.ServerId.ToByteArray()); writer.Write(request.CharacterId.ToByteArray());
                writer.Write(request.ExpectedVersion); writer.Write(request.FormatVersion);
                writer.Write(state.Length); writer.Write(state); writer.Write(result.Length); writer.Write(result);
                // Нулевая mutation не меняет старый fingerprint, сохраняя replay прежних операций.
                if (request.OptionalResourceMutation != null)
                {
                    var mutation = request.OptionalResourceMutation;
                    writer.Write("devgame-world-resource-v1"); writer.Write((int)mutation.Kind); writer.Write(mutation.Key);
                    writer.Write(mutation.ExpectedGeneration); writer.Write(mutation.ExpectedItemId.ToByteArray());
                    writer.Write(mutation.PreparedEventId.ToByteArray()); writer.Write(mutation.NewItemId.ToByteArray());
                }
                writer.Flush();
                using (var hash = SHA256.Create()) fingerprint = hash.ComputeHash(stream.ToArray());
            }
            using (var connection = connections())
            {
                await connection.OpenAsync(token).ConfigureAwait(false);
                using (var transaction = connection.BeginTransaction(IsolationLevel.ReadCommitted))
                {
                    using (var durability = Command(connection, transaction, "SET LOCAL synchronous_commit = on"))
                        await durability.ExecuteNonQueryAsync(token).ConfigureAwait(false);
                    // Сериализация повторов одного operation ID до чтения журнала; коллизия hash лишь задерживает.
                    using (var command = Command(connection, transaction,
                        "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))"))
                    {
                        Add(command, "key", DbType.String, request.ServerId.ToString("N") + request.OperationId.ToString("N"));
                        await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
                    }
                    using (var command = Command(connection, transaction,
                        "SELECT fingerprint, version, result FROM devgame_world.operations WHERE server_id=@server AND operation_id=@operation"))
                    {
                        Identity(command, request);
                        using (var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false))
                        {
                            if (await reader.ReadAsync(token).ConfigureAwait(false))
                            {
                                var savedHash = (byte[])reader.GetValue(0);
                                if (!Equal(savedHash, fingerprint)) throw new InvalidOperationException("operation_id уже использован с другими данными.");
                                return new CommitResult(reader.GetInt64(1), (byte[])reader.GetValue(2), true);
                            }
                        }
                    }
                    var version = request.ExpectedVersion + 1;
                    string sql = request.ExpectedVersion == 0
                        ? "INSERT INTO devgame_world.characters(server_id,character_id,version,format_version,state) VALUES(@server,@character,@next,@format,@state) ON CONFLICT DO NOTHING"
                        : "UPDATE devgame_world.characters SET version=@next,format_version=@format,state=@state WHERE server_id=@server AND character_id=@character AND version=@expected";
                    using (var command = Command(connection, transaction, sql))
                    {
                        Add(command, "server", DbType.Guid, request.ServerId);
                        Add(command, "character", DbType.Guid, request.CharacterId);
                        Add(command, "next", DbType.Int64, version);
                        Add(command, "format", DbType.Int32, request.FormatVersion);
                        Add(command, "state", DbType.Binary, state);
                        if (request.ExpectedVersion != 0) Add(command, "expected", DbType.Int64, request.ExpectedVersion);
                        if (await command.ExecuteNonQueryAsync(token).ConfigureAwait(false) != 1)
                            throw new DBConcurrencyException("Версия персонажа изменилась; операция не сохранена.");
                    }
                    if (request.OptionalResourceMutation != null)
                        await MutateResourceAsync(connection, transaction, request, token).ConfigureAwait(false);
                    using (var command = Command(connection, transaction,
                        "INSERT INTO devgame_world.operations(server_id,operation_id,fingerprint,character_id,version,result) VALUES(@server,@operation,@hash,@character,@version,@result)"))
                    {
                        Identity(command, request);
                        Add(command, "hash", DbType.Binary, fingerprint);
                        Add(command, "character", DbType.Guid, request.CharacterId);
                        Add(command, "version", DbType.Int64, version);
                        Add(command, "result", DbType.Binary, result);
                        await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
                    }
                    // Любая ошибка фиксации означает неопределённый результат: повторить тот же request/operation ID.
                    transaction.Commit();
                    return new CommitResult(version, result, false);
                }
            }
        }

        private static DbCommand Command(DbConnection connection, DbTransaction transaction, string sql)
        {
            var command = connection.CreateCommand(); command.Transaction = transaction;
            command.CommandText = sql; command.CommandTimeout = 15; return command;
        }
        private static void Identity(DbCommand command, CharacterCommit request)
        { Add(command, "server", DbType.Guid, request.ServerId); Add(command, "operation", DbType.Guid, request.OperationId); }
        private static void Add(DbCommand command, string name, DbType type, object value)
        { var parameter = command.CreateParameter(); parameter.ParameterName = name; parameter.DbType = type; parameter.Value = value; command.Parameters.Add(parameter); }
        private static bool Equal(byte[] left, byte[] right)
        {
            if (left.Length != right.Length) return false;
            int difference = 0;
            for (int i = 0; i < left.Length; i++) difference |= left[i] ^ right[i];
            return difference == 0;
        }
    }
}
