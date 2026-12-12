using System;
using System.Text;
using System.Collections.Generic;
using DevGame.World.Server;
using Newtonsoft.Json;

namespace DevGame.S1.Server
{
    // Конкретные существующие WorldTransaction/CharacterWrite/EntityWrite, без своего store/API/ledger.
    public static class S4ZoneTransactions
    {
        public static Guid EntityId(Guid world)=>S1InventoryCatalog.DeterministicId(world,"s3-zone");
        static EntityWrite Zone(S4ZoneState zone,long expectedVersion)
        {zone.Validate();return new EntityWrite(EntityId(zone.ServerId),"s3-zone",expectedVersion,S4ZoneState.Format,Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(zone)));}
        public static WorldTransaction Intent(Guid world,Guid actor,long expectedZoneVersion,S4ZoneIntentProposal proposal)
        {
            if(proposal==null||proposal.Zone.ServerId!=world||proposal.Character.CharacterId!=actor||proposal.Character.BodyId!=proposal.BodyId)throw new InvalidOperationException("S4_ZONE_TRANSACTION_FENCE");
            return new WorldTransaction(world,actor,proposal.OperationId,new[]{new CharacterWrite(actor,proposal.ExpectedCharacterVersion,ExpeditionState.Format,proposal.Character.Encode())},new[]{Zone(proposal.Zone,expectedZoneVersion)},Encoding.UTF8.GetBytes(proposal.Receipt),proposal.LegacyResourceMutation);
        }
        public static WorldTransaction Body(Guid world,Guid actor,long expectedZoneVersion,S4ZoneBodyProposal proposal,DateTimeOffset utc)
        {
            if(proposal==null||proposal.Zone.ServerId!=world||proposal.Character.CharacterId!=actor||proposal.Character.BodyId!=proposal.BodyId)throw new InvalidOperationException("S4_ZONE_TRANSACTION_FENCE");
            var character=proposal.Character;var entities=new List<EntityWrite>{Zone(proposal.Zone,expectedZoneVersion)};
            if(character.Vitals.Life==S2LifeState.Dead)
            {
                var death=S2LifeRules.ProposeDeath(character,proposal.OperationId,S1InventoryCatalog.DeterministicId(proposal.OperationId,"corpse"),utc);
                character=death.Character;entities.Add(new EntityWrite(death.Corpse.Id,"corpse",0,S2Corpse.Format,death.Corpse.Encode(),false,DateTimeOffset.FromUnixTimeSeconds(death.Corpse.ExpiresUnixSeconds)));
                proposal.Character=character;
            }
            return new WorldTransaction(world,actor,proposal.OperationId,new[]{new CharacterWrite(actor,proposal.ExpectedCharacterVersion,ExpeditionState.Format,character.Encode())},entities,Encoding.UTF8.GetBytes("S4_ZONE_BODY:"+proposal.BodyId.ToString("N")+":"+proposal.Zone.TickSequence));
        }
        // Maintenance: существующий WorldTransaction требует actor CharacterWrite; Root передаёт свой real realm coordinator.
        public static WorldTransaction Maintenance(S4ZoneState zone,long expectedZoneVersion,ExpeditionState coordinator,long expectedCharacterVersion,Guid operation,string receipt)
        {
            if(coordinator==null||operation==Guid.Empty)throw new ArgumentException("S4_ZONE_COORDINATOR");return new WorldTransaction(zone.ServerId,coordinator.CharacterId,operation,new[]{new CharacterWrite(coordinator.CharacterId,expectedCharacterVersion,ExpeditionState.Format,coordinator.Encode())},new[]{Zone(zone,expectedZoneVersion)},Encoding.UTF8.GetBytes(receipt??"S4_ZONE_MAINTENANCE"));
        }
    }
}
