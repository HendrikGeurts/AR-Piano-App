using System;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace PianoMR
{
    /// <summary>
    /// Single entry point for piano input. Reads the digital piano over MIDI
    /// (USB on the Quest, any MIDI input on Windows when testing over Quest Link) and turns it
    /// into note events on the main thread. In the editor the computer keyboard can play notes too.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class MidiInput : MonoBehaviour
    {
        /// <summary>note number (21 = A0 … 108 = C8), velocity 0..1</summary>
        public event Action<int, float> NoteOn;
        public event Action<int> NoteOff;
        /// <summary>controller number, value 0..127 (64 = sustain pedal)</summary>
        public event Action<int, int> ControlChange;

        [Tooltip("Play notes with the computer keyboard in the editor: A S D F G H J K L ; are white keys, " +
                 "W E T Y U O P black keys, Z / X shift an octave.")]
        public bool computerKeyboardInEditor = true;
        [Tooltip("Log every MIDI message to the console.")]
        public bool logMessages;

        public string Status => _backend != null ? _backend.Status : "No MIDI backend on this platform";

        /// <summary>
        /// When the message being handled arrived, on the Time.realtimeSinceStartupAsDouble clock.
        /// Read it inside a NoteOn / NoteOff / ControlChange handler. On the Quest it is the exact
        /// arrival time from Android, not the frame time, so recordings keep the real timing.
        /// </summary>
        public double EventTime => _dispatching ? _eventTime : Time.realtimeSinceStartupAsDouble;

        readonly bool[] _held = new bool[128];
        IMidiBackend _backend;
        double _eventTime;
        bool _dispatching;

        public bool IsHeld(int note) => note >= 0 && note < 128 && _held[note];

        void OnEnable()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            _backend = new AndroidMidiBackend();
#elif UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            _backend = new WindowsMidiBackend();
#endif
            _backend?.Open();
            if (_backend != null) Debug.Log("[MidiInput] " + _backend.Status);
        }

        void OnDisable()
        {
            _backend?.Close();
            _backend = null;
            for (int n = 0; n < 128; n++)
                if (_held[n]) InjectNoteOff(n);
        }

        void Update()
        {
            if (_backend != null)
            {
                while (_backend.TryRead(out int packed, out double time))
                {
                    _eventTime = time;
                    _dispatching = true;
                    try { Dispatch((packed >> 16) & 0xFF, (packed >> 8) & 0x7F, packed & 0x7F); }
                    finally { _dispatching = false; }
                }
            }
#if UNITY_EDITOR
            if (computerKeyboardInEditor) UpdateComputerKeyboard();
#endif
        }

        void Dispatch(int status, int data1, int data2)
        {
            if (logMessages) Debug.Log($"[MidiInput] status {status:X2} data {data1} {data2}");
            switch (status & 0xF0)
            {
                case 0x90 when data2 > 0: InjectNoteOn(data1, data2 / 127f); break;
                case 0x90:
                case 0x80: InjectNoteOff(data1); break;
                case 0xB0: ControlChange?.Invoke(data1, data2); break;
            }
        }

        /// <summary>Raise a note-on as if it came from the piano (simulators, tests, replays).</summary>
        public void InjectNoteOn(int note, float velocity)
        {
            if (note < 0 || note > 127) return;
            if (_held[note]) NoteOff?.Invoke(note); // a re-strike without note-off
            _held[note] = true;
            NoteOn?.Invoke(note, Mathf.Clamp01(velocity));
        }

        public void InjectNoteOff(int note)
        {
            if (note < 0 || note > 127 || !_held[note]) return;
            _held[note] = false;
            NoteOff?.Invoke(note);
        }

#if UNITY_EDITOR
        // Computer keyboard → notes. White keys on the home row, black keys on the row above.
        static readonly string Layout = "awsedftgyhujkolp;"; // C C# D D# E F F# G G# A A# B C C# D D# E
        readonly int[] _keyNote = new int[17];
        int _octaveBase = 60;

        void UpdateComputerKeyboard()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.zKey.wasPressedThisFrame) _octaveBase = Mathf.Max(24, _octaveBase - 12);
            if (kb.xKey.wasPressedThisFrame) _octaveBase = Mathf.Min(96, _octaveBase + 12);
            if (_controls == null || _controlsOwner != kb)
            {
                _controlsOwner = kb;
                _controls = new UnityEngine.InputSystem.Controls.KeyControl[Layout.Length];
                for (int i = 0; i < Layout.Length; i++) _controls[i] = KeyFor(kb, Layout[i]);
            }
            for (int i = 0; i < Layout.Length; i++)
            {
                var control = _controls[i];
                if (control == null) continue;
                if (control.wasPressedThisFrame)
                {
                    _keyNote[i] = _octaveBase + i;
                    InjectNoteOn(_keyNote[i], 0.8f);
                }
                else if (control.wasReleasedThisFrame)
                {
                    InjectNoteOff(_keyNote[i]);
                }
            }
#endif
        }

#if ENABLE_INPUT_SYSTEM
        UnityEngine.InputSystem.Controls.KeyControl[] _controls;
        Keyboard _controlsOwner;

        static UnityEngine.InputSystem.Controls.KeyControl KeyFor(Keyboard kb, char c)
        {
            switch (c)
            {
                case ';': return kb.semicolonKey;
                default:
                    var key = (Key)Enum.Parse(typeof(Key), c.ToString().ToUpperInvariant());
                    return kb[key];
            }
        }
#endif
#endif
    }

    /// <summary>A platform MIDI reader. Messages are packed as status &lt;&lt; 16 | data1 &lt;&lt; 8 | data2.</summary>
    interface IMidiBackend
    {
        string Status { get; }
        void Open();
        void Close();
        /// <summary>Next message and its arrival time (Time.realtimeSinceStartupAsDouble clock).</summary>
        bool TryRead(out int packed, out double time);
    }
}
