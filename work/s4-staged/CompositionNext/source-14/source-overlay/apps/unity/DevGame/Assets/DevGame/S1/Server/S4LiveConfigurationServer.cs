using System;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        S4PublishedProfile s4PublishedProfile,s4VehiclePublishedProfile;
        S4VehicleSettings s4PreparedVehicleContent;
        S4ClimateSettings s4PreparedClimateContent;
        S4VehicleSettings s4VehiclePublishedSettings;

        // Только active snapshot. Candidate commands используют отдельный accessor ниже.
        // Один DTO на опубликованный revision; никакого JSON/registry обхода на physics frame.
        S4VehicleSettings s4VehicleSettings
        {
            get
            {
                if(s4VehicleBaseSettings==null||s3Realm==null)return null;
                var profile=S4Profile(s3Realm);
                if(!ReferenceEquals(profile,s4VehiclePublishedProfile))
                {var prepared=profile.Vehicles();s4VehiclePublishedSettings=prepared;s4VehiclePublishedProfile=profile;}
                return s4VehiclePublishedSettings;
            }
        }
        S4VehicleSettings S4VehicleSettingsFor(S3Realm realm)
            =>ReferenceEquals(realm,s3Realm)?s4VehicleSettings:S4Profile(realm).Vehicles();

        S4PublishedProfile S4Profile(S3Realm realm)
        {
            if(realm==null||realm.Administration==null||realm.Administration.ServerId!=worldId)
                throw new InvalidOperationException("S4_LIVE_WORLD");
            // Рабочий клон с proposed revision никогда не попадает в cache active runtime.
            if(!ReferenceEquals(realm,s3Realm))return S4LiveConfiguration.Prepare(worldId,realm.Administration,s4VehicleBaseSettings,s4ClimateAuthored);
            var current=s4PublishedProfile;
            if(current!=null&&current.WorldId==worldId&&current.AdministrationRevision==realm.Administration.Revision&&ReferenceEquals(s4PreparedVehicleContent,s4VehicleBaseSettings)&&ReferenceEquals(s4PreparedClimateContent,s4ClimateAuthored))return current;
            var prepared=S4LiveConfiguration.Prepare(worldId,realm.Administration,s4VehicleBaseSettings,s4ClimateAuthored);
            s4PreparedVehicleContent=s4VehicleBaseSettings;s4PreparedClimateContent=s4ClimateAuthored;s4PublishedProfile=prepared;return prepared; // Только после полного Validate.
        }

        // Вызывается после admin-change на клоне WorldTransaction. Все старые наблюдения
        // до cut уже обработаны StageS4TerritoryBoundary по предыдущему профилю.
        void RefreshS4LiveConfiguration(S3Work work)
        {
            var profile=S4Profile(work.Realm);var settings=profile.Territories();
            if(s4VehicleBaseSettings!=null)S4VehicleRules.Validate(work.Realm.Vehicles,profile.Vehicles());
            if(work.S4Context==null||work.S4AdvancedThrough<0)throw new InvalidOperationException("S4_LIVE_BOUNDARY_REQUIRED");
            var context=S4Context(work,work.S4AdvancedThrough); // Свежие treasury/society caps того же кандидата.
            AddS4Result(work,S4TerritoryRules.Apply(work.Realm.Territories,work.Realm.Society,work.Realm.Progress,work.Realm.Storage,work.Characters,
                S4SystemActor,S1InventoryCatalog.DeterministicId(work.Operation,"s4-live-profile"),
                new S4TerritoryCommand{Action=S4TerritoryAction.Reconfigure},context,settings));
            work.S4Context=context;
            ApplyS4TerritoryServices(work.Realm,work.Now);
            RefreshS4ZoneClimateConfiguration(work,profile);
            // Нет мутации cache, active realm или physics. Исключение отклоняет ВСЮ WorldTransaction.
        }

        S4TerritoryDefinition S4DefinitionFromEditor(JObject input,S4TerritorySettings settings)
        {
            var result=input.ToObject<S4TerritoryDefinition>();
            if(result==null)throw new InvalidOperationException("S4_LIVE_DEFINITION");
            Func<string,bool> has=name=>input.GetValue(name,StringComparison.OrdinalIgnoreCase)!=null;
            if(!has("UseGlobalBenefits"))result.UseGlobalBenefits=!has("Benefits");
            if(!has("UseGlobalWindows"))result.UseGlobalWindows=!has("Windows");
            if(!has("UseGlobalGeometry"))result.UseGlobalGeometry=!new[]{"Radius","HalfWidth","HalfDepth","LowerOffset","UpperOffset"}.Any(has);
            // X/Y/Z, форма, имя и ID всегда авторские. Старые сохранения не проходят этот editor adapter.
            return S4LiveConfiguration.ResolveDefinition(result,settings);
        }
    }
}
