using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PianoMR
{
    /// <summary>
    /// Runs one world-space menu panel: keeps track of the highlighted button, moves the
    /// highlight with either thumbstick (or the arrow keys in the editor) and presses it with
    /// A / X, a thumbstick click or Enter. <see cref="ControllerPointer"/>s use
    /// <see cref="Raycast"/>, <see cref="Hover"/> and <see cref="Press"/> for pointing.
    /// Put it on the panel's root RectTransform.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class MenuController : MonoBehaviour
    {
        [Tooltip("Top to bottom. Found among the children when empty.")]
        [SerializeField] List<MenuButton> buttons = new List<MenuButton>();
        [Tooltip("Optional line of text for hints and messages.")]
        [SerializeField] Text status;
        [Tooltip("Optional scrolling area: its buttons can only be pointed at where they show inside it.")]
        [SerializeField] RectTransform scrollViewport;
        [Tooltip("How long the press flash shows before the button's action runs (seconds).")]
        [SerializeField] float pressDelay = 0.15f;

        [Header("Thumbstick")]
        [SerializeField] float stickPressThreshold = 0.6f;
        [SerializeField] float stickReleaseThreshold = 0.35f;
        [SerializeField] float repeatDelay = 0.45f;
        [SerializeField] float repeatInterval = 0.18f;

        InputAction _navigate, _confirm;
        int _selected;
        int _stickDir;
        float _nextRepeat;
        bool _busy;
        string _defaultStatus;

        /// <summary>
        /// When false, the thumbsticks and A / X don't move or press the highlight (another script
        /// uses the sticks), and the trigger only presses the button the ray points at.
        /// </summary>
        public bool StickNavigation { get; set; } = true;

        /// <summary>
        /// When true, the highlight stays where it is: the thumbsticks don't move it, pointing at
        /// another button doesn't take it, and any press (trigger, A / X) presses the highlighted
        /// button. Used while a value is being edited.
        /// </summary>
        public bool SelectionLocked { get; set; }

        public MenuButton Selected => _selected >= 0 && _selected < buttons.Count ? buttons[_selected] : null;
        /// <summary>The button pressed most recently, for messages from its action.</summary>
        public MenuButton LastPressed { get; private set; }

        void Awake()
        {
            if (buttons.Count == 0) GetComponentsInChildren(true, buttons); // hidden ones too
            if (status != null) _defaultStatus = status.text;

            _navigate = new InputAction("Navigate", InputActionType.Value, expectedControlType: "Vector2");
            _navigate.AddBinding("<XRController>{LeftHand}/{Primary2DAxis}");
            _navigate.AddBinding("<XRController>{RightHand}/{Primary2DAxis}");
            _navigate.AddBinding("<Gamepad>/leftStick");
            _navigate.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");

            _confirm = new InputAction("Confirm", InputActionType.Button);
            _confirm.AddBinding("<XRController>{LeftHand}/{PrimaryButton}");   // X
            _confirm.AddBinding("<XRController>{RightHand}/{PrimaryButton}");  // A
            _confirm.AddBinding("<XRController>{LeftHand}/{Primary2DAxisClick}");
            _confirm.AddBinding("<XRController>{RightHand}/{Primary2DAxisClick}");
            _confirm.AddBinding("<Gamepad>/buttonSouth");
            _confirm.AddBinding("<Keyboard>/enter");
            _confirm.AddBinding("<Keyboard>/space");
        }

        void OnEnable()
        {
            _navigate.Enable();
            _confirm.Enable();
            _busy = false;
            Select(Mathf.Clamp(_selected, 0, buttons.Count - 1));
        }

        void OnDisable()
        {
            _navigate.Disable();
            _confirm.Disable();
        }

        void OnDestroy()
        {
            _navigate.Dispose();
            _confirm.Dispose();
        }

        void Update()
        {
            // Keep the highlight on a visible button when buttons are shown / hidden.
            if (Selected == null || !Selected.isActiveAndEnabled) Select(_selected);
            if (!StickNavigation)
            {
                _stickDir = 0;
                return;
            }

            float y = SelectionLocked ? 0f : _navigate.ReadValue<Vector2>().y;
            int dir = _stickDir;
            if (Mathf.Abs(y) < stickReleaseThreshold) dir = 0;
            else if (Mathf.Abs(y) > stickPressThreshold) dir = y > 0f ? -1 : 1; // stick up = previous button

            if (dir != 0)
            {
                if (dir != _stickDir)
                {
                    Step(dir);
                    _nextRepeat = Time.unscaledTime + repeatDelay;
                }
                else if (Time.unscaledTime >= _nextRepeat)
                {
                    Step(dir);
                    _nextRepeat = Time.unscaledTime + repeatInterval;
                }
            }
            _stickDir = dir;

            if (_confirm.WasPressedThisFrame()) PressSelected();
        }

        /// <summary>Replaces the buttons (top to bottom), e.g. after creating them at runtime.</summary>
        public void SetButtons(IEnumerable<MenuButton> newButtons)
        {
            buttons.Clear();
            buttons.AddRange(newButtons);
            Select(0);
        }

        bool Usable(int i) => i >= 0 && i < buttons.Count && buttons[i] != null && buttons[i].isActiveAndEnabled;

        /// <summary>Moves the highlight to the next visible button up (-1) or down (+1).</summary>
        void Step(int dir)
        {
            for (int i = _selected + dir; i >= 0 && i < buttons.Count; i += dir)
            {
                if (Usable(i))
                {
                    Select(i);
                    return;
                }
            }
        }

        /// <summary>Highlights a button by index; hidden buttons pass the highlight to the nearest visible one.</summary>
        public void Select(int index)
        {
            if (buttons.Count == 0) return;
            index = Mathf.Clamp(index, 0, buttons.Count - 1);
            if (!Usable(index))
            {
                int found = -1;
                for (int d = 1; d < buttons.Count && found < 0; d++)
                {
                    if (Usable(index + d)) found = index + d;
                    else if (Usable(index - d)) found = index - d;
                }
                if (found >= 0) index = found;
            }
            _selected = index;
            for (int i = 0; i < buttons.Count; i++)
                if (buttons[i] != null) buttons[i].SetHighlighted(i == _selected);
        }

        /// <summary>A pointer moved onto a button.</summary>
        public void Hover(MenuButton button)
        {
            if (SelectionLocked) return;
            int i = buttons.IndexOf(button);
            if (i >= 0 && i != _selected) Select(i);
        }

        public void PressSelected()
        {
            if (Selected != null) Press(Selected);
        }

        public void Press(MenuButton button)
        {
            if (SelectionLocked) button = Selected;
            if (_busy || button == null || !button.isActiveAndEnabled) return;
            Hover(button);
            StartCoroutine(PressRoutine(button));
        }

        IEnumerator PressRoutine(MenuButton button)
        {
            _busy = true;
            LastPressed = button;
            button.Flash();
            yield return new WaitForSecondsRealtime(pressDelay);
            _busy = false;
            button.onPressed.Invoke();
        }

        /// <summary>Shows a message on the status line. Null or empty restores the default hint.</summary>
        public void ShowStatus(string message)
        {
            if (status != null) status.text = string.IsNullOrEmpty(message) ? _defaultStatus : message;
        }

        /// <summary>
        /// Intersects a world-space ray with the panel. Returns true when it lands on the panel
        /// (from the front, within maxDistance); <paramref name="button"/> is the button under it, if any.
        /// </summary>
        public bool Raycast(Ray ray, float maxDistance, out Vector3 point, out MenuButton button)
        {
            point = default;
            button = null;
            if (Vector3.Dot(ray.direction, transform.forward) <= 0f) return false; // behind the panel

            var plane = new Plane(-transform.forward, transform.position);
            if (!plane.Raycast(ray, out float distance) || distance > maxDistance) return false;

            point = ray.GetPoint(distance);
            var rect = (RectTransform)transform;
            if (!rect.rect.Contains((Vector2)rect.InverseTransformPoint(point))) return false;

            foreach (var b in buttons)
            {
                if (b == null || !b.isActiveAndEnabled) continue;
                if (scrollViewport != null && b.transform.IsChildOf(scrollViewport) &&
                    !scrollViewport.rect.Contains((Vector2)scrollViewport.InverseTransformPoint(point))) continue;
                if (b.Contains(point))
                {
                    button = b;
                    break;
                }
            }
            return true;
        }
    }
}
