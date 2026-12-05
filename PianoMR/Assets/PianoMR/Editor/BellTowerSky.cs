using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Step 3 of the Bell Tower build: puts the Blockade Labs night-storm panorama on the sky, turns it so the
    /// gold-domed cathedral and the city sit in the front opening (just right of centre), makes the light read
    /// as night and adds violet storm fog. Settings only (material, lighting, fog, sun; adds a "Storm Light" if the
    /// scene has no directional light), then generates the scene's own lighting data (no lightmaps yet). The
    /// blockout's stand-in City group is switched off, since the panorama now shows the city.
    /// Run it again any time to reset these values; tweak them by hand afterwards as you like.
    /// </summary>
    public static class BellTowerSky
    {
        const string SkyTexture = "Sky/Sky_BellsOfMoscow.png";
        const string SkyMaterial = "Materials/M_BoM_Sky.mat";

        /// <summary>Unity looks at image u = 0.25 + rotation/360 straight ahead (see tools/blender/sky_preview.py).
        /// 180 looks at u = 0.75: the cathedral (u = 0.78) lands about 12 degrees right of centre.</summary>
        const float Rotation = 180f;
        const float Exposure = 0.8f;
        // The panorama's storm is red-magenta here; this tint cools it to the concept's midnight violet
        // while the gold domes stay warm.
        static readonly Color Tint = new Color(0.42f, 0.45f, 0.58f);
        // Measured from the tinted sky just above the city's horizon, inside the opening.
        static readonly Color FogColor = new Color(0.20f, 0.12f, 0.26f); // #331F43
        const float FogDensity = 0.015f; // ~15% fog at the floor's far edge (8 m), ~5% at the keys' far end
        // Temporary night light until the real lighting (step 6): the concept's violet and midnight colours.
        static readonly Color SunColor = new Color(0.29f, 0.27f, 0.44f); // #49466F
        const float SunIntensity = 0.3f;
        static readonly Color Ambient = new Color(0.145f, 0.157f, 0.25f); // #252840

        [MenuItem("PianoMR/Environments/Bell Tower/Apply Sky and Fog", false, 2)]
        public static void Apply()
        {
            if (!BellTowerBlockout.OpenScene(out var scene, out var env)) return;
            string dir = System.IO.Path.GetDirectoryName(scene.path).Replace('\\', '/');

            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/{SkyTexture}");
            if (tex == null) { Debug.LogError($"[PianoMR] Sky texture not found: {dir}/{SkyTexture}"); return; }

            string matPath = $"{dir}/{SkyMaterial}";
            var shader = Shader.Find("Skybox/Panoramic");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(shader) { name = "M_BoM_Sky" };
                AssetDatabase.CreateAsset(mat, matPath);
            }
            Undo.RecordObject(mat, "Bell Tower sky");
            if (mat.shader != shader) { mat.shader = shader; mat.shaderKeywords = new string[0]; }
            mat.SetTexture("_MainTex", tex);
            mat.SetFloat("_Mapping", 1f);   // latitude-longitude
            mat.SetFloat("_ImageType", 0f); // 360 degrees
            mat.SetFloat("_Rotation", Rotation);
            mat.SetFloat("_Exposure", Exposure);
            mat.SetColor("_Tint", Tint);
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();

            // RenderSettings belong to the active scene.
            var previous = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(scene);
            RenderSettings.skybox = mat;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Ambient;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = FogColor;
            RenderSettings.fogDensity = FogDensity;

            var sun = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Light>(true))
                .FirstOrDefault(l => l.type == LightType.Directional);
            if (sun == null)
            {
                // Cold storm light coming in through the opening, from ahead and above.
                var go = new GameObject("Storm Light");
                SceneManager.MoveGameObjectToScene(go, scene);
                go.transform.rotation = Quaternion.Euler(35f, 180f, 0f);
                sun = go.AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.shadows = LightShadows.None; // shadows are decided with the real lighting (step 6)
                Undo.RegisterCreatedObjectUndo(go, "Bell Tower sky");
            }
            Undo.RecordObject(sun, "Bell Tower sky");
            sun.color = SunColor;
            sun.intensity = SunIntensity;
            RenderSettings.sun = sun;

            var city = env.transform.Find("World/Blockout/City");
            if (city != null && city.gameObject.activeSelf)
            {
                Undo.RecordObject(city.gameObject, "Bell Tower sky");
                city.gameObject.SetActive(false);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            // The scene was copied from Env_Default and still used Default's baked lighting data (a bright daytime
            // ambient light and sky reflection). Give it its own lighting settings and generate its own data, so the
            // night ambient and the storm sky's reflections are used here and in the build. Baked lightmaps stay off
            // until the real lighting (step 6), so this takes seconds.
            if (SceneManager.sceneCount > 1)
                Debug.LogWarning("[PianoMR] Other scenes are open next to " + scene.name + "; lighting was not generated. " +
                                 "Open only " + scene.name + " and run this again.");
            else
            {
                var lighting = AssetDatabase.FindAssets("t:LightingSettings", new[] { dir })
                    .Select(g => AssetDatabase.LoadAssetAtPath<LightingSettings>(AssetDatabase.GUIDToAssetPath(g)))
                    .FirstOrDefault(l => l != null);
                if (lighting == null)
                {
                    lighting = new LightingSettings { name = "LightingSettings_BellTower" };
                    AssetDatabase.CreateAsset(lighting, dir + "/LightingSettings_BellTower.lighting");
                }
                lighting.bakedGI = false;
                lighting.realtimeGI = false;
                lighting.autoGenerate = false;
                EditorUtility.SetDirty(lighting);
                Lightmapping.lightingSettings = lighting;
                if (Lightmapping.Bake()) EditorSceneManager.SaveScene(scene);
                else Debug.LogWarning("[PianoMR] Generating lighting failed; use Window > Rendering > Lighting > Generate Lighting.");
            }
            if (previous.IsValid() && previous != scene) SceneManager.SetActiveScene(previous);
            Debug.Log($"[PianoMR] Bell Tower sky applied (rotation {Rotation}, exposure {Exposure}), night light, fog {FogDensity}, " +
                      "own lighting data; Blockout/City switched off. Scene saved.");
        }
    }
}
