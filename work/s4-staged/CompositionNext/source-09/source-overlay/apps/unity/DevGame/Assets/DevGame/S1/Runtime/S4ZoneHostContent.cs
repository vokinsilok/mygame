using System;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace DevGame.S1
{
    [Serializable] public sealed class S4ZoneHostDefinition
    {
        public string Revision, LegacyFieldId;
        public S4ZonePoint LegacyPosition;
        public S4Anomaly[] Anomalies;
        public S4ArtifactField[] Fields;
    }
    [Serializable] public sealed class S4LocalExposureVolume
    {
        public Collider Volume;
        public float RadiationPerSecond, PsiPerSecond;
    }
    // Авторские данные и реальные scene bindings. Компонент не создаёт карту/rigs и не объявляет их готовыми.
    public sealed class S4ZoneHostContent : MonoBehaviour
    {
        public TextAsset ZoneDefinition, ClimateProfile;
        public LayerMask OpaqueLayers, BuildingLayers;
        public Collider[] PoweredChargers = Array.Empty<Collider>();
        public S4LocalExposureVolume[] ExposureVolumes = Array.Empty<S4LocalExposureVolume>();
        public S4ZoneHostDefinition ReadDefinition()
        {
            if(ZoneDefinition==null||OpaqueLayers.value==0||BuildingLayers.value==0)
                throw new InvalidOperationException("S4_ZONE_HOST_CONTENT_REQUIRED");
            var d=JsonConvert.DeserializeObject<S4ZoneHostDefinition>(ZoneDefinition.text);
            if(d==null||string.IsNullOrWhiteSpace(d.Revision)||d.LegacyPosition==null||d.Fields==null||d.Anomalies==null||
                d.Anomalies.Length==0||d.Fields.Length==0||!d.Fields.Any(f=>f.Id==d.LegacyFieldId))
                throw new InvalidOperationException("S4_ZONE_HOST_DEFINITION");
            d.LegacyPosition.Validate();return d;
        }
        public S4ClimateSettings ReadClimate()
        {
            if(ClimateProfile==null)throw new InvalidOperationException("S4_CLIMATE_PROFILE_REQUIRED");
            return JsonConvert.DeserializeObject<S4ClimateSettings>(ClimateProfile.text)??throw new InvalidOperationException("S4_CLIMATE_PROFILE_EMPTY");
        }
        public S4ZoneState CreateZone(Guid world,uint seed,long running)
        {
            var d=ReadDefinition();var z=S4ZoneEventRules.Create(world,seed,running);
            // Начальные field stocks рождаются только легальным legacy import/Emission/Reform.
            if(d.Fields.Any(f=>f.Items==null||f.Items.Count!=0))throw new InvalidOperationException("S4_ZONE_AUTHORED_ITEMS_FORBIDDEN");
            z.Anomalies=d.Anomalies.Select(a=>a.Copy()).ToList();z.Fields=d.Fields.Select(f=>f.Copy()).ToList();z.Validate();return z;
        }
        public bool ChargerInReach(Vector3 position)
        {
            foreach(var charger in PoweredChargers)
                if(charger!=null&&charger.enabled&&charger.gameObject.activeInHierarchy&&Vector3.Distance(charger.ClosestPoint(position),position)<=2.5f)
                    return true;
            return false;
        }
    }
}
