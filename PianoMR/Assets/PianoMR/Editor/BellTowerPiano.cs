using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// The Bells of Moscow piano case (ChatGPT's design: dark wood, brass, carved scrollwork panels, an arched cathedral
    /// panel, tapered legs, floor pedals), built and baked by tools/blender/bell_tower_piano.py --export into
    /// Models/BellTower_PianoCase.fbx (keyboard space) and one texture set, Textures/PianoCase. Puts it under the
    /// PianoMount in place of the blockout case (which is kept, switched off, as "Piano Case (blockout)"), with a URP
    /// Lit material from the textures, lightmapped like the rest of the belfry. Run Generate Lighting afterwards.
    /// </summary>
    public static class BellTowerPiano
    {
        const string ModelPath = "Assets/PianoMR/Models/BellTower_PianoCase.fbx";
        const string Script = "tools/blender/bell_tower_piano.py --export";

        [MenuItem("PianoMR/Environments/Bell Tower/Place Piano Case", false, 12)]
        public static void Place()
        {
            if (!BellTowerBlockout.OpenScene(out var scene, out var env)) return;
            if (env.pianoMount == null) { Debug.LogError("[PianoMR] The EnvironmentRoot has no PianoMount."); return; }
            string root = System.IO.Path.GetDirectoryName(scene.path).Replace('\\', '/');
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null) { Debug.LogError($"[PianoMR] {ModelPath} not found. Run {Script}."); return; }
            var mat = CaseMaterial(root);
            if (mat == null) return;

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

            const StaticEditorFlags flags = StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic |
                                            StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic |
                                            StaticEditorFlags.OccludeeStatic;
            foreach (var r in current.GetComponentsInChildren<MeshRenderer>(true))
            {
                Undo.RecordObject(r, "Piano case");
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.On;
                r.receiveGI = ReceiveGI.Lightmaps;
                GameObjectUtility.SetStaticEditorFlags(r.gameObject, flags);
                var so = new SerializedObject(r);
                so.FindProperty("m_ScaleInLightmap").floatValue = 2f;   // it's right under your hands
                so.ApplyModifiedProperties();
            }

            Selection.activeGameObject = current.gameObject;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[PianoMR] Piano case placed under the PianoMount (the blockout case is switched off). Scene saved. " +
                      "Run Generate Lighting so it gets its lightmap.");
        }

        /// <summary>M_BoM_PianoCase: URP Lit with the baked set (BaseColor, Normal, MetSmooth, AO), rebuilt each run.</summary>
        static Material CaseMaterial(string root)
        {
            string tex = root + "/Textures/PianoCase/PianoCase";
            var baseMap = ImportTexture(tex + "_BaseColor.png", true, false, 4096);
            var normal = ImportTexture(tex + "_Normal.png", false, true, 4096);
            var metSmooth = ImportTexture(tex + "_MetSmooth.png", false, false, 4096);
            var ao = ImportTexture(tex + "_AO.png", false, false, 2048);
            if (baseMap == null || normal == null || metSmooth == null || ao == null) return null;

            string path = $"{root}/Materials/M_BoM_PianoCase.mat";
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(lit) { name = "M_BoM_PianoCase" }; AssetDatabase.CreateAsset(m, path); }
            m.shader = lit;
            m.shaderKeywords = new string[0];
            m.SetTexture("_BaseMap", baseMap); m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP");
            m.SetTexture("_MetallicGlossMap", metSmooth); m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_Metallic", 1f); m.SetFloat("_Smoothness", 1f); m.SetFloat("_SmoothnessTextureChannel", 0f);
            m.SetTexture("_OcclusionMap", ao); m.SetFloat("_OcclusionStrength", 1f); m.EnableKeyword("_OCCLUSIONMAP");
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
    }
}
