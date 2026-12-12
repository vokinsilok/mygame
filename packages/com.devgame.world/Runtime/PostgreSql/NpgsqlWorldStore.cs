using System;
using Npgsql;

namespace DevGame.World.Server
{
    public static class NpgsqlWorldStore
    {
        public static bool IsTransientFailure(Exception error) => error is NpgsqlException database && database.IsTransient;

        // Строку передаёт dedicated из приватного окружения; не сериализовать её в сцене/логах.
        public static PostgreSqlCharacterStore Create(string connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString)) throw new ArgumentException("Строка подключения обязательна.", nameof(connectionString));
            var settings = new NpgsqlConnectionStringBuilder(connectionString);
            if (settings.Multiplexing) throw new ArgumentException("Сохранения требуют отдельного транзакционного подключения.", nameof(connectionString));
            return new PostgreSqlCharacterStore(() => new NpgsqlConnection(settings.ConnectionString));
        }
    }
}
