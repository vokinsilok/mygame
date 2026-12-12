using System;
using System.Collections.Generic;
using System.Linq;
using DevGame.World.Server;

namespace DevGame.S1.Server
{
    public static class S4ZoneLegacyImport
    {
        // completeCustody — действительные items всех character/corpse/storage/auction trees этого server_id.
        // Нельзя передать только online: Root использует существующий durable custody scan при миграции.
        public static S4ZoneState Propose(S4ZoneState current,WorldResourceSnapshot legacy,string authoredFieldId,S4ZonePoint position,IReadOnlyCollection<S3StorageItem> completeCustody)
        {
            current.Validate();if(current.LegacyFieldImported)return current.Copy();if(legacy==null||legacy.ItemId==Guid.Empty||legacy.Generation<=0||completeCustody==null)throw new InvalidOperationException("S4_LEGACY_RESOURCE_REQUIRED");position.Validate();
            var z=current.Copy();var field=z.Fields.SingleOrDefault(f=>f.Id==authoredFieldId)??throw new InvalidOperationException("S4_LEGACY_AUTHORED_FIELD");var found=completeCustody.Where(i=>i.Id==legacy.ItemId).ToArray();
            if(found.Length>1||legacy.State==WorldResourceState.Owned&&found.Length!=1||legacy.State!=WorldResourceState.Owned&&found.Length!=0||found.Any(i=>i.Template!=S1ItemTemplate.Artifact))throw new InvalidOperationException("S4_LEGACY_CUSTODY_MISMATCH");
            var born=legacy.PreparedEventId??S1InventoryCatalog.DeterministicId(z.ServerId,"s4-legacy-resource:"+legacy.Key+":"+legacy.Generation);
            if(legacy.State!=WorldResourceState.Consumed)
            {
                if(z.Artifacts.ContainsKey(legacy.ItemId))throw new InvalidOperationException("S4_LEGACY_UID_ALREADY_REGISTERED");z.Artifacts.Add(legacy.ItemId,S4ZoneArtifactRules.Profile(legacy.ItemId,born));
                if(legacy.State==WorldResourceState.Unclaimed)
                {
                    if(field.Items.Count>=2)throw new InvalidOperationException("S4_LEGACY_FIELD_FULL");field.Items.Add(new S4FieldItem{Item=new S3StorageItem{Id=legacy.ItemId,Template=S1ItemTemplate.Artifact,Slot=S1ItemSlot.Storage,Quantity=1,ChargeSeconds=36000,H=100,M=100,Origin="zone"},Position=position.Copy(),LegacyResourceKey=legacy.Key,LegacyResourceGeneration=legacy.Generation});
                }
            }
            z.LegacyFieldImported=true;z.Validate();return z;
        }
    }
}
