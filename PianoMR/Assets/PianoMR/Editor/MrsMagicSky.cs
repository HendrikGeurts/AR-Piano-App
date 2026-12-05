using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Step 4 of Mrs Magic, part 1: the far sky and the sea of clouds, a full 360-degree sky stitched from four ChatGPT
    /// paintings (ahead, right, behind, left; each continues the one before it) by tools/sky_panorama.py into
    /// Sky/Sky_Backdrop360.png. The pieces' placement is in Sky/Sky_Pieces.json, with the haze just above the horizon
    /// ahead, which becomes the fog colour. Only the skybox, no curved screen: a screen's edges would show against the
    /// blends. Everything near (the summit, the 3D clouds round its flanks) stands in front of it. Switches off the
    /// blockout's stand-in clouds and peaks (Blockout/Clouds, Blockout/Peaks) and removes the earlier single-painting
    /// screen and its files. Run Generate Lighting afterwards so reflections and ambient pick up the new sky.
    /// </summary>
    public static class MrsMagicSky
    {
        const string SkyTexture = MrsMagicBlockout.Dir + "/Sky/Sky_Backdrop360.png";
        const string PiecesFile = MrsMagicBlockout.Dir + "/Sky/Sky_Pieces.json";
        const string SkyMaterial = MrsMagicBlockout.Dir + "/Materials/M_MM_Sky.mat";
        const float Exposure = 1f;

        [System.Serializable]
        class Pieces { public float[] haze; }

        // the earlier single-painting screen (SkyBackdrop), replaced by the stitched sky
        static readonly string[] Obsolete =
        {
            MrsMagicBlockout.Dir + "/Materials/M_MM_Backdrop.mat",
            MrsMagicBlockout.Dir + "/Meshes/SkyBackdrop.asset",
            MrsMagicBlockout.Dir + "/Meshes",
            MrsMagicBlockout.Dir + "/Backdrop",
        };

        [MenuItem("PianoMR/Environments/Mrs Magic/Apply 360 Sky", false, 2)]
        public static void Apply()
        {
            if (!MrsMagicBlockout.OpenScene(out var scene, out var env)) return;
            var sky = ImportSky();
            if (sky == null)
            {
                Debug.LogError($"[PianoMR] {SkyTexture} not found. Run: python tools/sky_panorama.py {PiecesFile}");
                return;
            }
            var world = env.transform.Find("World") ?? env.transform;

            // the sky material (Skybox/Panoramic: rotation 0 looks at u = 0.25, where sky_panorama.py puts straight ahead)
            var mat = AssetDatabase.LoadAssetAtPath<Material>(SkyMaterial);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Skybox/Panoramic")) { name = "M_MM_Sky" };
                AssetDatabase.CreateAsset(mat, SkyMaterial);
            }
            Undo.RecordObject(mat, "Mrs Magic sky");
            mat.shader = Shader.Find("Skybox/Panoramic");
            mat.SetTexture("_MainTex", sky);
            mat.SetFloat("_Mapping", 1f);      // latitude-longitude
            mat.SetFloat("_ImageType", 0f);    // 360 degrees
            mat.SetFloat("_MirrorOnBack", 0f);
            mat.SetFloat("_Layout", 0f);       // no stereo layout
            mat.SetFloat("_Rotation", 0f);
            mat.SetFloat("_Exposure", Exposure);
            mat.SetColor("_Tint", new Color(0.5f, 0.5f, 0.5f, 0.5f));  // 0.5 = unchanged
            EditorUtility.SetDirty(mat);

            var previous = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(scene);
            RenderSettings.skybox = mat;
            var pieces = new Pieces();
            if (System.IO.File.Exists(PiecesFile)) JsonUtility.FromJsonOverwrite(System.IO.File.ReadAllText(PiecesFile), pieces);
            if (pieces.haze != null && pieces.haze.Length >= 3)
                RenderSettings.fogColor = new Color(pieces.haze[0], pieces.haze[1], pieces.haze[2]);
            if (previous.IsValid() && previous != scene) SceneManager.SetActiveScene(previous);

            foreach (var name in new[] { "Blockout/Clouds", "Blockout/Peaks" })
            {
                var t = world.Find(name);
                if (t == null || !t.gameObject.activeSelf) continue;
                Undo.RecordObject(t.gameObject, "Mrs Magic sky");
                t.gameObject.SetActive(false);
            }

            // the old screen and its files
            var screen = world.Find("Sky Backdrop");
            if (screen != null) Undo.DestroyObjectImmediate(screen.gameObject);
            foreach (var path in Obsolete)
                if (AssetDatabase.IsValidFolder(path) || AssetDatabase.LoadMainAssetAtPath(path) != null)
                    AssetDatabase.DeleteAsset(path);
            AssetDatabase.SaveAssets();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[PianoMR] Mrs Magic 360 sky applied, fog set to its haze, the blockout's clouds and peaks switched " +
                      "off, the old backdrop screen removed. Scene saved. Run Generate Lighting so reflections show the new sky.");
        }

        /// <summary>The stitched sky: full size (8192, about 23 pixels a degree, close to the Quest 3's), wrapping
        /// round, no mipmaps (they draw a seam where the panorama wraps), high-quality ASTC on the Quest.</summary>
        static Texture2D ImportSky()
        {
            if (AssetImporter.GetAtPath(SkyTexture) is TextureImporter ti)
            {
                var android = ti.GetPlatformTextureSettings("Android");
                bool changed = ti.mipmapEnabled || ti.maxTextureSize != 8192 || ti.wrapModeU != TextureWrapMode.Repeat ||
                               !android.overridden || android.maxTextureSize != 8192 ||
                               android.format != TextureImporterFormat.ASTC_4x4 || ti.npotScale != TextureImporterNPOTScale.None;
                ti.textureType = TextureImporterType.Default;
                ti.textureShape = TextureImporterShape.Texture2D;
                ti.sRGBTexture = true;
                ti.mipmapEnabled = false;
                ti.wrapModeU = TextureWrapMode.Repeat;
                ti.wrapModeV = TextureWrapMode.Clamp;
                ti.filterMode = FilterMode.Bilinear;
                ti.npotScale = TextureImporterNPOTScale.None;
                ti.maxTextureSize = 8192;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                android.overridden = true; android.maxTextureSize = 8192;
                android.format = TextureImporterFormat.ASTC_4x4; android.compressionQuality = 100;
                ti.SetPlatformTextureSettings(android);
                if (changed) ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(SkyTexture);
        }
    }
}
