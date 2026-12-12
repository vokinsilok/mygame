using System;
using System.Collections.Generic;

namespace DevGame.S1
{
    public enum S4InterestPolicy { NearbyShell, OwnerOnly, PublicWorldMetadata }

    public readonly struct S4InterestPosition
    {
        public readonly double X, Y, Z;
        public S4InterestPosition(double x, double y, double z) { X = x; Y = y; Z = z; }
    }

    public readonly struct S4InterestEntity
    {
        public readonly Guid WorldId;
        public readonly ulong ObjectId, Generation;
        public readonly string Space;
        public readonly S4InterestPosition Position;
        public readonly S4InterestPolicy Policy;
        public readonly ulong? OwnerClient;
        public readonly bool PinnedToOwner;

        public S4InterestEntity(Guid worldId, ulong objectId, ulong generation, string space,
            S4InterestPosition position, S4InterestPolicy policy, ulong? ownerClient = null, bool pinnedToOwner = false)
        {
            WorldId = worldId; ObjectId = objectId; Generation = generation; Space = space;
            Position = position; Policy = policy; OwnerClient = ownerClient; PinnedToOwner = pinnedToOwner;
        }
    }

    public readonly struct S4InterestObserver
    {
        public readonly Guid WorldId;
        public readonly ulong ClientId, Generation;
        public readonly string Space;
        public readonly S4InterestPosition Position;
        public readonly double EnterRadius, ExitRadius;

        public S4InterestObserver(Guid worldId, ulong clientId, ulong generation, string space,
            S4InterestPosition position, double enterRadius, double exitRadius)
        {
            WorldId = worldId; ClientId = clientId; Generation = generation; Space = space;
            Position = position; EnterRadius = enterRadius; ExitRadius = exitRadius;
        }
    }

    public sealed class S4InterestDelta
    {
        public readonly List<ulong> Hide = new List<ulong>();
        public readonly List<ulong> Show = new List<ulong>();
        public ulong Token { get; internal set; }
        internal void Clear() { Hide.Clear(); Show.Clear(); Token = 0; }
    }

    // Индекс принадлежит одному dedicated world и обновляется только его владельцем симуляции.
    // Он управляет присутствием сетевых объектов, а не разрешает отправку их закрытых полей.
    public sealed class S4InterestIndex
    {
        public const string Surface = "surface";
        const double CoordinateLimit = 10000000, RadiusLimit = 65536;
        readonly Guid worldId;
        readonly double cellMeters;
        readonly Func<S4InterestObserver, S4InterestEntity, bool> authorize;
        readonly Dictionary<ulong, EntityRecord> entities = new Dictionary<ulong, EntityRecord>();
        readonly Dictionary<ulong, ObserverRecord> observers = new Dictionary<ulong, ObserverRecord>();
        readonly Dictionary<Cell, HashSet<ulong>> cells = new Dictionary<Cell, HashSet<ulong>>();
        readonly Dictionary<ulong, HashSet<ulong>> ownerObjects = new Dictionary<ulong, HashSet<ulong>>();
        readonly HashSet<ulong> publicMetadata = new HashSet<ulong>();
        ulong sourceRevision, nextToken;

        sealed class EntityRecord
        {
            public S4InterestEntity Value;
            public Cell Cell;
        }

        sealed class ObserverRecord
        {
            public S4InterestObserver Value;
            public Dictionary<ulong, ulong> Visible = new Dictionary<ulong, ulong>();
            public Dictionary<ulong, ulong> Planned = new Dictionary<ulong, ulong>();
            public readonly HashSet<ulong> Candidates = new HashSet<ulong>();
            public ulong PlanToken, PlanRevision, VisibleGeneration;
        }

        readonly struct Cell : IEquatable<Cell>
        {
            public readonly string Space;
            public readonly int X, Y, Z;
            public Cell(string space, int x, int y, int z) { Space = space; X = x; Y = y; Z = z; }
            public bool Equals(Cell other) => X == other.X && Y == other.Y && Z == other.Z &&
                string.Equals(Space, other.Space, StringComparison.Ordinal);
            public override bool Equals(object obj) => obj is Cell other && Equals(other);
            public override int GetHashCode()
            {
                unchecked { return (((StringComparer.Ordinal.GetHashCode(Space) * 397) ^ X) * 397 ^ Y) * 397 ^ Z; }
            }
        }

        public S4InterestIndex(Guid worldId, Func<S4InterestObserver, S4InterestEntity, bool> authorize,
            double cellMeters = 64)
        {
            if (worldId == Guid.Empty) throw new ArgumentException("S4_INTEREST_WORLD", nameof(worldId));
            if (!Finite(cellMeters) || cellMeters < 1 || cellMeters > 4096)
                throw new ArgumentOutOfRangeException(nameof(cellMeters));
            this.worldId = worldId; this.authorize = authorize ?? throw new ArgumentNullException(nameof(authorize));
            this.cellMeters = cellMeters;
        }

        public int EntityCount => entities.Count;
        public int ObserverCount => observers.Count;
        public int OccupiedCellCount => cells.Count;

        public bool UpsertEntity(S4InterestEntity value)
        {
            Validate(value.WorldId, value.Space, value.Position, value.Generation);
            if (value.Policy != S4InterestPolicy.NearbyShell && value.Policy != S4InterestPolicy.OwnerOnly &&
                value.Policy != S4InterestPolicy.PublicWorldMetadata) throw new ArgumentException("S4_INTEREST_POLICY");
            if ((value.PinnedToOwner || value.Policy == S4InterestPolicy.OwnerOnly) && !value.OwnerClient.HasValue)
                throw new ArgumentException("S4_INTEREST_OWNER_REQUIRED");
            Cell cell = At(value.Space, value.Position);
            if (entities.TryGetValue(value.ObjectId, out var record))
            {
                if (value.Generation < record.Value.Generation) return false;
                var previous = record.Value;
                if (SameEntity(previous, value)) return true;
                bool movedCell = !record.Cell.Equals(cell);
                bool changedSpecial = previous.Policy != value.Policy || previous.OwnerClient != value.OwnerClient ||
                    previous.PinnedToOwner != value.PinnedToOwner;
                if (movedCell) RemoveCell(record);
                if (changedSpecial) RemoveSpecial(record);
                record.Value = value; record.Cell = cell;
                if (movedCell) AddCell(record);
                if (changedSpecial) AddSpecial(record);
            }
            else
            {
                record = new EntityRecord { Value = value, Cell = cell };
                entities.Add(value.ObjectId, record); AddCell(record); AddSpecial(record);
            }
            Changed(); return true;
        }

        public bool RemoveEntity(ulong objectId, ulong generation)
        {
            if (!entities.TryGetValue(objectId, out var record) || record.Value.Generation != generation) return false;
            RemoveCell(record); RemoveSpecial(record); entities.Remove(objectId); Changed(); return true;
        }

        public bool UpsertObserver(S4InterestObserver value)
        {
            Validate(value.WorldId, value.Space, value.Position, value.Generation);
            if (!Finite(value.EnterRadius) || !Finite(value.ExitRadius) || value.EnterRadius < 0 ||
                value.ExitRadius < value.EnterRadius || value.ExitRadius > RadiusLimit)
                throw new ArgumentException("S4_INTEREST_RADIUS");
            if (observers.TryGetValue(value.ClientId, out var record))
            {
                if (value.Generation < record.Value.Generation) return false;
            }
            else { record = new ObserverRecord(); observers.Add(value.ClientId, record); }
            record.Value = value; record.PlanToken = 0; Changed(); return true;
        }

        public bool RemoveObserver(ulong clientId, ulong generation)
        {
            if (!observers.TryGetValue(clientId, out var observer) || observer.Value.Generation != generation) return false;
            observers.Remove(clientId); Changed(); return true;
        }

        // Вызывать в том же серверном событии, где сменились права/членство/допуск.
        public void AuthorizationChanged() => Changed();

        public bool CanObserveNow(ulong clientId, ulong objectId)
        {
            if (!observers.TryGetValue(clientId, out var observer) || !entities.TryGetValue(objectId, out var entity)) return false;
            bool retained = observer.VisibleGeneration == observer.Value.Generation &&
                observer.Visible.TryGetValue(objectId, out var generation) && generation == entity.Value.Generation;
            return Allowed(observer.Value, entity.Value, retained);
        }

        public bool BuildDelta(ulong clientId, S4InterestDelta delta)
        {
            if (delta == null) throw new ArgumentNullException(nameof(delta));
            delta.Clear();
            if (!observers.TryGetValue(clientId, out var observer)) return false;
            observer.PlanToken = 0; observer.Planned.Clear(); observer.Candidates.Clear();
            GatherNearby(observer.Value, observer.Candidates);
            foreach (ulong id in publicMetadata) observer.Candidates.Add(id);
            if (ownerObjects.TryGetValue(clientId, out var own)) foreach (ulong id in own) observer.Candidates.Add(id);
            foreach (ulong id in observer.Candidates)
            {
                if (!entities.TryGetValue(id, out var record)) continue;
                bool retained = observer.VisibleGeneration == observer.Value.Generation &&
                    observer.Visible.TryGetValue(id, out var generation) && generation == record.Value.Generation;
                if (Allowed(observer.Value, record.Value, retained)) observer.Planned.Add(id, record.Value.Generation);
            }
            bool newObserverGeneration = observer.VisibleGeneration != observer.Value.Generation;
            foreach (var old in observer.Visible)
                if (newObserverGeneration || !observer.Planned.TryGetValue(old.Key, out var generation) || generation != old.Value) delta.Hide.Add(old.Key);
            foreach (var next in observer.Planned)
                if (newObserverGeneration || !observer.Visible.TryGetValue(next.Key, out var generation) || generation != next.Value) delta.Show.Add(next.Key);
            delta.Hide.Sort(); delta.Show.Sort();
            observer.PlanRevision = sourceRevision;
            observer.PlanToken = NextToken(); delta.Token = observer.PlanToken;
            return true;
        }

        // После успешных NetworkHide/Show; при исключении адаптер не коммитит план и восстанавливает соединение.
        public void CommitDelta(ulong clientId, ulong generation, ulong token)
        {
            if (!observers.TryGetValue(clientId, out var observer) || observer.Value.Generation != generation ||
                token == 0 || observer.PlanToken != token || observer.PlanRevision != sourceRevision)
                throw new InvalidOperationException("S4_INTEREST_STALE_PLAN");
            var previous = observer.Visible; observer.Visible = observer.Planned; observer.Planned = previous;
            observer.Planned.Clear(); observer.PlanToken = 0; observer.VisibleGeneration = generation;
        }

        public void CancelDelta(ulong clientId)
        {
            if (!observers.TryGetValue(clientId, out var observer)) return;
            observer.PlanToken = 0; observer.Planned.Clear();
        }

        bool Allowed(S4InterestObserver observer, S4InterestEntity entity, bool retained)
        {
            bool owned = entity.OwnerClient.HasValue && entity.OwnerClient.Value == observer.ClientId;
            bool eligible;
            if (entity.Policy == S4InterestPolicy.OwnerOnly) eligible = owned;
            else if (entity.Policy == S4InterestPolicy.PublicWorldMetadata || (owned && entity.PinnedToOwner)) eligible = true;
            else
            {
                if (!string.Equals(observer.Space, entity.Space, StringComparison.Ordinal)) return false;
                double dx = entity.Position.X - observer.Position.X, dy = entity.Position.Y - observer.Position.Y,
                    dz = entity.Position.Z - observer.Position.Z;
                double radius = retained ? observer.ExitRadius : observer.EnterRadius;
                eligible = dx * dx + dy * dy + dz * dz <= radius * radius;
            }
            return eligible && authorize(observer, entity);
        }

        void GatherNearby(S4InterestObserver observer, HashSet<ulong> result)
        {
            double r = observer.ExitRadius;
            Cell min = At(observer.Space, new S4InterestPosition(observer.Position.X - r, observer.Position.Y - r, observer.Position.Z - r));
            Cell max = At(observer.Space, new S4InterestPosition(observer.Position.X + r, observer.Position.Y + r, observer.Position.Z + r));
            double volume = ((double)max.X - min.X + 1) * ((double)max.Y - min.Y + 1) * ((double)max.Z - min.Z + 1);
            // Для редкой большой дальности дешевле прочитать занятые ячейки, чем обходить пустую карту.
            if (volume > cells.Count)
            {
                foreach (var pair in cells)
                {
                    Cell key = pair.Key;
                    if (!string.Equals(key.Space, observer.Space, StringComparison.Ordinal) || key.X < min.X || key.X > max.X ||
                        key.Y < min.Y || key.Y > max.Y || key.Z < min.Z || key.Z > max.Z) continue;
                    foreach (ulong id in pair.Value) result.Add(id);
                }
                return;
            }
            for (int x = min.X; x <= max.X; x++)
                for (int y = min.Y; y <= max.Y; y++)
                    for (int z = min.Z; z <= max.Z; z++)
                        if (cells.TryGetValue(new Cell(observer.Space, x, y, z), out var bucket))
                            foreach (ulong id in bucket) result.Add(id);
        }

        void AddCell(EntityRecord record)
        {
            if (!cells.TryGetValue(record.Cell, out var bucket)) { bucket = new HashSet<ulong>(); cells.Add(record.Cell, bucket); }
            bucket.Add(record.Value.ObjectId);
        }

        void AddSpecial(EntityRecord record)
        {
            if (record.Value.Policy == S4InterestPolicy.PublicWorldMetadata) publicMetadata.Add(record.Value.ObjectId);
            if (NeedsOwnerLookup(record.Value))
            {
                ulong owner = record.Value.OwnerClient.Value;
                if (!ownerObjects.TryGetValue(owner, out var own)) { own = new HashSet<ulong>(); ownerObjects.Add(owner, own); }
                own.Add(record.Value.ObjectId);
            }
        }

        void RemoveCell(EntityRecord record)
        {
            if (cells.TryGetValue(record.Cell, out var bucket))
            { bucket.Remove(record.Value.ObjectId); if (bucket.Count == 0) cells.Remove(record.Cell); }
        }

        void RemoveSpecial(EntityRecord record)
        {
            publicMetadata.Remove(record.Value.ObjectId);
            if (NeedsOwnerLookup(record.Value) && ownerObjects.TryGetValue(record.Value.OwnerClient.Value, out var own))
            { own.Remove(record.Value.ObjectId); if (own.Count == 0) ownerObjects.Remove(record.Value.OwnerClient.Value); }
        }

        static bool NeedsOwnerLookup(S4InterestEntity value) => value.OwnerClient.HasValue &&
            (value.PinnedToOwner || value.Policy == S4InterestPolicy.OwnerOnly);

        static bool SameEntity(S4InterestEntity a, S4InterestEntity b) => a.Generation == b.Generation &&
            a.Policy == b.Policy && a.OwnerClient == b.OwnerClient && a.PinnedToOwner == b.PinnedToOwner &&
            string.Equals(a.Space, b.Space, StringComparison.Ordinal) &&
            a.Position.X == b.Position.X && a.Position.Y == b.Position.Y && a.Position.Z == b.Position.Z;

        Cell At(string space, S4InterestPosition p) => new Cell(space, checked((int)Math.Floor(p.X / cellMeters)),
            checked((int)Math.Floor(p.Y / cellMeters)), checked((int)Math.Floor(p.Z / cellMeters)));

        void Validate(Guid world, string space, S4InterestPosition position, ulong generation)
        {
            if (world != worldId || generation == 0 || string.IsNullOrEmpty(space) || space.Length > 128 ||
                !Coordinate(position.X) || !Coordinate(position.Y) || !Coordinate(position.Z))
                throw new ArgumentException("S4_INTEREST_INVALID_SERVER_STATE");
        }

        void Changed() { sourceRevision = checked(sourceRevision + 1); }
        ulong NextToken() { nextToken = checked(nextToken + 1); return nextToken; }
        static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        static bool Coordinate(double value) => Finite(value) && Math.Abs(value) <= CoordinateLimit;
    }
}
