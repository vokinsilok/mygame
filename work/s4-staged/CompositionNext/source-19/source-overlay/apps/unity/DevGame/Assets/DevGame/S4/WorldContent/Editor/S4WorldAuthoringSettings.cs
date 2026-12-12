using System;
using UnityEngine;

namespace DevGame.S4.WorldContent.Editor
{
    [CreateAssetMenu(menuName = "DevGame/S4/Original world inputs", fileName = "OriginalWorldInputs")]
    public sealed class S4WorldAuthoringSettings : ScriptableObject
    {
        public string WorldId;
        public string Revision = "original-001";
        public int Seed = 740913;
        public TextAsset HorizontalLayout;
        public S4MaterialInput[] Materials = Array.Empty<S4MaterialInput>();
        public S4VegetationInput[] Vegetation = Array.Empty<S4VegetationInput>();
        public S4VisualOverride[] VisualOverrides = Array.Empty<S4VisualOverride>();
        // Static-only prefab, в исходных мировых координатах. Никакого перемещения сохранённых тел.
        public GameObject LegacyGroundPatch;
        public GameObject LegacyStaticStructures;
        public Rect LegacyGroundRect = new Rect(-30, -30, 60, 490);
        public string LegacyProvenanceFile;
        public string[] ProvenanceFiles = Array.Empty<string>();
        public float GroundSampleMeters = 5;
        public bool AllowGeometryOnly;
        public int NavigationArea;
        public string[] ExistingEntrypointScenes = Array.Empty<string>();
    }
    [Serializable] public sealed class S4MaterialInput
    {
        public string Role;
        public Material Material;
        public string ProvenanceFile;
        public string BaseColorProperty = "_MainTex", NormalProperty = "_BumpMap", SurfaceProperty = "_MetallicGlossMap";
        public float TextureMeters = 2;
    }
    [Serializable] public sealed class S4VegetationInput
    {
        public string Id, Kind, ProvenanceFile;
        public GameObject Prefab;
        public float SpacingMeters = 48, MinimumScale = .8f, MaximumScale = 1.2f;
    }
    [Serializable] public sealed class S4VisualOverride
    {
        public string StructureId, ProvenanceFile;
        public GameObject Prefab;
        public Vector3 WorldPosition;
        public float Yaw;
    }
    [Serializable] internal sealed class HorizontalLayout
    {
        public int version;
        public HorizontalMeters worldMeters;
        public HorizontalPlace[] pois;
        public HorizontalSafeZone[] safeZones;
        public HorizontalTerritory[] territories;
    }
    [Serializable] internal sealed class HorizontalMeters { public float width, depth, originX, originZ; }
    [Serializable] internal sealed class HorizontalPlace { public string id, name, kind, mapVisibility; public float x, z; }
    [Serializable] internal sealed class HorizontalSafeZone { public string poi, policy; public float radiusMeters; }
    [Serializable] internal sealed class HorizontalTerritory
    {
        public string id, poi, name;
        public float radiusMeters, minimumHeightOffset, maximumHeightOffset;
    }
    internal sealed class WorldPart
    {
        public string Id, StructureId, MaterialRole, Shape = "box";
        public Vector3 Position, Size;
        public Quaternion Rotation = Quaternion.identity;
        public bool Collision = true, Detail;
    }
    internal sealed class AnchorRequest
    {
        public string Id, PlaceId, Kind;
        public Vector3 Expected, Forward = Vector3.forward;
        public S4WorldAnchor Result;
        public string TerritoryId;
    }
    internal sealed class WorldRoad
    {
        public string Id;
        public Vector3[] Points;
        public float Width;
    }
}
