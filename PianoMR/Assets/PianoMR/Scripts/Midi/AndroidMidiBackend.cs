#if UNITY_ANDROID && !UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace PianoMR
{
    /// <summary>
    /// Reads USB MIDI on the Quest through Android's android.media.midi API.
    /// The Java side (Plugins/Android/MidiBridge.java) parses bytes on its own thread and
    /// queues them with their arrival time; this class drains that queue once per frame on the
    /// main thread and converts the times to Unity's realtime clock.
    /// </summary>
    class AndroidMidiBackend : IMidiBackend
    {
        AndroidJavaClass _bridge;
        readonly Queue<(int packed, double time)> _pending = new Queue<(int, double)>();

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

        public bool TryRead(out int packed, out double time)
        {
            if (_pending.Count == 0 && _bridge != null)
            {
                long[] batch = _bridge.CallStatic<long[]>("poll");
                if (batch != null)
                {
                    // Android times are System.nanoTime(); shift them onto Unity's realtime clock.
                    double offset = UnityEngine.Time.realtimeSinceStartupAsDouble - _bridge.CallStatic<long>("nowNanos") * 1e-9;
                    for (int i = 0; i + 1 < batch.Length; i += 2)
                        _pending.Enqueue(((int)batch[i], batch[i + 1] * 1e-9 + offset));
                }
            }
            if (_pending.Count > 0)
            {
                (packed, time) = _pending.Dequeue();
                return true;
            }
            packed = 0;
            time = 0;
            return false;
        }
    }
}
#endif
