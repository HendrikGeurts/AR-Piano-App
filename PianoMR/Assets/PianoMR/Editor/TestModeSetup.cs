using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Builds TestMode.unity: passthrough everywhere, the calibrated keyboard with key outlines, and
    /// the note bars rising from behind every played key, to check the alignment. Lighting the
    /// played keys (in the shape of the real key) can be switched on from the panel.
    /// Run from PianoMR > Build Test Mode Scene. It overwrites TestMode.unity only and adds it to the build.
    /// </summary>
    public static class TestModeSetup
    {
        const string ScenePath = "Assets/PianoMR/Scenes/TestMode.unity";

        [MenuItem("PianoMR/Build Test Mode Scene")]
        public static void BuildTestMode()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            PianoMRSetup.ConfigurePassthroughRendering();
            var rayMat = MainMenuSetup.RayMaterial();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var (cam, trackingSpace) = MainMenuSetup.AddPassthroughRig(scene);
            var (midi, keyboard, calibration, outline) = CalibrationSetup.AddCalibratedKeyboard(trackingSpace,
                holdToOpenCalibration: 1.5f, KeyboardOutline.HighlightShape.KeyShape);

            // The real note bars, exactly as in Core, rising from behind each key you play.
            var theme = AssetDatabase.LoadAssetAtPath<SongTheme>("Assets/PianoMR/Themes/Theme_Default.asset");
            var barMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/PianoMR/Materials/M_NoteBar.mat");
            if (barMat == null) barMat = PianoMRSetup.SaveMaterial("M_NoteBar", Shader.Find("PianoMR/NoteBar"), Color.white);
            if (theme == null) Debug.LogWarning("[PianoMR] Theme_Default not found, so Test Mode has no bars. Assign a SongTheme on the Piano Keyboard's NoteBarVisualizer.");
            var visualizer = keyboard.gameObject.AddComponent<NoteBarVisualizer>();
            PianoMRSetup.Wire(visualizer, ("midi", midi), ("keyboard", keyboard), ("theme", theme), ("defaultBarMaterial", barMat));

            // Follows the head like the main menu, but floats above the keys when you look down at them.
            var rect = MainMenuSetup.NewPanel("Test Mode Panel", new Vector2(700f, 620f), cam);
            MainMenuSetup.FollowAboveKeys(rect, distance: 1.1f);

            var c = MainMenuSetup.TextColor;
            MainMenuSetup.AddText("Title", rect, new Vector2(0f, 255f), new Vector2(640f, 70f), "Test Mode", 46, c, FontStyle.Bold);
            var body = MainMenuSetup.AddText("Body", rect, new Vector2(0f, 170f), new Vector2(640f, 100f), "", 28, c, FontStyle.Normal);
            var status = MainMenuSetup.AddText("Status", rect, new Vector2(0f, 95f), new Vector2(640f, 44f), "", 22,
                MainMenuSetup.HintColor, FontStyle.Normal);

            var size = new Vector2(480f, 76f);
            var outlines = MainMenuSetup.AddButton(rect, "Hide outlines", new Vector2(0f, 20f), size);
            var litKeys = MainMenuSetup.AddButton(rect, "Light played keys", new Vector2(0f, -72f), size);
            var calibrate = MainMenuSetup.AddButton(rect, "Calibration", new Vector2(0f, -164f), size);
            var back = MainMenuSetup.AddButton(rect, "Back to menu", new Vector2(0f, -256f), size);

            var menu = rect.gameObject.AddComponent<MenuController>();
            var test = rect.gameObject.AddComponent<TestMode>();
            PianoMRSetup.Wire(test, ("midi", midi), ("keyboard", keyboard), ("calibration", calibration),
                ("outline", outline), ("body", body), ("status", status),
                ("outlinesButton", outlines), ("litKeysButton", litKeys));

            UnityEventTools.AddVoidPersistentListener(outlines.onPressed, test.ToggleOutlines);
            UnityEventTools.AddVoidPersistentListener(litKeys.onPressed, test.ToggleLitKeys);
            UnityEventTools.AddStringPersistentListener(calibrate.onPressed, test.OpenScene, MainMenu.CalibrationScene);
            UnityEventTools.AddStringPersistentListener(back.onPressed, test.OpenScene, MainMenu.MenuScene);
            foreach (var b in new[] { outlines, litKeys, calibrate, back }) EditorUtility.SetDirty(b);

            MainMenuSetup.AddPointers(menu, trackingSpace, rayMat);

            EditorSceneManager.SaveScene(scene, ScenePath);
            MainMenuSetup.AddToBuild(ScenePath);
            MainMenuSetup.PutMenuFirstInBuild();
            AssetDatabase.SaveAssets();
            Debug.Log("[PianoMR] Test Mode scene built: " + ScenePath + ". It is in the build.");
        }
    }
}
