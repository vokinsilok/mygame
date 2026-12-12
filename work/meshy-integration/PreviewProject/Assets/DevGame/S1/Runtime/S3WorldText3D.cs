using UnityEngine;

namespace DevGame.S1
{
    // Материал принадлежит этой надписи; общий Font.material не изменяется.
    [DisallowMultipleComponent]
    public sealed class S3WorldText3D : MonoBehaviour
    {
        public TextMesh Target;
        public Shader ShaderTemplate;

        [Min(0), Tooltip("Максимальная ширина в локальных единицах родителя TextMesh; 0 — без ограничения.")]
        public float Width;
        [Min(0), Tooltip("Максимальная высота в локальных единицах родителя TextMesh; 0 — без ограничения.")]
        public float Height;

        // В Editor сохраняются только asset/component references, без временного материала.
        public void Configure(TextMesh text, Shader shader)
        {
#if !UNITY_SERVER
            if (Application.isPlaying) Release();
#endif
            Target = text;
            ShaderTemplate = shader;
#if !UNITY_SERVER
            if (Application.isPlaying && isActiveAndEnabled) Apply(true);
#endif
        }

#if !UNITY_SERVER
        const int FitFrameBudget = 8;
        TextMesh activeText;
        MeshRenderer textRenderer;
        Material ownedMaterial, previousMaterial;
        Vector3 initialScale, fittedScale;
        bool subscribed, fitted, validBounds;
        int fitFramesRemaining;

        void OnEnable()
        {
            if (Application.isPlaying) Apply(false);
        }

        void Start()
        {
            if (Application.isPlaying) Apply(true);
        }

        void Apply(bool reportMissing)
        {
            if (ownedMaterial != null) return;
            if (Target == null) Target = GetComponent<TextMesh>();
            if (Target == null || Target.font == null || ShaderTemplate == null)
            {
                if (reportMissing) Debug.LogError("S3_WORLD_TEXT_NOT_CONFIGURED: нужны TextMesh, Font и ShaderTemplate.", this);
                return;
            }
            var renderer = Target.GetComponent<MeshRenderer>();
            if (renderer == null)
            {
                if (reportMissing) Debug.LogError("S3_WORLD_TEXT_RENDERER_MISSING", this);
                return;
            }

            activeText = Target;
            textRenderer = renderer;
            previousMaterial = textRenderer.sharedMaterial;
            initialScale = activeText.transform.localScale;
            fitted = false;
            ownedMaterial = new Material(ShaderTemplate)
            {
                name = "S3 world text / " + activeText.name,
                hideFlags = HideFlags.DontSave
            };
            ownedMaterial.SetColor("_Color", Color.white);
            textRenderer.sharedMaterial = ownedMaterial;
            Font.textureRebuilt += OnFontTextureRebuilt;
            subscribed = true;

            activeText.font.RequestCharactersInTexture(activeText.text, activeText.fontSize, activeText.fontStyle);
            SyncAtlas();
            ScheduleFit();
        }

        void OnFontTextureRebuilt(Font rebuilt)
        {
            if (activeText == null || rebuilt != activeText.font) return;
            SyncAtlas();
            ScheduleFit();
        }

        void SyncAtlas()
        {
            if (ownedMaterial == null || activeText == null || activeText.font == null) return;
            var fontMaterial = activeText.font.material;
            ownedMaterial.mainTexture = fontMaterial != null ? fontMaterial.mainTexture : null;
            if (textRenderer != null) textRenderer.sharedMaterial = ownedMaterial;
        }

        void ScheduleFit()
        {
            validBounds = false;
            fitFramesRemaining = activeText != null && !string.IsNullOrEmpty(activeText.text)
                && (PositiveFinite(Width) || PositiveFinite(Height)) ? FitFrameBudget : 0;
        }

        void LateUpdate()
        {
            if (fitFramesRemaining == 0) return;
            --fitFramesRemaining;
            if (TryFit()) validBounds = true;
            if (fitFramesRemaining == 0 && !validBounds)
                Debug.LogWarning("S3_WORLD_TEXT_BOUNDS_UNAVAILABLE: за 8 кадров не получены пригодные границы, масштаб не пересчитан.", this);
        }

        bool TryFit()
        {
            if (activeText == null || textRenderer == null) return false;
            Vector3 size = textRenderer.localBounds.size;
            float width = size.x * Mathf.Abs(initialScale.x);
            float height = size.y * Mathf.Abs(initialScale.y);
            if (!PositiveFinite(width) || !PositiveFinite(height)) return false;

            // Границы mesh и исходный localScale дают размер в системе родителя,
            // в которой заданы размеры физической панели. Увеличения текста нет.
            float factor = 1;
            if (PositiveFinite(Width)) factor = Mathf.Min(factor, Width / width);
            if (PositiveFinite(Height)) factor = Mathf.Min(factor, Height / height);
            fittedScale = initialScale * factor;
            activeText.transform.localScale = fittedScale;
            fitted = true;
            return true;
        }

        static bool PositiveFinite(float value)
        {
            return value > 0 && !float.IsNaN(value) && !float.IsInfinity(value);
        }

        void OnDisable() { Release(); }
        void OnDestroy() { Release(); }

        void Release()
        {
            if (subscribed) Font.textureRebuilt -= OnFontTextureRebuilt;
            subscribed = false;
            fitFramesRemaining = 0;
            if (textRenderer != null && ownedMaterial != null && textRenderer.sharedMaterial == ownedMaterial)
                textRenderer.sharedMaterial = previousMaterial;
            if (activeText != null && fitted && activeText.transform.localScale == fittedScale)
                activeText.transform.localScale = initialScale;
            if (ownedMaterial != null) Destroy(ownedMaterial);
            ownedMaterial = null;
            previousMaterial = null;
            textRenderer = null;
            activeText = null;
            fitted = false;
        }
#endif
    }
}
