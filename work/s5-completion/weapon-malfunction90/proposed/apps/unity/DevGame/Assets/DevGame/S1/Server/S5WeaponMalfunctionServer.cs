using System;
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
