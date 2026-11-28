#if UNITY_ANDROID && !UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace PianoMR
{
    /// <summary>
    /// Reads USB MIDI on the Quest through Android's android.media.midi API.
    /// The Java side (Plugins/Android/MidiBridge.java) parses bytes on its own thread and
    /// queues them; this class drains that queue once per frame on the main thread.
    /// </summary>
    class AndroidMidiBackend : IMidiBackend
    {
        AndroidJavaClass _bridge;
        readonly Queue<int> _pending = new Queue<int>();

        public string Status
        {
            get
            {
                if (_bridge == null) return "Android MIDI not started";
                return _bridge.CallStatic<string>("getStatus");
            }
        }

        public void Open()
        {
            using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
            _bridge = new AndroidJavaClass("com.pianomr.midi.MidiBridge");
            _bridge.CallStatic("start", activity);
        }

        public void Close()
        {
            _bridge?.CallStatic("stop");
            _bridge?.Dispose();
            _bridge = null;
        }

        public bool TryRead(out int packed)
        {
            if (_pending.Count == 0 && _bridge != null)
            {
                int[] batch = _bridge.CallStatic<int[]>("poll");
                if (batch != null)
                    foreach (int m in batch) _pending.Enqueue(m);
            }
            if (_pending.Count > 0)
            {
                packed = _pending.Dequeue();
                return true;
            }
            packed = 0;
            return false;
        }
    }
}
#endif
