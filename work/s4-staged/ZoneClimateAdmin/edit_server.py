from pathlib import Path
p=Path(__file__).parent/'proposed/apps/unity/DevGame/Assets/DevGame/S1'
def edit(name,old,new):
 f=p/name;s=f.read_text();assert old in s,(name,old[:100]);f.write_text(s.replace(old,new))
edit('Server/S4LiveConfigurationServer.cs','s4VehicleBaseSettings);','s4VehicleBaseSettings,s4ClimateAuthored);')
edit('Server/S4LiveConfigurationServer.cs','ApplyS4TerritoryServices(work.Realm,work.Now);','ApplyS4TerritoryServices(work.Realm,work.Now);\n            RefreshS4ZoneClimateConfiguration(work,profile);')
edit('Server/S4WorldHostServer.cs','S4ClimateSettings s4ClimateSettings;','''S4ClimateSettings s4ClimateAuthored,s4ClimatePublishedSettings;
        S4PublishedProfile s4ClimatePublishedProfile;
        S4ClimateSettings s4ClimateSettings
        {
            get
            {
                if(s3Realm==null)return s4ClimateAuthored;
                var profile=S4Profile(s3Realm);
                if(!ReferenceEquals(profile,s4ClimatePublishedProfile)){s4ClimatePublishedSettings=profile.Climate();s4ClimatePublishedProfile=profile;}
                return s4ClimatePublishedSettings;
            }
        }''')
edit('Server/S4WorldHostServer.cs','RestoreS4ClimateDocument(WorldEntityRecord record)','RestoreS4ClimateDocument(WorldEntityRecord record,S3AdministrationState administration=null)')
edit('Server/S4WorldHostServer.cs','s4ClimateSettings=S4HostContent.ReadClimate();','s4ClimateAuthored=s4ClimateAuthored??S4HostContent.ReadClimate();\n            var settings=S4ZoneClimateConfiguration.Climate(administration??s3Realm.Administration,s4ClimateAuthored);')
# Inside only this restore method use prepared local profile, never publish candidate into live cache.
f=p/'Server/S4WorldHostServer.cs';s=f.read_text();a=s.index('S4ClimateState RestoreS4ClimateDocument');b=s.index('S4ZoneState RestoreS4ZoneDocument',a);s=s[:a]+s[a:b].replace('s4ClimateSettings','settings')+s[b:];f.write_text(s)
edit('Server/S3CommandsServer.cs','RestoreS4ClimateDocument(records[10])','RestoreS4ClimateDocument(records[10],realm.Administration)')
edit('Server/S4WorldHostServer.cs','zone=S4ZoneEventRules.Restore(zone,s4WorldBoot);','zone=S4ZoneClimateConfiguration.Reconfigure(zone,S4Profile(s3Realm).Zone());\n                zone=S4ZoneEventRules.Restore(zone,s4WorldBoot);')
edit('Server/S4WorldHostServer.cs','async Task RunS4WorldTick(double sampledNow)','async Task RunS4WorldTick(double sampledNow,bool gateHeld=false)')
edit('Server/S4WorldHostServer.cs','await s4WorldGate.WaitAsync(lifetime.Token);\n            try\n            {\n                // Один атомарный cut', 'if(!gateHeld)await s4WorldGate.WaitAsync(lifetime.Token);\n            try\n            {\n                // Один атомарный cut')
edit('Server/S4WorldHostServer.cs','finally{s4SamplingClimate=null;s4WorldGate.Release();s4WorldRunning=false;}','finally{s4SamplingClimate=null;if(!gateHeld)s4WorldGate.Release();s4WorldRunning=false;}')
edit('Server/S4DedicatedZoneAuthority.cs','var avatar=s.Player.Avatar;','S4ZoneArtifactRules.Bind(s.State,root.S4Profile(root.s3Realm).Zone());\n                var avatar=s.Player.Avatar;')
edit('Server/S4ZoneServerBridge.cs','z.RunningMilliseconds+300000','z.RunningMilliseconds+z.LiveSettings.WarningMilliseconds')
edit('Server/S4ZoneServerBridge.cs','frame.StartMilliseconds+300000','frame.StartMilliseconds+z.LiveSettings.WarningMilliseconds')
edit('Server/S4ZoneServerBridge.cs','frame.DetectorWorking&&distance<=30','frame.DetectorWorking&&distance<=current.LiveSettings.DetectorMeters')
# Revealed source remains real and can be seen without an active detector.
edit('Server/S4ZoneServerBridge.cs','item.Revealed&&distance<=30','item.Revealed&&distance<=current.LiveSettings.DetectorMeters')
edit('Server/S3CommandsServer.cs','if(ApplyS4VehicleIntent(work,action,args))return false;', 'if(ApplyS4VehicleIntent(work,action,args))return false;\n            if(ApplyS4ZoneClimateOperator(work,action,args))return false;')
edit('Server/S3WorldServer.cs','async Task RunS3Request(Session actor,Guid operation,JObject request)\n        {\n            await s3Lane', '''async Task RunS3Request(Session actor,Guid operation,JObject request,bool s4BoundaryHeld=false)
        {
            if(!s4BoundaryHeld&&S4WorldEnabled&&IsS4WorldEdit((string)request["action"]))
            {await RunS4WorldEdit(actor,operation,request);return;}
            await s3Lane''')
edit('Server/S3WorldServer.cs','work.Characters.Add(id,state);','if(S4WorldEnabled)S4ZoneArtifactRules.Bind(state,S4Profile(work.Realm).Zone());\n                    work.Characters.Add(id,state);')
edit('Server/S3WorldServer.cs','s3Realm=work.Realm;s3WeaponCatalogPending=false;','s3Realm=work.Realm;s3WeaponCatalogPending=false;\n            PublishS4ZoneClimateAfterAck();')
edit('Server/S3CalendarServer.cs','try{if(S3Auction.DueLotIds','try{await DispatchS4ZoneCalendar();if(S3Auction.DueLotIds')
edit('Server/S3ProjectionServer.cs','reply["settings"]=settings;','reply["settings"]=settings;\n            if(S4WorldEnabled&&(rights&S3WorldPermission.World)!=0)reply["worldOperator"]=ProjectS4ZoneClimateOperator(realm);')
