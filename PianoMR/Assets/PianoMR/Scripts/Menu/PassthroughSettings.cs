using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PianoMR
{
    /// <summary>
    /// The Passthrough scene's panel, in three pages (the first row switches between them):
    /// Keyboard (shape, size and position of the hole over the keys), Hands (hand passthrough) and
    /// Colour (grading of the passthrough image to fit the environment).
    ///
    /// Move between rows with the thumbstick (or point). Press a value row (trigger or A / X) to
    /// start editing it: the highlight is then locked on that row and the stick left / right
    /// changes the value. Press again to finish, which unlocks the highlight. Toggle rows switch
    /// with one press. Save keeps everything for every scene.
    /// </summary>
    public class PassthroughSettings : MonoBehaviour
    {
        public enum Row
        {
            Page,
            Shape, Front, Back, Sides, Above, Below, MoveSideways, MoveForward, MoveUp, Outlines,
            Hands, HandMargin,
            MatchScene, Brightness, Contrast, Saturation, Warmth,
        }

        public enum Page { Keyboard, Hands, Colour }

        [SerializeField] MenuController menu;
        [SerializeField] KeyboardCutout cutout;
        [SerializeField] KeyboardOutline outline;
        [Tooltip("Found at start when empty (ThemeLoader adds one).")]
        [SerializeField] HandPassthrough hands;
        [Tooltip("Found at start when empty (ThemeLoader adds one).")]
        [SerializeField] PassthroughGrade grade;
        [SerializeField] Text status;
        [Tooltip("One button per Row, in the same order.")]
        [SerializeField] MenuButton[] rows = new MenuButton[18];

        [Header("Stick")]
        [Tooltip("One tap changes a size by this much (meters).")]
        [SerializeField] float step = 0.001f;
        [Tooltip("Speed while held, from slow to fast (meters per second).")]
        [SerializeField] Vector2 holdSpeed = new Vector2(0.008f, 0.05f);
        [Tooltip("One tap changes a colour setting by this much.")]
        [SerializeField] float colourStep = 0.05f;
        [Tooltip("Colour change speed while held, from slow to fast (per second).")]
        [SerializeField] Vector2 colourHoldSpeed = new Vector2(0.3f, 1f);
        [SerializeField] float holdDelay = 0.35f;

        const string IdleHint = "Select a row to change it (trigger or A).";
        const string EditHint = "Stick left / right changes it. Press again when done.";

        StickStepper _stick;
        int _editing = -1;
        Page _page;
        KeyboardCutout.Settings _savedCutout;
        HandPassthrough.Settings _savedHands;
        PassthroughGrade.Settings _savedGrade;

        void Awake()
        {
            if (menu == null) menu = GetComponent<MenuController>();
            if (cutout == null) cutout = FindAnyObjectByType<KeyboardCutout>();
            _stick = new StickStepper();
        }

        void OnEnable() => _stick.Enable();
        void OnDisable() => _stick.Disable();
        void OnDestroy() => _stick.Dispose();

        void Start()
        {
            if (hands == null) hands = FindAnyObjectByType<HandPassthrough>();
            if (grade == null) grade = FindAnyObjectByType<PassthroughGrade>();
            _savedCutout = cutout.Current;
            if (hands != null) _savedHands = hands.Current;
            if (grade != null) _savedGrade = grade.Current;
            if (outline != null)
            {
                outline.Visible = true;
                outline.OutlinesVisible = true;
                outline.LightPlayedKeys = false;
            }
            ShowStatus(IdleHint);
            ShowPage(Page.Keyboard);
        }

        void Update()
        {
            if (_editing < 0) return;
            bool colour = IsColour((Row)_editing);
            float delta = _stick.Read(colour ? colourStep : step, colour ? colourHoldSpeed : holdSpeed, holdDelay);
            if (delta != 0f) Change((Row)_editing, delta);
        }

        // ------------------------------------------------------------------ rows and pages

        static bool IsToggle(Row row) =>
            row == Row.Page || row == Row.Shape || row == Row.Outlines || row == Row.Hands || row == Row.MatchScene;

        static bool IsColour(Row row) => row >= Row.Brightness && row <= Row.Warmth;

        static Page PageOf(Row row) =>
            row >= Row.MatchScene ? Page.Colour : row >= Row.Hands ? Page.Hands : Page.Keyboard;

        void ShowPage(Page page)
        {
            _page = page;
            for (int i = 1; i < rows.Length; i++)
                if (rows[i] != null) rows[i].gameObject.SetActive(PageOf((Row)i) == page);
            Refresh();
        }

        void SetEditing(int row)
        {
            _editing = row;
            _stick.Reset();
            menu.SelectionLocked = row >= 0;
            ShowStatus(row >= 0 ? EditHint : IdleHint);
            Refresh();
        }

        void Toggle(Row row)
        {
            switch (row)
            {
                case Row.Page:
                    ShowPage((Page)(((int)_page + 1) % 3));
                    return;
                case Row.Shape:
                    // Each shape starts from its own defaults; the position offset is kept.
                    var s = cutout.Current;
                    var next = KeyboardCutout.Settings.DefaultFor(s.shape == KeyboardCutout.CutoutShape.Keys
                        ? KeyboardCutout.CutoutShape.Box : KeyboardCutout.CutoutShape.Keys);
                    next.offset = s.offset;
                    cutout.Current = next;
                    break;
                case Row.Outlines:
                    if (outline != null) outline.OutlinesVisible = !outline.OutlinesVisible;
                    break;
                case Row.Hands:
                    if (hands == null) break;
                    var h = hands.Current;
                    h.enabled = !h.enabled;
                    hands.Current = h;
                    break;
                case Row.MatchScene:
                    if (grade != null) grade.Change(PassthroughGrade.Item.MatchScene, 0f);
                    break;
            }
            Refresh();
        }

        void Change(Row row, float delta)
        {
            if (row == Row.HandMargin)
            {
                if (hands == null) return;
                var h = hands.Current;
                h.margin = Mathf.Clamp(h.margin + delta, 0f, 0.03f);
                hands.Current = h;
            }
            else if (IsColour(row))
            {
                if (grade != null) grade.Change(GradeItem(row), delta);
            }
            else
            {
                var s = cutout.Current;
                switch (row)
                {
                    case Row.Front: s.frontMargin = Mathf.Clamp(s.frontMargin + delta, -0.02f, 0.3f); break;
                    case Row.Back: s.backMargin = Mathf.Clamp(s.backMargin + delta, -0.05f, 0.3f); break;
                    case Row.Sides: s.sideMargin = Mathf.Clamp(s.sideMargin + delta, -0.01f, 0.2f); break;
                    case Row.Above: s.heightAbove = Mathf.Clamp(s.heightAbove + delta, -0.01f, 0.5f); break;
                    case Row.Below: s.depthBelow = Mathf.Clamp(s.depthBelow + delta, 0f, 0.3f); break;
                    case Row.MoveSideways: s.offset.x = Mathf.Clamp(s.offset.x + delta, -0.1f, 0.1f); break;
                    case Row.MoveForward: s.offset.z = Mathf.Clamp(s.offset.z + delta, -0.1f, 0.1f); break;
                    case Row.MoveUp: s.offset.y = Mathf.Clamp(s.offset.y + delta, -0.1f, 0.1f); break;
                }
                cutout.Current = s;
            }
            Refresh();
        }

        static string Mm(float meters)
        {
            float mm = meters * 1000f;
            return (mm > 0.05f ? "+" : "") + mm.ToString("0") + " mm";
        }

        static PassthroughGrade.Item GradeItem(Row row) => (PassthroughGrade.Item)(row - Row.MatchScene);

        void Refresh()
        {
            string[] names = { "Keyboard", "Hands", "Colour" };
            string tabs = "";
            for (int i = 0; i < 3; i++) tabs += i == (int)_page ? "  [" + names[i] + "]  " : "  " + names[i] + "  ";
            Label(Row.Page, "Page:" + tabs);

            var s = cutout.Current;
            bool keys = s.shape == KeyboardCutout.CutoutShape.Keys;
            Label(Row.Shape, "Shape:  " + (keys ? "exact keys" : "box around the keys"));
            Label(Row.Front, "Front edge:  " + Mm(s.frontMargin));
            Label(Row.Back, "Back edge:  " + Mm(s.backMargin));
            Label(Row.Sides, (keys ? "Sides and black keys:  " : "Sides:  ") + Mm(s.sideMargin));
            Label(Row.Above, "Height above keys:  " + Mm(s.heightAbove));
            Label(Row.Below, "Depth below keys:  " + Mm(s.depthBelow));
            Label(Row.MoveSideways, "Move left / right:  " + Mm(s.offset.x));
            Label(Row.MoveForward, "Move closer / away:  " + Mm(s.offset.z));
            Label(Row.MoveUp, "Move down / up:  " + Mm(s.offset.y));
            Label(Row.Outlines, "Key outlines:  " + (outline != null && outline.OutlinesVisible ? "on" : "off"));

            Label(Row.Hands, "Hands show through:  " + (hands == null ? "not available" : hands.Current.enabled ? "on" : "off"));
            Label(Row.HandMargin, "Hand margin:  " + (hands == null ? "-" : Mm(hands.Current.margin)));

            for (var r = Row.MatchScene; r <= Row.Warmth; r++)
                Label(r, grade != null ? grade.Describe(GradeItem(r)) : r + ":  not available");
        }

        void Label(Row row, string text)
        {
            int i = (int)row;
            if (i >= rows.Length || rows[i] == null) return;
            rows[i].SetLabel(i == _editing ? "<   " + text + "   >" : text);
        }

        void ShowStatus(string text)
        {
            if (status != null) status.text = text;
        }

        // ------------------------------------------------------------------ buttons (wired in the scene)

        /// <summary>Pressing a row: toggle rows switch; value rows start or finish editing.</summary>
        public void PressRow(int row)
        {
            if (IsToggle((Row)row))
            {
                Toggle((Row)row);
                return;
            }
            SetEditing(_editing == row ? -1 : row);
        }

        public void ResetToDefaults()
        {
            SetEditing(-1);
            switch (_page)
            {
                case Page.Keyboard: cutout.Current = KeyboardCutout.Settings.DefaultFor(cutout.Current.shape); break;
                case Page.Hands: if (hands != null) hands.Current = HandPassthrough.Settings.Default; break;
                case Page.Colour: if (grade != null) grade.Current = PassthroughGrade.Settings.Default; break;
            }
            Refresh();
            ShowStatus("This page is back to its defaults. Save to keep them.");
        }

        public void SaveAndBack()
        {
            cutout.Save();
            if (hands != null) hands.Save();
            if (grade != null) grade.Save();
            SceneManager.LoadScene(MainMenu.MenuScene);
        }

        public void CancelAndBack()
        {
            cutout.Current = _savedCutout;
            if (hands != null) hands.Current = _savedHands;
            if (grade != null) grade.Current = _savedGrade;
            SceneManager.LoadScene(MainMenu.MenuScene);
        }
    }
}
