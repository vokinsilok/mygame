using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace DevGame.Presentation
{
    public static class PresentationFont
    {
        // Оба настоящих начертания получают SDF atlas/material через TMP.
        // Интегратор сохраняет штатные TMP shaders/Essential Resources в player.
        public static TMP_FontAsset CreateBundled()
        {
            var regular = Create("Regular");
            TMP_FontAsset semibold = null;
            try
            {
                semibold = Create("SemiBold");
                regular.fontWeightTable[6].regularTypeface = semibold;
                regular.fontWeightTable[7].regularTypeface = semibold;
                return regular;
            }
            catch { if (semibold != null) DestroySingle(semibold); DestroySingle(regular); throw; }
        }
        static TMP_FontAsset Create(string weight)
        {
            var source = Resources.Load<Font>("DevGamePresentation/RobotoCondensed-" + weight);
            if (source == null) throw new InvalidOperationException("Bundled Roboto Condensed " + weight + " was not imported.");
            var asset = TMP_FontAsset.CreateFontAsset(source);
            if (asset == null) throw new InvalidOperationException("TMP could not create Roboto Condensed " + weight + ".");
            asset.name = "DevGame Interface " + weight + " Runtime";
            if (!asset.HasCharacters("АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдеёжзийклмнопрстуфхцчшщъыьэюя0123456789₽%×•…—", out uint[] missing, true, true))
            { DestroySingle(asset); throw new InvalidOperationException("Bundled UI font lacks required Cyrillic glyphs."); }
            return asset;
        }
        // Только для объектов CreateBundled, после уничтожения всех использующих views.
        public static void DestroyRuntime(TMP_FontAsset asset)
        {
            if (asset == null) return;
            var children = new HashSet<TMP_FontAsset>();
            foreach (var pair in asset.fontWeightTable)
                if (pair.regularTypeface != null && pair.regularTypeface != asset) children.Add(pair.regularTypeface);
            foreach (var child in children) DestroySingle(child);
            DestroySingle(asset);
        }
        static void DestroySingle(TMP_FontAsset asset)
        {
            if (asset.atlasTextures != null) foreach (var texture in asset.atlasTextures) if (texture != null) UnityEngine.Object.Destroy(texture);
            if (asset.material != null) UnityEngine.Object.Destroy(asset.material);
            UnityEngine.Object.Destroy(asset);
        }
    }
}
