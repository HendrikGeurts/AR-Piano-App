using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PianoMR
{
    /// <summary>
    /// The real piano's calibration: where the keyboard sits in the room and how wide its keys are.
    /// Loads it at startup, places the <see cref="PianoKeyboard"/> on it, and saves new results
    /// from the Calibration scene (<see cref="CalibrationWizard"/>).
    ///
    /// The result is stored twice: relative to a spatial anchor (<see cref="KeyboardAnchor"/>), which
    /// survives restarts and recenters, and in tracking space as a fallback for when the anchor
    /// can't be found. While an anchor is tracked, the keyboard follows it, so a recenter
    /// mid-session puts it back in place within a second.
    ///
    /// Outside the Calibration scene, holding the lowest and highest key together opens that scene.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class PianoCalibration : MonoBehaviour
    {
        public enum AnchorState { None, Loading, Found, NotFound }
        public enum SaveResult { SavedWithAnchor, SavedWithoutAnchor }

        [SerializeField] MidiInput midi;
        [SerializeField] PianoKeyboard keyboard;
        [Tooltip("Created at runtime when empty.")]
        [SerializeField] KeyboardAnchor anchor;
        [Tooltip("The rig's TrackingSpace. Found by name when empty.")]
        [SerializeField] Transform trackingSpace;
        [Tooltip("Optional text shown when there is no calibration yet.")]
        [SerializeField] TextMesh instructions;

        [Tooltip("Hold the lowest and highest key together this long to open the Calibration scene. 0 = off.")]
        [SerializeField] float holdToOpenCalibration = 1.5f;
        [Tooltip("How often the keyboard is re-placed on the anchor (seconds).")]
        [SerializeField] float anchorCheckInterval = 1f;

        const string PrefsKey = "PianoMR.Calibration.v2";
        const string LegacyPrefsKey = "PianoMR.Calibration.v1";

        [Serializable]
        struct Saved
        {
            public float whiteKeyWidth;
            public Vector3 trackingPosition;   // keyboard origin in tracking space
            public float trackingYaw;          // degrees around tracking-space up
            public string anchorId;            // empty when no anchor was saved
            public Vector3 anchorPosition;     // keyboard origin in the anchor's space
            public Quaternion anchorRotation;
        }

        [Serializable]
        struct LegacySaved { public Vector3 position; public float yaw; public float whiteKeyWidth; }

        /// <summary>Raised whenever the calibrated pose or key width changes (loaded, saved, anchor found).</summary>
        public event Action Calibrated;

        public bool HasCalibration { get; private set; }
        /// <summary>The keyboard's pose in tracking space.</summary>
        public Pose TrackingPose { get; private set; }
        public float WhiteKeyWidth => _saved.whiteKeyWidth;
        public AnchorState Anchor { get; private set; }
        public Transform TrackingSpace => trackingSpace;

        /// <summary>While true, the keyboard is not moved (the Calibration scene is placing it itself).</summary>
        public bool HoldPlacement { get; set; }

        Saved _saved;
        float _bothHeldSince = -1f;
        float _nextAnchorCheck;
        Pose _lastAnchorSample;
        bool _hasAnchorSample;

        void Awake()
        {
            if (midi == null) midi = FindAnyObjectByType<MidiInput>();
            if (keyboard == null) keyboard = GetComponent<PianoKeyboard>();
            if (anchor == null) anchor = FindAnyObjectByType<KeyboardAnchor>();
            if (anchor == null) anchor = new GameObject("Keyboard Anchors").AddComponent<KeyboardAnchor>();
            if (trackingSpace == null)
            {
                var go = GameObject.Find("TrackingSpace");
                if (go != null) trackingSpace = go.transform;
            }
            Load();
        }

        async void Start()
        {
            ShowInstructions();
            if (HasCalibration) Calibrated?.Invoke();

            if (!HasCalibration || string.IsNullOrEmpty(_saved.anchorId)) return;
            if (!KeyboardAnchor.Available)
            {
                Anchor = AnchorState.NotFound; // editor without a headset: keep the tracking-space pose
                return;
            }
            Anchor = AnchorState.Loading;
            Transform found = await anchor.LoadAsync(_saved.anchorId);
            if (this == null) return;
            Anchor = found != null ? AnchorState.Found : AnchorState.NotFound;
            if (found != null) UpdateFromAnchor(force: true);
            else Debug.LogWarning("[PianoCalibration] Room anchor not found; using the last tracking-space pose. Recalibrate if the keys don't line up.");
        }

        void Update()
        {
            if (Anchor == AnchorState.Found && Time.unscaledTime >= _nextAnchorCheck)
            {
                _nextAnchorCheck = Time.unscaledTime + anchorCheckInterval;
                UpdateFromAnchor(force: false);
            }

            if (holdToOpenCalibration <= 0f || midi == null || keyboard == null) return;
            bool both = midi.IsHeld(keyboard.lowestNote) && midi.IsHeld(keyboard.highestNote);
            if (!both) _bothHeldSince = -1f;
            else if (_bothHeldSince < 0f) _bothHeldSince = Time.time;
            else if (Time.time - _bothHeldSince > holdToOpenCalibration)
            {
                _bothHeldSince = float.MaxValue; // once
                if (Application.CanStreamedLevelBeLoaded(MainMenu.CalibrationScene))
                    SceneManager.LoadScene(MainMenu.CalibrationScene);
            }
        }

        /// <summary>Puts the keyboard on a tracking-space pose without saving (previews, fine-tuning).</summary>
        public void Place(Pose trackingPose, float whiteKeyWidth)
        {
            if (keyboard == null) return;
            if (!Mathf.Approximately(keyboard.whiteKeyWidth, whiteKeyWidth)) keyboard.SetWhiteKeyWidth(whiteKeyWidth);
            if (trackingSpace != null)
                keyboard.transform.SetPositionAndRotation(trackingSpace.TransformPoint(trackingPose.position),
                                                          trackingSpace.rotation * trackingPose.rotation);
            else
                keyboard.transform.SetPositionAndRotation(trackingPose.position, trackingPose.rotation);
        }

        /// <summary>
        /// Saves a new calibration (tracking-space pose of the keyboard origin, yaw only) and anchors it
        /// to the room. The old anchor is removed once the new one is saved.
        /// </summary>
        public async Task<SaveResult> SaveAsync(Pose trackingPose, float whiteKeyWidth)
        {
            string oldAnchor = _saved.anchorId;
            _saved = new Saved
            {
                whiteKeyWidth = whiteKeyWidth,
                trackingPosition = trackingPose.position,
                trackingYaw = trackingPose.rotation.eulerAngles.y,
                anchorId = "",
                anchorRotation = Quaternion.identity,
            };
            Apply(notify: true);
            Store(); // the tracking-space pose is safe even if the anchor fails below

            Pose world = ToWorld(TrackingPose);
            string id = await anchor.CreateAsync(world);
            if (this == null) return SaveResult.SavedWithoutAnchor;
            if (string.IsNullOrEmpty(id) || anchor.Current == null)
            {
                Anchor = AnchorState.None;
                return SaveResult.SavedWithoutAnchor;
            }

            Transform a = anchor.Current;
            _saved.anchorId = id;
            _saved.anchorPosition = a.InverseTransformPoint(world.position);
            _saved.anchorRotation = Quaternion.Inverse(a.rotation) * world.rotation;
            Store();
            Anchor = AnchorState.Found;
            _hasAnchorSample = false;
            if (!string.IsNullOrEmpty(oldAnchor) && oldAnchor != id) anchor.Erase(oldAnchor);

            Debug.Log($"[PianoCalibration] Saved. White key width {whiteKeyWidth * 1000f:F2} mm, " +
                      $"key top {trackingPose.position.y * 100f:F1} cm above the floor, anchor {id}.");
            return SaveResult.SavedWithAnchor;
        }

        [ContextMenu("Forget calibration")]
        public void Forget()
        {
            if (!string.IsNullOrEmpty(_saved.anchorId)) anchor.Erase(_saved.anchorId);
            PlayerPrefs.DeleteKey(PrefsKey);
            PlayerPrefs.DeleteKey(LegacyPrefsKey);
            _saved = default;
            HasCalibration = false;
            Anchor = AnchorState.None;
            ShowInstructions();
        }

        // ------------------------------------------------------------------ internals

        void UpdateFromAnchor(bool force)
        {
            Transform a = anchor.Current;
            if (a == null || trackingSpace == null || (!force && !anchor.IsTracked)) return;

            Vector3 worldPos = a.TransformPoint(_saved.anchorPosition);
            Quaternion worldRot = a.rotation * _saved.anchorRotation;
            Vector3 pos = trackingSpace.InverseTransformPoint(worldPos);
            float yaw = (Quaternion.Inverse(trackingSpace.rotation) * worldRot).eulerAngles.y;
            var sample = new Pose(pos, Quaternion.Euler(0f, yaw, 0f));

            // Only move when two samples in a row agree, so a frame where the rig itself was just
            // moved (ThemeLoader) can't cause a jump.
            bool steady = force || (_hasAnchorSample && Close(sample, _lastAnchorSample, 0.001f, 0.1f));
            _lastAnchorSample = sample;
            _hasAnchorSample = true;
            if (!steady || (!force && Close(sample, TrackingPose, 0.003f, 0.3f))) return;

            _saved.trackingPosition = pos;
            _saved.trackingYaw = yaw;
            Apply(notify: true);
            Store();
        }

        static bool Close(Pose a, Pose b, float meters, float degrees) =>
            Vector3.Distance(a.position, b.position) < meters && Quaternion.Angle(a.rotation, b.rotation) < degrees;

        Pose ToWorld(Pose trackingPose) => trackingSpace == null ? trackingPose :
            new Pose(trackingSpace.TransformPoint(trackingPose.position), trackingSpace.rotation * trackingPose.rotation);

        void Load()
        {
            string json = PlayerPrefs.GetString(PrefsKey, "");
            if (!string.IsNullOrEmpty(json))
            {
                _saved = JsonUtility.FromJson<Saved>(json);
            }
            else
            {
                json = PlayerPrefs.GetString(LegacyPrefsKey, "");
                if (string.IsNullOrEmpty(json)) return;
                var old = JsonUtility.FromJson<LegacySaved>(json);
                _saved = new Saved { whiteKeyWidth = old.whiteKeyWidth, trackingPosition = old.position, trackingYaw = old.yaw, anchorId = "" };
            }
            if (_saved.whiteKeyWidth <= 0f) return;
            Apply(notify: false);
        }

        void Store()
        {
            PlayerPrefs.SetString(PrefsKey, JsonUtility.ToJson(_saved));
            PlayerPrefs.Save();
        }

        void Apply(bool notify)
        {
            TrackingPose = new Pose(_saved.trackingPosition, Quaternion.Euler(0f, _saved.trackingYaw, 0f));
            HasCalibration = true;
            if (!HoldPlacement) Place(TrackingPose, _saved.whiteKeyWidth);
            ShowInstructions();
            if (notify) Calibrated?.Invoke();
        }

        /// <summary>Hides the "Not calibrated yet" hint for good (Render Take replays a take on the PC).</summary>
        public void HideInstructions()
        {
            holdToOpenCalibration = 0f;
            if (instructions != null) instructions.gameObject.SetActive(false);
        }

        void ShowInstructions()
        {
            if (instructions == null) return;
            bool show = !HasCalibration && holdToOpenCalibration > 0f;
            instructions.gameObject.SetActive(show);
            if (!show) return;
            instructions.text = "Not calibrated yet.\nOpen Calibration from the main menu,\n" +
                                $"or hold {KeyboardLayout.NoteName(keyboard.lowestNote)} and {KeyboardLayout.NoteName(keyboard.highestNote)} together.";
            if (Camera.main != null)
            {
                Transform head = Camera.main.transform;
                Vector3 flatForward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
                if (flatForward.sqrMagnitude < 0.01f) flatForward = Vector3.forward;
                instructions.transform.position = head.position + flatForward * 0.7f;
                instructions.transform.rotation = Quaternion.LookRotation(flatForward, Vector3.up);
            }
        }
    }
}
