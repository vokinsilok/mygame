using System; namespace DevGame.S1 { public static class S4WorldBootstrap {
        public static string Space(Guid room) => room == Guid.Empty ? S4InterestIndex.Surface : "bunker:" + room.ToString("N");
        public static bool TryRoom(string space, out Guid room)
        { room = Guid.Empty; return space != null && space.StartsWith("bunker:", StringComparison.Ordinal) && Guid.TryParseExact(space.Substring(7), "N", out room) && room != Guid.Empty; }
} }
