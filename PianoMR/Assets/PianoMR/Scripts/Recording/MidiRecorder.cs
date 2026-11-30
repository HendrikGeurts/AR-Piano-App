using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace PianoMR
{
    /// <summary>
    /// Records what you play (notes, velocities, sustain / soft / sostenuto pedal and other
    /// controllers) with the exact arrival times from <see cref="MidiInput.EventTime"/>, and writes
    /// it as a Standard MIDI File (.mid), which every DAW, MuseScore and Synthesia can open.
    ///
    /// Time 0 of the file is the moment <see cref="Begin"/> is called (the sync beep). The file uses
    /// 120 BPM and 480 ticks per beat, so 1 beat = 0.5 s and ticks map straight to real time.
    /// </summary>
    public class MidiRecorder
    {
        public struct Event
        {
            public double time;   // seconds since Begin
            public byte status, data1, data2;
        }

        const int TicksPerBeat = 480;
        const int MicrosPerBeat = 500000; // 120 BPM
        const double TicksPerSecond = TicksPerBeat * 1e6 / MicrosPerBeat;

        readonly MidiInput _midi;
        readonly List<Event> _events = new List<Event>();
        readonly int[] _controllers = new int[128]; // last value of every controller, also outside takes
        readonly bool[] _noteDown = new bool[128];  // notes held inside the take
        double _start;

        public bool Recording { get; private set; }
        public IReadOnlyList<Event> Events => _events;
        public int NoteCount { get; private set; }
        /// <summary>Length of the last take (seconds), set by <see cref="End"/>.</summary>
        public double Length { get; private set; }

        public MidiRecorder(MidiInput midi)
        {
            _midi = midi;
            for (int i = 0; i < 128; i++) _controllers[i] = -1;
            _midi.NoteOn += OnNoteOn;
            _midi.NoteOff += OnNoteOff;
            _midi.ControlChange += OnControl;
        }

        public void Dispose()
        {
            _midi.NoteOn -= OnNoteOn;
            _midi.NoteOff -= OnNoteOff;
            _midi.ControlChange -= OnControl;
        }

        /// <summary>Starts a take at <paramref name="startTime"/> (Time.realtimeSinceStartupAsDouble clock).</summary>
        public void Begin(double startTime)
        {
            _events.Clear();
            Array.Clear(_noteDown, 0, 128);
            NoteCount = 0;
            _start = startTime;
            Recording = true;
            // Pedals already down when the take starts.
            foreach (int cc in new[] { 64, 66, 67 })
                if (_controllers[cc] > 0) Add(0, 0xB0, cc, _controllers[cc]);
        }

        /// <summary>
        /// Ends the take at <paramref name="endTime"/>. Everything played after it is dropped (the
        /// stop gesture itself), and notes and pedals still down are released at the end.
        /// </summary>
        public void End(double endTime)
        {
            if (!Recording) return;
            Recording = false;
            double end = Math.Max(0, endTime - _start);
            _events.RemoveAll(e => e.time > end);

            // Release whatever is still down after the cut.
            var down = new bool[128];
            var pedals = new int[128];
            foreach (var e in _events)
            {
                int type = e.status & 0xF0;
                if (type == 0x90 && e.data2 > 0) down[e.data1] = true;
                else if (type == 0x80 || type == 0x90) down[e.data1] = false;
                else if (type == 0xB0) pedals[e.data1] = e.data2;
            }
            for (int n = 0; n < 128; n++)
                if (down[n]) _events.Add(new Event { time = end, status = 0x80, data1 = (byte)n, data2 = 64 });
            foreach (int cc in new[] { 64, 66, 67 })
                if (pedals[cc] > 0) _events.Add(new Event { time = end, status = 0xB0, data1 = (byte)cc, data2 = 0 });

            NoteCount = 0;
            foreach (var e in _events)
                if ((e.status & 0xF0) == 0x90 && e.data2 > 0) NoteCount++;
            Length = end;
        }

        void OnNoteOn(int note, float velocity)
        {
            if (!Recording) return;
            _noteDown[note] = true;
            Add(_midi.EventTime - _start, 0x90, note, Mathf.Clamp(Mathf.RoundToInt(velocity * 127f), 1, 127));
        }

        void OnNoteOff(int note)
        {
            if (!Recording || !_noteDown[note]) return; // ignore notes held from before the take
            _noteDown[note] = false;
            Add(_midi.EventTime - _start, 0x80, note, 64);
        }

        void OnControl(int controller, int value)
        {
            if (controller < 0 || controller > 127) return;
            _controllers[controller] = value;
            if (Recording) Add(_midi.EventTime - _start, 0xB0, controller, value);
        }

        void Add(double time, int status, int d1, int d2) =>
            _events.Add(new Event { time = Math.Max(0, time), status = (byte)status, data1 = (byte)d1, data2 = (byte)d2 });

        // ------------------------------------------------------------------ Standard MIDI File

        /// <summary>Writes the last take as a format-0 Standard MIDI File.</summary>
        public void Save(string path, string trackName)
        {
            // Stable sort: events at the same time keep the order they were played in.
            var events = _events.OrderBy(e => e.time).ToList();

            var track = new List<byte>();
            void Meta(int type, byte[] data)
            {
                WriteVarLen(track, 0);
                track.Add(0xFF);
                track.Add((byte)type);
                WriteVarLen(track, data.Length);
                track.AddRange(data);
            }
            Meta(0x03, System.Text.Encoding.ASCII.GetBytes(trackName));
            Meta(0x51, new byte[] { (MicrosPerBeat >> 16) & 0xFF, (MicrosPerBeat >> 8) & 0xFF, MicrosPerBeat & 0xFF });
            Meta(0x58, new byte[] { 4, 2, 24, 8 }); // 4/4
            Meta(0x06, System.Text.Encoding.ASCII.GetBytes("Sync beep")); // marker at time 0

            long lastTick = 0;
            foreach (var e in events)
            {
                long tick = (long)Math.Round(e.time * TicksPerSecond);
                WriteVarLen(track, (int)(tick - lastTick));
                lastTick = tick;
                track.Add(e.status);
                track.Add(e.data1);
                track.Add(e.data2);
            }
            // End of track one second after the last event.
            WriteVarLen(track, (int)TicksPerSecond);
            track.Add(0xFF); track.Add(0x2F); track.Add(0x00);

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using var file = new FileStream(path, FileMode.Create, FileAccess.Write);
            using var w = new BinaryWriter(file);
            w.Write(new[] { (byte)'M', (byte)'T', (byte)'h', (byte)'d' });
            WriteBigEndian(w, 6, 4);
            WriteBigEndian(w, 0, 2);            // format 0: one track
            WriteBigEndian(w, 1, 2);            // one track
            WriteBigEndian(w, TicksPerBeat, 2);
            w.Write(new[] { (byte)'M', (byte)'T', (byte)'r', (byte)'k' });
            WriteBigEndian(w, track.Count, 4);
            w.Write(track.ToArray());
        }

        static void WriteVarLen(List<byte> o, int value)
        {
            if (value < 0) value = 0;
            var stack = new Stack<byte>();
            stack.Push((byte)(value & 0x7F));
            while ((value >>= 7) > 0) stack.Push((byte)((value & 0x7F) | 0x80));
            o.AddRange(stack);
        }

        static void WriteBigEndian(BinaryWriter w, int value, int bytes)
        {
            for (int i = bytes - 1; i >= 0; i--) w.Write((byte)((value >> (8 * i)) & 0xFF));
        }
    }
}
