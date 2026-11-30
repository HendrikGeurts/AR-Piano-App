using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Builds SceneSelection.unity: passthrough everywhere (like the main menu) and a panel listing
    /// every playable scene. The list is filled with every SongTheme in the project, Theme_Default
    /// first, then by name. Run from PianoMR > Build Scene Selection Scene, again after adding a
    /// new SongTheme (or drag the theme into the list on the panel's SceneSelection component).
    /// It overwrites SceneSelection.unity only and adds it to the build.
    /// </summary>
    public static class SceneSelectionSetup
    {
        const string ScenePath = "Assets/PianoMR/Scenes/SceneSelection.unity";

        [MenuItem("PianoMR/Build Scene Selection Scene")]
        public static void BuildSceneSelection()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            PianoMRSetup.ConfigurePassthroughRendering();
            var rayMat = MainMenuSetup.RayMaterial();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Load the themes only now: creating a new scene unloads assets loaded before it, and
            // references to them would be saved as "None".
            var themes = AssetDatabase.FindAssets("t:SongTheme")
                .Select(g => AssetDatabase.LoadAssetAtPath<SongTheme>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(t => t != null)
                .OrderBy(t => t.name == "Theme_Default" ? 0 : 1).ThenBy(t => t.DisplayName)
                .ToList();
            var (cam, trackingSpace) = MainMenuSetup.AddPassthroughRig(scene);

            var rect = MainMenuSetup.NewPanel("Scene Selection", new Vector2(680f, 800f), cam);
            var c = MainMenuSetup.TextColor;
            MainMenuSetup.AddText("Title", rect, new Vector2(0f, 330f), new Vector2(620f, 80f), "Scene Selection", 54, c, FontStyle.Bold);
            var status = MainMenuSetup.AddText("Status", rect, new Vector2(0f, -350f), new Vector2(620f, 56f),
                "Pick a scene to play in. Hold B / Y there to come back.", 24, MainMenuSetup.HintColor, FontStyle.Normal);

            // Scrolling list: a masked viewport with a content column that grows with the buttons.
            var viewport = MainMenuSetup.NewRect("Scene List", rect, new Vector2(0f, 45f), new Vector2(600f, 470f));
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = MainMenuSetup.NewRect("Content", viewport, Vector2.zero, Vector2.zero);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 16f;
            layout.padding = new RectOffset(0, 0, 10, 10); // room for the highlighted button's slight zoom
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var size = new Vector2(520f, 88f);
            var template = MainMenuSetup.AddButton(content, "Scene", Vector2.zero, size);
            template.gameObject.SetActive(false);
            var back = MainMenuSetup.AddButton(rect, "Back to menu", new Vector2(0f, -258f), size);

            var menu = rect.gameObject.AddComponent<MenuController>();
            var selection = rect.gameObject.AddComponent<SceneSelection>();
            PianoMRSetup.Wire(menu, ("status", status), ("scrollViewport", viewport));
            PianoMRSetup.Wire(selection, ("menu", menu), ("viewport", viewport), ("content", content),
                ("buttonTemplate", template), ("backButton", back));

            var so = new SerializedObject(selection);
            var list = so.FindProperty("scenes");
            list.arraySize = themes.Count;
            for (int i = 0; i < themes.Count; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = themes[i];
            so.ApplyModifiedPropertiesWithoutUndo();

            UnityEventTools.AddVoidPersistentListener(back.onPressed, selection.BackToMenu);
            EditorUtility.SetDirty(back);

            MainMenuSetup.AddPointers(menu, trackingSpace, rayMat);

            EditorSceneManager.SaveScene(scene, ScenePath);
            MainMenuSetup.AddToBuild(ScenePath);
            MainMenuSetup.PutMenuFirstInBuild();
            AssetDatabase.SaveAssets();
            Debug.Log($"[PianoMR] Scene Selection built: {ScenePath}, listing {themes.Count} scene(s): " +
                      string.Join(", ", themes.Select(t => t.DisplayName)) + ".");
        }
    }
}
