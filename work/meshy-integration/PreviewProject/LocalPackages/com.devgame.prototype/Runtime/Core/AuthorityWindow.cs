using System;

namespace DevGame.Prototype.Core
{
    public sealed class AuthorityWindow
    {
        private double deadline;
        private bool revoked;

        public AuthorityWindow(double deadline)
        {
            if (double.IsNaN(deadline) || double.IsInfinity(deadline) || deadline < 0)
                throw new ArgumentOutOfRangeException(nameof(deadline));
            this.deadline = deadline;
        }

        public double Deadline => deadline;

        public bool IsActive(double now)
        {
            if (double.IsNaN(now) || double.IsInfinity(now) || now >= deadline) revoked = true;
            return !revoked;
        }

        public bool TryExtend(double now, double renewedDeadline)
        {
            // Поздний ответ не возобновляет уже утраченные полномочия: нужен новый вход.
            if (!IsActive(now) || double.IsNaN(renewedDeadline) || double.IsInfinity(renewedDeadline) || renewedDeadline <= now)
                return false;
            deadline = Math.Max(deadline, renewedDeadline);
            return true;
        }

        public void Revoke() => revoked = true;
    }
}
