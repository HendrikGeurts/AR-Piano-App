using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Builds the starter content: materials, a default song theme, the Core scene (camera rig,
    /// passthrough, MIDI, keyboard, note bars) and an environment template with a placeholder
    /// piano frame. Safe to run again: it overwrites only the files it made itself.
    /// Run from the menu PianoMR > Build Starter Scenes, or headless with
    /// -executeMethod PianoMR.EditorTools.PianoMRSetup.BuildAll
    /// </summary>
    public static class PianoMRSetup
    {
        const string Root = "Assets/PianoMR";
        const string MatDir = Root + "/Materials";
        const string ThemeDir = Root + "/Themes";
        const string SceneDir = Root + "/Scenes";
        const string CoreScenePath = SceneDir + "/Core.unity";
        const string EnvScenePath = SceneDir + "/Env_Template.unity";
        const string RigPrefabPath = "Packages/com.meta.xr.sdk.core/Prefabs/OVRCameraRig.prefab";

        // Where the template environment expects the piano: keys 74 cm above the floor,
        // keyboard centred in front of the player's starting point.
        static readonly Vector3 MountPosition = new Vector3(-0.6115f, 0.74f, 0.35f);

        [MenuItem("PianoMR/Build Starter Scenes")]
        public static void BuildAll()
        {
            Directory.CreateDirectory(MatDir);
            Directory.CreateDirectory(ThemeDir);
            Directory.CreateDirectory(SceneDir);
            AssetDatabase.Refresh();

            var cutoutMat = SaveMaterial("M_PassthroughCutout", Shader.Find("PianoMR/PassthroughCutout"), null);
            var barMat = SaveMaterial("M_NoteBar", Shader.Find("Universal Render Pipeline/Unlit"), Color.white);
            var frameMat = SaveMaterial("M_FramePlaceholder", Shader.Find("Universal Render Pipeline/Lit"), new Color(0.16f, 0.1f, 0.07f));
            var groundMat = SaveMaterial("M_Ground", Shader.Find("Universal Render Pipeline/Lit"), new Color(0.35f, 0.38f, 0.42f));

            var theme = AssetDatabase.LoadAssetAtPath<SongTheme>(ThemeDir + "/Theme_Default.asset");
            if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<SongTheme>();
                theme.environmentScene = "Env_Template";
                AssetDatabase.CreateAsset(theme, ThemeDir + "/Theme_Default.asset");
            }

            BuildEnvironmentTemplate(frameMat, groundMat);
            BuildCoreScene(cutoutMat, barMat, theme);

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(CoreScenePath, true),
                new EditorBuildSettingsScene(EnvScenePath, true),
            };

            ConfigurePlayer();
            ConfigureMetaProject();
            AssetDatabase.SaveAssets();
            EditorSceneManager.OpenScene(CoreScenePath);
            Debug.Log("[PianoMR] Starter scenes built. Open Assets/PianoMR/Scenes/Core.unity and press Play.");
        }

        static Material SaveMaterial(string name, Shader shader, Color? color)
        {
            string path = $"{MatDir}/{name}.mat";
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
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ---------------------------------------------------------------- Environment template

        static void BuildEnvironmentTemplate(Material frameMat, Material groundMat)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            foreach (var go in scene.GetRootGameObjects())
                if (go.GetComponent<Camera>() != null) Object.DestroyImmediate(go);

            var root = new GameObject("Environment");
            var env = root.AddComponent<EnvironmentRoot>();
            var mount = new GameObject("PianoMount").transform;
            mount.SetParent(root.transform, false);
            mount.localPosition = MountPosition;
            env.pianoMount = mount;

            // Placeholder piano frame, built around the reference keys (88 keys = 1.223 m wide,
            // keys 15 cm deep). Replace it with each song's own frame. Leave a slot behind the
            // keys so the note bars can rise out of it.
            var frame = new GameObject("PianoFrame (placeholder)").transform;
            frame.SetParent(mount, false);
            const float w = 52 * KeyboardLayout.StandardWhiteKeyWidth;
            Block(frame, "Body", frameMat, new Vector3(-0.06f, -0.11f, -0.02f), new Vector3(w + 0.06f, -0.02f, 0.38f));
            Block(frame, "Cheek L", frameMat, new Vector3(-0.06f, -0.02f, -0.02f), new Vector3(-0.012f, 0.05f, 0.38f));
            Block(frame, "Cheek R", frameMat, new Vector3(w + 0.012f, -0.02f, -0.02f), new Vector3(w + 0.06f, 0.05f, 0.38f));
            Block(frame, "Back Panel", frameMat, new Vector3(-0.06f, -0.02f, 0.19f), new Vector3(w + 0.06f, 0.09f, 0.38f));
            Block(frame, "Leg L", frameMat, new Vector3(-0.05f, -MountPosition.y, 0.05f), new Vector3(-0.01f, -0.11f, 0.33f));
            Block(frame, "Leg R", frameMat, new Vector3(w + 0.01f, -MountPosition.y, 0.05f), new Vector3(w + 0.05f, -0.11f, 0.33f));

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            Object.DestroyImmediate(ground.GetComponent<Collider>());
            ground.transform.SetParent(root.transform, false);
            ground.transform.localScale = new Vector3(3f, 1f, 3f);
            ground.GetComponent<MeshRenderer>().sharedMaterial = groundMat;

            EditorSceneManager.SaveScene(scene, EnvScenePath);
        }

        static void Block(Transform parent, string name, Material mat, Vector3 min, Vector3 max)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = (min + max) * 0.5f;
            go.transform.localScale = max - min;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            go.isStatic = true;
        }

        // ---------------------------------------------------------------- Core scene

        static void BuildCoreScene(Material cutoutMat, Material barMat, SongTheme theme)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Camera rig with passthrough as an underlay.
            var rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RigPrefabPath);
            if (rigPrefab != null)
            {
                var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab, scene);
                var manager = rig.GetComponent<OVRManager>();
                if (manager == null) manager = rig.AddComponent<OVRManager>();
                manager.isInsightPassthroughEnabled = true;
                if (rig.GetComponent<OVRPassthroughLayer>() == null) rig.AddComponent<OVRPassthroughLayer>();
                var cam = rig.GetComponentInChildren<Camera>();
                if (cam != null)
                {
                    // The environment draws its own sky; the cutout box is where passthrough shows.
                    cam.clearFlags = CameraClearFlags.Skybox;
                    cam.tag = "MainCamera";
                }
            }
            else
            {
                Debug.LogWarning("[PianoMR] OVRCameraRig prefab not found. Add the Camera Rig and Passthrough building blocks by hand.");
            }

            var midiGo = new GameObject("MIDI");
            var midi = midiGo.AddComponent<MidiInput>();

            var piano = new GameObject("Piano Keyboard");
            piano.transform.position = MountPosition;
            var keyboard = piano.AddComponent<PianoKeyboard>();
            var calibration = piano.AddComponent<PianoCalibration>();
            var visualizer = piano.AddComponent<NoteBarVisualizer>();

            var cutoutGo = new GameObject("Passthrough Cutout", typeof(MeshFilter), typeof(MeshRenderer));
            cutoutGo.transform.SetParent(piano.transform, false);
            var cutoutRenderer = cutoutGo.GetComponent<MeshRenderer>();
            cutoutRenderer.sharedMaterial = cutoutMat;
            cutoutRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            cutoutRenderer.receiveShadows = false;
            var cutout = cutoutGo.AddComponent<KeyboardCutout>();

            var textGo = new GameObject("Calibration Text");
            textGo.transform.SetParent(piano.transform, false);
            var text = textGo.AddComponent<TextMesh>();
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.font = font;
            textGo.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            text.fontSize = 48;
            text.characterSize = 0.006f;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.text = "";
            textGo.SetActive(false);

            var themeGo = new GameObject("Theme Loader");
            var loader = themeGo.AddComponent<ThemeLoader>();

            var previewGo = new GameObject("Editor Preview Camera", typeof(Camera));
            var preview = previewGo.AddComponent<EditorPreviewCamera>();
            previewGo.GetComponent<Camera>().nearClipPlane = 0.02f;

            Wire(calibration, ("midi", midi), ("keyboard", keyboard), ("instructions", text));
            Wire(visualizer, ("midi", midi), ("keyboard", keyboard), ("theme", theme), ("defaultBarMaterial", barMat));
            Wire(cutout, ("keyboard", keyboard));
            Wire(loader, ("theme", theme), ("keyboard", keyboard), ("calibration", calibration), ("visualizer", visualizer));
            Wire(preview, ("keyboard", keyboard));

            EditorSceneManager.SaveScene(scene, CoreScenePath);
        }

        static void Wire(Object target, params (string field, Object value)[] fields)
        {
            var so = new SerializedObject(target);
            foreach (var (field, value) in fields)
            {
                var prop = so.FindProperty(field);
                if (prop == null) { Debug.LogError($"[PianoMR] {target.GetType().Name} has no field '{field}'"); continue; }
                prop.objectReferenceValue = value;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------------------------------------------------------------- Project settings

        static void ConfigurePlayer()
        {
            PlayerSettings.companyName = "PianoMR";
            PlayerSettings.productName = "Piano MR";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.pianomr.app");
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
            PlayerSettings.colorSpace = ColorSpace.Linear;
        }

        static void ConfigureMetaProject()
        {
            var config = OVRProjectConfig.CachedProjectConfig;
            config.handTrackingSupport = OVRProjectConfig.HandTrackingSupport.ControllersAndHands;
            config.insightPassthroughSupport = OVRProjectConfig.FeatureSupport.Required;
            OVRProjectConfig.CommitProjectConfig(config);
        }
    }
}
