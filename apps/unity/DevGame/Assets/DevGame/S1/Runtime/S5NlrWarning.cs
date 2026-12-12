using System;
using System.IO;
using System.Linq;
using System.Text;

namespace DevGame.S1
{
    // Persisted as a bounded world entity, without changing character/corpse formats.
    public sealed class S5NlrWarning
    {
        public const int Format = 1, MaximumZoneCount = 64;
        public const long DurationMilliseconds = 10000;
        public Guid World, Character, Body, Operation;
        public long StartedUnixMilliseconds;
        public float X, Y, Z;
        public Guid[] ZoneIds = Array.Empty<Guid>();
        public long DeadlineUnixMilliseconds => checked(StartedUnixMilliseconds + DurationMilliseconds);
        public int RemainingSeconds(long now)
        {
            Validate(); if (now < 0) throw new ArgumentOutOfRangeException(nameof(now));
            long remaining = DeadlineUnixMilliseconds - now; return remaining <= 0 ? 0 : remaining >= DurationMilliseconds ? 10 : (int)((remaining + 999) / 1000);
        }
        static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        public void Validate()
        {
            if (World == Guid.Empty || Character == Guid.Empty || Body == Guid.Empty || Operation == Guid.Empty ||
                StartedUnixMilliseconds < 1 || StartedUnixMilliseconds > long.MaxValue - DurationMilliseconds ||
                !Finite(X) || !Finite(Y) || !Finite(Z) || Math.Abs(X) > 100000 || Math.Abs(Y) > 10000 || Math.Abs(Z) > 100000 ||
                ZoneIds == null || ZoneIds.Length < 1 || ZoneIds.Length > MaximumZoneCount ||
                ZoneIds.Any(id => id == Guid.Empty) || ZoneIds.Distinct().Count() != ZoneIds.Length)
                throw new InvalidDataException("S5_NLR_WARNING_INVARIANT");
        }
        public S5NlrWarning Copy() => new S5NlrWarning { World = World, Character = Character, Body = Body, Operation = Operation,
            StartedUnixMilliseconds = StartedUnixMilliseconds, X = X, Y = Y, Z = Z, ZoneIds = (Guid[])ZoneIds.Clone() };
        public byte[] Encode()
        {
            Validate(); using var s = new MemoryStream(); using var w = new BinaryWriter(s, Encoding.UTF8, true);
            w.Write(Format); foreach (var id in new[] { World, Character, Body, Operation }) w.Write(id.ToByteArray());
            w.Write(StartedUnixMilliseconds); w.Write(X); w.Write(Y); w.Write(Z); w.Write((byte)ZoneIds.Length);
            foreach (var id in ZoneIds) w.Write(id.ToByteArray()); w.Flush(); return s.ToArray();
        }
        public static S5NlrWarning Decode(byte[] payload, Guid world, Guid character)
        {
            if (payload == null || payload.Length < 105 || payload.Length > 89 + 16 * MaximumZoneCount)
                throw new InvalidDataException("S5_NLR_WARNING_LENGTH");
            try
            {
                using var s = new MemoryStream(payload, false); using var r = new BinaryReader(s);
                if (r.ReadInt32() != Format) throw new InvalidDataException("S5_NLR_WARNING_FORMAT");
                Guid Id() { var b = r.ReadBytes(16); if (b.Length != 16) throw new EndOfStreamException(); return new Guid(b); }
                var warning = new S5NlrWarning { World = Id(), Character = Id(), Body = Id(), Operation = Id(),
                    StartedUnixMilliseconds = r.ReadInt64(), X = r.ReadSingle(), Y = r.ReadSingle(), Z = r.ReadSingle() };
                int count = r.ReadByte(); if (count < 1 || count > MaximumZoneCount) throw new InvalidDataException("S5_NLR_WARNING_ZONE_COUNT");
                warning.ZoneIds = new Guid[count]; for (int i = 0; i < count; i++) warning.ZoneIds[i] = Id();
                if (s.Position != s.Length) throw new InvalidDataException("S5_NLR_WARNING_TRAILING"); warning.Validate();
                if (warning.World != world || warning.Character != character) throw new InvalidDataException("S5_NLR_WARNING_OWNER");
                return warning;
            }
            catch (EndOfStreamException e) { throw new InvalidDataException("S5_NLR_WARNING_TRUNCATED", e); }
        }
    }
    public enum S5NlrWarningAction { None, Start, Continue, Clear, Sanction }
    public readonly struct S5NlrZone
    {
        public readonly Guid Id;
        public readonly long ActiveUnixSeconds, ExpiresUnixSeconds;
        public readonly float X, Y, Z;
        public S5NlrZone(Guid id, long active, long expires, float x, float y, float z)
        { Id = id; ActiveUnixSeconds = active; ExpiresUnixSeconds = expires; X = x; Y = y; Z = z; }
    }
    public static class S5NlrWarningRules
    {
        public static Guid[] ActiveZones(long nowMilliseconds, float x, float y, float z, S5NlrZone[] zones)
        {
            if (nowMilliseconds < 0 || !Finite(x) || !Finite(y) || !Finite(z) || zones == null)
                throw new ArgumentException("S5_NLR_WARNING_INPUT");
            long now = nowMilliseconds / 1000;
            foreach (var zone in zones) if (zone.Id == Guid.Empty || zone.ActiveUnixSeconds < 0 || zone.ExpiresUnixSeconds <= zone.ActiveUnixSeconds ||
                !Finite(zone.X) || !Finite(zone.Y) || !Finite(zone.Z)) throw new InvalidDataException("S5_NLR_ZONE_INPUT");
            return zones.Where(zone => zone.ActiveUnixSeconds <= now && zone.ExpiresUnixSeconds > now &&
                Math.Pow(x - (double)zone.X, 2) + Math.Pow(y - (double)zone.Y, 2) + Math.Pow(z - (double)zone.Z, 2) < 300d * 300d)
                .Select(zone => zone.Id).Distinct().OrderBy(id => id).ToArray();
        }
        static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        public static S5NlrWarningAction Evaluate(S5NlrWarning warning, Guid world, Guid character, Guid body,
            bool alive, long nowMilliseconds, float x, float y, float z, S5NlrZone[] zones)
        {
            if (world == Guid.Empty || character == Guid.Empty || body == Guid.Empty) throw new ArgumentException("S5_NLR_WARNING_IDENTITY");
            var active = ActiveZones(nowMilliseconds, x, y, z, zones);
            if (warning != null)
            {
                warning.Validate(); if (warning.World != world || warning.Character != character) throw new InvalidDataException("S5_NLR_WARNING_OWNER");
                if (!alive || warning.Body != body || active.Length == 0) return S5NlrWarningAction.Clear;
                // Reentry/restart/overlapping-zone changes keep the original deadline.
                return nowMilliseconds >= warning.DeadlineUnixMilliseconds ? S5NlrWarningAction.Sanction : S5NlrWarningAction.Continue;
            }
            return alive && active.Length > 0 ? S5NlrWarningAction.Start : S5NlrWarningAction.None;
        }
        public static S5NlrWarning Start(Guid world, Guid character, Guid body, Guid operation,
            long nowMilliseconds, float x, float y, float z, S5NlrZone[] zones)
        {
            var warning = new S5NlrWarning { World = world, Character = character, Body = body, Operation = operation,
                StartedUnixMilliseconds = nowMilliseconds, X = x, Y = y, Z = z, ZoneIds = ActiveZones(nowMilliseconds, x, y, z, zones) };
            warning.Validate(); return warning;
        }
    }
}
