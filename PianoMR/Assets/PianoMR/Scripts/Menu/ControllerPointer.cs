using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.Hands;

namespace PianoMR
{
    /// <summary>
    /// A laser pointer for a <see cref="MenuController"/> panel. It comes from one controller's aim
    /// pose and draws a line to the panel. Pointing at a button highlights it, and the trigger
    /// presses it. Pulling the trigger while not pointing at the panel presses the button picked
    /// with the thumbstick. When the controller is asleep or put down (the Quest then switches to
    /// hand tracking), the same hand points instead and an index pinch clicks; hand rays only show
    /// while they point at the panel. With the EditorMouse source (editor only, no headset) the
    /// mouse points and the left button clicks.
    /// </summary>
    public class ControllerPointer : MonoBehaviour
    {
        public enum Source { LeftController, RightController, EditorMouse }

        [SerializeField] Source source = Source.RightController;
        [SerializeField] MenuController menu;
        [Tooltip("The rig's TrackingSpace: controller poses are relative to it. Found by name when empty.")]
        [SerializeField] Transform trackingSpace;
        [SerializeField] LineRenderer line;
        [Tooltip("Optional dot drawn where the ray meets the panel.")]
        [SerializeField] Transform cursor;
        [SerializeField] float maxDistance = 5f;
        [Tooltip("Length of the ray when it isn't pointing at the panel (meters).")]
        [SerializeField] float idleLength = 0.3f;
        [Tooltip("Keep showing the last ray this long when tracking drops for a moment (seconds).")]
        [SerializeField] float trackingGraceSeconds = 0.25f;

        InputAction _aimPos, _aimRot, _gripPos, _gripRot, _tracked, _trigger;
        MenuButton _hovered;
        Ray _lastRay;
        Mode _lastMode;
        float _lastSeen;

        void Awake()
        {
            if (menu == null) menu = FindAnyObjectByType<MenuController>();
            if (line == null) line = GetComponent<LineRenderer>();
            if (trackingSpace == null)
            {
                var go = GameObject.Find("TrackingSpace");
                if (go != null) trackingSpace = go.transform;
            }
            if (source == Source.EditorMouse) return;

            string hand = source == Source.LeftController ? "{LeftHand}" : "{RightHand}";
            _aimPos = Value($"<XRController>{hand}/pointerPosition", "Vector3");
            _aimRot = Value($"<XRController>{hand}/pointerRotation", "Quaternion");
            _gripPos = Value($"<XRController>{hand}/devicePosition", "Vector3");
            _gripRot = Value($"<XRController>{hand}/deviceRotation", "Quaternion");
            _tracked = new InputAction(type: InputActionType.Button, binding: $"<XRController>{hand}/isTracked");
            _trigger = new InputAction(type: InputActionType.Button, binding: $"<XRController>{hand}/{{TriggerButton}}");
        }

        static InputAction Value(string binding, string controlType) =>
            new InputAction(type: InputActionType.Value, binding: binding, expectedControlType: controlType);

        void OnEnable() => ForEachAction(a => a.Enable());
        void OnDisable()
        {
            ForEachAction(a => a.Disable());
            SetVisible(false, false);
        }
        void OnDestroy() => ForEachAction(a => a.Dispose());

        void ForEachAction(System.Action<InputAction> f)
        {
            foreach (var a in new[] { _aimPos, _aimRot, _gripPos, _gripRot, _tracked, _trigger })
                if (a != null) f(a);
        }

        void Update()
        {
            Ray ray = default;
            Mode mode = menu == null ? Mode.None : GetRay(out ray);
            if (mode != Mode.None)
            {
                _lastRay = ray;
                _lastMode = mode;
                _lastSeen = Time.unscaledTime;
            }
            else if (_lastMode != Mode.None && Time.unscaledTime - _lastSeen < trackingGraceSeconds)
            {
                // Tracking dropped for a moment: keep the last ray instead of flickering.
                ray = _lastRay;
                mode = _lastMode;
            }
            if (mode == Mode.None)
            {
                _hovered = null;
                _lastMode = Mode.None;
                SetVisible(false, false);
                return;
            }

            Vector3 point = default;
            MenuButton button = null;
            bool onPanel = menu.isActiveAndEnabled && menu.Raycast(ray, maxDistance, out point, out button);
            if (!onPanel)
            {
                // Hand rays only show while pointing at the panel, so they don't get in the way
                // (or click anything) while you play.
                if (mode == Mode.Hand)
                {
                    _hovered = null;
                    SetVisible(false, false);
                    return;
                }
                button = null;
                point = ray.GetPoint(idleLength);
            }

            if (button != null && button != _hovered) menu.Hover(button);
            _hovered = button;

            if (Pressed(mode))
            {
                if (button != null) menu.Press(button);
                else if (!onPanel && mode == Mode.Controller && menu.StickNavigation) menu.PressSelected();
            }

            bool drawLine = source != Source.EditorMouse;
            SetVisible(drawLine, onPanel);
            if (drawLine)
            {
                line.positionCount = 2;
                line.SetPosition(0, ray.origin);
                line.SetPosition(1, point);
            }
            if (cursor != null && onPanel)
                cursor.SetPositionAndRotation(point - menu.transform.forward * 0.002f, menu.transform.rotation);
        }

        enum Mode { None, Controller, Hand, Mouse }

        /// <summary>The controller's aim ray; when the controller is asleep or put down, the hand's aim ray instead.</summary>
        Mode GetRay(out Ray ray)
        {
            ray = default;
            if (source == Source.EditorMouse)
            {
                if (!Application.isEditor || XRSettings.isDeviceActive) return Mode.None;
                var cam = Camera.main;
                var mouse = Mouse.current;
                if (cam == null || mouse == null) return Mode.None;
                ray = cam.ScreenPointToRay(mouse.position.ReadValue());
                return Mode.Mouse;
            }

            bool hasAim = _aimPos.controls.Count > 0;
            bool hasGrip = _gripPos.controls.Count > 0;
            bool tracked = _tracked.controls.Count == 0 || _tracked.ReadValue<float>() > 0.5f;
            if ((hasAim || hasGrip) && tracked)
            {
                Vector3 pos = hasAim ? _aimPos.ReadValue<Vector3>() : _gripPos.ReadValue<Vector3>();
                Quaternion rot = hasAim ? _aimRot.ReadValue<Quaternion>() : _gripRot.ReadValue<Quaternion>();
                ray = ToWorld(pos, rot);
                return Mode.Controller;
            }

            // The Quest sends idle controllers to sleep and switches to hand tracking.
            var hand = Hand;
            if (hand != null && hand.added && hand.isTracked.isPressed &&
                ((MetaAimFlags)(ulong)hand.aimFlags.ReadValue() & MetaAimFlags.Valid) != 0)
            {
                ray = ToWorld(hand.devicePosition.ReadValue(), hand.deviceRotation.ReadValue());
                return Mode.Hand;
            }
            return Mode.None;
        }

        MetaAimHand Hand => source == Source.LeftController ? MetaAimHand.left : MetaAimHand.right;

        Ray ToWorld(Vector3 pos, Quaternion rot)
        {
            if (trackingSpace != null)
            {
                pos = trackingSpace.TransformPoint(pos);
                rot = trackingSpace.rotation * rot;
            }
            return new Ray(pos, rot * Vector3.forward);
        }

        /// <summary>Trigger on a controller, index pinch on a hand, left click with the mouse.</summary>
        bool Pressed(Mode mode)
        {
            switch (mode)
            {
                case Mode.Mouse: return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
                case Mode.Controller: return _trigger.WasPressedThisFrame();
                case Mode.Hand: return Hand != null && Hand.indexPressed.wasPressedThisFrame;
                default: return false;
            }
        }

        void SetVisible(bool lineOn, bool cursorOn)
        {
            if (line != null) line.enabled = lineOn;
            if (cursor != null) cursor.gameObject.SetActive(cursorOn);
        }
    }
}
