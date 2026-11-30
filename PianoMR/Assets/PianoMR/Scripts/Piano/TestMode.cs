using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PianoMR
{
    /// <summary>
    /// The Test Mode scene: passthrough everywhere, with the calibrated key outlines and the note
    /// bars rising from behind each key you play, so you can check that every bar comes out of the
    /// right key. Lighting the played keys themselves can be switched on as well. The panel shows
    /// the last key played, the MIDI connection and the calibration state.
    /// </summary>
    public class TestMode : MonoBehaviour
    {
        [SerializeField] MidiInput midi;
        [SerializeField] PianoKeyboard keyboard;
        [SerializeField] PianoCalibration calibration;
        [SerializeField] KeyboardOutline outline;
        [SerializeField] Text body;
        [SerializeField] Text status;
        [SerializeField] MenuButton outlinesButton;
        [SerializeField] MenuButton litKeysButton;
        [Tooltip("Whether played keys light up at the start (the bars show either way).")]
        [SerializeField] bool lightKeysAtStart = false;

        int _lastNote = -1;
        float _lastVelocity;
        int _played;

        void Awake()
        {
            if (midi == null) midi = FindAnyObjectByType<MidiInput>();
            if (keyboard == null) keyboard = FindAnyObjectByType<PianoKeyboard>();
            if (calibration == null) calibration = FindAnyObjectByType<PianoCalibration>();
        }

        void OnEnable() => midi.NoteOn += OnNoteOn;
        void OnDisable() => midi.NoteOn -= OnNoteOn;

        void Start()
        {
            outline.Visible = true;
            outline.OutlinesVisible = true;
            outline.LightPlayedKeys = lightKeysAtStart;
            UpdateLabels();
        }

        void OnNoteOn(int note, float velocity)
        {
            _lastNote = note;
            _lastVelocity = velocity;
            _played++;
        }

        void Update()
        {
            if (body != null) body.text = BodyText();
            if (status != null) status.text = "MIDI: " + midi.Status;
        }

        string BodyText()
        {
            if (!calibration.HasCalibration)
                return "The piano isn't calibrated yet, so the keys won't line up.\nOpen Calibration first.";

            string anchor = calibration.Anchor switch
            {
                PianoCalibration.AnchorState.Loading => "\nLooking for the room anchor...",
                PianoCalibration.AnchorState.NotFound => "\nRoom anchor not found: the keys may be off. Recalibrate if so.",
                _ => "",
            };
            string last = _lastNote < 0
                ? "Play any key. Its bar should rise right behind it."
                : $"Last key: {KeyboardLayout.NoteName(_lastNote)}  (MIDI {_lastNote}, velocity {Mathf.RoundToInt(_lastVelocity * 127f)})" +
                  (keyboard.Contains(_lastNote) ? "" : "  outside the keyboard range");
            return last + anchor;
        }

        void UpdateLabels()
        {
            if (outlinesButton != null) outlinesButton.SetLabel(outline.OutlinesVisible ? "Hide outlines" : "Show outlines");
            if (litKeysButton != null) litKeysButton.SetLabel(outline.LightPlayedKeys ? "Stop lighting keys" : "Light played keys");
        }

        // ------------------------------------------------------------------ buttons (wired in the scene)

        public void ToggleOutlines()
        {
            outline.OutlinesVisible = !outline.OutlinesVisible;
            UpdateLabels();
        }

        public void ToggleLitKeys()
        {
            outline.LightPlayedKeys = !outline.LightPlayedKeys;
            UpdateLabels();
        }

        public void OpenScene(string sceneName)
        {
            if (Application.CanStreamedLevelBeLoaded(sceneName)) SceneManager.LoadScene(sceneName);
            else if (status != null) status.text = $"Scene '{sceneName}' isn't in the build.";
        }
    }
}
