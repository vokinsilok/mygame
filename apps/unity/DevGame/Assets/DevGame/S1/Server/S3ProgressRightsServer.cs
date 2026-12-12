using System;
using System.Linq;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        // До PrepareS3History в том же WorldTransaction. Берём только новые immutable права,
        // никогда не пересчитываем старые завершения по нынешнему каталогу заданий.
        void ApplyS3CompletionSpawnRights(S3Work work)
        {
            if(work==null||work.Realm==null||work.Operation==Guid.Empty||work.Now<=0||s3Realm==null)
                throw new InvalidOperationException("S3_QUEST_SPAWN_INPUT");
            var oldRights=s3Realm.Progress.RewardRights.Select(r=>r.Id).ToHashSet();
            foreach(var right in work.Realm.Progress.RewardRights.Where(r=>!oldRights.Contains(r.Id)).OrderBy(r=>r.Id)){
                var grants=right.Reward.Access.Where(g=>S3ProgressRules.TryReadSpawnGrant(g,out _,out _,out _)).ToArray();
                if(grants.Length==0)continue;
                var run=work.Realm.Progress.Runs.SingleOrDefault(r=>r.Id==right.RunId);
                var before=s3Realm.Progress.Runs.SingleOrDefault(r=>r.Id==right.RunId);
                if(run==null||run.Status!=S3QuestStatus.Completed||run.CompletedUnix!=work.Now||right.CreatedUnix!=run.CompletedUnix||
                    before==null||before.Status!=S3QuestStatus.Active||
                    right.Id!=S1InventoryCatalog.DeterministicId(run.Id,"reward:"+right.CharacterId.ToString("N"))||
                    !run.RewardRightIds.Contains(right.Id)||!work.Characters.ContainsKey(right.CharacterId))
                    throw new InvalidOperationException("S3_QUEST_SPAWN_COMPLETION_REQUIRED");
                if(!work.Realm.Progress.Characters.TryGetValue(right.CharacterId,out var progress))
                    throw new InvalidOperationException("S3_QUEST_SPAWN_PROGRESS_REQUIRED");
                // CAS нужен и для награды без money/XP: получатель должен входить в этот commit.
                work.RequiredCharacterWrites.Add(right.CharacterId);
                foreach(var grant in grants){
                    S3ProgressRules.TryReadSpawnGrant(grant,out var group,out var kind,out var definitionId);
                    long end=group?0:checked(right.CreatedUnix+grant.DurationSeconds);
                    if(!progress.Access.Any(a=>a.SourceRunId==run.Id&&a.Key==grant.Key&&a.Condition==grant.Condition&&
                        a.GrantedUnix==right.CreatedUnix&&a.ExpiresUnix==end))
                        throw new InvalidOperationException("S3_QUEST_SPAWN_ACCESS_SNAPSHOT_REQUIRED");
                    Guid actor=group?work.Actor:right.CharacterId;
                    if(!work.Characters.TryGetValue(actor,out var character))throw new InvalidOperationException("S3_QUEST_SPAWN_ACTOR_REQUIRED");
                    var settings=SpawnSettings(work.Realm,actor,work.Characters);
                    if(kind==S3SpawnKind.Point){
                        var point=settings.Points.SingleOrDefault(p=>p.Id==definitionId);
                        // Lease/territory имеют собственный источник и не становятся вечной quest-наградой.
                        if(point==null||point.Base||point.BunkerId!=Guid.Empty||point.TerritoryId!=Guid.Empty)
                            throw new InvalidOperationException("S3_QUEST_SPAWN_PREPARED_POINT_REQUIRED");
                    }else if(!settings.Kits.Any(k=>k.Id==definitionId&&!k.Base))
                        throw new InvalidOperationException("S3_QUEST_SPAWN_PREPARED_KIT_REQUIRED");
                    var access=SpawnAccess(work.Realm,actor,character);access.CanGrantRights=true;
                    S3SpawnRight issued;
                    if(group){
                        if(run.Definition.Scope!=S3QuestScope.Group||run.GroupId==Guid.Empty)
                            throw new InvalidOperationException("S3_QUEST_SPAWN_GROUP_REQUIRED");
                        issued=S3SpawnRules.GrantGroupPoint(work.Realm.Spawn,work.Realm.Society,actor,run.GroupId,work.Operation,
                            work.Now,definitionId,run.Id,S3SpawnSource.GroupQuest,access,settings);
                    }else issued=S3SpawnRules.GrantReward(work.Realm.Spawn,right.CharacterId,work.Operation,work.Now,right.CreatedUnix,
                        run.Id,kind,definitionId,grant.DurationSeconds,access,settings);
                    if(issued.SourceId!=run.Id||issued.Source!=(group?S3SpawnSource.GroupQuest:S3SpawnSource.Reward)||
                        issued.Kind!=kind||issued.DefinitionId!=definitionId||issued.GroupId!=(group?run.GroupId:Guid.Empty)||
                        issued.CharacterId!=(group?Guid.Empty:right.CharacterId)||issued.GrantedUnixSeconds!=right.CreatedUnix||
                        issued.ExpiresUnixSeconds!=end||issued.Revoked)
                        throw new InvalidOperationException("S3_QUEST_SPAWN_IMMUTABLE_RIGHT_CHANGED");
                }
            }
        }
    }
}
