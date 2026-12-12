#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

namespace DevGame.S1.Editor
{
    /// <summary>Восемь прозрачных превью прежних предметов. Не меняет сцену или игровые prefab.</summary>
    public static class S3LegacyItemPreviews
    {
        public const string SpriteRoot = "Assets/Resources/DevGameItems";
        const string FrozenManifestSha256 = "e247ddf49a53cdf635f2bd4cac0c17acd185a20a6126a12eb13193d6e9d0df06";

#pragma warning disable CS0649
        [Serializable] sealed class Manifest
        {
            public int schemaVersion;
            public string pack;
            public Preview[] sprites;
        }
        [Serializable] sealed class Preview
        {
            public string itemType, path, sha256;
            public int templateId;
        }
#pragma warning restore CS0649

        [MenuItem("DevGame/S3/Import legacy item previews (8 sprites only)")]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("LEGACY_PREVIEWS_EDITOR_ONLY");
            string sourceRoot = Path.GetFullPath(Path.Combine(Application.dataPath,
                "../../../../assets-source/art-sample/item-previews-legacy-v1"));
            string manifestPath = Path.Combine(sourceRoot, "IMPORT.json");
            if (!File.Exists(manifestPath) || Hash(manifestPath) != FrozenManifestSha256)
                throw new InvalidDataException("LEGACY_PREVIEWS_MANIFEST_SHA");
            var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(manifestPath));
            var expected = new Dictionary<string, S1ItemTemplate>(StringComparer.Ordinal)
            {
                ["Rifle"] = S1ItemTemplate.Rifle, ["Magazine"] = S1ItemTemplate.Magazine,
                ["Torso"] = S1ItemTemplate.Torso, ["Pants"] = S1ItemTemplate.Pants,
                ["Boots"] = S1ItemTemplate.Boots, ["Backpack"] = S1ItemTemplate.Backpack,
                ["Knife"] = S1ItemTemplate.Knife, ["Saline"] = S1ItemTemplate.Saline
            };
            if (manifest == null || manifest.schemaVersion != 1 ||
                manifest.pack != "item-previews-legacy-v1" || manifest.sprites == null ||
                manifest.sprites.Length != expected.Count ||
                manifest.sprites.Any(s => s == null) ||
                manifest.sprites.Select(s => s.itemType).Distinct(StringComparer.Ordinal).Count() != expected.Count)
                throw new InvalidDataException("LEGACY_PREVIEWS_MANIFEST_SET");

            // Validate every input before copying the first image. File names are
            // the actual enum names consumed by Resources.Load<Sprite>.
            foreach (var sprite in manifest.sprites)
            {
                if (sprite.itemType == null || !expected.TryGetValue(sprite.itemType, out var template) ||
                    sprite.templateId != (int)template || sprite.path != "icons/" + sprite.itemType + ".png")
                    throw new InvalidDataException("LEGACY_PREVIEWS_TEMPLATE " + sprite.itemType);
                string source = Path.Combine(sourceRoot, sprite.path);
                if (!File.Exists(source) || Hash(source) != sprite.sha256)
                    throw new InvalidDataException("LEGACY_PREVIEWS_PNG_SHA " + sprite.itemType);
            }

            Directory.CreateDirectory(SpriteRoot);
            foreach (var sprite in manifest.sprites)
            {
                string path = SpriteRoot + "/" + sprite.itemType + ".png";
                // Existing .meta remains in place, preserving any assigned GUID.
                File.Copy(Path.Combine(sourceRoot, sprite.path), path, true);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) throw new InvalidOperationException("LEGACY_PREVIEWS_TEXTURE_IMPORTER " + path);
                importer.textureType = TextureImporterType.Sprite;
                importer.textureShape = TextureImporterShape.Texture2D;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 100;
                importer.spritePivot = new Vector2(.5f, .5f);
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.spriteMeshType = SpriteMeshType.FullRect;
                settings.spriteAlignment = (int)SpriteAlignment.Center;
                settings.spritePivot = new Vector2(.5f, .5f);
                importer.SetTextureSettings(settings);
                importer.sRGBTexture = true;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.isReadable = false;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.maxTextureSize = 512;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.crunchedCompression = false;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.SaveAndReimport();
                var loaded = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (loaded == null || loaded.texture.width != 512 || loaded.texture.height != 512)
                    throw new InvalidOperationException("LEGACY_PREVIEWS_SPRITE_UNAVAILABLE " + path);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("S3_LEGACY_ITEM_PREVIEWS_IMPORTED sprites=8 scene_assignment=unchanged native_visual=not_verified");
        }

        static string Hash(string path)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
        }
    }
}
#endif
