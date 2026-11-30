using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PianoMR
{
    /// <summary>
    /// The Scene Selection panel: one button per playable scene (a <see cref="SongTheme"/>), in a
    /// list that scrolls to keep the highlighted button in view. Pressing one loads Core with that
    /// theme, and Core loads the theme's environment around the real keys.
    ///
    /// To add a scene, add its SongTheme to <see cref="scenes"/> (or rerun
    /// PianoMR > Build Scene Selection Scene, which lists every SongTheme in the project).
    /// </summary>
    public class SceneSelection : MonoBehaviour
    {
        [SerializeField] MenuController menu;
        [Tooltip("The list's visible area (has a RectMask2D).")]
        [SerializeField] RectTransform viewport;
        [Tooltip("Holds the scene buttons; moved up and down to scroll.")]
        [SerializeField] RectTransform content;
        [Tooltip("Hidden button copied once per scene.")]
        [SerializeField] MenuButton buttonTemplate;
        [SerializeField] MenuButton backButton;
        [Tooltip("Every playable scene, top to bottom. Add each new song's SongTheme here.")]
        [SerializeField] List<SongTheme> scenes = new List<SongTheme>();
        [Tooltip("Space kept between the highlighted button and the list's edge when scrolling (UI units = mm).")]
        [SerializeField] float scrollPadding = 12f;

        float _scrollTarget;

        void Awake()
        {
            if (menu == null) menu = GetComponent<MenuController>();
        }

        void Start()
        {
            var buttons = new List<MenuButton>();
            foreach (var theme in scenes)
            {
                if (theme == null) continue;
                var button = Instantiate(buttonTemplate, content);
                button.name = theme.DisplayName + " Button";
                button.gameObject.SetActive(true);
                button.SetLabel(theme.DisplayName);
                var picked = theme;
                button.onPressed.AddListener(() => Play(picked));
                buttons.Add(button);
            }
            if (buttons.Count == 0) menu.ShowStatus("No scenes yet. Add a SongTheme to the Scene Selection list.");
            if (backButton != null) buttons.Add(backButton);
            menu.SetButtons(buttons);
        }

        void LateUpdate()
        {
            if (viewport == null || content == null) return;
            float maxScroll = Mathf.Max(0f, content.rect.height - viewport.rect.height);

            MenuButton selected = menu.Selected;
            if (selected != null && selected.transform.parent == content)
            {
                // The selected button's top and bottom, in the viewport's space.
                Rect r = selected.Rect.rect;
                float top = viewport.InverseTransformPoint(selected.transform.TransformPoint(new Vector3(0f, r.yMax))).y;
                float bottom = viewport.InverseTransformPoint(selected.transform.TransformPoint(new Vector3(0f, r.yMin))).y;
                Rect view = viewport.rect;
                float y = content.anchoredPosition.y;
                if (top > view.yMax - scrollPadding) _scrollTarget = y - (top - (view.yMax - scrollPadding));
                else if (bottom < view.yMin + scrollPadding) _scrollTarget = y + (view.yMin + scrollPadding - bottom);
            }
            _scrollTarget = Mathf.Clamp(_scrollTarget, 0f, maxScroll);

            Vector2 pos = content.anchoredPosition;
            pos.y = Mathf.Lerp(pos.y, _scrollTarget, 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));
            content.anchoredPosition = pos;
        }

        /// <summary>Opens a scene: Core with this theme, which loads the theme's environment.</summary>
        public void Play(SongTheme theme)
        {
            if (!Application.CanStreamedLevelBeLoaded(MainMenu.PlayScene))
            {
                menu.ShowStatus($"The '{MainMenu.PlayScene}' scene isn't in the build.");
                return;
            }
            if (!string.IsNullOrEmpty(theme.environmentScene) && !Application.CanStreamedLevelBeLoaded(theme.environmentScene))
            {
                menu.ShowStatus($"\"{theme.DisplayName}\" isn't in the build yet ({theme.environmentScene}).");
                return;
            }
            ThemeLoader.Requested = theme;
            SceneManager.LoadScene(MainMenu.PlayScene);
        }

        public void BackToMenu() => SceneManager.LoadScene(MainMenu.MenuScene);
    }
}
