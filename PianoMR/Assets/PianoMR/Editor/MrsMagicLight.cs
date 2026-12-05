using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Step 7 of Mrs Magic: the light, following Light_Layout.json. The sun stays where the sky painting has it (low,
    /// ahead, a little right: a backlight); this sets its colour and strength, the ambient light, a warm haze over the
    /// meadow (exponential fog, golden towards the sun on the grass and flowers) and the grass shader's light (rim,
    /// translucency, haze glow) on M_MM_Grass. Then it regenerates the scene's lighting (reflections and ambient from
    /// the sky; there are no lightmaps: the grass and flowers are built when the scene loads, the ground is lit
    /// in realtime by the sun) and renders previews to tools/blender/previews/mrsmagic_light_*.png.
    /// Mrs Magic > Grass applies the grass part again after it remakes the material.
    /// Headless: -executeMethod PianoMR.EditorTools.MrsMagicLight.Batch
    /// </summary>
    public static class MrsMagicLight
    {
        const string LayoutPath = MrsMagicBlockout.Dir + "/Light_Layout.json";

        [System.Serializable]
        class Layout
        {
            public float[] sunEuler, sunColor, ambientSky, ambientEquator, ambientGround, fogColor;
            public float sunIntensity, sunShadowStrength, fogDensity;
            public Grass grass;
        }

        [System.Serializable]
        class Grass
        {
            public float ambient, wrap, translucency, transPower, transRoot, rootDark, rim, rimPower, hazeSun, hazeSunPower;
            public float[] transTint, hazeSunColor;
        }

        [MenuItem("PianoMR/Environments/Mrs Magic/Light", false, 9)]
        public static void Run()
        {
            if (!Apply(out var scene)) return;
            if (SceneManager.sceneCount > 1)
                Debug.LogWarning("[PianoMR] Other scenes are open next to " + scene.name + ": lighting not regenerated (it would mix them).");
            else if (Lightmapping.Bake()) EditorSceneManager.SaveScene(scene);
            MrsMagicVolumetricClouds.RenderPreviews("light", far: false);
        }

        public static void Batch() => Run();

        static Layout Load() => JsonUtility.FromJson<Layout>(File.ReadAllText(LayoutPath));

        static bool Apply(out Scene scene)
        {
            if (!MrsMagicBlockout.OpenScene(out scene, out var env)) return false;
            var L = Load();

            var sun = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Light>(true))
                .FirstOrDefault(x => x.type == LightType.Directional);
            if (sun == null) { Debug.LogError("[PianoMR] No sun in " + scene.name + ": run Mrs Magic > Build Blockout first."); return false; }
            Undo.RecordObjects(new Object[] { sun, sun.transform }, "Mrs Magic light");
            sun.transform.rotation = Quaternion.Euler(L.sunEuler[0], L.sunEuler[1], L.sunEuler[2]);
            sun.color = C(L.sunColor);
            sun.intensity = L.sunIntensity;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = L.sunShadowStrength;
            RenderSettings.sun = sun;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = C(L.ambientSky);
            RenderSettings.ambientEquatorColor = C(L.ambientEquator);
            RenderSettings.ambientGroundColor = C(L.ambientGround);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = L.fogDensity;
            RenderSettings.fogColor = C(L.fogColor);

            var mat = AssetDatabase.LoadAssetAtPath<Material>(MrsMagicBlockout.Dir + "/Materials/M_MM_Grass.mat");
            if (mat != null) ApplyGrass(mat);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[PianoMR] Mrs Magic light: sun {L.sunIntensity}, haze density {L.fogDensity}, rim {L.grass.rim}, haze glow {L.grass.hazeSun}.");
            return true;
        }

        /// <summary>The grass shader's light from Light_Layout.json (does nothing if there is none yet).</summary>
        internal static void ApplyGrass(Material mat)
        {
            if (!File.Exists(LayoutPath)) return;
            var g = Load().grass;
            mat.SetFloat("_Ambient", g.ambient);
            mat.SetFloat("_Wrap", g.wrap);
            mat.SetFloat("_Translucency", g.translucency);
            mat.SetFloat("_TransPower", g.transPower);
            mat.SetFloat("_TransRoot", g.transRoot);
            mat.SetColor("_TransTint", C(g.transTint));
            mat.SetFloat("_RootDark", g.rootDark);
            mat.SetFloat("_Rim", g.rim);
            mat.SetFloat("_RimPower", g.rimPower);
            mat.SetFloat("_HazeSun", g.hazeSun);
            mat.SetColor("_HazeSunColor", C(g.hazeSunColor));
            mat.SetFloat("_HazeSunPower", g.hazeSunPower);
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssetIfDirty(mat);
        }

        static Color C(float[] c) => new Color(c[0], c[1], c[2]);
    }
}
