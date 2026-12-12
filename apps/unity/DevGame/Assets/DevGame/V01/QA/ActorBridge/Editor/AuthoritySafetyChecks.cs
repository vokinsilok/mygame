using System;
using System.IO;
using Newtonsoft.Json.Linq;
using DevGame.V01.Admission;
namespace DevGame.V01.QA.ActorBridge.Editor
{
    public static class AuthoritySafetyChecks
    {
        public static void Run(string output)
        {
            var results=new JObject();double wall=1000,mono=10;bool proof=true;
            AuthorityClockGuard Clock()=>new AuthorityClockGuard(()=>new AuthorityClockReading(wall,mono,proof));
            void Check(string name,bool value) { results[name]=value;if(!value)throw new InvalidOperationException(name); }
            var exact=new AuthorityBudget(Clock());Check("remaining30_rejected",!exact.ObserveActive(1030));
            var near=new AuthorityBudget(Clock());Check("remaining31_budget1",near.ObserveActive(1031)&&near.Deadline==11);
            var normal=new AuthorityBudget(Clock());Check("remaining60_budget30",normal.ObserveActive(1060)&&normal.Deadline==40);
            wall=1005;mono=15;Check("same_get_no_extension",normal.ObserveActive(1060)&&normal.Deadline==40);
            wall=1030;mono=40;Check("expiry_terminal",!normal.IsCurrent()&&!normal.ObserveActive(1200));
            wall=1000;mono=10;var cap=new AuthorityBudget(Clock());Check("cap60",cap.ObserveActive(4000)&&cap.Deadline==70);
            wall=1030;mono=10;var plus=new AuthorityBudget(Clock());Check("plus30_rejected",!plus.ObserveActive(1060));
            wall=970;mono=10;var minus=new AuthorityBudget(Clock());Check("minus30_capped",minus.ObserveActive(1060)&&minus.Deadline==70);
            wall=1000;mono=10;var rollback=new AuthorityBudget(Clock());Check("rollback_initial",rollback.ObserveActive(1060));wall=999;mono=11;
            Check("rollback_rejected",!rollback.IsCurrent());wall=1002;mono=12;Check("rollback_no_revival",!rollback.ObserveActive(1100));
            wall=1000;mono=10;var untrusted=new AuthorityBudget(Clock());Check("proof_initial",untrusted.ObserveActive(1060));proof=false;
            Check("proof_loss_terminal",!untrusted.IsCurrent());proof=true;Check("proof_not_revived",!untrusted.ObserveActive(1100));
            var delayed=new AuthorityBudget(Clock());Check("callback_initial",delayed.ObserveActive(1031));wall=1002;mono=12;
            Check("late_callback_no_resume",!delayed.IsCurrent()&&!delayed.ObserveActive(1100));
            wall=1000;mono=10;var runtime=new AuthorityBudget(Clock());var actor=new AuthorityBudget(Clock());
            Check("combined_runtime_actor",runtime.ObserveActive(1060)&&actor.ObserveActive(1050)&&Math.Min(runtime.Deadline,actor.Deadline)==30);
            File.WriteAllText(Path.Combine(output,"authority-safety-checks.json"),results.ToString());
        }
    }
}
