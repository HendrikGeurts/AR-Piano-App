using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Builds Passthrough.unity: the calibrated keyboard inside an environment (the last scene
    /// picked in Scene Selection, else Default), exactly as when playing, plus a panel to change
    /// the shape, size and position of the passthrough hole over the keys and the hand passthrough
    /// (<see cref="PassthroughSettings"/>). Run from PianoMR > Build Passthrough Scene. It
    /// overwrites Passthrough.unity only and adds it to the build.
    /// </summary>
    public static class PassthroughSetup
    {
        const string ScenePath = "Assets/PianoMR/Scenes/Passthrough.unity";

        [MenuItem("PianoMR/Build Passthrough Scene")]
        public static void BuildPassthrough()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            PianoMRSetup.ConfigurePassthroughRendering();
            EnsureHandMaterial();
            var rayMat = MainMenuSetup.RayMaterial();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Like Core: the environment draws its sky; passthrough shows only through the hole.
            var rig = PianoMRSetup.AddCameraRig(scene, CameraClearFlags.Skybox, Color.black);
            var cam = rig != null ? PianoMRSetup.CenterEyeCamera(rig) : null;
            var trackingSpace = rig != null ? rig.transform.Find("TrackingSpace") : null;
            var (midi, keyboard, calibration, outline) = CalibrationSetup.AddCalibratedKeyboard(trackingSpace,
                holdToOpenCalibration: 1.5f, KeyboardOutline.HighlightShape.KeyShape);

            // Loaded only now: creating the scene unloads assets loaded before it.
            var cutoutMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/PianoMR/Materials/M_PassthroughCutout.mat");
            var barMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/PianoMR/Materials/M_NoteBar.mat");
            var theme = AssetDatabase.LoadAssetAtPath<SongTheme>("Assets/PianoMR/Themes/Theme_Default.asset");
            if (cutoutMat == null) Debug.LogWarning("[PianoMR] M_PassthroughCutout.mat not found. Run PianoMR > Build Starter Scenes once.");

            var cutoutGo = new GameObject("Passthrough Cutout", typeof(MeshFilter), typeof(MeshRenderer));
            cutoutGo.transform.SetParent(keyboard.transform, false);
            var cutoutRenderer = cutoutGo.GetComponent<MeshRenderer>();
            cutoutRenderer.sharedMaterial = cutoutMat;
            cutoutRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            cutoutRenderer.receiveShadows = false;
            var cutout = cutoutGo.AddComponent<KeyboardCutout>();
            PianoMRSetup.Wire(cutout, ("keyboard", keyboard));

            var visualizer = keyboard.gameObject.AddComponent<NoteBarVisualizer>();
            PianoMRSetup.Wire(visualizer, ("midi", midi), ("keyboard", keyboard), ("theme", theme), ("defaultBarMaterial", barMat));
            var loader = new GameObject("Theme Loader").AddComponent<ThemeLoader>();
            PianoMRSetup.Wire(loader, ("theme", theme), ("keyboard", keyboard), ("calibration", calibration),
                ("visualizer", visualizer), ("trackingSpace", trackingSpace));

            // ---- Panel
            var rect = MainMenuSetup.NewPanel("Passthrough Panel", new Vector2(720f, 860f), cam);
            MainMenuSetup.FollowAboveKeys(rect, distance: 1.25f);
            var c = MainMenuSetup.TextColor;
            MainMenuSetup.AddText("Title", rect, new Vector2(0f, 395f), new Vector2(660f, 60f), "Passthrough", 44, c, FontStyle.Bold);
            var status = MainMenuSetup.AddText("Status", rect, new Vector2(0f, 340f), new Vector2(660f, 50f),
                "Select a row to change it (trigger or A).", 22, MainMenuSetup.HintColor, FontStyle.Normal);

            var list = MainMenuSetup.NewRect("Rows", rect, new Vector2(0f, -10f), new Vector2(660f, 630f));
            var layout = list.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 6f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            var menu = rect.gameObject.AddComponent<MenuController>();
            var settings = rect.gameObject.AddComponent<PassthroughSettings>();

            int rowCount = System.Enum.GetValues(typeof(PassthroughSettings.Row)).Length;
            var rows = new MenuButton[rowCount];
            for (int i = 0; i < rowCount; i++)
            {
                rows[i] = MainMenuSetup.AddButton(list, ((PassthroughSettings.Row)i).ToString(), Vector2.zero, new Vector2(620f, 46f));
                rows[i].GetComponentInChildren<Text>().fontSize = 28;
                UnityEventTools.AddIntPersistentListener(rows[i].onPressed, settings.PressRow, i);
                EditorUtility.SetDirty(rows[i]);
            }

            var size = new Vector2(205f, 64f);
            var save = MainMenuSetup.AddButton(rect, "Save", new Vector2(-225f, -375f), size);
            var reset = MainMenuSetup.AddButton(rect, "Reset", new Vector2(0f, -375f), size);
            var cancel = MainMenuSetup.AddButton(rect, "Cancel", new Vector2(225f, -375f), size);
            UnityEventTools.AddVoidPersistentListener(save.onPressed, settings.SaveAndBack);
            UnityEventTools.AddVoidPersistentListener(reset.onPressed, settings.ResetToDefaults);
            UnityEventTools.AddVoidPersistentListener(cancel.onPressed, settings.CancelAndBack);
            foreach (var b in new[] { save, reset, cancel }) EditorUtility.SetDirty(b);

            PianoMRSetup.Wire(menu, ("status", status));
            PianoMRSetup.Wire(settings, ("menu", menu), ("cutout", cutout), ("outline", outline), ("status", status));
            var so = new SerializedObject(settings);
            var rowsProp = so.FindProperty("rows");
            rowsProp.arraySize = rowCount;
            for (int i = 0; i < rowCount; i++) rowsProp.GetArrayElementAtIndex(i).objectReferenceValue = rows[i];
            so.ApplyModifiedPropertiesWithoutUndo();

            MainMenuSetup.AddPointers(menu, trackingSpace, rayMat);

            EditorSceneManager.SaveScene(scene, ScenePath);
            MainMenuSetup.AddToBuild(ScenePath);
            MainMenuSetup.PutMenuFirstInBuild();
            AssetDatabase.SaveAssets();
            Debug.Log("[PianoMR] Passthrough scene built: " + ScenePath + ". It is in the build.");
        }

        /// <summary>
        /// Resources/M_HandPassthrough.mat, which HandPassthrough loads at runtime (it is added to
        /// song scenes by ThemeLoader, so no scene has to reference it).
        /// </summary>
        [MenuItem("PianoMR/Create Hand Passthrough Material")]
        public static void EnsureHandMaterial()
        {
            const string dir = "Assets/PianoMR/Resources";
            const string path = dir + "/M_HandPassthrough.mat";
            System.IO.Directory.CreateDirectory(dir);
            AssetDatabase.Refresh();
            var shader = Shader.Find("PianoMR/HandPassthrough");
            if (shader == null)
            {
                Debug.LogError("[PianoMR] Shader PianoMR/HandPassthrough not found.");
                return;
            }
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) AssetDatabase.CreateAsset(new Material(shader) { name = "M_HandPassthrough" }, path);
            else if (mat.shader != shader) { mat.shader = shader; EditorUtility.SetDirty(mat); }
            AssetDatabase.SaveAssets();
        }
    }
}
