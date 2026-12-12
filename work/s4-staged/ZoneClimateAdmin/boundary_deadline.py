from pathlib import Path
pkg=Path(__file__).parent;p=pkg/'proposed/apps/unity/DevGame/Assets/DevGame/S1';n=pkg/'source/apps/unity/DevGame/Assets/DevGame/S1'
def change(f,a,b):
 s=f.read_text();assert a in s,(f,a[:70]);f.write_text(s.replace(a,b))
f=n/'Server/S4ZoneClimateAdministrationServer.cs'
change(f,'        bool IsS4WorldEdit(','''        bool s4WorldEditRunning,s4WorldEditQuarantined;
        double s4WorldEditBegan;
        // Update watchdog: при UNKNOWN не выпускаем старые тела/настройки обратно в gameplay.
        void WatchS4WorldEdit()
        {
            if(!s4WorldEditRunning||s4WorldEditQuarantined||Time.realtimeSinceStartupAsDouble-s4WorldEditBegan<=10)return;
            s4WorldEditQuarantined=true;s4WorldFailed=true;stopping=true;
            foreach(var session in sessions.Values){session.Authority?.Revoke();if(session.Player!=null)session.Player.Avatar.StopServerSimulation();}
            game.Status="S4_ADMIN_COMMIT_RECOVERY_REQUIRED";
            Debug.LogError("S4_ADMIN_COMMIT_RECOVERY_REQUIRED: immutable request retained; restart must read durable profile before admission");
        }
        bool IsS4WorldEdit(''')
change(f,'                double cut=Time.realtimeSinceStartupAsDouble;','                s4WorldEditBegan=Time.realtimeSinceStartupAsDouble;s4WorldEditRunning=true;\n                double cut=s4WorldEditBegan;')
change(f,'finally{if(entered)s4WorldGate.Release();}','finally{if(!s4WorldEditQuarantined){s4WorldEditRunning=false;if(entered)s4WorldGate.Release();}}')
# Step is called every Update even while a request awaits its durable ACK.
change(p/'Server/S4WorldHostServer.cs','        void StepS4WorldHost()\n        {','        void StepS4WorldHost()\n        {\n            WatchS4WorldEdit();')
f=p/'Server/S3WorldServer.cs'
change(f,'UnlockS3Work(work);s3Lane.Release();s3Queued--;}', 'if(!s4WorldEditQuarantined){UnlockS3Work(work);s3Lane.Release();}s3Queued--;}')
change(f,'            s3Realm=work.Realm;s3WeaponCatalogPending=false;', '            if(s4WorldEditQuarantined)throw new InvalidOperationException("S4_ADMIN_COMMIT_RECOVERY_REQUIRED");\n            s3Realm=work.Realm;s3WeaponCatalogPending=false;')
# Readability in the established editor; identifiers remain unchanged on the wire.
f=n/'Server/S4ZoneClimateAdministrationServer.cs'
change(f,'JObject.FromObject(new{z.Active.EventId,z.Active.Kind,z.Active.Phase,remaining=Math.Max(0,z.Active.PhaseEndsMilliseconds-z.RunningMilliseconds)})','new JObject{["EventId"]=z.Active.EventId.ToString("D"),["Kind"]=z.Active.Kind.ToString(),["Phase"]=z.Active.Phase.ToString(),["remaining"]=Math.Max(0,z.Active.PhaseEndsMilliseconds-z.RunningMilliseconds)}')
s=f.read_text().replace('using System.Collections.Generic;\n','').replace('using System.Globalization;\n','');f.write_text(s)
f=p/'Runtime/S3Hud.cs'
change(f,'        void WorldOperatorView(int rights)','''        static string WorldEventText(string value)=>value=="Emission"?"Выброс":value=="PsiStorm"?"Пси-буря":value=="Reform"?"Переформирование":value;
        static string WorldWeatherText(string value)
        {switch(value){case "Clear":return "ясно";case "Cloudy":return "облачно";case "Rain":return "дождь";case "Fog":return "туман";case "Wind":return "ветер";case "Thunderstorm":return "гроза";case "Snow":return "снег";case "Frost":return "мороз";default:return value;}}
        void WorldOperatorView(int rights)''')
change(f,'" · погода: "+S(world,"weather")','" · погода: "+WorldWeatherText(S(world,"weather"))')
change(f,'"Сейчас: "+S(active,"Kind")+" / "+S(active,"Phase")','"Сейчас: "+WorldEventText(S(active,"Kind"))+" / "+(S(active,"Phase")=="Warning"?"предупреждение":"вредная фаза")')
change(f,'Date(N(entry,"at"))+" · "+S(entry,"event")','Date(N(entry,"at"))+" · "+WorldEventText(S(entry,"event"))')
