using System;
using System.Linq;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        // Реальная привязка к существующим Session, server Avatar и admission context.
        // Root создаёт adapter один раз; climate/exposure callback читает свои server-only источники.
        sealed class S4DedicatedZoneAuthority : IS4ZoneAuthority
        {
            readonly S1Dedicated root;
            readonly Func<Guid,S2Environment,S2Environment> climate;
            readonly Func<string,Vector3,bool> poweredCharger;
            readonly Func<string,Vector3,S4ZoneExposure> localExposure;
            public S4DedicatedZoneAuthority(S1Dedicated root,Func<Guid,S2Environment,S2Environment> climate,Func<string,Vector3,bool> poweredCharger,Func<string,Vector3,S4ZoneExposure> localExposure)
            {this.root=root??throw new ArgumentNullException(nameof(root));this.climate=climate??throw new ArgumentNullException(nameof(climate));this.poweredCharger=poweredCharger??throw new ArgumentNullException(nameof(poweredCharger));this.localExposure=localExposure??throw new ArgumentNullException(nameof(localExposure));}
            public S4ZoneActor Capture(Guid characterId)
            {
                var s=root.sessions.Values.SingleOrDefault(x=>x.Character==characterId&&(root.CurrentS3Admission(x)||x.Detached&&Time.realtimeSinceStartupAsDouble<x.VulnerableUntil));
                if(s==null||s.Player==null||s.Player.Avatar==null||s.Busy&&!root.s4WorldCaptureOwners.Contains(s)||s.Freezing||root.HasQueuedCombat(s))throw new InvalidOperationException("S4_SESSION_NOT_CURRENT");
                if(!Guid.TryParseExact(root.S3NavigationContextFor(s,out _).Scope,"N",out var admission)||admission==Guid.Empty)throw new InvalidOperationException("S4_ADMISSION_CONTEXT_MISSING");
                S4ZoneArtifactRules.Bind(s.State,root.S4Profile(root.s3Realm).Zone());
                var avatar=s.Player.Avatar;var env=climate(characterId,new S2Environment{AmbientTemperature=avatar.ServerSwimming?6:15,Sprinting=avatar.ServerIsSprinting,Swimming=avatar.ServerSwimming,Submerged=avatar.ServerHeadSubmerged,HeavyLoad=s.State.Overweight});
                string space=root.S4CharacterSpace(characterId);root.S4ActorPhysics(s);
                var position=s.Player.transform.position;var exposure=localExposure(space,position)??throw new InvalidOperationException("S4_LOCAL_EXPOSURE_UNAVAILABLE");
                return new S4ZoneActor{Space=space,CurrentAdmission=root.CurrentS3Admission(s),InputAllowed=!s.Player.S3ControlBlocked.Value,ServerId=root.worldId,AdmissionId=admission,Character=s.State.Copy(),CharacterVersion=s.Version,Position=position,Eye=avatar.ServerEyePosition,Environment=env,PoweredChargerInReach=poweredCharger(space,position),RadiationPerSecond=exposure.RadiationPerSecond,PsiPerSecond=exposure.PsiPerSecond,PsiSource=exposure.PsiSource};
            }
        }
    }
}
