using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Builds MainMenu.unity, the scene the app starts in: passthrough everywhere, with a menu panel
    /// that follows the head, laser pointers on both controllers and thumbstick navigation.
    /// Run from PianoMR > Build Main Menu Scene. It overwrites MainMenu.unity only, and puts it
    /// first in the build's scene list. Also holds the panel helpers the other menu scenes use.
    /// </summary>
    public static class MainMenuSetup
    {
        public const string MenuScenePath = "Assets/PianoMR/Scenes/MainMenu.unity";
        const int UILayer = 5;

        internal static readonly Color PanelColor = new Color(0.07f, 0.08f, 0.1f, 0.92f);
        internal static readonly Color TextColor = new Color(0.95f, 0.96f, 1f);
        internal static readonly Color HintColor = new Color(0.62f, 0.66f, 0.75f);
        static readonly Color ButtonColor = new Color(0.16f, 0.17f, 0.21f, 0.96f);

        [MenuItem("PianoMR/Build Main Menu Scene")]
        public static void BuildMainMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            PianoMRSetup.ConfigurePassthroughRendering();
            var rayMat = RayMaterial();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var (cam, trackingSpace) = AddPassthroughRig(scene);

            var rect = NewPanel("Main Menu", new Vector2(640f, 770f), cam);
            AddText("Title", rect, new Vector2(0f, 310f), new Vector2(600f, 90f), "Piano MR", 64, TextColor, FontStyle.Bold);
            var status = AddText("Status", rect, new Vector2(0f, -335f), new Vector2(600f, 60f),
                "Point and pull the trigger, or use the stick and press A", 24, HintColor, FontStyle.Normal);

            var menu = rect.gameObject.AddComponent<MenuController>();
            var mainMenu = rect.gameObject.AddComponent<MainMenu>();
            PianoMRSetup.Wire(menu, ("status", status));
            PianoMRSetup.Wire(mainMenu, ("menu", menu));

            // Top to bottom; MenuController picks them up in this order.
            var size = new Vector2(520f, 88f);
            var b = AddButton(rect, "Scene Selection", new Vector2(0f, 190f), size);
            UnityEventTools.AddStringPersistentListener(b.onPressed, mainMenu.OpenScene, MainMenu.SceneSelectionScene);
            b = AddButton(rect, "Test Mode", new Vector2(0f, 82f), size);
            UnityEventTools.AddStringPersistentListener(b.onPressed, mainMenu.OpenScene, MainMenu.TestModeScene);
            b = AddButton(rect, "Calibration", new Vector2(0f, -26f), size);
            UnityEventTools.AddStringPersistentListener(b.onPressed, mainMenu.OpenScene, MainMenu.CalibrationScene);
            b = AddButton(rect, "Passthrough", new Vector2(0f, -134f), size);
            UnityEventTools.AddStringPersistentListener(b.onPressed, mainMenu.OpenScene, MainMenu.PassthroughScene);
            b = AddButton(rect, "Exit", new Vector2(0f, -242f), size);
            UnityEventTools.AddVoidPersistentListener(b.onPressed, mainMenu.Quit);

            AddPointers(menu, trackingSpace, rayMat);

            EditorSceneManager.SaveScene(scene, MenuScenePath);
            PutMenuFirstInBuild();
            Debug.Log("[PianoMR] Main menu built: " + MenuScenePath + ". It is now the first scene in the build.");
        }

        /// <summary>Rebuilds the generated menu scenes in one go. Doesn't touch Core or the environments.</summary>
        [MenuItem("PianoMR/Rebuild All Menu Scenes")]
        public static void RebuildMenuScenes()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildMainMenu();
            SceneSelectionSetup.BuildSceneSelection();
            CalibrationSetup.BuildCalibration();
            TestModeSetup.BuildTestMode();
            PassthroughSetup.BuildPassthrough();
            PlayMenuSetup.BuildPlayMenuPrefab();
            EditorSceneManager.OpenScene(MenuScenePath);
            Debug.Log("[PianoMR] Main Menu, Scene Selection, Calibration, Test Mode, Passthrough and the Play Menu rebuilt.");
        }

        /// <summary>Makes MainMenu.unity the first scene in the build, keeping the others after it.</summary>
        public static void PutMenuFirstInBuild()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(MenuScenePath) == null) return;
            var scenes = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(MenuScenePath, true) };
            scenes.AddRange(EditorBuildSettings.scenes.Where(s => s.path != MenuScenePath));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        /// <summary>Adds a scene to the build list if it isn't there yet.</summary>
        public static void AddToBuild(string scenePath)
        {
            if (EditorBuildSettings.scenes.Any(s => s.path == scenePath)) return;
            EditorBuildSettings.scenes = EditorBuildSettings.scenes.Append(new EditorBuildSettingsScene(scenePath, true)).ToArray();
        }

        // ------------------------------------------------------------------ shared helpers

        /// <summary>Camera rig with passthrough everywhere (transparent clear colour).</summary>
        internal static (Camera cam, Transform trackingSpace) AddPassthroughRig(UnityEngine.SceneManagement.Scene scene)
        {
            var rig = PianoMRSetup.AddCameraRig(scene, CameraClearFlags.SolidColor, new Color(0f, 0f, 0f, 0f));
            if (rig != null) rig.AddComponent<PassthroughBackground>();
            var cam = rig != null ? PianoMRSetup.CenterEyeCamera(rig) : null;
            var trackingSpace = rig != null ? rig.transform.Find("TrackingSpace") : null;
            return (cam, trackingSpace);
        }

        internal static Material RayMaterial()
        {
            PianoMRSetup.SaveMaterial("M_MenuRay", Shader.Find("Universal Render Pipeline/Unlit"), new Color(0.55f, 0.75f, 1f));
            AssetDatabase.SaveAssets();
            return AssetDatabase.LoadAssetAtPath<Material>("Assets/PianoMR/Materials/M_MenuRay.mat");
        }

        /// <summary>
        /// A world-space canvas (1 unit = 1 mm) with a rounded dark background and a HeadFollow.
        /// </summary>
        internal static RectTransform NewPanel(string name, Vector2 sizeMm, Camera cam)
        {
            var root = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler)) { layer = UILayer };
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = cam;
            root.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 3f; // sharper text up close
            var rect = (RectTransform)root.transform;
            rect.sizeDelta = sizeMm;
            rect.localScale = Vector3.one * 0.001f;
            rect.position = new Vector3(0f, 1.5f, 1.1f);

            var bg = NewRect("Background", rect, Vector2.zero, sizeMm).gameObject.AddComponent<Image>();
            bg.sprite = RoundedSprite;
            bg.type = Image.Type.Sliced;
            bg.pixelsPerUnitMultiplier = 0.4f; // bigger corner radius
            bg.color = PanelColor;
            bg.raycastTarget = false;

            var follow = root.AddComponent<HeadFollow>();
            if (cam != null) PianoMRSetup.Wire(follow, ("head", cam.transform));
            return rect;
        }

        /// <summary>
        /// Same smooth follow as the main menu (no dead zone), except the panel stops going lower
        /// once you look down at the keys, so it floats above them instead of covering them.
        /// </summary>
        internal static void FollowAboveKeys(RectTransform panel, float distance)
        {
            var follow = new SerializedObject(panel.GetComponent<HeadFollow>());
            follow.FindProperty("distance").floatValue = distance;
            follow.FindProperty("verticalOffset").floatValue = 0.08f;
            follow.FindProperty("deadZoneDegrees").floatValue = 0f;
            follow.FindProperty("maxPitchDown").floatValue = 25f;
            follow.ApplyModifiedPropertiesWithoutUndo();
        }

        static Sprite RoundedSprite => AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");

        internal static MenuButton AddButton(RectTransform parent, string label, Vector2 pos, Vector2 size)
        {
            var rt = NewRect(label + " Button", parent, pos, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = RoundedSprite;
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = 0.5f;
            img.raycastTarget = false;
            img.color = ButtonColor;
            var text = AddText("Label", rt, Vector2.zero, size, label, 38, TextColor, FontStyle.Normal);
            var stretch = text.rectTransform; // follow the button's size when a layout group resizes it
            stretch.anchorMin = Vector2.zero;
            stretch.anchorMax = Vector2.one;
            stretch.sizeDelta = Vector2.zero;
            var button = rt.gameObject.AddComponent<MenuButton>();
            PianoMRSetup.Wire(button, ("background", img), ("label", text));
            var layout = rt.gameObject.AddComponent<LayoutElement>();
            layout.preferredWidth = size.x;
            layout.preferredHeight = size.y;
            return button;
        }

        internal static Text AddText(string name, RectTransform parent, Vector2 pos, Vector2 size, string value, int fontSize,
                                     Color color, FontStyle style, TextAnchor alignment = TextAnchor.MiddleCenter)
        {
            var text = NewRect(name, parent, pos, size).gameObject.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = value;
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.color = color;
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        internal static RectTransform NewRect(string name, Transform parent, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = UILayer };
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        /// <summary>Rays for both controllers, plus the mouse in the editor.</summary>
        internal static void AddPointers(MenuController menu, Transform trackingSpace, Material mat)
        {
            AddPointer("Left Controller Ray", ControllerPointer.Source.LeftController, menu, trackingSpace, mat);
            AddPointer("Right Controller Ray", ControllerPointer.Source.RightController, menu, trackingSpace, mat);
            AddPointer("Mouse Pointer (editor only)", ControllerPointer.Source.EditorMouse, menu, trackingSpace, mat);
        }

        static void AddPointer(string name, ControllerPointer.Source source, MenuController menu, Transform trackingSpace, Material mat)
        {
            var go = new GameObject(name);
            var pointer = go.AddComponent<ControllerPointer>();
            LineRenderer line = null;

            if (source != ControllerPointer.Source.EditorMouse)
            {
                line = go.AddComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.positionCount = 2;
                line.widthCurve = new AnimationCurve(new Keyframe(0f, 0.004f), new Keyframe(1f, 0.0015f));
                line.sharedMaterial = mat;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.numCapVertices = 2;
                line.enabled = false;
            }

            var dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dot.name = "Cursor";
            Object.DestroyImmediate(dot.GetComponent<Collider>());
            dot.transform.SetParent(go.transform, false);
            dot.transform.localScale = new Vector3(0.012f, 0.012f, 0.002f);
            var r = dot.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            dot.SetActive(false);

            var so = new SerializedObject(pointer);
            so.FindProperty("source").enumValueIndex = (int)source;
            so.ApplyModifiedPropertiesWithoutUndo();
            PianoMRSetup.Wire(pointer, ("menu", menu), ("trackingSpace", trackingSpace), ("line", line), ("cursor", dot.transform));
        }
    }
}
