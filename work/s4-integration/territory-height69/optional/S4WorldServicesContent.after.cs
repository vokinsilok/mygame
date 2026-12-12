using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace DevGame.S1
{
    [Serializable] public sealed class S4WorldContentAdoption
    {
        public Guid World, Operation; public string Revision, ManifestSha256;
    }
    // Публичная геометрия служб считывается из того же pinned manifest, что и загружаемые столкновения.
    [DisallowMultipleComponent] public sealed class S4WorldServicesContent : MonoBehaviour
    {
        [Serializable] public sealed class Service
        {
            public string Id, PlaceId, Kind; public Vector3 Position, Forward;
            public Guid Trader(Guid world) => S1InventoryCatalog.DeterministicId(world, PlaceId == "zastava" ? "s3-main-trader" : "s4-service:" + Id);
        }
        [Serializable] public sealed class Arrival { public string PlaceId; public Vector3 Position; }
        [Serializable] public sealed class Zone { public string PlaceId, Policy; public Vector3 GroundAnchor; public float RadiusMeters; }
        [Serializable] sealed class Anchor { public string Id, PlaceId, Kind; public Vector3 Position, Forward; public bool GeometricallyMeasured; }
        [Serializable] sealed class Territory { public string Id, PlaceId, Name; public Vector3 GroundAnchor; public Bounds MeasuredBounds; public float RadiusMeters; public int MeasuredGroundSamples; }
        [Serializable] public sealed class MapPlace
        {
            public string Id, Name, MapVisibility; public Vector3 GroundAnchor; public Bounds PhysicalBounds;
        }
        [Serializable] sealed class MapSurface { public Vector2 Origin; public float TileMeters; public int Columns, Rows; }
        [Serializable] sealed class View { public string Schema, Revision; public Anchor[] Anchors; public Zone[] SafeZones; public Territory[] Territories; public MapSurface Surface; public MapPlace[] Places; }
        MapPlace[] places; Vector4 mapBounds;
        string sha, revision; Guid world; Service[] services; Zone[] zones; S4TerritoryDefinition[] territories; Arrival[] arrivals;
        static readonly string[] Kinds = { "trader", "registrar", "storage", "guide", "auction", "workshop" };
        public void Prepare(S4WorldBootstrap bootstrap)
        {
            if (bootstrap == null || !bootstrap.Initialized || bootstrap.WorldId == Guid.Empty || bootstrap.OriginalManifest == null) throw new InvalidDataException("S4_WORLD_SERVICES_BOOTSTRAP_REQUIRED");
            if (services != null) { RequireSame(bootstrap); return; }
            var view = JsonUtility.FromJson<View>(bootstrap.OriginalManifest.text);
            if (view == null || view.Schema != "devgame-original-world-v1" || view.Revision != bootstrap.Revision || view.Anchors == null || view.SafeZones == null || view.SafeZones.Length != 3 ||
                view.SafeZones.Any(z => z == null || z.Policy != "player-caused-damage-only" || z.RadiusMeters != 60 || !Finite(z.GroundAnchor)) || view.SafeZones.Select(z => z.PlaceId).Distinct().Count() != 3)
                throw new InvalidDataException("S4_WORLD_SERVICES_MANIFEST_INVALID");
            var surface=view.Surface;
            if(surface==null||!float.IsFinite(surface.Origin.x)||!float.IsFinite(surface.Origin.y)||!float.IsFinite(surface.TileMeters)||surface.TileMeters<=0||surface.Columns<1||surface.Columns>256||surface.Rows<1||surface.Rows>256)
                throw new InvalidDataException("S4_WORLD_MAP_BOUNDS");
            mapBounds=new Vector4(surface.Origin.x,surface.Origin.x+surface.TileMeters*surface.Columns,surface.Origin.y,surface.Origin.y+surface.TileMeters*surface.Rows);
            if(!float.IsFinite(mapBounds.y)||!float.IsFinite(mapBounds.w)||mapBounds.y<=mapBounds.x||mapBounds.w<=mapBounds.z||view.Places==null||view.Places.Length!=24||view.Places.Select(p=>p?.Id).Distinct(StringComparer.Ordinal).Count()!=24||
                view.Places.Any(p=>p==null||string.IsNullOrWhiteSpace(p.Id)||string.IsNullOrWhiteSpace(p.Name)||!Finite(p.GroundAnchor)||!Finite(p.PhysicalBounds.center)||!Finite(p.PhysicalBounds.size)||p.PhysicalBounds.size.x<=0||p.PhysicalBounds.size.z<=0||
                    p.GroundAnchor.x<mapBounds.x||p.GroundAnchor.x>mapBounds.y||p.GroundAnchor.z<mapBounds.z||p.GroundAnchor.z>mapBounds.w||p.MapVisibility!="immediate"&&p.MapVisibility!="discovered"))
                throw new InvalidDataException("S4_WORLD_MAP_PLACES");
            places=view.Places.Select(p=>new MapPlace{Id=p.Id,Name=p.Name,MapVisibility=p.MapVisibility,GroundAnchor=p.GroundAnchor,PhysicalBounds=p.PhysicalBounds}).ToArray();
            var hubs = new HashSet<string>(view.SafeZones.Select(z => z.PlaceId), StringComparer.Ordinal);
            if (!hubs.SetEquals(new[] { "zastava", "depot", "station" }) || view.Territories == null || view.Territories.Length != 6 || view.Territories.Any(t => t == null || string.IsNullOrWhiteSpace(t.Id) || string.IsNullOrWhiteSpace(t.Name) || !Finite(t.GroundAnchor) || !Finite(t.MeasuredBounds.center) || !Finite(t.MeasuredBounds.size) || t.MeasuredBounds.size.y <= 0 || !float.IsFinite(t.RadiusMeters) || t.RadiusMeters <= 0 || t.RadiusMeters > 1000 || t.MeasuredGroundSamples < 1) || view.Territories.Select(t => t.Id).Distinct().Count() != 6)
                throw new InvalidDataException("S4_WORLD_SIX_MEASURED_TERRITORIES_REQUIRED");
            // Public measured supports must remain inside the authored vertical capture gate.
            // This validates content; no position/hidden gameplay information is added to projection.
            foreach (var territory in view.Territories)
            {
                if (string.IsNullOrWhiteSpace(territory.PlaceId) || !view.Places.Any(p => p.Id == territory.PlaceId) || !territory.MeasuredBounds.Contains(territory.GroundAnchor))
                    throw new InvalidDataException("S4_WORLD_TERRITORY_GROUND_OUTSIDE_MEASURED_BOUNDS:" + territory.Id);
                var supports = view.Anchors.Where(a => a != null && a.PlaceId == territory.PlaceId &&
                    (a.Kind == "place-ground" || a.Kind == "search-source-candidate")).ToArray();
                if (supports.Length == 0 || supports.Any(a => !a.GeometricallyMeasured || !Finite(a.Position)))
                    throw new InvalidDataException("S4_WORLD_TERRITORY_MEASURED_SUPPORTS_REQUIRED:" + territory.Id);
                foreach (var support in supports)
                    if (new Vector2(support.Position.x - territory.GroundAnchor.x, support.Position.z - territory.GroundAnchor.z).sqrMagnitude <= territory.RadiusMeters * territory.RadiusMeters &&
                        !territory.MeasuredBounds.Contains(support.Position))
                        throw new InvalidDataException("S4_WORLD_TERRITORY_SUPPORT_OUTSIDE_MEASURED_BOUNDS:" + territory.Id + ":" + support.Id);
            }
            var found = view.Anchors.Where(a => a != null && a.Kind != null && a.Kind.StartsWith("service-", StringComparison.Ordinal)).ToArray();
            if (found.Length != 18 || found.Select(a => a.Id).Distinct().Count() != found.Length || found.Any(a => !a.GeometricallyMeasured || !Finite(a.Position) || !Finite(a.Forward) || !hubs.Contains(a.PlaceId)))
                throw new InvalidDataException("S4_WORLD_ALL_HUB_SERVICES_REQUIRED");
            foreach (var hub in hubs) foreach (var kind in Kinds) if (found.Count(a => a.PlaceId == hub && a.Kind == "service-" + kind) != 1) throw new InvalidDataException("S4_WORLD_HUB_SERVICE_BINDING");
            var starts = view.Anchors.Where(a => a != null && a.Kind == "player-arrival-candidate").ToArray();
            if (starts.Length != 3 || starts.Select(a => a.PlaceId).Distinct().Count() != 3 || starts.Any(a => !hubs.Contains(a.PlaceId) || !a.GeometricallyMeasured || !Finite(a.Position))) throw new InvalidDataException("S4_WORLD_HUB_ARRIVALS_REQUIRED");
            arrivals = starts.Select(a => new Arrival { PlaceId = a.PlaceId, Position = a.Position }).ToArray();
            services = found.OrderBy(a => a.Id, StringComparer.Ordinal).Select(a => new Service { Id = a.Id, PlaceId = a.PlaceId, Kind = a.Kind.Substring(8), Position = a.Position, Forward = a.Forward }).ToArray();
            zones = view.SafeZones.Select(z => new Zone { PlaceId = z.PlaceId, Policy = z.Policy, GroundAnchor = z.GroundAnchor, RadiusMeters = z.RadiusMeters }).ToArray();
            world = bootstrap.WorldId; sha = bootstrap.ManifestSha256; revision = bootstrap.Revision;
            territories = view.Territories.Select(t => new S4TerritoryDefinition { Id = S1InventoryCatalog.DeterministicId(world, "s4-territory:" + t.Id), Name = t.Name, Shape = S4TerritoryShape.Cylinder,
                X = t.GroundAnchor.x, Y = t.GroundAnchor.y, Z = t.GroundAnchor.z, Radius = t.RadiusMeters, LowerOffset = t.MeasuredBounds.min.y - t.GroundAnchor.y, UpperOffset = t.MeasuredBounds.max.y - t.GroundAnchor.y,
                UseGlobalBenefits = true, UseGlobalWindows = true, UseGlobalGeometry = false }).ToArray();
        }
        void RequireSame(S4WorldBootstrap bootstrap)
        { if (bootstrap == null || !bootstrap.Initialized || bootstrap.WorldId != world || bootstrap.ManifestSha256 != sha || bootstrap.Revision != revision) throw new InvalidDataException("S4_WORLD_SERVICES_SCOPE_CHANGED"); }
        void Ready() { if (services == null || zones == null) throw new InvalidOperationException("S4_WORLD_SERVICES_NOT_PREPARED"); }
        public bool ProtectsPlayer(Vector3 position, string space)
        {
            Ready(); if (space != S4InterestIndex.Surface || !Finite(position)) return false;
            // Горизонтальная граница60м, общая для тела и player-owned имущества; AI/среда этот метод не вызывают.
            return zones.Any(z => new Vector2(position.x - z.GroundAnchor.x, position.z - z.GroundAnchor.z).sqrMagnitude <= z.RadiusMeters * z.RadiusMeters);
        }
        public bool Near(string kind, Vector3 position, string space, float distance)
        { Ready(); return space == S4InterestIndex.Surface && Finite(position) && distance > 0 && services.Any(s => s.Kind == kind && Vector3.Distance(s.Position, position) <= distance); }
        public bool NearTrader(Guid trader, Vector3 position, string space, float distance)
        { Ready(); return space == S4InterestIndex.Surface && Finite(position) && distance > 0 && services.Any(s => s.Kind == "trader" && s.Trader(world) == trader && Vector3.Distance(s.Position, position) <= distance); }
        public IReadOnlyList<Service> ReadServices()
        { Ready(); return Array.AsReadOnly(services.Select(s => new Service { Id = s.Id, PlaceId = s.PlaceId, Kind = s.Kind, Position = s.Position, Forward = s.Forward }).ToArray()); }
        public IReadOnlyList<Arrival> ReadArrivals() { Ready(); return Array.AsReadOnly(arrivals.Select(a => new Arrival { PlaceId = a.PlaceId, Position = a.Position }).ToArray()); }
        public IReadOnlyList<S4TerritoryDefinition> ReadTerritories() { Ready(); return Array.AsReadOnly(territories.Select(t => t.Copy()).ToArray()); }
        public Vector4 ReadMapBounds() { Ready(); return mapBounds; }
        public IReadOnlyList<MapPlace> ReadMapPlaces(ISet<string> discovered)
        {
            Ready(); return Array.AsReadOnly(places.Where(p=>p.MapVisibility=="immediate"||discovered!=null&&discovered.Contains(p.Id)).Select(p=>new MapPlace{Id=p.Id,Name=p.Name,MapVisibility=p.MapVisibility,GroundAnchor=p.GroundAnchor,PhysicalBounds=p.PhysicalBounds}).ToArray());
        }
        public string[] DiscoverMapPlaces(Vector3 position)
        {
            Ready(); if(!Finite(position))return Array.Empty<string>();
            return places.Where(p=>p.MapVisibility=="discovered"&&position.x>=p.PhysicalBounds.min.x-20&&position.x<=p.PhysicalBounds.max.x+20&&position.z>=p.PhysicalBounds.min.z-20&&position.z<=p.PhysicalBounds.max.z+20&&
                position.y>=p.PhysicalBounds.min.y-5&&position.y<=p.PhysicalBounds.max.y+30).Select(p=>p.Id).ToArray();
        }
        public S4WorldContentAdoption Adoption(Guid operation)
        { Ready(); if (operation == Guid.Empty) throw new InvalidOperationException("S4_WORLD_CONTENT_OPERATION_REQUIRED"); return new S4WorldContentAdoption { World = world, Operation = operation, Revision = revision, ManifestSha256 = sha }; }
        public bool Matches(S4WorldContentAdoption value)
        { Ready(); return value != null && value.World == world && value.Operation != Guid.Empty && value.Revision == revision && value.ManifestSha256 == sha; }
        static bool Finite(Vector3 p) => float.IsFinite(p.x) && float.IsFinite(p.y) && float.IsFinite(p.z);
    }
}
