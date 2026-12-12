using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        S4WorldServicesContent s4Services;
        void PrepareS4WorldServices()
        {
            if (!S4WorldEnabled) return;
            s4Services = game.GetComponent<S4WorldServicesContent>() ?? throw new InvalidOperationException("S4_WORLD_SERVICES_CONTENT_REQUIRED");
            s4Services.Prepare(S4Content);PrepareS4WorldResources();
        }
        bool S4PlayerProtected(Vector3 position, string space)
        {
            if (!S4WorldEnabled) return S2WorldLayout.TraderDistance(position) <= 12;
            return (s4Services ?? throw new InvalidOperationException("S4_WORLD_SERVICES_NOT_PREPARED")).ProtectsPlayer(position,space);
        }
        bool S4HubServiceNear(S3Realm realm, string kind, ExpeditionState actor, float radius)
        {
            return S4WorldEnabled && actor != null && s4Services != null && s4Services.Matches(realm.Administration.WorldContent) &&
                s4Services.Near(kind, new Vector3(actor.X,actor.Y,actor.Z), S4CharacterSpace(actor.CharacterId), radius);
        }
        string S4HubServiceLocation(S3Realm realm, ExpeditionState actor)
        {
            if (!S4WorldEnabled || actor == null || s4Services == null || !s4Services.Matches(realm.Administration.WorldContent) || S4CharacterSpace(actor.CharacterId) != S4InterestIndex.Surface) return null;
            var p = new Vector3(actor.X,actor.Y,actor.Z);
            var service = s4Services.ReadServices().Where(s => (s.Kind == "registrar" || s.Kind == "trader") && Vector3.Distance(s.Position,p) <= 3.5f).OrderBy(s => Vector3.SqrMagnitude(s.Position-p)).ThenBy(s => s.Id,StringComparer.Ordinal).FirstOrDefault();
            return service == null ? null : service.PlaceId + "-services";
        }
        bool S4HubTraderNear(S3Realm realm, Guid trader, ExpeditionState actor, float radius)
        {
            return S4WorldEnabled && actor != null && s4Services != null && s4Services.Matches(realm.Administration.WorldContent) &&
                s4Services.NearTrader(trader,new Vector3(actor.X,actor.Y,actor.Z),S4CharacterSpace(actor.CharacterId),radius);
        }
        S3StorageSettings AddS4HubStorageSettings(S3Realm realm, S3StorageSettings settings)
        {
            if (!S4WorldEnabled || s4Services == null || !s4Services.Matches(realm.Administration.WorldContent)) return settings;
            var services = s4Services.ReadServices();
            foreach (var service in services.Where(s => s.Kind == "storage" || s.Kind == "guide"))
            {
                string id = service.Kind == "storage" ? (service.PlaceId == "zastava" ? "storage-main" : "storage-" + service.PlaceId) : (service.PlaceId == "zastava" ? "guide-main" : "guide-" + service.PlaceId);
                var point = settings.AccessPoints.SingleOrDefault(p => p.Id == id);
                if (point == null) { point = new S3StorageAccessPoint { Id = id, Kind = service.Kind == "storage" ? S3StorageAccessKind.PersonalStorage : S3StorageAccessKind.Guide }; settings.AccessPoints.Add(point); }
                point.Position = new S3StoragePoint { X = service.Position.x, Y = service.Position.y, Z = service.Position.z };
            }
            foreach (var source in services.Where(s => s.Kind == "guide")) foreach (var destination in s4Services.ReadArrivals().Where(a => a.PlaceId != source.PlaceId))
                settings.Routes.Add(new S3StorageRoute { Id = "hub-" + source.PlaceId + "-" + destination.PlaceId,
                    SourceIds = new System.Collections.Generic.List<string> { source.PlaceId == "zastava" ? "guide-main" : "guide-" + source.PlaceId },
                    Destinations = new System.Collections.Generic.List<S3StorageDestination> { new S3StorageDestination { Id = destination.PlaceId, Position = new S3StoragePoint { X = destination.Position.x, Y = destination.Position.y, Z = destination.Position.z } } },
                    FixedPrice = (int)S3Administration.Value(realm.Administration,"guide.fee") });
            settings.Validate(); return settings;
        }
        bool S4HubTraderKnown(S3Realm realm,Guid trader)
        { return S4WorldEnabled&&s4Services!=null&&s4Services.Matches(realm.Administration.WorldContent)&&s4Services.ReadServices().Any(s=>s.Kind=="trader"&&s.Trader(worldId)==trader); }
        void DiscoverS4MapPlaces(S3Realm realm,Guid actor,ExpeditionState captured)
        {
            // Вызывается при подготовке immutable world frame, по захваченной сервером позиции.
            // Изменённый society входит в тот же durable batch; клиент не выбирает discovered ID.
            if(!S4WorldEnabled||s4Services==null||captured==null||captured.CharacterId!=actor||realm.Storage.Visits.Any(v=>v.CharacterId==actor))return;
            foreach(string id in s4Services.DiscoverMapPlaces(new Vector3(captured.X,captured.Y,captured.Z)))S3SocietyRules.DiscoverArea(realm.Society,actor,id);
        }
        JObject S4WorldContentSummary(S3Realm realm)=>new JObject { ["revision"] = S4Content.Revision, ["manifest"] = S4Content.ManifestSha256,
            ["adopted"] = s4Services.Matches(realm.Administration.WorldContent), ["services"] = s4Services.ReadServices().Count, ["territories"] = s4Services.ReadTerritories().Count,
            ["administration_revision"] = realm.Administration.Revision };
        void ProjectS4WorldContent(S3Work work)
        {
            if (!S4WorldEnabled || s4Services == null) throw new InvalidOperationException("S4_WORLD_CONTENT_NOT_CONFIGURED");
            work.Detail["world_content"] = S4WorldContentSummary(work.Realm);
            work.Message = "Службы трёх поселений и шесть территорий: состояние пакета мира";
        }
        bool ApplyS4WorldContentIntent(S3Work work, string action, JObject args)
        {
            if (action != "admin-world-content-adopt") return false;
            if (!S4WorldEnabled || s4Services == null) throw new InvalidOperationException("S4_WORLD_CONTENT_NOT_CONFIGURED");
            RequireS4Args(args,"manifest","revision","reason"); RequireS4WorldEdit(work,args);
            if (!S3Administration.Has(work.Realm.Administration,worldId,work.Actor,S3WorldPermission.Content) || (string)args["manifest"] != S4Content.ManifestSha256)
                throw new InvalidOperationException("Нет актуального права или пакета содержимого мира");
            if (s4Services.Matches(work.Realm.Administration.WorldContent)) { work.Message = "Этот пакет мира уже применён; запасы и владение не изменены"; return true; }
            if (work.Realm.Administration.WorldContent != null && work.Realm.Administration.WorldContent.World != worldId) throw new InvalidOperationException("S4_WORLD_CONTENT_NAMESPACE");
            foreach (var service in s4Services.ReadServices().Where(s => s.Kind == "trader"))
            {
                var id = service.Trader(worldId);
                if (!work.Realm.Economy.Traders.Any(t => t.Id == id)) S3Economy.AddTrader(work.Realm.Economy,id,"Торговец · " + service.PlaceId,work.Now);
            }
            StageS4TerritoryBoundary(work);
            foreach (var definition in s4Services.ReadTerritories())
            {
                var operation = S1InventoryCatalog.DeterministicId(work.Operation,"world-territory:" + definition.Id.ToString("D"));
                AddS4Result(work,S4TerritoryRules.Apply(work.Realm.Territories,work.Realm.Society,work.Realm.Progress,work.Realm.Storage,work.Characters,
                    work.Actor,operation,new S4TerritoryCommand { Action = S4TerritoryAction.DefineTerritory, Definition = definition },work.S4Context,S4MenuSettings(work.Realm)));
            }
            // Клон administration/economy/territories и audit входят в существующий один WorldTransaction.
            work.Realm.Administration.WorldContent = s4Services.Adoption(work.Operation);
            ApplyS4TerritoryServices(work.Realm,work.Now);
            RecordS4WorldEdit(work,args,action,new JObject { ["manifest"] = S4Content.ManifestSha256, ["world_revision"] = S4Content.Revision, ["hub_services"] = 18, ["territories"] = 6 });
            work.Message = "Пакет мира сохранён: службы Заставы, Депо и Станции, шесть территорий";
            return true;
        }
    }
}
