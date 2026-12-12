using System;
using System.Security.Cryptography;
using System.Text;

namespace DevGame.Compatibility;

// Общие закреплённые идентификаторы для каталога и доставки. Граница счётчика — не доказательство нагрузки.
internal sealed record GameplayProfile(string Id, string Revision, string DisplayName, int NetworkProtocol, int MaximumReportedCapacity)
{
    internal string Sha256 => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Revision)));
}

internal static class GameplayProfileCompatibility
{
    internal const string Protocol = "s1-v1";
    internal static GameplayProfile? Find(string? revision) => revision switch
    {
        "s3.0.0-dev" => new("s3", "s3.0.0-dev", "S3 — Зона", 204, 50),
        "s4.0.0-dev" => new("s4", "s4.0.0-dev", "Зона — большой мир", 205, 500),
        "s5.0.0-dev" => new("s5", "s5.0.0-dev", "Зона", 208, 1000),
        _ => null
    };
    internal static bool Matches(string? protocol, string? id, string? revision, string? sha256)
    {
        var profile = Find(revision);
        return protocol == Protocol && profile is not null && id == profile.Id && sha256 == profile.Sha256;
    }
}
