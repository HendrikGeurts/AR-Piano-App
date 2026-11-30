using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Hands;

namespace PianoMR
{
    /// <summary>
    /// Runs the Calibration scene in three steps:
    /// 1. Press a handful of keys spread over the keyboard with one index finger. Hand tracking
    ///    samples the fingertip while each key is held, and <see cref="KeyboardFit"/> fits the
    ///    keyboard to all of them.
    /// 2. Fine-tune by eye: key outlines are drawn over passthrough and the thumbsticks nudge them
    ///    until they sit on the real keys (this is what the recording shows, so it beats any sensor).
    /// 3. Save: <see cref="PianoCalibration"/> stores it and anchors it to the room.
    /// </summary>
    public class CalibrationWizard : MonoBehaviour
    {
        enum Step { Intro, Pressing, FineTune, Saving, Saved }

        [Header("Scene")]
        [SerializeField] MidiInput midi;
        [SerializeField] PianoKeyboard keyboard;
        [SerializeField] PianoCalibration calibration;
        [SerializeField] KeyboardOutline outline;
        [SerializeField] MenuController menu;

        [Header("Panel")]
        [SerializeField] Text title;
        [SerializeField] Text body;
        [SerializeField] Text status;
        [SerializeField] MenuButton fineTuneButton;
        [SerializeField] MenuButton startOverButton;
        [SerializeField] MenuButton doneButton;
        [SerializeField] MenuButton redoButton;
        [SerializeField] MenuButton backButton;

        [Header("Key presses")]
        [Tooltip("Keys to press, in order. White keys spread over the whole keyboard work best.")]
        [SerializeField] int[] keysToPress = { 21, 36, 60, 84, 108 }; // A0 C2 C4 C6 C8
        [Tooltip("How far behind the front edge of the key the fingertip presses (meters). Fine-tuning corrects the rest.")]
        [SerializeField] float fingertipDepthFromFront = 0.04f;
        [Tooltip("Fingertip joint height to the key's resting top surface (meters). The key is pressed down ~1 cm " +
                 "when the note fires; the joint sits a few mm above the finger pad.")]
        [SerializeField] float heightOffset = 0.006f;
        [Tooltip("While the key is held, the fingertip is sampled this long and the median is used (seconds).")]
        [SerializeField] float sampleSeconds = 0.25f;
        [Tooltip("Retry when the presses disagree by more than this (meters, RMS).")]
        [SerializeField] float maxFitError = 0.02f;

        [Header("Fine-tune speeds at full stick")]
        [SerializeField] float moveSpeed = 0.03f;      // m/s
        [SerializeField] float heightSpeed = 0.015f;   // m/s
        [SerializeField] float turnSpeed = 4f;         // deg/s
        [SerializeField] float keyWidthSpeed = 0.0001f; // m/s per white key (≈ 5 mm/s over the whole keyboard)

        Step _step;
        readonly List<KeyboardFit.Sample> _samples = new List<KeyboardFit.Sample>();
        int _next;
        bool _sampling;
        Pose _pose;          // keyboard origin in tracking space, being edited
        float _width;
        Pose _scenePose;     // where the keyboard sits in the scene file (editor simulation)
        InputAction _leftStick, _rightStick, _grip;
        InputAction _kbMove, _kbHeight, _kbTurn, _kbWidth;
        static readonly List<XRHandSubsystem> HandSubsystems = new List<XRHandSubsystem>();

        // ------------------------------------------------------------------ lifecycle

        void Awake()
        {
            if (midi == null) midi = FindAnyObjectByType<MidiInput>();
            if (keyboard == null) keyboard = FindAnyObjectByType<PianoKeyboard>();
            if (calibration == null) calibration = FindAnyObjectByType<PianoCalibration>();
            if (menu == null) menu = GetComponent<MenuController>();
            _scenePose = new Pose(keyboard.transform.position, keyboard.transform.rotation);

            _leftStick = Stick("<XRController>{LeftHand}/{Primary2DAxis}");
            _rightStick = Stick("<XRController>{RightHand}/{Primary2DAxis}");
            _grip = new InputAction("Grip", InputActionType.Button);
            _grip.AddBinding("<XRController>{LeftHand}/{GripButton}");
            _grip.AddBinding("<XRController>{RightHand}/{GripButton}");
            _grip.AddBinding("<Keyboard>/leftShift");

            // Editor without a headset: arrows move, PageUp/Down height, , . turn, - = key width.
            _kbMove = new InputAction("Move", InputActionType.Value, expectedControlType: "Vector2");
            _kbMove.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
                   .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            _kbHeight = Axis("<Keyboard>/pageDown", "<Keyboard>/pageUp");
            _kbTurn = Axis("<Keyboard>/comma", "<Keyboard>/period");
            _kbWidth = Axis("<Keyboard>/minus", "<Keyboard>/equals");
        }

        static InputAction Stick(string binding) =>
            new InputAction(type: InputActionType.Value, binding: binding, expectedControlType: "Vector2");

        static InputAction Axis(string negative, string positive)
        {
            var a = new InputAction(type: InputActionType.Value, expectedControlType: "Axis");
            a.AddCompositeBinding("1DAxis").With("Negative", negative).With("Positive", positive);
            return a;
        }

        IEnumerable<InputAction> Actions()
        {
            yield return _leftStick; yield return _rightStick; yield return _grip;
            yield return _kbMove; yield return _kbHeight; yield return _kbTurn; yield return _kbWidth;
        }

        void OnEnable()
        {
            foreach (var a in Actions()) a.Enable();
            midi.NoteOn += OnNoteOn;
        }

        void OnDisable()
        {
            foreach (var a in Actions()) a.Disable();
            midi.NoteOn -= OnNoteOn;
            if (calibration != null) calibration.HoldPlacement = false;
        }

        void OnDestroy()
        {
            foreach (var a in Actions()) a.Dispose();
        }

        void Start()
        {
            if (calibration.HasCalibration) EnterIntro();
            else EnterPressing();
        }

        void Update()
        {
            switch (_step)
            {
                case Step.Intro: body.text = IntroText(); break;
                case Step.FineTune: UpdateFineTune(); break;
            }
        }

        // ------------------------------------------------------------------ steps

        void EnterIntro()
        {
            _step = Step.Intro;
            calibration.HoldPlacement = false;
            menu.StickNavigation = true;
            outline.Visible = true;
            outline.TargetNote = -1;
            title.text = "Calibration";
            body.text = IntroText();
            SetStatus("");
            ShowButtons(fineTuneButton, startOverButton, backButton);
        }

        string IntroText()
        {
            string anchor = calibration.Anchor switch
            {
                PianoCalibration.AnchorState.Found => "It is anchored to this room.",
                PianoCalibration.AnchorState.Loading => "Looking for the room anchor...",
                PianoCalibration.AnchorState.NotFound => "The room anchor wasn't found, so it may be off.",
                _ => "It isn't anchored to the room yet.",
            };
            return "Your piano is calibrated. " + anchor + "\nCheck that the outlines sit on your real keys.";
        }

        void EnterPressing()
        {
            _step = Step.Pressing;
            _samples.Clear();
            _next = 0;
            _sampling = false;
            calibration.HoldPlacement = true;
            menu.StickNavigation = true;
            outline.Visible = false;
            outline.TargetNote = -1;
            title.text = "Calibration: press the keys";
            SetStatus("Put the controllers down so your hands are tracked.");
            ShowButtons(backButton);
            ShowPressText();
        }

        void ShowPressText()
        {
            int note = keysToPress[_next];
            body.text = $"Press {KeyboardLayout.NoteName(note)} with one index finger and hold it briefly.\n" +
                        $"Key {_next + 1} of {keysToPress.Length}";
            outline.TargetNote = note;
        }

        void OnNoteOn(int note, float velocity)
        {
            if (_step == Step.Intro || _step == Step.Saved)
            {
                return; // outlines light up by themselves
            }
            if (_step != Step.Pressing || _sampling) return;

            int expected = keysToPress[_next];
            if (note != expected)
            {
                SetStatus($"That was {KeyboardLayout.NoteName(note)}. Press {KeyboardLayout.NoteName(expected)}.");
                return;
            }
            StartCoroutine(SampleKey(note));
        }

        IEnumerator SampleKey(int note)
        {
            _sampling = true;
            var points = new List<Vector3>();
            int hand = PressingHand();
            float end = Time.time + sampleSeconds;
            do
            {
                if (TryGetFingertip(hand, note, out Vector3 p)) points.Add(p);
                yield return null;
            } while (Time.time < end && midi.IsHeld(note));
            _sampling = false;

            if (points.Count == 0)
            {
                SetStatus("Can't see your hand. Put the controllers down and press the key again.");
                yield break;
            }

            _samples.Add(new KeyboardFit.Sample { note = note, fingertip = Median(points) });
            SetStatus("");
            _next++;

            // Show the fit so far: from the second key on, the outlines appear and get closer each time.
            var fit = KeyboardFit.Solve(_samples, keyboard.lowestNote, fingertipDepthFromFront, heightOffset);
            if (fit.valid)
            {
                _pose = fit.pose;
                _width = fit.whiteKeyWidth;
                calibration.Place(_pose, _width);
                outline.Visible = true;
            }

            if (_next < keysToPress.Length)
            {
                ShowPressText();
                yield break;
            }

            outline.TargetNote = -1;
            if (!fit.valid || fit.rmsError > maxFitError)
            {
                string why = !fit.valid ? fit.problem : $"the presses were {fit.rmsError * 1000f:F0} mm apart from each other";
                Debug.LogWarning("[CalibrationWizard] Fit rejected: " + why);
                EnterPressing();
                SetStatus($"That didn't line up ({why}). Let's try again.");
                yield break;
            }
            Debug.Log($"[CalibrationWizard] Fit from {_samples.Count} keys: white key {fit.whiteKeyWidth * 1000f:F2} mm, " +
                      $"error {fit.rmsError * 1000f:F1} mm RMS.");
            EnterFineTune();
        }

        void EnterFineTune()
        {
            if (_step != Step.Pressing)
            {
                _pose = calibration.TrackingPose;
                _width = keyboard.whiteKeyWidth;
            }
            _step = Step.FineTune;
            calibration.HoldPlacement = true;
            menu.StickNavigation = false; // the sticks move the keyboard now
            outline.Visible = true;
            outline.TargetNote = -1;
            calibration.Place(_pose, _width);
            title.text = "Calibration: fine-tune";
            body.text = "Pick up the controllers and line the outlines up with your real keys.\n" +
                        "Left stick: move   Right stick: up/down, turn\n" +
                        "Hold grip + right stick up/down: key width\n" +
                        "Play a few keys to check, then point at Done.";
            ShowButtons(doneButton, redoButton, backButton);
        }

        void UpdateFineTune()
        {
            float dt = Time.deltaTime;
            Vector2 left = Curve(_leftStick.ReadValue<Vector2>()) + _kbMove.ReadValue<Vector2>();
            Vector2 right = Curve(_rightStick.ReadValue<Vector2>());
            bool grip = _grip.IsPressed();

            float height = (grip ? 0f : right.y) + _kbHeight.ReadValue<float>();
            float turn = (grip ? 0f : right.x) + _kbTurn.ReadValue<float>();
            float widen = (grip ? right.y : 0f) + _kbWidth.ReadValue<float>();

            bool changed = false;
            Vector3 kRight = _pose.rotation * Vector3.right;
            Vector3 kForward = _pose.rotation * Vector3.forward;

            if (left.sqrMagnitude > 0f || height != 0f)
            {
                _pose.position += (kRight * left.x + kForward * left.y) * (moveSpeed * dt) + Vector3.up * (height * heightSpeed * dt);
                changed = true;
            }
            if (turn != 0f)
            {
                // Turn around the middle of the keyboard, so both ends move.
                Vector3 center = Center(_pose, _width);
                _pose.rotation = Quaternion.Euler(0f, turn * turnSpeed * dt, 0f) * _pose.rotation;
                _pose.position = center - _pose.rotation * CenterLocal(_width);
                changed = true;
            }
            if (widen != 0f)
            {
                // Grow from the middle, so both ends move out.
                Vector3 center = Center(_pose, _width);
                _width = Mathf.Clamp(_width + widen * keyWidthSpeed * dt, KeyboardFit.MinWhiteKeyWidth, KeyboardFit.MaxWhiteKeyWidth);
                _pose.position = center - _pose.rotation * CenterLocal(_width);
                changed = true;
            }

            if (changed) calibration.Place(_pose, _width);
            SetStatus($"Key width {_width * 1000f:F2} mm    Key height {_pose.position.y * 100f:F1} cm above the floor");
        }

        Vector3 CenterLocal(float width) =>
            new Vector3(KeyboardLayout.WhiteKeyCount(keyboard.lowestNote, keyboard.highestNote) * width * 0.5f, 0f, 0f);

        Vector3 Center(Pose pose, float width) => pose.position + pose.rotation * CenterLocal(width);

        static Vector2 Curve(Vector2 v)
        {
            const float dead = 0.15f;
            float m = v.magnitude;
            if (m < dead) return Vector2.zero;
            float t = (Mathf.Min(m, 1f) - dead) / (1f - dead);
            return v / m * (t * t); // gentle near the centre for precise nudges
        }

        async void Save()
        {
            _step = Step.Saving;
            menu.StickNavigation = true;
            title.text = "Calibration";
            body.text = "Saving...";
            SetStatus("");
            ShowButtons();
            calibration.HoldPlacement = false;

            var result = await calibration.SaveAsync(_pose, _width);
            if (this == null) return;

            _step = Step.Saved;
            body.text = result == PianoCalibration.SaveResult.SavedWithAnchor
                ? "Saved and anchored to this room. It stays put after restarts and recentering."
                : "Saved, but the room anchor failed. Recalibrate after you recenter the headset.";
            ShowButtons(backButton, fineTuneButton);
            menu.Select(0);
        }

        // ------------------------------------------------------------------ buttons (wired in the scene)

        public void FineTune() => EnterFineTune();
        public void StartOver() => EnterPressing();
        public void Done()
        {
            if (_step == Step.FineTune) Save();
        }
        public void RedoKeys() => EnterPressing();
        public void BackToMenu()
        {
            calibration.HoldPlacement = false;
            if (Application.CanStreamedLevelBeLoaded(MainMenu.MenuScene)) SceneManager.LoadScene(MainMenu.MenuScene);
            else SetStatus("The main menu scene isn't in the build.");
        }

        // ------------------------------------------------------------------ helpers

        void ShowButtons(params MenuButton[] visible)
        {
            foreach (var b in new[] { fineTuneButton, startOverButton, doneButton, redoButton, backButton })
                if (b != null) b.gameObject.SetActive(System.Array.IndexOf(visible, b) >= 0);
            menu.Select(0);
        }

        void SetStatus(string text)
        {
            if (status != null) status.text = text;
        }

        static Vector3 Median(List<Vector3> points)
        {
            float M(System.Func<Vector3, float> f)
            {
                var v = points.ConvertAll(p => f(p));
                v.Sort();
                return v[v.Count / 2];
            }
            return new Vector3(M(p => p.x), M(p => p.y), M(p => p.z));
        }

        /// <summary>0 = left, 1 = right: the hand whose index fingertip is lowest (the one pressing). -1 if none.</summary>
        int PressingHand()
        {
            int best = -1;
            float lowest = float.MaxValue;
            SubsystemManager.GetSubsystems(HandSubsystems);
            foreach (var hands in HandSubsystems)
            {
                if (!hands.running) continue;
                for (int h = 0; h < 2; h++)
                {
                    var hand = h == 0 ? hands.leftHand : hands.rightHand;
                    if (!hand.isTracked || !hand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out Pose tip)) continue;
                    if (tip.position.y < lowest)
                    {
                        lowest = tip.position.y;
                        best = h;
                    }
                }
            }
            return best;
        }

        /// <summary>The pressing hand's index fingertip in tracking space.</summary>
        bool TryGetFingertip(int hand, int note, out Vector3 position)
        {
            position = default;
            if (hand >= 0)
            {
                SubsystemManager.GetSubsystems(HandSubsystems);
                foreach (var hands in HandSubsystems)
                {
                    if (!hands.running) continue;
                    var h = hand == 0 ? hands.leftHand : hands.rightHand;
                    if (h.isTracked && h.GetJoint(XRHandJointID.IndexTip).TryGetPose(out Pose tip))
                    {
                        position = tip.position;
                        return true;
                    }
                }
                return false;
            }

            // Editor without a headset: pretend the finger hit the key where the scene put the
            // keyboard, with a little noise, so the whole flow can be tried with the computer keyboard.
            if (!Application.isEditor || UnityEngine.XR.XRSettings.isDeviceActive) return false;
            Vector3 local = new Vector3(keyboard.KeyCenterX(note), -heightOffset, fingertipDepthFromFront) + Random.insideUnitSphere * 0.003f;
            Vector3 world = _scenePose.position + _scenePose.rotation * local;
            Transform ts = calibration.TrackingSpace;
            position = ts != null ? ts.InverseTransformPoint(world) : world;
            return true;
        }
    }
}
