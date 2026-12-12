from pathlib import Path
pkg=Path(__file__).parent;p=pkg/'proposed/apps/unity/DevGame/Assets/DevGame/S1';n=pkg/'source/apps/unity/DevGame/Assets/DevGame/S1'
def change(f,a,b):
 s=f.read_text();assert a in s,(f,a[:80]);f.write_text(s.replace(a,b))
f=n/'Server/S4ZoneClimateAdministrationServer.cs'
change(f,'if(!CurrentS3Admission(actor)||!S3Administration.Has(s3Realm.Administration,worldId,actor.Character,S3WorldPermission.World)&&\n                    (string)request["action"]!="admin-change")throw new InvalidOperationException("Нет локального права управления миром");', '''if(!CurrentS3Admission(actor))throw new InvalidOperationException("Нет локального права управления миром");
                var permission=S3WorldPermission.World;
                if((string)request["action"]=="admin-change")
                {var key=(string)S3Args(request)["key"];var definition=S3Administration.Definitions.SingleOrDefault(d=>d.Key==key);if(definition==null)throw new InvalidOperationException("Нет локального права на неизвестную настройку");permission=definition.Permission;}
                if(!S3Administration.Has(s3Realm.Administration,worldId,actor.Character,permission))throw new InvalidOperationException("Нет локального права управления миром");''')
change(f,'reply["worldEdit"]=new JObject','if(outcome=="Accepted")reply["error"]="";\n                reply["worldEdit"]=new JObject')
change(p/'Server/S3ProjectionServer.cs','var self=actor.State.Copy();var physical=', 'var self=actor.State.Copy();if(S4WorldEnabled&&realm.Zone!=null)S4ZoneArtifactRules.Bind(self,realm.Zone.LiveSettings);var physical=')
f=p/'Runtime/S3Hud.cs'
change(f,'string stamp="profile:"+id+":"+revision;\n                if(!checks.ContainsKey(stamp)){foreach(string reset in keys)inputs["world-value:"+reset]=S(world["profile"],reset);checks[stamp]=true;}', 'string stamp=revision.ToString(CultureInfo.InvariantCulture);\n                if(GetInput("world-profile-stamp:"+id,"")!=stamp){foreach(string reset in keys)inputs["world-value:"+reset]=S(world["profile"],reset);inputs["world-profile-stamp:"+id]=stamp;}')
f=n/'Runtime/S4ZoneClimateConfiguration.cs'
change(f,'            foreach(S4Weather weather in Enum.GetValues(typeof(S4Weather)))','            string[] weatherNames={"ясно","облачно","дождь","туман","ветер","гроза","снег","мороз"};\n            foreach(S4Weather weather in Enum.GetValues(typeof(S4Weather)))')
s=f.read_text().replace('"Климат: "+weather+','"Климат: "+weatherNames[(int)weather]+');f.write_text(s)
