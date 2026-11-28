using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Hands;

namespace PianoMR
{
    /// <summary>
    /// Lines the virtual keyboard up with the real one, using the piano itself as the trigger:
    /// press the lowest key with an index finger, then the highest key. The moment each MIDI
    /// note-on arrives, the fingertip position is sampled from hand tracking. Two points give
    /// the keyboard's position, direction and real key width.
    ///
    /// Start it again any time by holding the lowest and highest key together for 1.5 seconds.
    /// The result is saved in tracking space (PlayerPrefs). Recentering the headset moves tracking
    /// space, so recalibrate after a recenter.
    /// </summary>
    public class PianoCalibration : MonoBehaviour
    {
        [SerializeField] MidiInput midi;
        [SerializeField] PianoKeyboard keyboard;
        [Tooltip("Optional: used when no tracked hand is found, e.g. a transform at a controller's tip. " +
                 "Its position must be in the same space as TrackingSpace.")]
        [SerializeField] Transform fallbackPointer;
        [Tooltip("Optional text that shows instructions.")]
        [SerializeField] TextMesh instructions;

        [Header("Fingertip to key surface")]
        [Tooltip("How far from the front edge of the key your fingertip is when pressing (meters).")]
        [SerializeField] float fingertipDepthFromFront = 0.04f;
        [Tooltip("Added to the fingertip height to get the key's resting top surface. The key is pressed down " +
                 "about 1 cm when the note fires, the fingertip joint sits a few mm above the pad.")]
        [SerializeField] float heightOffset = 0.004f;

        [SerializeField] float holdToRecalibrateSeconds = 1.5f;

        const string PrefsKey = "PianoMR.Calibration.v1";

        [Serializable]
        struct Saved
        {
            public Vector3 position;   // keyboard origin in tracking space
            public float yaw;          // degrees around tracking-space up
            public float whiteKeyWidth;
        }

        enum Step { Idle, WaitLowest, WaitHighest }

        /// <summary>Raised after a calibration is applied (new or loaded).</summary>
        public event Action Calibrated;

        public bool HasCalibration { get; private set; }
        /// <summary>The keyboard's pose in tracking space.</summary>
        public Pose TrackingPose { get; private set; }

        Step _step = Step.Idle;
        Vector3 _lowestPoint;
        float _bothHeldSince = -1f;
        static readonly List<XRHandSubsystem> HandSubsystems = new List<XRHandSubsystem>();

        void Awake()
        {
            if (midi == null) midi = FindAnyObjectByType<MidiInput>();
            if (keyboard == null) keyboard = GetComponent<PianoKeyboard>();
            Load();
        }

        void Start()
        {
            if (HasCalibration) Calibrated?.Invoke();
            else if (!Application.isEditor) Begin();
            ShowInstructions();
        }

        void OnEnable() => midi.NoteOn += HandleNoteOn;
        void OnDisable() => midi.NoteOn -= HandleNoteOn;

        void Update()
        {
            bool both = midi.IsHeld(keyboard.lowestNote) && midi.IsHeld(keyboard.highestNote);
            if (!both) _bothHeldSince = -1f;
            else if (_bothHeldSince < 0f) _bothHeldSince = Time.time;
            else if (_step == Step.Idle && Time.time - _bothHeldSince > holdToRecalibrateSeconds) Begin();
        }

        [ContextMenu("Start calibration")]
        public void Begin()
        {
            _step = Step.WaitLowest;
            ShowInstructions();
        }

        [ContextMenu("Forget calibration")]
        public void Forget()
        {
            PlayerPrefs.DeleteKey(PrefsKey);
            HasCalibration = false;
        }

        void HandleNoteOn(int note, float velocity)
        {
            if (_step == Step.Idle) return;
            if (_step == Step.WaitLowest && note == keyboard.lowestNote)
            {
                if (!TryGetFingertip(out _lowestPoint)) { Warn(); return; }
                _step = Step.WaitHighest;
                ShowInstructions();
            }
            else if (_step == Step.WaitHighest && note == keyboard.highestNote)
            {
                if (!TryGetFingertip(out Vector3 highest)) { Warn(); return; }
                Solve(_lowestPoint, highest);
                _step = Step.Idle;
                ShowInstructions();
            }
        }

        void Solve(Vector3 low, Vector3 high)
        {
            Vector3 along = high - low;
            along.y = 0f;
            int whiteKeysBetween = KeyboardLayout.WhiteKeysBelow(keyboard.lowestNote, keyboard.highestNote);
            float whiteWidth = along.magnitude / whiteKeysBetween;
            if (whiteWidth < 0.015f || whiteWidth > 0.03f)
            {
                Debug.LogWarning($"[PianoCalibration] Measured white key width {whiteWidth * 1000f:F1} mm looks wrong, ignoring.");
                Begin();
                return;
            }

            Vector3 right = along.normalized;
            Vector3 forward = Vector3.Cross(right, Vector3.up); // towards the fallboard
            Quaternion rotation = Quaternion.LookRotation(forward, Vector3.up);

            float lowCenterX = KeyboardLayout.KeyCenterX(keyboard.lowestNote, keyboard.lowestNote, whiteWidth);
            Vector3 origin = low - right * lowCenterX - forward * fingertipDepthFromFront;
            origin.y = (low.y + high.y) * 0.5f + heightOffset;

            var result = new Saved { position = origin, yaw = rotation.eulerAngles.y, whiteKeyWidth = whiteWidth };
            Apply(result);
            PlayerPrefs.SetString(PrefsKey, JsonUtility.ToJson(result));
            PlayerPrefs.Save();
            // Tracking space is floor-level on Quest, so origin.y is the key height above the floor.
            // Set each environment's PianoMount to this height so the virtual floor meets the real one.
            Debug.Log($"[PianoCalibration] Calibrated. White key width {whiteWidth * 1000f:F1} mm, " +
                      $"key top {origin.y * 100f:F1} cm above the floor.");
        }

        void Load()
        {
            string json = PlayerPrefs.GetString(PrefsKey, "");
            if (string.IsNullOrEmpty(json)) return;
            Apply(JsonUtility.FromJson<Saved>(json), notify: false);
        }

        void Apply(Saved s, bool notify = true)
        {
            TrackingPose = new Pose(s.position, Quaternion.Euler(0f, s.yaw, 0f));
            HasCalibration = true;
            keyboard.SetWhiteKeyWidth(s.whiteKeyWidth);
            if (notify) Calibrated?.Invoke();
        }

        /// <summary>The index fingertip closest to the keys (lowest), in tracking space.</summary>
        bool TryGetFingertip(out Vector3 position)
        {
            position = default;
            bool found = false;
            SubsystemManager.GetSubsystems(HandSubsystems);
            foreach (var hands in HandSubsystems)
            {
                if (!hands.running) continue;
                foreach (var hand in new[] { hands.leftHand, hands.rightHand })
                {
                    if (!hand.isTracked) continue;
                    if (!hand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out Pose tip)) continue;
                    if (!found || tip.position.y < position.y)
                    {
                        position = tip.position;
                        found = true;
                    }
                }
            }
            if (!found && fallbackPointer != null)
            {
                position = fallbackPointer.position;
                found = true;
            }
            return found;
        }

        void Warn()
        {
            Debug.LogWarning("[PianoCalibration] No tracked hand found. Put the controllers down so hand tracking takes over.");
            if (instructions != null) instructions.text = "Can't see your hand.\nPut the controllers down and try again.";
        }

        void ShowInstructions()
        {
            if (instructions == null) return;
            switch (_step)
            {
                case Step.WaitLowest:
                    instructions.text = $"Calibration\nPress the lowest key ({KeyboardLayout.NoteName(keyboard.lowestNote)})\nwith one index finger.";
                    break;
                case Step.WaitHighest:
                    instructions.text = $"Now press the highest key ({KeyboardLayout.NoteName(keyboard.highestNote)})\nwith one index finger.";
                    break;
                default:
                    instructions.text = "";
                    break;
            }
            instructions.gameObject.SetActive(_step != Step.Idle);
            if (_step != Step.Idle && Camera.main != null)
            {
                // Float the text in front of the player, level with their view.
                Transform head = Camera.main.transform;
                Vector3 flatForward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
                instructions.transform.position = head.position + flatForward * 0.7f;
                instructions.transform.rotation = Quaternion.LookRotation(flatForward, Vector3.up);
            }
        }
    }
}
