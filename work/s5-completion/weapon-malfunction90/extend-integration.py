from pathlib import Path
import hashlib,json,uuid
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/weapon-malfunction90';rel='apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1InventoryWeapons.cs';p=D/'proposed'/rel;b=p.read_bytes();(D/'core-before-forced-proposal.cs.txt').write_bytes(b);s=b.decode();anchor='''        public static double MalfunctionChance(ExpeditionState state)
''';assert s.count(anchor)==1;s=s.replace(anchor,'''        // A server-side controlled fault uses the same validated failure state. No client RPC flag.
        internal static ExpeditionState ProposeFailureToFire(ExpeditionState current,Guid operation)
        {
            Propose(current,ExpeditionAction.Fire,operation);
            var jam=current.Copy();jam.HeldFirearm.BoltState=S3BoltState.Jammed;jam.Validate();return jam;
        }
'''+anchor);p.write_text(s)
rel='apps/unity/DevGame/Assets/DevGame/S1/Server/S1Dedicated.cs';p=D/'proposed'/rel;b=p.read_bytes();(D/'server-before-clear-dispatch-fence.cs.txt').write_bytes(b);s=b.decode();a='''_ = Execute(s, pending.Operation, pending.Action, pending.Aim,pending.Weapon,pending.WeaponStamp);''';assert s.count(a)==1;s=s.replace(a,'''_ = Execute(s, pending.Operation, pending.Action, pending.Aim,pending.Weapon,pending.WeaponStamp,
                            expectedPose:pending.Action==ExpeditionAction.ClearWeaponMalfunction?(Vector3?)pending.Position:null,
                            expectedDamageRevision:pending.Action==ExpeditionAction.ClearWeaponMalfunction?(ulong?)pending.ExternalDamageRevision:null);''')
a='''Guid expectedWeapon=default,string expectedStamp=null,bool receiptChecked=false)''';assert s.count(a)==1;s=s.replace(a,'''Guid expectedWeapon=default,string expectedStamp=null,bool receiptChecked=false,Vector3? expectedPose=null,ulong? expectedDamageRevision=null)''')
a='''preDispatchGuard:()=>IntentSessionActive(s,requestPlayer,requestClient,requestAuthority));''';assert s.count(a)==1;s=s.replace(a,'''preDispatchGuard:()=>IntentSessionActive(s,requestPlayer,requestClient,requestAuthority)&&s.State.BodyId==current.BodyId&&
                        (!expectedPose.HasValue||Vector3.Distance(requestPlayer.transform.position,expectedPose.Value)<=.15f)&&
                        (!expectedDamageRevision.HasValue||s.ExternalDamageRevision==expectedDamageRevision.Value)&&
                        (expectedWeapon==Guid.Empty||s.State.HandsId==expectedWeapon&&s.State.S3ExportTree(expectedWeapon).Stamp()==expectedStamp));''');p.write_text(s)
rel='apps/unity/DevGame/Assets/DevGame/S1/Server/S5WeaponMalfunctionServer.cs';p=D/'proposed'/rel;assert not p.exists();p.parent.mkdir(parents=True,exist_ok=True);p.write_text('''using System;
using System.Linq;
using System.Security.Cryptography;
using UnityEngine;
namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        static double DrawS5WeaponMalfunctionSample()
        {
            var bytes=new byte[8];using(var random=RandomNumberGenerator.Create())random.GetBytes(bytes);
            return (BitConverter.ToUInt64(bytes,0)>>11)*(1d/9007199254740992d);
        }
        int s5ForcedMalfunctionTraceRows;
        bool ForceS5WeaponMalfunction(Session actor,Guid operation)
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            string Env(string key)=>Environment.GetEnvironmentVariable(key)??"";
            if(!Debug.isDebugBuild||S1Game.Version!="s5.0.0-dev"||Env("DEVGAME_SYNTHETIC_TEST")!="1"||
                Env("DEVGAME_LOCAL_CONTAINER")!="1"||Env("DEVGAME_S5_QA_WEAPON_MALFUNCTION")!="1"||
                Env("DEVGAME_S3_QA_PURPOSE")!="devgame-s3-qa-v1"||
                !System.Text.RegularExpressions.Regex.IsMatch(Env("DEVGAME_S3_QA_RUN_ID"),"^[0-9a-f]{32}$")||
                Env("DEVGAME_S3_QA_RUN_ID")==new string('0',32))return false;
            bool Id(string text,out Guid value)=>Guid.TryParseExact(text,"D",out value)&&value!=Guid.Empty&&value.ToString("D")==text;
            if(!Id(Env("DEVGAME_S3_QA_SERVER_ID"),out var server)||server!=worldId||
                server.ToString("D")=="75e6925e-44e7-4786-9a25-6cb21ff6f904"||
                Env("DEVGAME_WORLD_ID")!=server.ToString("D")||Env("DEVGAME_SERVER_ID")!=server.ToString("D")||
                !Id(Env("DEVGAME_S5_QA_MALFUNCTION_ACTOR"),out var account)||actor==null||actor.Character!=account||
                actor.Player==null||!CurrentS3Admission(actor))return false;
            var common=Env("DEVGAME_COMMON_URL");if(common!="http://host.docker.internal:5380"&&common!="http://127.0.0.1:5380")return false;
            string text=Env("DEVGAME_S5_QA_MALFUNCTION_OPERATIONS");var raw=text.Split(',');
            if(raw.Length<1||raw.Length>2||raw.Distinct().Count()!=raw.Length||raw.Any(x=>!Id(x,out _))||!raw.Contains(operation.ToString("D")))return false;
            var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"--s5-qa-weapon-malfunction");
            if(at<0||at+1>=args.Length||args[at+1]!=text)return false;
            if(s5ForcedMalfunctionTraceRows++<4)Debug.Log("S5_WEAPON_MALFUNCTION_FORCED_PROPOSAL "+operation.ToString("D"));
            return true; // bounded explicit QA fault; not evidence of a naturally sampled failure
#else
            return false;
#endif
        }
    }
}
''');meta=Path(str(p)+'.meta');meta.write_text('fileFormatVersion: 2\nguid: '+uuid.uuid4().hex+'\n')
for manifest in ['CORE-PROPOSAL.json','SERVER-CLIENT-PROPOSAL.json']:
 p=D/manifest;j=json.loads(p.read_text())
 for row in j['changes']:row['proposedSha256']=hashlib.sha256((D/'proposed'/row['path']).read_bytes()).hexdigest()
 j['lastIntegrationUpdate']='validated forced proposal for one/two explicit local QA Fire IDs; clear first-send body/pose/damage/weapon-stamp fence';p.write_text(json.dumps(j,indent=2)+'\n')
(D/'PRIVATE-RNG-SCOPE.json').write_text(json.dumps({'status':'STAGED_NOT_COMPILED_NOT_APPLIED','naturalSample':'server cryptographic uniform53 bits; called after existing operation lookup; immutable commit does not reroll','optionalFault':'development/editor + explicit synthetic/localcontainer/purpose/run/world/account/common-loopback/two-canonical-operations/exact-command-line guards','faultResult':'normal validated failure state; explicit forced-proposal trace; not natural-probability proof','noClientForceField':True,'newServerSource':rel,'schemaMigrationNotRun':True},indent=2)+'\n');print('WPN005_SERVER_PRIVATE_RNG_QA_SCOPE_AND_CLEAR_DISPATCH_FENCE_STAGED')
