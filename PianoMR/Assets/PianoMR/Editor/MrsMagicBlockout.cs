using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Step 3 of Mrs Magic (Strawberry Guy): the floating cloud meadow as a blockout. The first run makes
    /// Env_MrsMagic (a copy of Env_Default: Environment, PianoMount, PlayerView, the plain piano case, the sun),
    /// gives it a low backlight sun, sky, fog and ambient light, adds it to the build, makes Theme_MrsMagic and
    /// lists it in Scene Selection. Every run (re)builds Environment/World/Blockout: the meadow's ground and the
    /// flower stand-ins (Models/MrsMagic_MeadowBlockout.fbx from tools/blender/meadow_blockout.py, which also
    /// renders previews) plus the clouds from Blockout_Layout.json, so scale and framing can be judged in the
    /// headset before anything is modelled.
    /// World space: origin = ground under the middle of the keys, +Z straight ahead, +Y up, meters.
    /// </summary>
    public static class MrsMagicBlockout
    {
        internal const string SceneName = "Env_MrsMagic";
        internal const string Dir = "Assets/PianoMR/Environments/MrsMagic";
        internal const string ScenePath = Dir + "/" + SceneName + ".unity";
        const string LayoutPath = Dir + "/Blockout_Layout.json";
        const string SourceScene = "Assets/PianoMR/Environments/Default/Env_Default.unity";
        const string ThemePath = "Assets/PianoMR/Themes/Theme_MrsMagic.asset";
        const string MeadowPath = "Assets/PianoMR/Models/MrsMagic_MeadowBlockout.fbx";

        [Serializable] class Layout { public Mat[] materials; public Item[] items; public LightingCfg lighting; }
        [Serializable] class Mat { public string name; public float[] color; public float smoothness; }
        [Serializable] class Item { public string shape, group, name, mat; public float[] center, size; public float rotY; }
        [Serializable] class LightingCfg
        {
            public float[] sunEuler, sunColor, ambientSky, ambientEquator, ambientGround, fogColor, skyTint, skyGround;
            public float sunIntensity, fogStart, fogEnd, skyExposure, skyAtmosphere, sunSize;
        }

        /// <summary>Env_MrsMagic, opened if it isn't loaded yet, with its EnvironmentRoot. False if missing or cancelled.</summary>
        internal static bool OpenScene(out Scene scene, out EnvironmentRoot env)
        {
            env = null;
            scene = SceneManager.GetSceneByPath(ScenePath);
            if (!scene.isLoaded)
            {
                if (!File.Exists(ScenePath)) { Debug.LogError("[PianoMR] " + ScenePath + " not found. Run Mrs Magic > Build Blockout first."); return false; }
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }
            env = scene.GetRootGameObjects()
                .Select(g => g.GetComponentInChildren<EnvironmentRoot>(true)).FirstOrDefault(e => e != null);
            if (env == null) { Debug.LogError("[PianoMR] No EnvironmentRoot in " + SceneName + "."); return false; }
            return true;
        }

        [MenuItem("PianoMR/Environments/Mrs Magic/Build Blockout", false, 1)]
        public static void Build()
        {
            if (!File.Exists(LayoutPath)) { Debug.LogError("[PianoMR] " + LayoutPath + " not found."); return; }
            var layout = JsonUtility.FromJson<Layout>(File.ReadAllText(LayoutPath));
            var meadow = AssetDatabase.LoadAssetAtPath<GameObject>(MeadowPath);
            if (meadow == null) { Debug.LogError("[PianoMR] " + MeadowPath + " not found. Run tools/blender/meadow_blockout.py first."); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            bool firstRun = !File.Exists(ScenePath);
            if (firstRun && !AssetDatabase.CopyAsset(SourceScene, ScenePath))
            {
                Debug.LogError("[PianoMR] Couldn't copy " + SourceScene + " to " + ScenePath + ".");
                return;
            }

            var scene = SceneManager.GetSceneByPath(ScenePath);
            if (!scene.isLoaded) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            SceneManager.SetActiveScene(scene);
            var env = scene.GetRootGameObjects()
                .Select(g => g.GetComponentInChildren<EnvironmentRoot>(true)).FirstOrDefault(e => e != null);
            if (env == null) { Debug.LogError("[PianoMR] No EnvironmentRoot in " + SceneName + "."); return; }

            var world = env.transform.Find("World");
            if (world == null)
            {
                world = new GameObject("World").transform;
                world.SetParent(env.transform, false);
            }

            if (firstRun) PrepareCopiedScene(scene, env, world, layout.lighting);

            var old = world.Find("Blockout");
            if (old != null)
            {
                if (!EditorUtility.DisplayDialog("Replace the blockout?",
                        SceneName + " already has a Blockout. Replace it with a fresh one from Blockout_Layout.json? " +
                        "Your changes inside it are lost (Ctrl+Z brings it back).", "Replace", "Cancel"))
                    return;
                Undo.DestroyObjectImmediate(old.gameObject);
            }

            var materials = layout.materials.ToDictionary(m => m.name, BlockMaterial);
            var root = new GameObject("Blockout").transform;
            root.SetParent(world, false);

            // The meadow and the flower stand-ins, built in world space: Meadow_Ground, Flowers_<colour>, Flowers_Stems.
            var ground = (GameObject)PrefabUtility.InstantiatePrefab(meadow, scene);
            ground.name = "Meadow";
            ground.transform.SetParent(root, false);
            foreach (var r in ground.GetComponentsInChildren<MeshRenderer>(true))
            {
                string key = r.name == "Meadow_Ground" ? "Meadow"
                    : r.name == "Flowers_Stems" ? "Stem" : r.name.Replace("Flowers_", "");
                if (materials.TryGetValue(key, out var m)) r.sharedMaterial = m;
                else Debug.LogWarning("[PianoMR] No blockout material for " + r.name);
            }
            foreach (var t in ground.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;

            foreach (var it in layout.items)
            {
                var group = root.Find(it.group);
                if (group == null)
                {
                    group = new GameObject(it.group).transform;
                    group.SetParent(root, false);
                }
                Place(it, group, materials[it.mat]);
            }
            Undo.RegisterCreatedObjectUndo(root.gameObject, "Mrs Magic blockout");
            Selection.activeGameObject = root.gameObject;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            if (firstRun)
            {
                // Captures the sky for reflections (no lightmaps yet); takes seconds.
                if (Lightmapping.Bake()) EditorSceneManager.SaveScene(scene);
                MainMenuSetup.AddToBuild(ScenePath);
                MainMenuSetup.PutMenuFirstInBuild();
                if (MakeTheme())
                {
                    SceneSelectionSetup.BuildSceneSelection(); // lists "Mrs Magic"; opens SceneSelection.unity
                    EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                }
            }
            Debug.Log("[PianoMR] Mrs Magic meadow blockout built in " + ScenePath + ": meadow, flower stand-ins, " + layout.items.Length + " clouds.");
        }

        /// <summary>Turns the copy of Env_Default into the meadow's starting point: its own lighting, the
        /// recording-angle PlayerView, no Default floor or platform, the plain piano case kept as a stand-in.</summary>
        static void PrepareCopiedScene(Scene scene, EnvironmentRoot env, Transform world, LightingCfg l)
        {
            foreach (var leftover in new[] { "Floor", "Platform" })
            {
                var t = world.Find(leftover);
                if (t != null) Object.DestroyImmediate(t.gameObject);
            }

            var pianoCase = env.pianoMount != null ? env.pianoMount.Find("Piano Case") : null;
            if (pianoCase != null) pianoCase.name = "Piano Case (blockout)";

            // The recording frame: head ~30 deg down. Scene view: select it, GameObject > Align View to Selected,
            // and set the Scene camera's Field of View to ~80 to see what the Quest video shows.
            var view = env.transform.Find("PlayerView");
            if (view == null)
            {
                view = new GameObject("PlayerView").transform;
                view.SetParent(env.transform, false);
            }
            view.localPosition = new Vector3(0f, 1.2f, 0f);
            view.localRotation = Quaternion.Euler(30f, 0f, 0f);

            // Own lighting settings, so nothing here touches Env_Default's.
            Lightmapping.lightingDataAsset = null;
            string lightingPath = Dir + "/LightingSettings_MrsMagic.lighting";
            var lighting = AssetDatabase.LoadAssetAtPath<LightingSettings>(lightingPath);
            if (lighting == null)
            {
                lighting = new LightingSettings { name = "LightingSettings_MrsMagic" };
                AssetDatabase.CreateAsset(lighting, lightingPath);
            }
            lighting.bakedGI = false;
            lighting.realtimeGI = false;
            lighting.autoGenerate = false;
            EditorUtility.SetDirty(lighting);
            Lightmapping.lightingSettings = lighting;

            var sky = AssetDatabase.LoadAssetAtPath<Material>(Dir + "/Materials/M_MM_Sky.mat");
            if (sky == null)
            {
                Directory.CreateDirectory(Dir + "/Materials");
                AssetDatabase.Refresh();
                sky = new Material(Shader.Find("Skybox/Procedural")) { name = "M_MM_Sky" };
                sky.SetFloat("_SunSize", l.sunSize);
                sky.SetFloat("_SunSizeConvergence", 4f);
                sky.SetFloat("_AtmosphereThickness", l.skyAtmosphere);
                sky.SetColor("_SkyTint", C(l.skyTint));
                sky.SetColor("_GroundColor", C(l.skyGround));
                sky.SetFloat("_Exposure", l.skyExposure);
                AssetDatabase.CreateAsset(sky, Dir + "/Materials/M_MM_Sky.mat");
            }
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = C(l.ambientSky);
            RenderSettings.ambientEquatorColor = C(l.ambientEquator);
            RenderSettings.ambientGroundColor = C(l.ambientGround);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = C(l.fogColor);
            RenderSettings.fogStartDistance = l.fogStart;
            RenderSettings.fogEndDistance = l.fogEnd;

            // The sun sits on the cloud horizon a little right of ahead and lights the meadow from behind.
            var sun = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Light>(true))
                .FirstOrDefault(x => x.type == LightType.Directional);
            if (sun == null)
            {
                sun = new GameObject("Sun").AddComponent<Light>();
                sun.type = LightType.Directional;
                SceneManager.MoveGameObjectToScene(sun.gameObject, scene);
            }
            sun.name = "Sun";
            sun.color = C(l.sunColor);
            sun.intensity = l.sunIntensity;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.85f;
            sun.transform.rotation = Quaternion.Euler(l.sunEuler[0], l.sunEuler[1], l.sunEuler[2]);
            RenderSettings.sun = sun;
        }

        /// <summary>Theme_MrsMagic with temporary bar settings (the bar look is a later step). False if it existed.</summary>
        static bool MakeTheme()
        {
            if (AssetDatabase.LoadAssetAtPath<SongTheme>(ThemePath) != null) return false;
            var theme = ScriptableObject.CreateInstance<SongTheme>();
            theme.displayName = "Mrs Magic";
            theme.environmentScene = SceneName;
            theme.barColor = new Color(1f, 0.82f, 0.88f);            // pale pink, until the glass look (step 9)
            theme.velocityHighlight = new Color(1f, 0.93f, 0.8f);
            theme.speed = 0.8f;
            theme.maxDistance = 30f;                                // over the crest (13 m) and out over the clouds
            theme.barWidthScale = 0.95f;
            theme.streamHeight = 0f;                                // the stand-in case's deck is below the keys
            theme.lightPoolFloorHeight = -0.74f;
            AssetDatabase.CreateAsset(theme, ThemePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[PianoMR] Made " + ThemePath + " (Speed 0.8, Max Distance 30: bars run over the crest into the clouds).");
            return true;
        }

        static void Place(Item it, Transform parent, Material mat)
        {
            var type = it.shape == "cylinder" ? PrimitiveType.Cylinder
                : it.shape == "sphere" ? PrimitiveType.Sphere : PrimitiveType.Cube;
            var go = GameObject.CreatePrimitive(type);
            go.name = it.name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            go.isStatic = true;
            go.transform.localPosition = V(it.center);
            go.transform.localRotation = Quaternion.Euler(0f, it.rotY, 0f);
            var s = V(it.size);
            if (type == PrimitiveType.Cylinder) s.y *= 0.5f; // Unity's cylinder is 2 m tall
            go.transform.localScale = s;
        }

        static Material BlockMaterial(Mat m)
        {
            string path = $"{Dir}/Materials/M_Block_{m.name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat; // keep any colour you changed
            Directory.CreateDirectory(Dir + "/Materials");
            AssetDatabase.Refresh();
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "M_Block_" + m.name };
            mat.SetColor("_BaseColor", C(m.color));
            mat.SetFloat("_Smoothness", m.smoothness);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        static Vector3 V(float[] v) => new Vector3(v[0], v[1], v[2]);
        static Color C(float[] v) => new Color(v[0], v[1], v[2]);
    }
}
