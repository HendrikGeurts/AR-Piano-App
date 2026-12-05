using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// The Mrs Magic piano case (a vintage French painted piano: cream paint, gold trim, cabriole legs, a lyre), built
    /// by tools/blender/mrs_magic_piano.py into Models/MrsMagic_PianoCase.fbx (keyboard space). Puts it under the
    /// PianoMount in place of the blockout case (kept, switched off, as "Piano Case (blockout)").
    /// Painted (mrs_magic_piano.py --export): one submesh with a baked texture set (Textures/PianoCase), given the URP
    /// Lit material M_MM_PianoCase. Clay (--look clay --export-clay): three submeshes (paint, gold, felt) given plain
    /// materials. Lit by the realtime sun like the meadow (no lightmap). Lifts the bar stream just over the case's
    /// deck (15 mm above the keys).
    /// </summary>
    public static class MrsMagicPiano
    {
        const string ModelPath = "Assets/PianoMR/Models/MrsMagic_PianoCase.fbx";
        const string ThemePath = "Assets/PianoMR/Themes/Theme_MrsMagic.asset";
        const string Script = "tools/blender/mrs_magic_piano.py --export";
        static readonly Color BounceLight = new Color(0.34f, 0.27f, 0.17f);   // times the paint colour

        [MenuItem("PianoMR/Environments/Mrs Magic/Place Piano Case", false, 11)]
        public static void Place()
        {
            if (!MrsMagicBlockout.OpenScene(out var scene, out var env)) return;
            if (env.pianoMount == null) { Debug.LogError("[PianoMR] The EnvironmentRoot has no PianoMount."); return; }
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null) { Debug.LogError($"[PianoMR] {ModelPath} not found. Run {Script}."); return; }
            string root = System.IO.Path.GetDirectoryName(scene.path).Replace('\\', '/');
            var modelMesh = model.GetComponentInChildren<MeshFilter>(true);
            bool baked = modelMesh != null && modelMesh.sharedMesh != null && modelMesh.sharedMesh.subMeshCount == 1;
            Material[] mats;
            if (baked)
            {
                var m = CaseMaterial(root);
                if (m == null) return;
                mats = new[] { m };
            }
            else mats = new[]
            {
                Lit(root, "M_MM_CasePaint", new Color(0.93f, 0.87f, 0.77f), 0f, 0.35f),   // #F3E6D2-ish cream
                Lit(root, "M_MM_CaseGold", new Color(0.86f, 0.66f, 0.36f), 1f, 0.62f),
                Lit(root, "M_MM_CaseFelt", new Color(0.35f, 0.1f, 0.12f), 0f, 0.05f),
            };

            // the blockout case stays in the scene, switched off; the new one takes its name
            var mount = env.pianoMount;
            Transform current = null;
            foreach (Transform t in mount)
            {
                if (t.name != "Piano Case") continue;
                if (PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject) == model) current = t;
                else
                {
                    Undo.RecordObject(t.gameObject, "Piano case");
                    t.name = "Piano Case (blockout)";
                    t.gameObject.SetActive(false);
                }
            }
            var old = mount.Find("Piano Case (blockout)");
            if (old != null) old.gameObject.SetActive(false);
            if (current == null)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(model, scene);
                Undo.RegisterCreatedObjectUndo(go, "Piano case");
                go.name = "Piano Case";
                go.transform.SetParent(mount, false);
                current = go.transform;
            }
            current.localPosition = Vector3.zero;
            current.localRotation = Quaternion.identity;
            current.localScale = Vector3.one;

            const StaticEditorFlags flags = StaticEditorFlags.ReflectionProbeStatic | StaticEditorFlags.BatchingStatic |
                                            StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic;
            foreach (var r in current.GetComponentsInChildren<MeshRenderer>(true))
            {
                Undo.RecordObject(r, "Piano case");
                var mf = r.GetComponent<MeshFilter>();
                int n = mf != null && mf.sharedMesh != null ? mf.sharedMesh.subMeshCount : 1;
                var use = new Material[n];
                for (int i = 0; i < n; i++) use[i] = mats[Mathf.Min(i, mats.Length - 1)];
                r.sharedMaterials = use;
                r.shadowCastingMode = ShadowCastingMode.On;
                r.receiveShadows = true;
                r.receiveGI = ReceiveGI.LightProbes;
                GameObjectUtility.SetStaticEditorFlags(r.gameObject, flags);
            }

            // the bars glide just over the deck (15 mm above the keys), like Clair de Lune's
            var theme = AssetDatabase.LoadAssetAtPath<SongTheme>(ThemePath);
            if (theme != null && theme.streamHeight < 0.017f)
            {
                Undo.RecordObject(theme, "Piano case");
                theme.streamHeight = 0.017f;
                EditorUtility.SetDirty(theme);
                AssetDatabase.SaveAssets();
            }

            Selection.activeGameObject = current.gameObject;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[PianoMR] Mrs Magic piano case placed under the PianoMount (the blockout case is switched off). Scene saved.");
            MrsMagicVolumetricClouds.RenderPreviews("piano", far: false);
            Shots();
        }

        /// <summary>The case itself in the meadow: 3/4 from the front left at standing height, and close at the
        /// keys' left end (mrsmagic_piano_case34 / _caseclose.png).</summary>
        public static void Shots()
        {
            if (!MrsMagicBlockout.OpenScene(out _, out var env) || env.pianoMount == null) return;
            var m = env.pianoMount;
            Vector3 P(float x, float y, float z) => m.TransformPoint(new Vector3(x, y, z));
            Quaternion Look(Vector3 from, Vector3 to) => Quaternion.LookRotation(to - from, Vector3.up);
            var eye = P(-0.9f, 0.55f, -1.5f);
            MrsMagicVolumetricClouds.RenderShot("piano_case34", eye, Look(eye, P(0.55f, -0.3f, 0.2f)), 50f);
            eye = P(-0.3f, 0.12f, -0.45f);
            MrsMagicVolumetricClouds.RenderShot("piano_caseclose", eye, Look(eye, P(0.15f, -0.1f, 0.05f)), 50f);
        }

        public static void Batch() => Place();

        /// <summary>M_MM_PianoCase: URP Lit with the baked set (BaseColor, Normal, MetSmooth, AO), rebuilt each run.</summary>
        static Material CaseMaterial(string root)
        {
            string tex = root + "/Textures/PianoCase/PianoCase";
            var baseMap = ImportTexture(tex + "_BaseColor.png", true, false, 4096);
            var normal = ImportTexture(tex + "_Normal.png", false, true, 4096);
            var metSmooth = ImportTexture(tex + "_MetSmooth.png", false, false, 4096);
            var ao = ImportTexture(tex + "_AO.png", false, false, 2048);
            if (baseMap == null || normal == null || metSmooth == null || ao == null) return null;

            string path = $"{root}/Materials/M_MM_PianoCase.mat";
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(lit) { name = "M_MM_PianoCase" }; AssetDatabase.CreateAsset(m, path); }
            m.shader = lit;
            m.shaderKeywords = new string[0];
            m.SetTexture("_BaseMap", baseMap); m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP");
            m.SetTexture("_MetallicGlossMap", metSmooth); m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_Metallic", 1f); m.SetFloat("_Smoothness", 1f); m.SetFloat("_SmoothnessTextureChannel", 0f);
            m.SetTexture("_OcclusionMap", ao); m.SetFloat("_OcclusionStrength", 1f); m.EnableKeyword("_OCCLUSIONMAP");
            // a little warm light of its own (the paint's colour), like light bounced off the sunlit meadow: the sun
            // is low behind the piano, so the faces you see only get the pink sky and the cream read dusty pink;
            // the concept shows the case lit warm and ivory
            m.SetTexture("_EmissionMap", baseMap);
            m.SetColor("_EmissionColor", BounceLight);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssets();
            return m;
        }

        /// <summary>Import options for a baked texture: sRGB or data, normal map, mipmaps, ASTC 6x6 up to maxSize on the Quest.</summary>
        static Texture2D ImportTexture(string path, bool srgb, bool normal, int maxSize)
        {
            if (AssetImporter.GetAtPath(path) is TextureImporter ti)
            {
                var android = ti.GetPlatformTextureSettings("Android");
                bool changed = ti.sRGBTexture != srgb || (ti.textureType == TextureImporterType.NormalMap) != normal ||
                               ti.maxTextureSize != maxSize || !android.overridden || android.maxTextureSize != maxSize ||
                               android.format != TextureImporterFormat.ASTC_6x6;
                ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                ti.sRGBTexture = srgb;
                ti.mipmapEnabled = true;
                ti.anisoLevel = 4;
                ti.maxTextureSize = maxSize;
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.alphaIsTransparency = false;
                android.overridden = true;
                android.maxTextureSize = maxSize;
                android.format = TextureImporterFormat.ASTC_6x6;
                ti.SetPlatformTextureSettings(android);
                if (changed) ti.SaveAndReimport();
            }
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (t == null) Debug.LogError($"[PianoMR] Missing texture {path}. Run {Script} (and Ctrl+R in Unity).");
            return t;
        }

        /// <summary>A plain URP Lit material in the environment's Materials folder, created or updated.</summary>
        static Material Lit(string root, string name, Color color, float metallic, float smoothness)
        {
            string path = $"{root}/Materials/{name}.mat";
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(lit) { name = name }; AssetDatabase.CreateAsset(m, path); }
            m.shader = lit;
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
