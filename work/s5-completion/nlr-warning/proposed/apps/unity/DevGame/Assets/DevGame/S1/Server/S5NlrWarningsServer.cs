using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DevGame.World.Server;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        Guid NlrWarningKey(Session s) => S1InventoryCatalog.DeterministicId(s.Character,"s5-nlr-warning-v1");
        S5NlrZone[] NlrWarningZones(Session s) => s.State.NlrZones.Select(z=>new S5NlrZone(z.DeathOperationId,z.ActiveUnixSeconds,z.ExpiresUnixSeconds,z.X,z.Y,z.Z)).ToArray();
        Vector3 NlrPosition(Session s) => s.Player!=null?s.Player.transform.position:new Vector3(s.State.X,s.State.Y,s.State.Z);
        S5NlrWarningAction NlrWarningAction(Session s,long now)
        {
            var p=NlrPosition(s);return S5NlrWarningRules.Evaluate(s.NlrDurableWarning,worldId,s.Character,s.State.BodyId,
                s.State.Vitals.Life!=S2LifeState.Dead,now,p.x,p.y,p.z,NlrWarningZones(s));
        }
        void BindNlrWarningReceipt(Session s)
        {
            var w=s.NlrDurableWarning;
            s.NlrWarningStartedUnixSeconds=w?.StartedUnixMilliseconds/1000??0;
            s.NlrWarningPosition=w==null?Vector3.zero:new Vector3(w.X,w.Y,w.Z);
            s.NlrWarningZoneIds=w==null?Array.Empty<Guid>():(Guid[])w.ZoneIds.Clone();
        }
        EntityWrite NlrWarningWrite(Session s,S5NlrWarning warning,bool tombstone) =>
            new EntityWrite(NlrWarningKey(s),"s5-nlr-warning",s.NlrDurableVersion,S5NlrWarning.Format,warning.Encode(),tombstone);
        async Task LoadNlrWarning(Session s)
        {
            var record=await store.ReadEntityAsync(worldId,NlrWarningKey(s),lifetime.Token);
            if(record!=null&&(record.Kind!="s5-nlr-warning"||record.FormatVersion!=S5NlrWarning.Format||record.ExpiresAt.HasValue))
                throw new InvalidDataException("S5_NLR_WARNING_ENTITY_BINDING");
            s.NlrDurableVersion=record?.Version??0;
            s.NlrDurableWarning=record==null||record.Tombstone?null:S5NlrWarning.Decode(record.Payload,worldId,s.Character);
            s.NlrWarningLoaded=true;BindNlrWarningReceipt(s);
        }
        async Task RestoreNlrWarning(Session s,bool coldRestore)
        {
            await LoadNlrWarning(s);long now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var action=NlrWarningAction(s,now);
            if(action==S5NlrWarningAction.Clear)await SaveNlrWarning(s,null);
            else if(action==S5NlrWarningAction.Sanction)
            {
                await BanNlr(s,coldRestore);
                if(!coldRestore)throw new InvalidOperationException("S2_WORLD_BANNED");
            }
        }
        void CheckDurableNlr(Session s)
        {
            if(s.State==null||s.Busy||HasQueuedCombat(s)||s.Freezing)return;
            if(!s.NlrWarningLoaded){_=RefreshDurableNlr(s);return;}
            long now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();var action=NlrWarningAction(s,now);
            if(action==S5NlrWarningAction.Start)
            {
                var p=NlrPosition(s);var warning=S5NlrWarningRules.Start(worldId,s.Character,s.State.BodyId,Guid.NewGuid(),now,p.x,p.y,p.z,NlrWarningZones(s));
                _=SaveNlrWarningTransition(s,warning);
            }
            else if(action==S5NlrWarningAction.Clear)_=SaveNlrWarningTransition(s,null);
            else if(action==S5NlrWarningAction.Sanction){BindNlrWarningReceipt(s);_=BanNlr(s);}
            else if(action==S5NlrWarningAction.Continue)Say(s,"NLR: покиньте зону 300 м; осталось "+s.NlrDurableWarning.RemainingSeconds(now)+" с");
        }
        async Task RefreshDurableNlr(Session s)
        {
            s.Busy=true;
            try{await LoadNlrWarning(s);}
            catch(Exception){s.NlrWarningLoaded=false;Debug.LogError("S5_NLR_WARNING_LOAD_FAILED");if(s.Player!=null&&!s.Closing)Close(s.Player.OwnerClientId,s);}
            finally{s.Busy=false;}
        }
        async Task SaveNlrWarningTransition(Session s,S5NlrWarning warning)
        {
            s.Busy=true;
            try{await SaveNlrWarning(s,warning);}
            catch(Exception){s.NlrWarningLoaded=false;Debug.LogError("S5_NLR_WARNING_SAVE_FAILED");if(s.Player!=null&&!s.Closing)Close(s.Player.OwnerClientId,s);}
            finally{s.Busy=false;}
        }
        async Task SaveNlrWarning(Session s,S5NlrWarning warning)
        {
            var prior=s.NlrDurableWarning;if(warning==null&&prior==null)return;
            if(!s.NlrWarningLoaded||s.State==null||s.Character!=s.State.CharacterId)throw new InvalidDataException("S5_NLR_WARNING_SESSION_BINDING");
            // Fixed snapshot, warning bytes, operation and receipt precede the first await.
            // Busy belongs to the caller; admission/cold restore already owns the character.
            var next=s.State.Copy();Capture(s,next);Guid operation=Guid.NewGuid();var entity=NlrWarningWrite(s,warning??prior,warning==null);
            byte[] receipt=Encoding.UTF8.GetBytes("S5_NLR_WARNING_1:"+(warning==null?"clear:":"start:")+(warning??prior).Operation.ToString("D"));
            var raw=new WorldTransaction(worldId,s.Character,operation,new[]{new CharacterWrite(s.Character,s.Version,ExpeditionState.Format,next.Encode())},new[]{entity},receipt);
            if(s3Ready)
            {
                var accepted=await CommitS3EventsAsync(raw,new Dictionary<Guid,ExpeditionState>{{s.Character,next}},Array.Empty<S3AuthoritativeEvent>());
                AcceptSurvivor(s,accepted.Characters[s.Character],accepted.Versions[s.Character],warning==null?"NLR: зона покинута":"NLR: покиньте зону 300 м за 10 с");
                s.NlrDurableVersion=accepted.EntityVersions[entity.EntityId];
            }
            else
            {
                var accepted=await CommitWorldDurableAsync(raw,lifetime.Token);
                AcceptSurvivor(s,next,accepted.Characters.Single(c=>c.Id==s.Character).Version,warning==null?"NLR: зона покинута":"NLR: покиньте зону 300 м за 10 с");
                s.NlrDurableVersion=accepted.Entities.Single(e=>e.Id==entity.EntityId).Version;
            }
            s.NlrDurableWarning=warning?.Copy();BindNlrWarningReceipt(s);
        }
    }
}
