using System;
using UnityEngine;

namespace DevGame.S2.Content
{
    /// <summary>Общие статические LOD головы; персональные оттенки хранятся только в property block.</summary>
    [DisallowMultipleComponent]
    public sealed class TexturedAvatarHead : MonoBehaviour
    {
        public const string ResourcePath = "DevGame/HeadsV1/Male";

        [Serializable]
        public sealed class LodVisual
        {
            public MeshFilter Filter;
            public MeshRenderer Renderer;
            public Mesh[] HairShapes = Array.Empty<Mesh>();
        }

        [SerializeField] LodVisual[] lods = Array.Empty<LodVisual>();
        static readonly int SkinTintId = Shader.PropertyToID("_SkinTint");
        static readonly int HairTintId = Shader.PropertyToID("_HairTint");
        static readonly Color DarkHair = new Color(.45f, .34f, .26f, 1);
        static readonly Color LightHair = new Color(1.25f, .95f, .57f, 1);
        MaterialPropertyBlock block;
        int hair;
        Color skin = Color.white;
        bool covered;

        public bool IsReady
        {
            get
            {
                if (lods == null || lods.Length != 3) return false;
                foreach (var lod in lods)
                {
                    if (lod == null || lod.Filter == null || lod.Renderer == null ||
                        lod.HairShapes == null || lod.HairShapes.Length != 8) return false;
                    foreach (var mesh in lod.HairShapes) if (mesh == null) return false;
                    var materials = lod.Renderer.sharedMaterials;
                    if (materials.Length == 0) return false;
                    foreach (var material in materials)
                        if (material == null || !material.HasProperty(SkinTintId) || !material.HasProperty(HairTintId)) return false;
                }
                return true;
            }
        }

        // Вызывается Editor-builder только для нового resource prefab.
        public void SetVisuals(LodVisual[] visuals) { lods = visuals; }

        public void Configure(Color skinTint, int hairIndex, bool hairCovered)
        {
            skin = skinTint;
            hair = Mathf.Clamp(hairIndex, 0, 15);
            covered = hairCovered;
            Refresh();
        }

        public void SetHairCovered(bool hairCovered)
        {
            if (covered == hairCovered) return;
            covered = hairCovered;
            Refresh();
        }

        void Refresh()
        {
            if (!IsReady) return;
            int style = covered ? 0 : hair % 8;
            if (block == null) block = new MaterialPropertyBlock();
            foreach (var lod in lods)
            {
                lod.Filter.sharedMesh = lod.HairShapes[style];
                // Одна общая текстура и материал на всех персонажей; глаза/зубы исключены RG-маской.
                lod.Renderer.GetPropertyBlock(block);
                block.SetColor(SkinTintId, skin);
                block.SetColor(HairTintId, hair < 8 ? DarkHair : LightHair);
                lod.Renderer.SetPropertyBlock(block);
            }
        }
    }
}
