using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Management;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;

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
        internal static readonly Vector3 MountPosition = new Vector3(-0.6115f, 0.74f, 0.35f);

        [MenuItem("PianoMR/Build Starter Scenes")]
        public static void BuildAll()
        {
            Directory.CreateDirectory(MatDir);
            Directory.CreateDirectory(ThemeDir);
            Directory.CreateDirectory(SceneDir);
            AssetDatabase.Refresh();

            var cutoutMat = SaveMaterial("M_PassthroughCutout", Shader.Find("PianoMR/PassthroughCutout"), null);
            var barMat = SaveMaterial("M_NoteBar", Shader.Find("PianoMR/NoteBar"), Color.white);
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

            // Opening a new scene can unload freshly created assets, leaving dead references
            // that save as "None". Save, then load everything again from disk before wiring.
            AssetDatabase.SaveAssets();
            cutoutMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/M_PassthroughCutout.mat");
            barMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/M_NoteBar.mat");
            theme = AssetDatabase.LoadAssetAtPath<SongTheme>(ThemeDir + "/Theme_Default.asset");
            BuildCoreScene(cutoutMat, barMat, theme);

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(CoreScenePath, true),
                new EditorBuildSettingsScene(EnvScenePath, true),
            };
            MainMenuSetup.PutMenuFirstInBuild(); // keeps the main menu as the start scene, if it exists

            ConfigurePlayer();
            ConfigureXR();
            ConfigureMetaProject();
            AssetDatabase.SaveAssets();
            EditorSceneManager.OpenScene(CoreScenePath);
            Debug.Log("[PianoMR] Starter scenes built. Open Assets/PianoMR/Scenes/Core.unity and press Play.");
        }

        internal static Material SaveMaterial(string name, Shader shader, Color? color)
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

            // Camera rig with passthrough as an underlay. The environment draws its own sky;
            // the cutout box is where passthrough shows.
            AddCameraRig(scene, CameraClearFlags.Skybox, Color.black);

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

        /// <summary>
        /// Adds an OVRCameraRig with passthrough as an underlay. With a clear colour of alpha 0
        /// (SolidColor), passthrough shows everywhere nothing virtual is drawn.
        /// </summary>
        internal static GameObject AddCameraRig(Scene scene, CameraClearFlags clearFlags, Color background)
        {
            var rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RigPrefabPath);
            if (rigPrefab == null)
            {
                Debug.LogWarning("[PianoMR] OVRCameraRig prefab not found. Add the Camera Rig and Passthrough building blocks by hand.");
                return null;
            }
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab, scene);
            var manager = rig.GetComponent<OVRManager>();
            if (manager == null) manager = rig.AddComponent<OVRManager>();
            manager.isInsightPassthroughEnabled = true;
            if (rig.GetComponent<OVRPassthroughLayer>() == null) rig.AddComponent<OVRPassthroughLayer>();
            var cam = CenterEyeCamera(rig);
            if (cam != null)
            {
                cam.clearFlags = clearFlags;
                cam.backgroundColor = background;
                cam.tag = "MainCamera";
            }
            return rig;
        }

        /// <summary>
        /// The camera that actually renders. The rig also has per-eye cameras on LeftEyeAnchor and
        /// RightEyeAnchor, which are disabled, and GetComponentInChildren finds those first.
        /// </summary>
        internal static Camera CenterEyeCamera(GameObject rig)
        {
            var center = rig.transform.Find("TrackingSpace/CenterEyeAnchor");
            if (center != null && center.TryGetComponent(out Camera cam)) return cam;
            foreach (var c in rig.GetComponentsInChildren<Camera>(true))
                if (c.enabled) return c;
            return null;
        }

        internal static void Wire(Object target, params (string field, Object value)[] fields)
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

        // OpenXR features the Quest build needs, by class name (avoids compile-time ties to
        // feature types that move between package versions). MetaXRFeature brings passthrough.
        static readonly string[] AndroidOpenXRFeatures =
        {
            "MetaQuestFeature",                   // Meta Quest Support: Quest manifest + runtime
            "MetaXRFeature",                      // Meta XR Core SDK on OpenXR (passthrough, OVRPlugin)
            "HandTracking",                       // XR Hands joints
            "MetaHandTrackingAim",                // pinch / aim poses
            "OculusTouchControllerProfile",
            "MetaQuestTouchPlusControllerProfile", // Quest 3 controllers
        };

        /// <summary>
        /// Enables OpenXR as the XR plug-in for Android (Quest) and turns on the features above.
        /// Without an Android loader the APK starts as a flat 2D app, and the Meta SDK's
        /// post-build step throws a NullReferenceException, failing the build.
        /// </summary>
        [MenuItem("PianoMR/Configure XR for Quest")]
        public static void ConfigureXR()
        {
            const BuildTargetGroup android = BuildTargetGroup.Android;

            if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey,
                    out XRGeneralSettingsPerBuildTarget perTarget) || perTarget == null)
            {
                Debug.LogError("[PianoMR] No XR Plug-in Management settings found. Open Project Settings > XR Plug-in Management once, then run this again.");
                return;
            }

            if (!perTarget.HasManagerSettingsForBuildTarget(android))
                perTarget.CreateDefaultManagerSettingsForBuildTarget(android);
            var general = perTarget.SettingsForBuildTarget(android);
            general.InitManagerOnStart = true;
            var manager = general.Manager;

            bool hasOpenXR = false;
            foreach (var l in manager.activeLoaders) hasOpenXR |= l is UnityEngine.XR.OpenXR.OpenXRLoader;
            if (!hasOpenXR && !XRPackageMetadataStore.AssignLoader(manager, typeof(UnityEngine.XR.OpenXR.OpenXRLoader).FullName, android))
                Debug.LogError("[PianoMR] Could not assign the OpenXR loader for Android.");

            var openxr = UnityEngine.XR.OpenXR.OpenXRSettings.GetSettingsForBuildTargetGroup(android);
            if (openxr == null)
            {
                Debug.LogError("[PianoMR] No OpenXR settings for Android yet. Open Project Settings > XR Plug-in Management > OpenXR (Android tab) once, then run this again.");
                return;
            }
            var wanted = new HashSet<string>(AndroidOpenXRFeatures);
            foreach (var feature in openxr.GetFeatures<UnityEngine.XR.OpenXR.Features.OpenXRFeature>())
            {
                string name = feature.GetType().Name;
                if (wanted.Contains(name) && !feature.enabled)
                {
                    feature.enabled = true;
                    EditorUtility.SetDirty(feature);
                }
                wanted.Remove(name);
                // The old Oculus Quest feature conflicts with Meta Quest Support.
                if (name == "OculusQuestFeature" && feature.enabled)
                {
                    feature.enabled = false;
                    EditorUtility.SetDirty(feature);
                }
            }
            foreach (var missing in wanted)
                Debug.LogWarning($"[PianoMR] OpenXR feature '{missing}' not found for Android.");

            EditorUtility.SetDirty(general);
            EditorUtility.SetDirty(manager);
            EditorUtility.SetDirty(perTarget);
            EditorUtility.SetDirty(openxr);
            AssetDatabase.SaveAssets();
            Debug.Log("[PianoMR] XR configured for Quest: OpenXR on Android with Meta Quest Support, Meta XR and hand tracking.");
        }

        /// <summary>
        /// Passthrough shows through where the camera image has alpha 0. With HDR on, URP renders
        /// into a colour buffer without alpha (R11G11B10), so the image comes out opaque and
        /// passthrough is hidden (grey/black instead of the room). Turns HDR off on every URP asset
        /// Android uses.
        /// </summary>
        [MenuItem("PianoMR/Fix Passthrough Rendering")]
        public static void ConfigurePassthroughRendering()
        {
            var assets = new List<UnityEngine.Rendering.RenderPipelineAsset>();
            QualitySettings.GetAllRenderPipelineAssetsForPlatform("Android", ref assets);
            foreach (var urp in assets.OfType<UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset>())
            {
                if (!urp.supportsHDR) continue;
                urp.supportsHDR = false;
                EditorUtility.SetDirty(urp);
                Debug.Log($"[PianoMR] Turned HDR off on {urp.name} so passthrough can show through.");
            }
            AssetDatabase.SaveAssets();
        }

        internal static void ConfigureMetaProject()
        {
            var config = OVRProjectConfig.CachedProjectConfig;
            config.handTrackingSupport = OVRProjectConfig.HandTrackingSupport.ControllersAndHands;
            config.insightPassthroughSupport = OVRProjectConfig.FeatureSupport.Required;
            // Spatial anchors keep the piano calibration tied to the room (adds USE_ANCHOR_API to the manifest).
            config.anchorSupport = OVRProjectConfig.AnchorSupport.Enabled;
            OVRProjectConfig.CommitProjectConfig(config);
        }
    }
}
