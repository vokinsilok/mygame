using System;

namespace DevGame.World.Server
{
    public sealed class WorldIdentityWrite
    {
        public Guid CharacterId { get; }
        public string Callsign { get; }
        public string NormalizedName { get; }
        public string PublicId { get; }
        public WorldIdentityWrite(Guid characterId, string callsign, string publicId)
        {
            if (characterId == Guid.Empty) throw new ArgumentException("Требуется character ID.");
            string display = callsign?.Trim();
            string canonical = display?.ToUpperInvariant();
            if (canonical == null || canonical.Length < 3 || canonical.Length > 24) throw new ArgumentException("Позывной должен содержать 3..24 символа.");
            foreach (char c in canonical)
                if (!((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || (c >= 'А' && c <= 'Я') || c == 'Ё' || c == ' ' || c == '-' || c == '_'))
                    throw new ArgumentException("Позывной содержит недопустимый символ.");
            ValidatePublicId(publicId);
            CharacterId = characterId; Callsign = display; NormalizedName = canonical; PublicId = publicId;
        }
        internal static void ValidatePublicId(string value)
        {
            if (value == null || value.Length != 35 || !value.StartsWith("DG-", StringComparison.Ordinal)) throw new ArgumentException("Некорректный public ID.");
            for (int i = 3; i < value.Length; i++)
                if (!((value[i] >= '0' && value[i] <= '9') || (value[i] >= 'a' && value[i] <= 'f'))) throw new ArgumentException("Некорректный public ID.");
        }
    }
    public sealed class WorldIdentityRecord
    {
        public Guid CharacterId { get; }
        public string Callsign { get; }
        public string PublicId { get; }
        internal WorldIdentityRecord(Guid characterId, string callsign, string publicId)
        { CharacterId = characterId; Callsign = callsign; PublicId = publicId; }
    }
}
