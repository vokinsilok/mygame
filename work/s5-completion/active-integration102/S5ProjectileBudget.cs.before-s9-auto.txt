using System;

namespace DevGame.S1.Server
{
    // Main-thread admission for both live rounds and Fire commits awaiting persistence.
    // This is a memory bound, not a measured throughput or T5 capacity guarantee.
    sealed class S5ProjectileBudget
    {
        public const double MinimumFireIntervalSeconds = .22;
        public const float MaximumFlightSeconds = 2;
        public const int MaximumPlayers = 1000;
        // ceil(2 / .22) live rounds, plus one pending commit, per supported player.
        public const int Capacity = MaximumPlayers * 11;

        int pending;
        public int Pending => pending;

        public Reservation TryReserve(int liveRounds)
        {
            if (liveRounds < 0 || liveRounds > Capacity || pending < 0 || pending > Capacity)
                throw new InvalidOperationException("S5_PROJECTILE_BUDGET_INVARIANT");
            if (liveRounds >= Capacity - pending) return null;
            pending++;
            return new Reservation(this);
        }

        public bool Holds(Reservation reservation) => ReferenceEquals(reservation?.Owner, this);

        public sealed class Reservation : IDisposable
        {
            internal S5ProjectileBudget Owner;
            internal Reservation(S5ProjectileBudget owner) { Owner = owner; }
            public void Dispose()
            {
                if (Owner == null) return;
                var owner = Owner;
                if (owner.pending <= 0) throw new InvalidOperationException("S5_PROJECTILE_BUDGET_INVARIANT");
                Owner = null;
                owner.pending--;
            }
        }
    }
}
