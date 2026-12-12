using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        // Root вызывает под Busy текущего тела, после terminal receipt lookup и Intent.
        // Здесь используется существующая s3Lane/история/progress/WorldTransaction, собственного ledger нет.
        async Task<S3EventCommitResult> CommitS4ZoneCatalogIntentAsync(Session session,S4ZoneState before,
            long expectedZoneVersion,S4ZoneIntent intent,S4ZoneIntentProposal proposal,Func<bool> preDispatchGuard)
        {
            if(session==null||session.State==null||before==null||intent==null||proposal==null||preDispatchGuard==null||
                before.ServerId!=worldId||proposal.Zone==null||proposal.Zone.ServerId!=worldId||
                proposal.Character==null||proposal.Character.CharacterId!=session.Character||
                proposal.BodyId!=session.State.BodyId||proposal.ExpectedCharacterVersion!=session.Version||
                proposal.OperationId!=S4ZoneServerBridge.Operation(worldId,session.Character,intent.RequestId))
                throw new InvalidOperationException("S4_ZONE_CATALOG_COMMIT_FENCE");
            string receipt=JsonConvert.SerializeObject(new {version=1,kind="s4-zone-intent",actor=session.Character,
                intent.RequestId,payload=S4ZoneServerBridge.Payload(intent)});
            if(proposal.Receipt!=receipt)throw new InvalidOperationException("S4_ZONE_CATALOG_PAYLOAD_BINDING");
            before.Validate();proposal.Zone.Validate();session.State.Validate();proposal.Character.Validate();
            var events=new List<S3AuthoritativeEvent>();
            if(intent.Kind==S4ZoneIntentKind.PickupArtifact)
            {
                var source=before.Fields.SelectMany(f=>f.Items).SingleOrDefault(i=>i.Item.Id==intent.ItemUid);
                var received=proposal.Character.Items.SingleOrDefault(i=>i.Id==intent.ItemUid);
                if(source==null||!source.Revealed||received==null||session.State.Items.Any(i=>i.Id==intent.ItemUid)||
                    proposal.Zone.Fields.Any(f=>f.Items.Any(i=>i.Item.Id==intent.ItemUid))||
                    received.Template!=source.Item.Template||received.Quantity!=source.Item.Quantity||
                    received.ParentId!=source.Item.ParentId||received.Slot!=source.Item.Slot||
                    received.ChargeSeconds!=source.Item.ChargeSeconds||received.H!=source.Item.H||received.M!=source.Item.M||
                    received.WaterMl!=source.Item.WaterMl||received.Origin!=source.Item.Origin||
                    received.Contaminated!=source.Item.Contaminated||received.BoltState!=source.Item.BoltState||
                    received.ChamberState!=source.Item.ChamberState)
                    throw new InvalidOperationException("S4_ZONE_PICKUP_CUSTODY_BINDING");
                var e=ResultEvent(proposal.OperationId,proposal.Character,S3ProgressEventKind.Gather,
                    S3Skill.ArtifactSearch,1,"zone-artifact-pickup");
                e.ItemId=received.Id;e.ItemTemplate=S1ItemTemplate.Artifact;e.AwardSimpleActionXp=true;
                events.Add(e); // BAL-046: существующий ApplyEvent начислит5 общего+5 навыка и provenance.
            }
            var raw=S4ZoneTransactions.Intent(worldId,session.Character,expectedZoneVersion,proposal);
            return await CommitS3EventsAsync(raw,new Dictionary<Guid,ExpeditionState>{{session.Character,proposal.Character}},
                events,new Dictionary<Guid,ExpeditionState>{{session.Character,session.State.Copy()}},
                preDispatchGuard:preDispatchGuard);
        }
    }
}
