using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Builds Calibration.unity: passthrough everywhere, key outlines on a virtual keyboard, and a
    /// panel that walks you through pressing keys, fine-tuning with the thumbsticks and saving
    /// (see <see cref="CalibrationWizard"/>). Run from PianoMR > Build Calibration Scene. It
    /// overwrites Calibration.unity only, adds it to the build and turns on spatial anchor support.
    /// </summary>
    public static class CalibrationSetup
    {
        const string ScenePath = "Assets/PianoMR/Scenes/Calibration.unity";

        [MenuItem("PianoMR/Build Calibration Scene")]
        public static void BuildCalibration()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            PianoMRSetup.ConfigurePassthroughRendering();
            var rayMat = MainMenuSetup.RayMaterial();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var (cam, trackingSpace) = MainMenuSetup.AddPassthroughRig(scene);
            var (midi, keyboard, calibration, outline) = AddCalibratedKeyboard(trackingSpace,
                holdToOpenCalibration: 0f, // we're already here
                KeyboardOutline.HighlightShape.Compact);

            // Panel: follows the head like the main menu, but stops going lower once you look
            // down at the keys, so it floats above them instead of covering them.
            var rect = MainMenuSetup.NewPanel("Calibration Panel", new Vector2(760f, 680f), cam);
            MainMenuSetup.FollowAboveKeys(rect, distance: 1.0f);

            var c = MainMenuSetup.TextColor;
            var title = MainMenuSetup.AddText("Title", rect, new Vector2(0f, 290f), new Vector2(700f, 70f), "Calibration", 46, c, FontStyle.Bold);
            var body = MainMenuSetup.AddText("Body", rect, new Vector2(0f, 160f), new Vector2(700f, 200f), "", 28, c, FontStyle.Normal);
            var status = MainMenuSetup.AddText("Status", rect, new Vector2(0f, 25f), new Vector2(700f, 60f), "", 24,
                MainMenuSetup.HintColor, FontStyle.Normal);

            // Buttons stack in a layout group, so hiding some closes the gaps.
            var list = MainMenuSetup.NewRect("Buttons", rect, new Vector2(0f, -185f), new Vector2(700f, 300f));
            var layout = list.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 16f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            var size = new Vector2(520f, 80f);
            var fineTune = MainMenuSetup.AddButton(list, "Fine-tune", Vector2.zero, size);
            var startOver = MainMenuSetup.AddButton(list, "Start over", Vector2.zero, size);
            var done = MainMenuSetup.AddButton(list, "Done", Vector2.zero, size);
            var redo = MainMenuSetup.AddButton(list, "Redo key presses", Vector2.zero, size);
            var back = MainMenuSetup.AddButton(list, "Back to menu", Vector2.zero, size);

            var menu = rect.gameObject.AddComponent<MenuController>();
            var wizard = rect.gameObject.AddComponent<CalibrationWizard>();
            PianoMRSetup.Wire(wizard,
                ("midi", midi), ("keyboard", keyboard), ("calibration", calibration), ("outline", outline), ("menu", menu),
                ("title", title), ("body", body), ("status", status),
                ("fineTuneButton", fineTune), ("startOverButton", startOver), ("doneButton", done),
                ("redoButton", redo), ("backButton", back));

            UnityEventTools.AddVoidPersistentListener(fineTune.onPressed, wizard.FineTune);
            UnityEventTools.AddVoidPersistentListener(startOver.onPressed, wizard.StartOver);
            UnityEventTools.AddVoidPersistentListener(done.onPressed, wizard.Done);
            UnityEventTools.AddVoidPersistentListener(redo.onPressed, wizard.RedoKeys);
            UnityEventTools.AddVoidPersistentListener(back.onPressed, wizard.BackToMenu);
            foreach (var b in new[] { fineTune, startOver, done, redo, back }) EditorUtility.SetDirty(b);

            MainMenuSetup.AddPointers(menu, trackingSpace, rayMat);

            EditorSceneManager.SaveScene(scene, ScenePath);
            MainMenuSetup.AddToBuild(ScenePath);
            MainMenuSetup.PutMenuFirstInBuild();
            PianoMRSetup.ConfigureMetaProject();
            AssetDatabase.SaveAssets();
            Debug.Log("[PianoMR] Calibration scene built: " + ScenePath + ". It is in the build, and spatial anchor support is on.");
        }

        /// <summary>
        /// MIDI, the room-anchor service and a keyboard placed by the saved calibration, with key
        /// outlines and lit keys. The keyboard starts at the template's mount (for trying scenes in
        /// the editor) until the calibration moves it onto the real piano.
        /// </summary>
        internal static (MidiInput, PianoKeyboard, PianoCalibration, KeyboardOutline) AddCalibratedKeyboard(
            Transform trackingSpace, float holdToOpenCalibration, KeyboardOutline.HighlightShape shape)
        {
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            PianoMRSetup.SaveMaterial("M_KeyOutline", unlit, new Color(0.35f, 0.9f, 1f));
            PianoMRSetup.SaveMaterial("M_KeyHighlight", unlit, new Color(1f, 0.62f, 0.15f));
            PianoMRSetup.SaveMaterial("M_KeyTarget", unlit, new Color(0.3f, 1f, 0.45f));
            AssetDatabase.SaveAssets();
            var outlineMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/PianoMR/Materials/M_KeyOutline.mat");
            var highlightMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/PianoMR/Materials/M_KeyHighlight.mat");
            var targetMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/PianoMR/Materials/M_KeyTarget.mat");

            var midi = new GameObject("MIDI").AddComponent<MidiInput>();
            var anchors = new GameObject("Keyboard Anchors").AddComponent<KeyboardAnchor>();

            var piano = new GameObject("Piano Keyboard");
            piano.transform.position = PianoMRSetup.MountPosition;
            var keyboard = piano.AddComponent<PianoKeyboard>();
            var calibration = piano.AddComponent<PianoCalibration>();
            var so = new SerializedObject(calibration);
            so.FindProperty("holdToOpenCalibration").floatValue = holdToOpenCalibration;
            so.ApplyModifiedPropertiesWithoutUndo();
            PianoMRSetup.Wire(calibration, ("midi", midi), ("keyboard", keyboard), ("anchor", anchors), ("trackingSpace", trackingSpace));

            var outlineGo = new GameObject("Key Outlines", typeof(MeshFilter), typeof(MeshRenderer));
            outlineGo.transform.SetParent(piano.transform, false);
            var outlineRenderer = outlineGo.GetComponent<MeshRenderer>();
            outlineRenderer.sharedMaterial = outlineMat;
            outlineRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            outlineRenderer.receiveShadows = false;
            var outline = outlineGo.AddComponent<KeyboardOutline>();
            PianoMRSetup.Wire(outline, ("keyboard", keyboard), ("midi", midi),
                ("highlightMaterial", highlightMat), ("targetMaterial", targetMat));
            var oso = new SerializedObject(outline);
            oso.FindProperty("highlightShape").enumValueIndex = (int)shape;
            oso.ApplyModifiedPropertiesWithoutUndo();

            return (midi, keyboard, calibration, outline);
        }
    }
}
