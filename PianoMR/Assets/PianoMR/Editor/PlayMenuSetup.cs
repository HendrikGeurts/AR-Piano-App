using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.UI;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Builds Resources/PlayMenu.prefab, the menu inside song scenes (<see cref="PlayMenu"/>):
    /// a panel standing right behind the keys with the Colour, Record, View and Close buttons, the
    /// colour rows and the take review, a big countdown, laser pointers and an audio source for
    /// the beeps. ThemeLoader instantiates it at runtime, so Core.unity doesn't need rebuilding.
    /// Run from PianoMR > Build Play Menu.
    /// </summary>
    public static class PlayMenuSetup
    {
        const string PrefabPath = "Assets/PianoMR/Resources/PlayMenu.prefab";

        [MenuItem("PianoMR/Build Play Menu")]
        public static void BuildPlayMenuPrefab()
        {
            System.IO.Directory.CreateDirectory("Assets/PianoMR/Resources");
            var rayMat = MainMenuSetup.RayMaterial();

            var root = new GameObject("Play Menu");
            var playMenu = root.AddComponent<PlayMenu>();
            var audio = root.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = 0f;

            // ---- Panel: 1 unit = 1 mm, pivot at the bottom centre so it stands on the keys.
            var panel = MainMenuSetup.NewPanel("Play Menu Panel", new Vector2(520f, 480f), null);
            Object.DestroyImmediate(panel.GetComponent<HeadFollow>());
            panel.SetParent(root.transform, false);
            panel.pivot = new Vector2(0.5f, 0f);
            panel.localPosition = Vector3.zero;

            var c = MainMenuSetup.TextColor;
            // Children are placed relative to the panel's centre (240 mm above its bottom edge).
            MainMenuSetup.AddText("Title", panel, new Vector2(0f, 212f), new Vector2(480f, 44f), "Piano MR", 34, c, FontStyle.Bold);
            var status = MainMenuSetup.AddText("Status", panel, new Vector2(0f, -212f), new Vector2(480f, 44f), "", 20,
                MainMenuSetup.HintColor, FontStyle.Normal);

            var menu = panel.gameObject.AddComponent<MenuController>();
            PianoMRSetup.Wire(menu, ("status", status));

            var buttonSize = new Vector2(440f, 64f);
            var rowSize = new Vector2(440f, 44f);

            // Main page
            var main = Page(panel, "Main");
            var colour = MainMenuSetup.AddButton(main, "Colour", Vector2.zero, buttonSize);
            var record = MainMenuSetup.AddButton(main, "Record a take", Vector2.zero, buttonSize);
            var view = MainMenuSetup.AddButton(main, "View: virtual world", Vector2.zero, buttonSize);
            var close = MainMenuSetup.AddButton(main, "Close", Vector2.zero, buttonSize);
            UnityEventTools.AddVoidPersistentListener(colour.onPressed, playMenu.OpenColour);
            UnityEventTools.AddVoidPersistentListener(record.onPressed, playMenu.StartTake);
            UnityEventTools.AddVoidPersistentListener(view.onPressed, playMenu.ToggleView);
            UnityEventTools.AddVoidPersistentListener(close.onPressed, playMenu.Hide);

            // Colour page
            var colourPage = Page(panel, "Colour");
            int itemCount = System.Enum.GetValues(typeof(PassthroughGrade.Item)).Length;
            var rows = new MenuButton[itemCount];
            for (int i = 0; i < itemCount; i++)
            {
                rows[i] = MainMenuSetup.AddButton(colourPage, ((PassthroughGrade.Item)i).ToString(), Vector2.zero, rowSize);
                rows[i].GetComponentInChildren<Text>().fontSize = 26;
                UnityEventTools.AddIntPersistentListener(rows[i].onPressed, playMenu.PressColourRow, i);
            }
            var save = MainMenuSetup.AddButton(colourPage, "Save", Vector2.zero, rowSize);
            var back = MainMenuSetup.AddButton(colourPage, "Back", Vector2.zero, rowSize);
            UnityEventTools.AddVoidPersistentListener(save.onPressed, playMenu.SaveColour);
            UnityEventTools.AddVoidPersistentListener(back.onPressed, playMenu.CancelColour);

            // Review page (after a take)
            var review = Page(panel, "Review");
            var info = MainMenuSetup.AddText("Info", review, Vector2.zero, new Vector2(460f, 90f), "", 28, c, FontStyle.Normal);
            var infoLayout = info.gameObject.AddComponent<LayoutElement>();
            infoLayout.preferredWidth = 460f;
            infoLayout.preferredHeight = 90f;
            var keep = MainMenuSetup.AddButton(review, "Keep", Vector2.zero, buttonSize);
            var again = MainMenuSetup.AddButton(review, "Start over", Vector2.zero, buttonSize);
            var discard = MainMenuSetup.AddButton(review, "Discard", Vector2.zero, buttonSize);
            UnityEventTools.AddVoidPersistentListener(keep.onPressed, playMenu.KeepTake);
            UnityEventTools.AddVoidPersistentListener(again.onPressed, playMenu.StartOver);
            UnityEventTools.AddVoidPersistentListener(discard.onPressed, playMenu.DiscardTake);

            foreach (var b in panel.GetComponentsInChildren<MenuButton>(true)) EditorUtility.SetDirty(b);

            // ---- Countdown: big text only, no background, same spot as the panel.
            var countdown = MainMenuSetup.NewPanel("Countdown", new Vector2(600f, 400f), null);
            Object.DestroyImmediate(countdown.GetComponent<HeadFollow>());
            Object.DestroyImmediate(countdown.Find("Background").gameObject);
            countdown.SetParent(root.transform, false);
            countdown.pivot = new Vector2(0.5f, 0f);
            countdown.localPosition = Vector3.zero;
            var countdownText = MainMenuSetup.AddText("Text", countdown, Vector2.zero, new Vector2(600f, 400f), "", 110,
                Color.white, FontStyle.Bold);
            countdown.gameObject.SetActive(false);

            // ---- Pointers, under one object so they show and hide with the panel.
            var pointers = new GameObject("Pointers");
            pointers.transform.SetParent(root.transform, false);
            MainMenuSetup.AddPointers(menu, null, rayMat);
            foreach (var name in new[] { "Left Controller Ray", "Right Controller Ray", "Mouse Pointer (editor only)" })
            {
                var go = GameObject.Find(name);
                if (go != null) go.transform.SetParent(pointers.transform, false);
            }

            PianoMRSetup.Wire(playMenu, ("menu", menu), ("panel", panel), ("pointers", pointers),
                ("mainPage", main.gameObject), ("colourPage", colourPage.gameObject), ("reviewPage", review.gameObject),
                ("reviewInfo", info), ("viewButton", view), ("countdownCanvas", countdown), ("countdownText", countdownText), ("audioSource", audio));
            var so = new SerializedObject(playMenu);
            var rowsProp = so.FindProperty("colourRows");
            rowsProp.arraySize = itemCount;
            for (int i = 0; i < itemCount; i++) rowsProp.GetArrayElementAtIndex(i).objectReferenceValue = rows[i];
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            Debug.Log("[PianoMR] Play menu built: " + PrefabPath + ". Song scenes load it at runtime.");
        }

        /// <summary>A page: a column of buttons in the middle of the panel.</summary>
        static RectTransform Page(RectTransform panel, string name)
        {
            var page = MainMenuSetup.NewRect(name, panel, Vector2.zero, new Vector2(480f, 344f));
            var layout = page.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 6f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            return page;
        }
    }
}
