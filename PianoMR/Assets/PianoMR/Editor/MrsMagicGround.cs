using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Step 5 of Mrs Magic, part 1: the meadow ground. tools/blender/meadow_ground.py builds the terrain
    /// (Models/MrsMagic_Meadow.fbx: the summit meadow as the blockout had it, and the mountain's flanks running down
    /// through the cloud sea, so no floor shows under the clouds) and its textures (Ground/: one painted texture over
    /// the whole mountain, grass to rock, and a tiled fine grass detail) from Ground_Layout.json. This menu sets the
    /// textures' import, makes M_MM_Meadow (URP Lit: the painted texture as base map, the grass as its detail map),
    /// places the terrain as "Meadow Ground" under World, hides the blockout's ground (its flower stand-ins stay until
    /// step 6), saves the scene and renders previews to tools/blender/previews/mrsmagic_ground_*.png.
    /// Headless: -executeMethod PianoMR.EditorTools.MrsMagicGround.Batch
    /// </summary>
    public static class MrsMagicGround
    {
        const string ModelPath = "Assets/PianoMR/Models/MrsMagic_Meadow.fbx";
        const string MeadowTex = MrsMagicBlockout.Dir + "/Ground/T_MM_Meadow.png";
        const string DetailTex = MrsMagicBlockout.Dir + "/Ground/T_MM_GrassDetail.png";
        const string MaterialFile = MrsMagicBlockout.Dir + "/Materials/M_MM_Meadow.mat";
        const string LayoutPath = MrsMagicBlockout.Dir + "/Ground_Layout.json";

        [System.Serializable] class Layout { public Tex texture; }
        [System.Serializable] class Tex { public float extent, detailTile; }

        [MenuItem("PianoMR/Environments/Mrs Magic/Meadow Ground", false, 5)]
        public static void Run()
        {
            if (Place()) MrsMagicVolumetricClouds.RenderPreviews("ground", far: true);
        }

        public static void Batch() => Run();

        static bool Place()
        {
            if (!MrsMagicBlockout.OpenScene(out var scene, out var env)) return false;
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null)
            {
                Debug.LogError($"[PianoMR] {ModelPath} not found. Run tools/blender/meadow_ground.py first (see the Mrs Magic DESIGN.md).");
                return false;
            }
            var layout = JsonUtility.FromJson<Layout>(System.IO.File.ReadAllText(LayoutPath));

            SetTextureImport(MeadowTex, srgb: true, maxSize: 4096, wrap: TextureWrapMode.Clamp);
            SetTextureImport(DetailTex, srgb: false, maxSize: 1024, wrap: TextureWrapMode.Repeat);   // the detail map is data: 0.5 = no change

            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialFile);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "M_MM_Meadow" };
                AssetDatabase.CreateAsset(mat, MaterialFile);
            }
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(MeadowTex));
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Smoothness", 0.08f);
            mat.SetFloat("_Metallic", 0f);
            mat.SetTexture("_DetailAlbedoMap", AssetDatabase.LoadAssetAtPath<Texture2D>(DetailTex));
            mat.SetFloat("_DetailAlbedoMapScale", 1f);
            float tiles = layout.texture.extent / layout.texture.detailTile;   // UV0 spans the texture's extent
            mat.SetTextureScale("_DetailAlbedoMap", new Vector2(tiles, tiles));
            mat.EnableKeyword("_DETAIL_MULX2");                                // what the Lit inspector sets for scale 1
            mat.DisableKeyword("_DETAIL_SCALED");
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();

            var world = env.transform.Find("World") ?? env.transform;
            var old = world.Find("Meadow Ground");
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
            var ground = (GameObject)PrefabUtility.InstantiatePrefab(model, scene);
            ground.name = "Meadow Ground";
            ground.transform.SetParent(world, false);
            Undo.RegisterCreatedObjectUndo(ground, "Meadow ground");
            foreach (var r in ground.GetComponentsInChildren<MeshRenderer>(true))
            {
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.On;
                r.receiveShadows = true;
            }
            foreach (var t in ground.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;

            // the blockout's ground goes (hidden, not deleted: Build Blockout would bring it back anyway)
            var blockGround = world.Find("Blockout/Meadow/Meadow_Ground");
            if (blockGround != null && blockGround.gameObject.activeSelf)
            {
                Undo.RecordObject(blockGround.gameObject, "Meadow ground");
                blockGround.gameObject.SetActive(false);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Selection.activeGameObject = ground;
            Debug.Log("[PianoMR] Mrs Magic meadow ground placed. Scene saved.");
            return true;
        }

        static void SetTextureImport(string path, bool srgb, int maxSize, TextureWrapMode wrap)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) { AssetDatabase.ImportAsset(path); imp = AssetImporter.GetAtPath(path) as TextureImporter; }
            if (imp == null) { Debug.LogError("[PianoMR] " + path + " not found. Run tools/blender/meadow_ground.py first."); return; }
            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = srgb;
            imp.mipmapEnabled = true;
            imp.wrapMode = wrap;
            imp.anisoLevel = 8;
            imp.maxTextureSize = maxSize;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            var android = imp.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.maxTextureSize = maxSize;
            android.format = TextureImporterFormat.ASTC_6x6;
            imp.SetPlatformTextureSettings(android);
            imp.SaveAndReimport();
        }
    }
}
