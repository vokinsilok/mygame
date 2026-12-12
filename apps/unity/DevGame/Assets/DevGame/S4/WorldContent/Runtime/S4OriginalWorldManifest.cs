using System;
using DevGame.S1;
using UnityEngine;

namespace DevGame.S4.WorldContent
{
    // Этот документ появляется только после успешного authoring run. Он не активирует мировые данные.
    [Serializable] public sealed class S4OriginalWorldManifest
    {
        public string Schema = "devgame-original-world-v1", Revision, GeneratedUtc, LayoutSha256;
        public string GeometryState = "generated-pending-T4", ArtState;
        public bool RuntimeActivationApproved;
        public S4SurfaceManifest Surface;
        public S4WorldAnchor[] Anchors;
        public S4WorldPlace[] Places;
        public S4WorldTerritory[] Territories;
        public S4WorldSafeZone[] SafeZones;
        public S4WorldWater[] Water;
        public S4WorldNavSource[] NavigationSources;
        // Подробный authoring census не десериализуется клиентом вместе с маленьким runtime manifest.
        public string NavigationSourceCatalog, NavigationSourceCatalogSha256;
        public string EvidenceManifest, EvidenceManifestSha256;
        public S4WorldSourcePin[] SourcePins;
        public string[] BuildScenes, RemainingProduction;
    }
    [Serializable] public sealed class S4WorldAnchor
    {
        public string Id, PlaceId, Kind, ColliderId, CollisionScene;
        public Vector3 Position, Forward;
        public float SupportSlopeDegrees;
        public bool GeometricallyMeasured;
    }
    [Serializable] public sealed class S4WorldPlace
    {
        public string Id, Name, Kind, MapVisibility;
        public Vector3 GroundAnchor;
        public Bounds PhysicalBounds;
        public string[] StructureIds, AnchorIds;
    }
    [Serializable] public sealed class S4WorldTerritory
    {
        public string Id, PlaceId, Name;
        public Vector3 GroundAnchor;
        public Bounds MeasuredBounds;
        public float RadiusMeters;
        public int MeasuredGroundSamples;
        public string Activation = "explicit-authorized-world-content-operation";
    }
    [Serializable] public sealed class S4WorldSafeZone
    {
        public string PlaceId, Policy = "player-caused-damage-only";
        public Vector3 GroundAnchor;
        public float RadiusMeters;
        public bool RuntimeEnabled;
    }
    [Serializable] public sealed class S4WorldWater
    {
        public string Id, ScenePath, SurfaceMeshPath, SurfaceNodeId;
        public Bounds Bounds;
        public float SurfaceY, MaximumDepthMeters;
        public bool SolidSurface, Potable;
        // Берег/дно — обычная физическая геометрия; вода не является невидимым твёрдым полом.
    }
    [Serializable] public sealed class S4WorldNavSource
    {
        public string Id, ScenePath, Shape, MeshAssetPath;
        public Vector3 Position, Scale, Center, Size;
        public Quaternion Rotation;
        public int Area;
        public Bounds WorldBounds;
    }
    [Serializable] public sealed class S4WorldSourcePin
    {
        public string Path, Sha256, Guid, Role, EngineVersion;
    }
}
