using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        double s3NextNavigation;
        void SendS3Navigation()
        {
            double real=Time.realtimeSinceStartupAsDouble;if(real<s3NextNavigation)return;s3NextNavigation=real+1;
            long timingNavigation=S3TimingBegin();try{ExpireS3DocumentDeliveries();
            long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            foreach(var session in sessions.Values.Where(s=>s.Player!=null&&s.State!=null&&!s.Detached&&!s.Closing&&s.Authority!=null&&s.Authority.IsActive(real))){
                var group=S3SocietyRules.Membership(s3Realm.Society,session.Character);
                var map=S3ProjectMap(s3Realm,session.Character,group,now,new S3ProjectionBudget(24000));
                SendS3(session,new JObject{["type"]="navigation-update",["map"]=map,["navigation"]=S3NavigationEnvelope(session)});
            }}finally{S3TimingEnd(S3TimingPart.Navigation,timingNavigation);}
        }
        async Task CheckpointS3PlayedTime()
        {
            double sampled=Time.realtimeSinceStartupAsDouble;
            var eligible=sessions.Values.Where(s=>s.Player!=null&&s.State!=null&&!s.Detached&&!s.Closing&&!s.Busy&&!s.Freezing&&!HasQueuedCombat(s)&&s.Authority!=null&&s.Authority.IsActive(sampled)&&s.S3PlayedAnchor>0&&sampled-s.S3PlayedAnchor>=5).Take(50).ToArray();
            if(eligible.Length==0)return;
            var anchors=eligible.ToDictionary(s=>s.Character,s=>s.S3PlayedAnchor);
            Guid operation=Guid.NewGuid();S3Work work=null;
            try{
                work=await LockS3Work(eligible[0].Character,operation,new JObject{["action"]="played-time"},eligible.Select(s=>s.Character));
                var elapsed=eligible.ToDictionary(s=>s.Character,s=>(long)Math.Min(3600,Math.Floor(sampled-anchors[s.Character])));
                ApplyProgress(work,S3ProgressRules.ReportPlayedSecondsBatch(work.Realm.Progress,work.Characters,work.Actor,operation,work.Now,elapsed,ProgressAccess(work.Realm,work.Actor,work.Characters),ProgressSettings(work.Realm)));
                work.Message="Наигранное время сохранено";await CommitS3Work(work,"played-time:"+operation);
                foreach(var session in eligible)session.S3PlayedAnchor=anchors[session.Character]+Math.Min(3600,Math.Floor(sampled-anchors[session.Character]));
            }finally{UnlockS3Work(work);}
        }
    }
}
