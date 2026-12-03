using UnityEditor;
using UnityEngine;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Import settings for environment skies in <c>Environments/&lt;Name&gt;/Sky/</c>, applied on a file's
    /// first import (changes in the inspector stick afterwards):
    /// <list type="bullet">
    /// <item>PNG / JPG: the visible 360° sky (equirectangular, for Skybox/Panoramic). Full 8K, no
    /// mipmaps (at 8K the sky is about as sharp as the Quest 3's display, so it never shrinks),
    /// ASTC 4x4 on Android so night-sky gradients don't band.</item>
    /// <item>EXR / HDR: only for lighting and reflections, imported as a 512 HDR cubemap.</item>
    /// </list>
    /// </summary>
    class SkyImportSettings : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/PianoMR/Environments/") || !assetPath.Contains("/Sky/")) return;
            var importer = (TextureImporter)assetImporter;
            if (!importer.importSettingsMissing) return;

            string ext = System.IO.Path.GetExtension(assetPath).ToLowerInvariant();
            if (ext == ".exr" || ext == ".hdr")
            {
                importer.textureShape = TextureImporterShape.TextureCube;
                importer.generateCubemap = TextureImporterGenerateCubemap.Cylindrical;
                importer.maxTextureSize = 512;
                importer.mipmapEnabled = true;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                return;
            }

            importer.textureType = TextureImporterType.Default;
            importer.textureShape = TextureImporterShape.Texture2D;
            importer.sRGBTexture = true;
            importer.mipmapEnabled = false;
            importer.wrapModeU = TextureWrapMode.Repeat; // the left and right edges meet behind you
            importer.wrapModeV = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.anisoLevel = 0;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.maxTextureSize = 8192;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SetPlatformTextureSettings(new TextureImporterPlatformSettings
            {
                name = "Android",
                overridden = true,
                maxTextureSize = 8192,
                format = TextureImporterFormat.ASTC_4x4,
                compressionQuality = 100,
            });
        }
    }
}
