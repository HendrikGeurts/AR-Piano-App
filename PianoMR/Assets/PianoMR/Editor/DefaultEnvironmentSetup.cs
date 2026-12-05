using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Builds the "Default" scene: Environments/Default/Env_Default.unity, a plain, calm world
    /// (soft sky, floor fading into haze, one sun) with a simple satin-black piano case built
    /// around the real keys. Points Theme_Default at it, so it shows in Scene Selection as "Default".
    /// Run from PianoMR > Environments > Default > Build Default Environment. It asks before overwriting Env_Default.unity,
    /// so your own edits to it aren't lost by accident.
    /// </summary>
    public static class DefaultEnvironmentSetup
    {
        const string Dir = "Assets/PianoMR/Environments/Default";
        const string ScenePath = Dir + "/Env_Default.unity";
        const string SceneName = "Env_Default";
        const string ThemePath = "Assets/PianoMR/Themes/Theme_Default.asset";

        // Colours: the sky's horizon, the fog and the sky's ground half match, so the floor
        // melts into the sky with no visible edge.
        static readonly Color Haze = new Color(0.70f, 0.74f, 0.80f);
        static readonly Color SkyTint = new Color(0.52f, 0.60f, 0.72f);

        [MenuItem("PianoMR/Environments/Default/Build Default Environment", false, 1)]
        public static void BuildDefaultEnvironment()
        {
            if (File.Exists(ScenePath) && !Application.isBatchMode &&
                !EditorUtility.DisplayDialog("Rebuild Default environment?",
                    ScenePath + " already exists. Rebuilding replaces it, including your changes to it.", "Rebuild", "Cancel"))
                return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            Directory.CreateDirectory(Dir);
            AssetDatabase.Refresh();
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var caseMat = SaveMaterial("M_Default_PianoCase", lit, new Color(0.035f, 0.035f, 0.04f), smoothness: 0.62f);
            var floorMat = SaveMaterial("M_Default_Floor", lit, new Color(0.46f, 0.47f, 0.50f), smoothness: 0.15f);
            var platformMat = SaveMaterial("M_Default_Platform", lit, new Color(0.60f, 0.61f, 0.64f), smoothness: 0.25f);
            var skyMat = SaveMaterial("M_Default_Sky", Shader.Find("Skybox/Procedural"), null, 0f);
            skyMat.SetFloat("_SunSize", 0.035f);
            skyMat.SetFloat("_SunSizeConvergence", 6f);
            skyMat.SetFloat("_AtmosphereThickness", 0.75f);
            skyMat.SetColor("_SkyTint", SkyTint);
            skyMat.SetColor("_GroundColor", Haze);
            skyMat.SetFloat("_Exposure", 1.15f);
            EditorUtility.SetDirty(skyMat);
            AssetDatabase.SaveAssets();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // No lightmaps (realtime sun only), but a lighting "bake" still captures the sky's
            // reflections for the glossy piano case. It takes seconds.
            string lightingPath = Dir + "/LightingSettings_Default.lighting";
            var lighting = AssetDatabase.LoadAssetAtPath<LightingSettings>(lightingPath);
            if (lighting == null)
            {
                lighting = new LightingSettings { name = "LightingSettings_Default" };
                AssetDatabase.CreateAsset(lighting, lightingPath);
            }
            lighting.bakedGI = false;
            lighting.realtimeGI = false;
            lighting.autoGenerate = false;
            EditorUtility.SetDirty(lighting);
            Lightmapping.lightingSettings = lighting;

            // ---- Sky, haze and light. Everything except the keys is virtual, so the sky covers all around.
            RenderSettings.skybox = skyMat;
            RenderSettings.ambientMode = AmbientMode.Trilight; // needs no lighting bake
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.67f, 0.76f);
            RenderSettings.ambientEquatorColor = new Color(0.52f, 0.53f, 0.56f);
            RenderSettings.ambientGroundColor = new Color(0.26f, 0.25f, 0.24f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = Haze;
            RenderSettings.fogStartDistance = 6f;
            RenderSettings.fogEndDistance = 38f;

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.96f, 0.9f);
            sun.intensity = 1.1f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.55f;
            sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            RenderSettings.sun = sun;

            // ---- World
            var root = new GameObject("Environment");
            var env = root.AddComponent<EnvironmentRoot>();
            var mount = new GameObject("PianoMount").transform;
            mount.SetParent(root.transform, false);
            mount.localPosition = PianoMRSetup.MountPosition;
            env.pianoMount = mount;

            var world = new GameObject("World").transform;
            world.SetParent(root.transform, false);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane); // 10 x 10 m per unit of scale
            Prepare(floor, "Floor", world, floorMat);
            floor.transform.localScale = new Vector3(10f, 1f, 10f);
            // A low round platform under the piano and bench, so the piano has a place to stand.
            var platform = GameObject.CreatePrimitive(PrimitiveType.Cylinder); // 1 m wide, 2 m tall
            Prepare(platform, "Platform", world, platformMat);
            platform.transform.localPosition = new Vector3(0f, 0.01f, 0.25f);
            platform.transform.localScale = new Vector3(3.4f, 0.01f, 3.4f);

            BuildPianoCase(mount, caseMat);

            EditorSceneManager.SaveScene(scene, ScenePath);
            if (Lightmapping.Bake()) EditorSceneManager.SaveScene(scene, ScenePath);
            else Debug.LogWarning("[PianoMR] Lighting bake failed. Open Env_Default and press Window > Rendering > Lighting > Generate Lighting.");
            MainMenuSetup.AddToBuild(ScenePath);
            MainMenuSetup.PutMenuFirstInBuild();

            // Point the default theme at this scene; it is listed in Scene Selection as "Default".
            var theme = AssetDatabase.LoadAssetAtPath<SongTheme>(ThemePath);
            if (theme != null)
            {
                theme.environmentScene = SceneName;
                theme.displayName = "Default";
                theme.streamHeight = 0f; // bars level with the keys, just over the back deck
                EditorUtility.SetDirty(theme);
                AssetDatabase.SaveAssets();
            }
            else
            {
                Debug.LogWarning("[PianoMR] Theme_Default not found. Make a SongTheme with environmentScene = " + SceneName + ".");
            }
            Debug.Log("[PianoMR] Default environment built: " + ScenePath + ". It is in the build; Theme_Default now uses it.");
        }

        /// <summary>Builds the Default scene, then Scene Selection (so it lists "Default"). For headless runs.</summary>
        public static void BuildDefaultAndSceneSelection()
        {
            BuildDefaultEnvironment();
            SceneSelectionSetup.BuildSceneSelection();
        }

        /// <summary>
        /// A plain digital-piano case around the keys, in the mount's keyboard space (origin = front-left
        /// corner of the lowest key's top, +X along the keys, +Z away from you, meters).
        ///
        /// It stays clear of the passthrough box around the keys (1 cm beside them, 3 cm below their
        /// tops, 6 cm in front, 3 cm behind). Behind the keys is a flat deck 1.2 cm below the key
        /// tops, so the flat note bars (level with the keys) slide out over it into the distance.
        /// </summary>
        static void BuildPianoCase(Transform mount, Material mat)
        {
            var piano = new GameObject("Piano Case").transform;
            piano.SetParent(mount, false);
            const float w = 52 * KeyboardLayout.StandardWhiteKeyWidth; // 88 keys: 1.223 m
            const float side = 0.065f, back = 0.40f, front = -0.035f;
            float floorY = -PianoMRSetup.MountPosition.y;

            Block(piano, "Key Bed", mat, new Vector3(-side, -0.13f, front), new Vector3(w + side, -0.035f, back));
            Block(piano, "Key Slip", mat, new Vector3(-side, -0.06f, front - 0.012f), new Vector3(w + side, -0.035f, front));
            Block(piano, "Cheek L", mat, new Vector3(-side, -0.035f, front), new Vector3(-0.015f, 0.045f, back));
            Block(piano, "Cheek R", mat, new Vector3(w + 0.015f, -0.035f, front), new Vector3(w + side, 0.045f, back));
            Block(piano, "Back Deck", mat, new Vector3(-side, -0.035f, 0.19f), new Vector3(w + side, -0.012f, back));
            Block(piano, "Side L", mat, new Vector3(-side, floorY, 0.02f), new Vector3(-side + 0.035f, -0.13f, back - 0.02f));
            Block(piano, "Side R", mat, new Vector3(w + side - 0.035f, floorY, 0.02f), new Vector3(w + side, -0.13f, back - 0.02f));
            Block(piano, "Back Board", mat, new Vector3(-side + 0.035f, floorY + 0.12f, back - 0.05f), new Vector3(w + side - 0.035f, -0.13f, back - 0.03f));
            Block(piano, "Pedal Box", mat, new Vector3(w * 0.5f - 0.17f, floorY, 0.10f), new Vector3(w * 0.5f + 0.17f, floorY + 0.07f, 0.30f));
        }

        static void Block(Transform parent, string name, Material mat, Vector3 min, Vector3 max)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Prepare(go, name, parent, mat);
            go.transform.localPosition = (min + max) * 0.5f;
            go.transform.localScale = max - min;
        }

        static void Prepare(GameObject go, string name, Transform parent, Material mat)
        {
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            go.isStatic = true;
        }

        static Material SaveMaterial(string name, Shader shader, Color? color, float smoothness)
        {
            string path = $"{Dir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
            }
            if (color.HasValue && mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color.Value);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
