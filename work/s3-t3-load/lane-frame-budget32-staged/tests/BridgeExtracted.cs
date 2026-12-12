using System.Text;
public partial class GateExperiment
{
        Task<S3EventCommitResult> CommitSurvivalResult(Session s,ExpeditionState next,Guid operation,string message,S2ActionJob job,
            IEnumerable<EntityWrite> entities=null,WorldResourceMutation mutation=null,S3AuthoritativeEvent extraEvent=null)
        {
            var e=extraEvent??(job==null?null:SurvivalResultEvent(s.State,next,job));
            var chars=new Dictionary<Guid,ExpeditionState>{{s.Character,next}};
            var raw=new WorldTransaction(worldId,s.Character,operation,new[]{new CharacterWrite(s.Character,s.Version,ExpeditionState.Format,next.Encode())},entities??Array.Empty<EntityWrite>(),job==null?System.Text.Encoding.UTF8.GetBytes(message):SurvivalReceipt(job,message),mutation);
            var reservedJob=job??(extraEvent!=null?s.SurvivalJob:null);bool reserve=reservedJob!=null&&reservedJob.BunkerId!=Guid.Empty;
            // Передаём тот же Task: Accept вызывающего должен попасть до следующего LateUpdate drain.
            if(e!=null||reserve)return CommitS3EventsAsync(raw,chars,e==null?Array.Empty<S3AuthoritativeEvent>():new[]{e},
                e==null?null:new Dictionary<Guid,ExpeditionState>{{s.Character,s.State}},reserve?(Action<S3Realm>)(realm=>EditS3JobReservation(realm,reservedJob,job!=null&&e==null&&job.Operation==job.Request&&
                    (next.Craft?.Id==job.Request||job.Action==S2Action.ProfessionalRepair||job.Action==S2Action.ProcessNutrition))):null);
            return CommitDirect();
            async Task<S3EventCommitResult> CommitDirect()
            {
                var result=await CommitWorldDurableAsync(raw,lifetime.Token);
                if(result.Replayed){var saved=await store.LoadAsync(worldId,s.Character,lifetime.Token);return new S3EventCommitResult{Replayed=true,Characters=new Dictionary<Guid,ExpeditionState>{{s.Character,ExpeditionState.Decode(saved.State)}},Versions=new Dictionary<Guid,long>{{s.Character,saved.Version}}};}
                return new S3EventCommitResult{Characters=chars,Versions=result.Characters.ToDictionary(x=>x.Id,x=>x.Version)};
            }
        }

}
