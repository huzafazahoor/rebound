using UnityEditor;
using UnityEngine;

namespace TankArena.EditorTools
{
    /// <summary>
    /// Import settings for everything under Art/. Kenney's retina tiles are 128 px, so 128 pixels
    /// per unit makes one arena tile one world unit, matching the simulation.
    /// </summary>
    public sealed class SpriteImport : AssetPostprocessor
    {
        private const string ArtRoot = "Assets/TankArena/Art/";
        public const float PixelsPerUnit = 128f;

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(ArtRoot)) return;

            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = PixelsPerUnit;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            string file = System.IO.Path.GetFileNameWithoutExtension(assetPath);

            // Floor tiles are drawn in Tiled mode, which needs a full-rect mesh.
            settings.spriteMeshType = file.StartsWith("tile") ? SpriteMeshType.FullRect : SpriteMeshType.Tight;

            // Barrels rotate around their base, which sits over the tank's centre.
            if (file.Contains("_barrel"))
            {
                settings.spriteAlignment = (int)SpriteAlignment.Custom;
                settings.spritePivot = new Vector2(0.5f, 0.12f);
            }
            else
            {
                settings.spriteAlignment = (int)SpriteAlignment.Center;
            }

            importer.SetTextureSettings(settings);
        }
    }
}
