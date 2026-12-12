using System;
namespace DevGame.V01.Admission
{
    public readonly struct AuthorityClockReading
    {
        public readonly double Wall,Monotonic;public readonly bool Trusted;
        public AuthorityClockReading(double wall,double monotonic,bool trusted) { Wall=wall;Monotonic=monotonic;Trusted=trusted; }
    }
    // Источник proof задаёт deployment. В QA он явно test-only; OS clock не меняется.
    public sealed class AuthorityClockGuard
    {
        readonly Func<AuthorityClockReading> source;bool sampled,terminal;AuthorityClockReading first,last;
        public AuthorityClockGuard(Func<AuthorityClockReading> source) { this.source=source??throw new ArgumentNullException(nameof(source)); }
        public bool TryRead(out AuthorityClockReading value)
        {
            value=source();
            if(terminal)return false;
            if(!value.Trusted||double.IsNaN(value.Wall)||double.IsInfinity(value.Wall)||double.IsNaN(value.Monotonic)||double.IsInfinity(value.Monotonic)||value.Monotonic<0)
                return Fail();
            if(sampled&&(value.Monotonic<last.Monotonic||value.Wall<last.Wall||Math.Abs((value.Wall-first.Wall)-(value.Monotonic-first.Monotonic))>.5))return Fail();
            if(!sampled) { first=value;sampled=true; }last=value;return true;
        }
        bool Fail() { terminal=true;return false; }
    }
    public sealed class AuthorityBudget
    {
        readonly AuthorityClockGuard clock;bool installed,terminal;long expires;double deadline;
        public AuthorityBudget(AuthorityClockGuard clock) { this.clock=clock??throw new ArgumentNullException(nameof(clock)); }
        public double Deadline=>deadline;
        public bool IsTerminal=>terminal;
        public bool ObserveActive(long expiresAt)
        {
            if(terminal||!clock.TryRead(out var now))return Revoke();
            if(installed&&now.Monotonic>=deadline)return Revoke();
            if(now.Wall+30>=expiresAt)return Revoke();
            if(installed&&expiresAt<expires)return false;
            if(installed&&expiresAt==expires)return true;
            double proposed=now.Monotonic+Math.Max(0,Math.Min(60,expiresAt-now.Wall-30));
            if(proposed<=now.Monotonic)return Revoke();
            expires=expiresAt;deadline=proposed;installed=true;return true;
        }
        public bool IsCurrent()
        {
            if(terminal||!installed||!clock.TryRead(out var now))return Revoke();
            if(now.Monotonic>=deadline||now.Wall+30>=expires)return Revoke();return true;
        }
        public bool Revoke() { terminal=true;return false; }
    }
}
