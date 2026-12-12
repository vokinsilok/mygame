using DevGame.Prototype.Core;

namespace DevGame.Prototype.Gameplay
{
    public sealed class SessionSafety
    {
        public const double LeaseSafetySeconds = 20;
        public AuthorityWindow Authority { get; }
        public bool Faulted { get; private set; }
        public string FailureCode { get; private set; }

        public SessionSafety(double requestedAt) => Authority = new AuthorityWindow(requestedAt + LeaseSafetySeconds);

        public bool Check(double now)
        {
            if (!Faulted && !Authority.IsActive(now)) Fail("PROTO_LEASE_UNCERTAIN");
            return !Faulted;
        }

        public bool Renew(double now, double requestedAt)
        {
            if (!Check(now) || !Authority.TryExtend(now, requestedAt + LeaseSafetySeconds))
            { Fail("PROTO_LEASE_UNCERTAIN"); return false; }
            return true;
        }

        public bool ObserveItemFailure(long status, string code)
        {
            if (Faulted) return false;
            if (ApiResponsePolicy.IsRecoverableItemRejection(status, code)) return true;
            Fail(code ?? "PROTO_ITEM_RESPONSE_INVALID");
            return false;
        }

        public void Fail(string code)
        {
            if (!Faulted) FailureCode = code;
            Faulted = true;
            Authority.Revoke();
        }
    }
}
