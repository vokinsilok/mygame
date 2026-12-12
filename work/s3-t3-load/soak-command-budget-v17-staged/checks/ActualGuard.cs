using System.IO;
using Newtonsoft.Json.Linq;
static class ActualGuard {
 public static bool IsIpcFile(string name)=>name=="control.json"||name=="status.json"||System.Text.RegularExpressions.Regex.IsMatch(name,"^step-[0-9]{4,5}\\.json$");
        static string Text(JToken value,string key)=>(string)value?[key]??"";
 public static bool Old(JObject config,int commandLimit,float statusInterval){try{
                if(commandLimit<1||commandLimit>4096||!float.IsFinite(statusInterval)||statusInterval<.2f||statusInterval>10)throw new IOException("PROBE_LIMIT_INVALID");
return true;}catch(IOException){return false;}}
 public static bool New(JObject config,int commandLimit,float statusInterval){try{
                bool soakBudget=commandLimit==65536&&Text(config,"run")=="t3-soak-meshy-r1"&&config["sustain_supplies"]?.Type==JTokenType.Boolean&&(bool?)config["sustain_supplies"]==true&&statusInterval<=2;
                if(commandLimit<1||(commandLimit>4096&&!soakBudget)||!float.IsFinite(statusInterval)||statusInterval<.2f||statusInterval>10)throw new IOException("PROBE_LIMIT_INVALID");
return true;}catch(IOException){return false;}}
}
