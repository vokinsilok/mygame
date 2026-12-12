using System;

namespace DevGame.Prototype.Core
{
    public readonly struct MovementIntent
    {
        public readonly uint Sequence;
        public readonly float X;
        public readonly float Z;
        public readonly float Yaw;
        public readonly bool Sprint;

        public MovementIntent(uint sequence, float x, float z, float yaw, bool sprint)
        {
            Sequence = sequence;
            X = x;
            Z = z;
            Yaw = yaw;
            Sprint = sprint;
        }
    }

    public sealed class MovementIntentGate
    {
        public const float InputLifetimeSeconds = 0.25f;
        private const double TokensPerSecond = 40;
        private const double BurstTokens = 10;
        private uint lastSequence;
        private bool hasSequence;
        private double lastReceived;
        private double lastRefill;
        private double tokens = BurstTokens;
        private MovementIntent current;

        public bool TryAccept(MovementIntent intent, double now)
        {
            // Частота ограничивает и неверные пакеты; они не продлевают действие старого ввода.
            tokens = Math.Min(BurstTokens, tokens + Math.Max(0, now - lastRefill) * TokensPerSecond);
            lastRefill = now;
            if (tokens < 1) return false;
            tokens -= 1;
            if (!Finite(intent.X) || !Finite(intent.Z) || !Finite(intent.Yaw) ||
                intent.X * intent.X + intent.Z * intent.Z > 1.001f || intent.Yaw < 0 || intent.Yaw >= 360)
                return false;
            if (hasSequence && unchecked((int)(intent.Sequence - lastSequence)) <= 0) return false;
            hasSequence = true;
            lastSequence = intent.Sequence;
            lastReceived = now;
            current = intent;
            return true;
        }

        public bool TryRead(double now, out MovementIntent intent)
        {
            intent = current;
            return hasSequence && now - lastReceived <= InputLifetimeSeconds;
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
