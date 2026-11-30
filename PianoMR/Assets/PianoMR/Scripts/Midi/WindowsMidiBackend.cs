#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace PianoMR
{
    /// <summary>
    /// Reads every MIDI input on Windows through winmm, so you can play the real piano
    /// in the editor while previewing over Quest Link. Windows lets only one program open a
    /// MIDI input at a time: close your DAW first, or record audio instead of MIDI there.
    /// </summary>
    class WindowsMidiBackend : IMidiBackend
    {
        const int CALLBACK_FUNCTION = 0x30000;
        const int MIM_DATA = 0x3C3;

        delegate void MidiInProc(IntPtr handle, int msg, IntPtr instance, IntPtr param1, IntPtr param2);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct MidiInCaps
        {
            public ushort wMid;
            public ushort wPid;
            public uint vDriverVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szPname;
            public uint dwSupport;
        }

        [DllImport("winmm.dll")] static extern int midiInGetNumDevs();
        [DllImport("winmm.dll", CharSet = CharSet.Unicode, EntryPoint = "midiInGetDevCapsW")]
        static extern int midiInGetDevCaps(IntPtr deviceId, ref MidiInCaps caps, int size);
        [DllImport("winmm.dll")] static extern int midiInOpen(out IntPtr handle, int deviceId, MidiInProc proc, IntPtr instance, int flags);
        [DllImport("winmm.dll")] static extern int midiInStart(IntPtr handle);
        [DllImport("winmm.dll")] static extern int midiInStop(IntPtr handle);
        [DllImport("winmm.dll")] static extern int midiInClose(IntPtr handle);

        // Kept in a static field so the garbage collector never frees the callback winmm holds.
        static readonly MidiInProc Callback = OnMidi;
        static readonly ConcurrentQueue<int> Queue = new ConcurrentQueue<int>();

        readonly List<IntPtr> _handles = new List<IntPtr>();
        string _status = "No MIDI inputs found";

        public string Status => _status;

        public void Open()
        {
            int count = midiInGetNumDevs();
            var names = new StringBuilder();
            for (int i = 0; i < count; i++)
            {
                var caps = new MidiInCaps();
                midiInGetDevCaps((IntPtr)i, ref caps, Marshal.SizeOf(typeof(MidiInCaps)));
                if (midiInOpen(out IntPtr h, i, Callback, IntPtr.Zero, CALLBACK_FUNCTION) == 0)
                {
                    midiInStart(h);
                    _handles.Add(h);
                    names.Append(names.Length > 0 ? ", " : "").Append(caps.szPname);
                }
                else
                {
                    names.Append(names.Length > 0 ? ", " : "").Append(caps.szPname).Append(" (busy)");
                }
            }
            if (count > 0) _status = "MIDI inputs: " + names;
        }

        public void Close()
        {
            foreach (var h in _handles)
            {
                midiInStop(h);
                midiInClose(h);
            }
            _handles.Clear();
            while (Queue.TryDequeue(out _)) { }
        }

        public bool TryRead(out int packed, out double time)
        {
            time = UnityEngine.Time.realtimeSinceStartupAsDouble; // frame time is close enough for testing
            return Queue.TryDequeue(out packed);
        }

        [AOT.MonoPInvokeCallback(typeof(MidiInProc))]
        static void OnMidi(IntPtr handle, int msg, IntPtr instance, IntPtr param1, IntPtr param2)
        {
            if (msg != MIM_DATA) return;
            // winmm packs status in the low byte; convert to status << 16 | data1 << 8 | data2.
            int p = (int)param1.ToInt64();
            int status = p & 0xFF, d1 = (p >> 8) & 0x7F, d2 = (p >> 16) & 0x7F;
            if (status < 0x80 || status >= 0xF0) return;
            Queue.Enqueue((status << 16) | (d1 << 8) | d2);
        }
    }
}
#endif
