using System;
using Unity.Collections;
namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        static bool S3UiItemAction(S2Action action)=>action==S2Action.Hands||action==S2Action.Equip||action==S2Action.Use||action==S2Action.Gather||action==S2Action.CraftBandage||action==S2Action.Aid||action==S2Action.Revive||action==S2Action.Melee;
        static void AckS3UiAction(Session session,Guid operation,S2Action action,bool rejected)
        {
            if(!S3UiItemAction(action)||session.Player==null||operation==Guid.Empty)return;
            session.Player.LastActionResult.Value=(byte)(rejected?2:1);
            session.Player.LastActionOperation.Value=new FixedString64Bytes(operation.ToString("D"));
        }
    }
}
