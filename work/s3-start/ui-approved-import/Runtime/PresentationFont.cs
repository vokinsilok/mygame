using System;
using TMPro;
using UnityEngine;

namespace DevGame.Presentation
{
    public static class PresentationFont
    {
        // Создать один раз при старте client UI; время жизни — до удаления всех views.
        // Для player build TMP shader/material должен быть включён интегратором.
        public static TMP_FontAsset CreateBundled()
        {
            var source = Resources.Load<Font>("DevGamePresentation/PT_Sans-Web-Regular");
            if (source == null) throw new InvalidOperationException("Bundled PT Sans font was not imported.");
            var asset = TMP_FontAsset.CreateFontAsset(source);
            if (asset == null) throw new InvalidOperationException("Could not create a TMP font asset from PT Sans.");
            asset.name = "DevGame Interface Runtime";
            if (!asset.HasCharacters("АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдеёжзийклмнопрстуфхцчшщъыьэюя0123456789₽%×•…", out uint[] missing, true, true))
            {
                DestroyRuntime(asset);
                throw new InvalidOperationException("Bundled TMP atlas could not provide the required Cyrillic UI glyphs.");
            }
            return asset;
        }
        public static void DestroyRuntime(TMP_FontAsset asset)
        {
            if (asset == null) return;
            if (asset.atlasTextures != null)
                foreach (var texture in asset.atlasTextures) if (texture != null) UnityEngine.Object.Destroy(texture);
            if (asset.material != null) UnityEngine.Object.Destroy(asset.material);
            UnityEngine.Object.Destroy(asset);
        }
    }
}
