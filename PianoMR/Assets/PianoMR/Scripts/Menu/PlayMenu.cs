using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PianoMR
{
    /// <summary>
    /// The menu inside a song scene. It stands upright right behind the keys, where the note bars
    /// come out, and only shows when you pull a controller trigger (Tab in the editor).
    ///
    /// - Colour: fine-tune the passthrough grading (<see cref="PassthroughGrade"/>) while you see
    ///   the scene. Save keeps it, Back undoes it.
    /// - Record a take: records what you play as a MIDI file, to go with the Quest's own video
    ///   recording. A countdown shows the take number (so you can find the take in the video),
    ///   then a beep marks time 0 of the MIDI file. Stop with a controller (trigger or A / X) or by
    ///   holding the three lowest keys; the stop gesture itself is cut off. Then Keep (saves the
    ///   .mid), Start over (a new take straight away) or Discard.
    /// - View: switches between the virtual world and room view (the real room everywhere, no
    ///   environment or bars). In room view a take also shows the sync strip at the top of your view and
    ///   saves where your eyes were every frame (<see cref="TakeTracker"/>), so the PC can render the
    ///   virtual world to match the Quest's video frame by frame (PianoMR > Render Take).
    ///
    /// Takes are saved in the app's folder on the headset: Android/data/(app id)/files/Recordings.
    /// <see cref="ThemeLoader"/> adds this menu (Resources/PlayMenu prefab) to song scenes.
    /// </summary>
    public class PlayMenu : MonoBehaviour
    {
        enum State { Hidden, Main, Colour, Countdown, Recording, Review }

        [SerializeField] MenuController menu;
        [Tooltip("The panel canvas; its pivot is the bottom centre.")]
        [SerializeField] RectTransform panel;
        [Tooltip("The laser pointers, shown together with the panel.")]
        [SerializeField] GameObject pointers;
        [SerializeField] GameObject mainPage, colourPage, reviewPage;
        [Tooltip("One row per PassthroughGrade.Item, in order.")]
        [SerializeField] MenuButton[] colourRows = new MenuButton[5];
        [SerializeField] Text reviewInfo;
        [Tooltip("The View button on the main page (its label shows the current view).")]
        [SerializeField] MenuButton viewButton;
        [Tooltip("Big countdown above the keys (canvas, pivot bottom centre). It shows in the video.")]
        [SerializeField] RectTransform countdownCanvas;
        [SerializeField] Text countdownText;
        [SerializeField] AudioSource audioSource;

        [Header("Placement")]
        [Tooltip("Distance from the back edge of the white keys to the panel (meters).")]
        [SerializeField] float behindKeys = 0.03f;

        [Header("Recording")]
        [SerializeField] int countdownSeconds = 3;
        [Tooltip("How long the lowest keys must be held together to stop (seconds).")]
        [SerializeField] float stopHoldSeconds = 0.8f;
        [Tooltip("How many of the lowest keys make the stop gesture.")]
        [SerializeField] int stopKeyCount = 3;

        [Header("Colour rows")]
        [SerializeField] float colourStep = 0.05f;
        [SerializeField] Vector2 colourHoldSpeed = new Vector2(0.3f, 1f);

        const string MainHint = "Start the Quest's video recording first, then record a take.";
        const string RoomHint = "Room view: start the Quest's video recording, then record a take. " +
                                "The virtual world is added on the PC (PianoMR > Render Take).";

        MidiInput _midi;
        PianoKeyboard _keyboard;
        PassthroughGrade _grade;
        MidiRecorder _recorder;
        TakeTracker _tracker;
        ThemeLoader _themeLoader;
        bool _tracked;      // the current take shows the sync strip and logs the eyes
        double _beepTime;
        StickStepper _stick;
        InputAction _show, _stop;
        State _state = State.Hidden;
        int _editing = -1;
        PassthroughGrade.Settings _gradeBefore;
        int _take;
        DateTime _takeStarted;
        readonly double[] _noteOnTime = new double[128];
        AudioClip _tick, _go;

        void Awake()
        {
            if (menu == null) menu = GetComponentInChildren<MenuController>(true);
            _stick = new StickStepper();

            _show = new InputAction("ShowMenu", InputActionType.Button);
            _show.AddBinding("<XRController>{LeftHand}/{TriggerButton}");
            _show.AddBinding("<XRController>{RightHand}/{TriggerButton}");
            _show.AddBinding("<Keyboard>/tab");

            _stop = new InputAction("StopTake", InputActionType.Button);
            _stop.AddBinding("<XRController>{LeftHand}/{TriggerButton}");
            _stop.AddBinding("<XRController>{RightHand}/{TriggerButton}");
            _stop.AddBinding("<XRController>{LeftHand}/{PrimaryButton}");   // X
            _stop.AddBinding("<XRController>{RightHand}/{PrimaryButton}");  // A
            _stop.AddBinding("<Keyboard>/space");

            _tick = Beep("Tick", 880f, 0.12f);
            _go = Beep("Go", 1760f, 0.25f);
        }

        void Start()
        {
            _midi = FindAnyObjectByType<MidiInput>();
            _keyboard = FindAnyObjectByType<PianoKeyboard>();
            _grade = FindAnyObjectByType<PassthroughGrade>();
            _themeLoader = FindAnyObjectByType<ThemeLoader>();
            _tracker = gameObject.AddComponent<TakeTracker>();
            if (_midi != null)
            {
                _recorder = new MidiRecorder(_midi);
                _midi.NoteOn += OnNoteOn;
            }
            if (Camera.main != null)
            {
                foreach (var c in GetComponentsInChildren<Canvas>(true)) c.worldCamera = Camera.main;
            }
            SetState(State.Hidden);
        }

        // The actions are made in Awake; after a script reload during Play mode they are gone (null).
        void OnEnable()
        {
            _stick?.Enable();
            _show?.Enable();
            _stop?.Enable();
        }

        void OnDisable()
        {
            _stick?.Disable();
            _show?.Disable();
            _stop?.Disable();
        }

        void OnDestroy()
        {
            _stick?.Dispose();
            _show?.Dispose();
            _stop?.Dispose();
            _recorder?.Dispose();
            if (_midi != null) _midi.NoteOn -= OnNoteOn;
        }

        void OnNoteOn(int note, float velocity) => _noteOnTime[note] = _midi.EventTime;

        void Update()
        {
            switch (_state)
            {
                case State.Hidden:
                    if (_show.WasPressedThisFrame()) SetState(State.Main);
                    break;
                case State.Colour:
                    if (_editing >= 0 && _grade != null)
                    {
                        float delta = _stick.Read(colourStep, colourHoldSpeed);
                        if (delta != 0f)
                        {
                            _grade.Change((PassthroughGrade.Item)_editing, delta);
                            RefreshColour();
                        }
                    }
                    break;
                case State.Recording:
                    UpdateStop();
                    break;
            }
        }

        void LateUpdate()
        {
            if (_keyboard == null) return;
            // Upright, right behind the keys, centred on the keyboard, facing you.
            Vector3 anchor = _keyboard.transform.TransformPoint(
                new Vector3(_keyboard.TotalWidth * 0.5f, 0.005f, _keyboard.whiteKeyLength + behindKeys));
            Quaternion rotation = _keyboard.transform.rotation;
            if (panel != null) panel.SetPositionAndRotation(anchor, rotation);
            if (countdownCanvas != null) countdownCanvas.SetPositionAndRotation(anchor, rotation);
        }

        // ------------------------------------------------------------------ states

        void SetState(State state)
        {
            _state = state;
            bool panelVisible = state == State.Main || state == State.Colour || state == State.Review;
            panel.gameObject.SetActive(panelVisible);
            if (pointers != null) pointers.SetActive(panelVisible);
            mainPage.SetActive(state == State.Main);
            colourPage.SetActive(state == State.Colour);
            reviewPage.SetActive(state == State.Review);
            if (countdownCanvas != null && state != State.Countdown && state != State.Recording)
                countdownCanvas.gameObject.SetActive(false);
            SetEditing(-1);
            if (panelVisible) menu.Select(0);

            if (state == State.Main)
            {
                menu.ShowStatus(RoomView ? RoomHint : MainHint);
                RefreshViewButton();
            }
            if (state == State.Colour)
            {
                menu.ShowStatus("Select a row to change it. Save keeps it for every scene.");
                RefreshColour();
            }
        }

        void SetEditing(int row)
        {
            _editing = row;
            _stick.Reset();
            if (menu != null) menu.SelectionLocked = row >= 0;
            if (_state == State.Colour)
            {
                menu.ShowStatus(row >= 0 ? "Stick left / right changes it. Press again when done."
                                         : "Select a row to change it. Save keeps it for every scene.");
                RefreshColour();
            }
        }

        void RefreshColour()
        {
            for (int i = 0; i < colourRows.Length; i++)
            {
                if (colourRows[i] == null) continue;
                string text = _grade != null ? _grade.Describe((PassthroughGrade.Item)i) : "Colour grading not available";
                colourRows[i].SetLabel(i == _editing ? "<   " + text + "   >" : text);
            }
        }

        // ------------------------------------------------------------------ buttons (wired in the prefab)

        public void Hide() => SetState(State.Hidden);

        bool RoomView => _themeLoader != null && _themeLoader.RoomView;

        public void ToggleView()
        {
            if (_themeLoader == null)
            {
                menu.ShowStatus("Room view isn't available in this scene.");
                return;
            }
            _themeLoader.SetRoomView(!_themeLoader.RoomView);
            RefreshViewButton();
            menu.ShowStatus(RoomView ? RoomHint : MainHint);
        }

        void RefreshViewButton()
        {
            if (viewButton != null) viewButton.SetLabel(RoomView ? "View: real room" : "View: virtual world");
        }

        public void OpenColour()
        {
            if (_grade != null) _gradeBefore = _grade.Current;
            SetState(State.Colour);
        }

        public void PressColourRow(int row)
        {
            if (_grade == null) return;
            var item = (PassthroughGrade.Item)row;
            if (PassthroughGrade.IsToggle(item))
            {
                _grade.Change(item, 0f);
                RefreshColour();
                return;
            }
            SetEditing(_editing == row ? -1 : row);
        }

        public void SaveColour()
        {
            if (_grade != null) _grade.Save();
            SetState(State.Main);
            menu.ShowStatus("Colour saved for every scene.");
        }

        public void CancelColour()
        {
            if (_grade != null) _grade.Current = _gradeBefore;
            SetState(State.Main);
        }

        public void StartTake()
        {
            if (_recorder == null)
            {
                menu.ShowStatus("No MIDI input in this scene, so nothing can be recorded.");
                return;
            }
            StopAllCoroutines();
            StartCoroutine(Countdown());
        }

        public void KeepTake()
        {
            string dir = Path.Combine(Application.persistentDataPath, "Recordings");
            string file = $"PianoMR_{_takeStarted:yyyy-MM-dd_HH-mm-ss}_take{_take}.mid";
            string path = Path.Combine(dir, file);
            try
            {
                _recorder.Save(path, $"Piano MR take {_take}");
                Debug.Log("[PlayMenu] Saved " + path);
                if (_tracked && _tracker.FrameCount > 0) _tracker.Save(Path.ChangeExtension(path, null), _beepTime, TakeInfo());
                SetState(State.Main);
                menu.ShowStatus($"Saved take {_take}: Recordings/{file}" + (_tracked ? " (with head movement for the PC render)" : ""));
            }
            catch (Exception e)
            {
                Debug.LogError("[PlayMenu] Could not save the take: " + e);
                menu.ShowStatus("Could not save the take: " + e.Message);
            }
        }

        public void StartOver() => StartTake();

        public void DiscardTake()
        {
            SetState(State.Main);
            menu.ShowStatus($"Take {_take} discarded.");
        }

        // ------------------------------------------------------------------ recording

        TakeInfo TakeInfo()
        {
            var info = new TakeInfo
            {
                take = _take,
                roomView = true,
                length = _recorder.Length,
                theme = _themeLoader != null && _themeLoader.Theme != null ? _themeLoader.Theme.name : "",
                environmentScene = _themeLoader != null && _themeLoader.Theme != null ? _themeLoader.Theme.environmentScene : "",
            };
            if (_keyboard != null)
            {
                info.lowestNote = _keyboard.lowestNote;
                info.highestNote = _keyboard.highestNote;
                info.whiteKeyWidth = _keyboard.whiteKeyWidth;
                info.whiteKeyLength = _keyboard.whiteKeyLength;
                info.blackKeyLength = _keyboard.blackKeyLength;
                info.blackKeyHeight = _keyboard.blackKeyHeight;
                var cutout = _keyboard.GetComponentInChildren<KeyboardCutout>(true);
                if (cutout != null) info.cutout = cutout.Current;
            }
            return info;
        }

        IEnumerator Countdown()
        {
            _take++;
            SetState(State.Countdown);
            // Room view: the sync strip shows from the countdown on, so the take is easy to find in the video.
            _tracked = RoomView && _tracker.Begin();
            countdownCanvas.gameObject.SetActive(true);
            for (int i = countdownSeconds; i > 0; i--)
            {
                countdownText.text = $"Take {_take}\n{i}";
                audioSource.PlayOneShot(_tick);
                yield return new WaitForSecondsRealtime(1f);
            }

            // The beep is time 0 of the MIDI file. Schedule it on the audio clock so the moment we
            // start counting is the moment the beep is actually mixed.
            double lead = 0.05;
            audioSource.clip = _go;
            audioSource.PlayScheduled(AudioSettings.dspTime + lead);
            yield return new WaitForSecondsRealtime((float)lead);
            _takeStarted = DateTime.Now;
            _beepTime = Time.realtimeSinceStartupAsDouble;
            _recorder.Begin(_beepTime);
            SetState(State.Recording);
            countdownText.text = $"Take {_take}\n●";
            yield return new WaitForSecondsRealtime(0.6f);
            countdownCanvas.gameObject.SetActive(false);
        }

        void UpdateStop()
        {
            if (_stop.WasPressedThisFrame())
            {
                StopTake(Time.realtimeSinceStartupAsDouble - 0.05);
                return;
            }
            if (_keyboard == null || _midi == null) return;

            // Lowest keys held together: the take ends where the gesture began.
            double first = double.MaxValue, last = double.MinValue;
            for (int i = 0; i < stopKeyCount; i++)
            {
                int note = _keyboard.lowestNote + i;
                if (!_midi.IsHeld(note)) return;
                first = Math.Min(first, _noteOnTime[note]);
                last = Math.Max(last, _noteOnTime[note]);
            }
            if (Time.realtimeSinceStartupAsDouble - last >= stopHoldSeconds) StopTake(first - 0.02);
        }

        void StopTake(double endTime)
        {
            StopAllCoroutines();
            _recorder.End(endTime);
            _tracker.End();
            SetState(State.Review);
            TimeSpan length = TimeSpan.FromSeconds(_recorder.Length);
            reviewInfo.text = $"Take {_take}:  {(int)length.TotalMinutes}:{length.Seconds:00}  ·  {_recorder.NoteCount} notes\n" +
                              "Keep it, or start over?";
            menu.ShowStatus("");
        }

        static AudioClip Beep(string name, float frequency, float seconds)
        {
            int rate = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
            int n = Mathf.CeilToInt(rate * seconds);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate;
                float envelope = Mathf.Min(1f, t / 0.005f) * Mathf.Clamp01((seconds - t) / 0.03f); // no clicks
                data[i] = 0.5f * envelope * Mathf.Sin(2f * Mathf.PI * frequency * t);
            }
            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
