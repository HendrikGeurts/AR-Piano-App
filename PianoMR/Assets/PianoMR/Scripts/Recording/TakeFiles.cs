using System;
using UnityEngine;

namespace PianoMR
{
    /// <summary>
    /// What a take played in room view is made of. Next to the MIDI file (base.mid) the headset saves:
    /// <list type="bullet">
    /// <item>base.take.json: <see cref="TakeInfo"/> (scene, keyboard, the sync strip's layout)</item>
    /// <item>base.frames.csv: one row per app frame while the sync strip showed: the frame number (the
    /// strip's code), its time on the MIDI timeline (0 = the beep) and the centre-eye and left-eye poses,
    /// in keyboard space (meters; origin at the front-left corner of the lowest key, +X along the keys,
    /// +Y up, +Z towards the fallboard)</item>
    /// </list>
    /// On the PC, PianoMR > Render Take reads the Quest's own video recording and adds:
    /// <list type="bullet">
    /// <item>base.sync.csv: for every video frame of the take, the app frame it shows and the framing</item>
    /// <item>base.real.mp4: the take cut out of the Quest video</item>
    /// <item>base.virtual.mp4: the virtual world rendered frame by frame from the same eye, same size</item>
    /// <item>base.matte.mp4: white where the headset would have shown the real keys (the keyboard hole)</item>
    /// <item>base.check.mp4: real and virtual mixed 50 / 50, to check that they line up</item>
    /// </list>
    /// </summary>
    public static class TakeFiles
    {
        public const string Info = ".take.json";
        public const string Frames = ".frames.csv";
        public const string Sync = ".sync.csv";
        public const string Real = ".real.mp4";
        public const string Virtual = ".virtual.mp4";
        public const string Matte = ".matte.mp4";
        public const string Check = ".check.mp4";
    }

    [Serializable]
    public class TakeInfo
    {
        public int version = 2;
        public int take;
        public string theme;
        public string environmentScene;
        public bool roomView;
        /// <summary>Seconds from the beep (MIDI time 0) to the end of the take.</summary>
        public double length;

        public int lowestNote, highestNote;
        public float whiteKeyWidth, whiteKeyLength, blackKeyLength, blackKeyHeight;
        public KeyboardCutout.Settings cutout;

        /// <summary>Where the left-eye poses came from: "LeftEyeAnchor", "XR left eye" or "centre eye + offset".</summary>
        public string leftEyeSource;
        public SyncStrip strip = new SyncStrip();
    }

    /// <summary>
    /// The sync strip: a row of black and white squares that the headset shows at the top of your view while
    /// a room-view take records. It spells out the app's frame number, so every frame of the Quest's video
    /// says exactly which app frame (and so which head pose and which moment of the MIDI) it shows. Two
    /// coloured squares at its ends (green left, magenta right) show where it sits in the video, which also
    /// gives the video's framing (how wide it is and where its centre is).
    ///
    /// It hangs in front of the centre eye (head-locked). Angles are degrees from straight ahead.
    /// </summary>
    [Serializable]
    public class SyncStrip
    {
        [Tooltip("Distance from the eyes (meters). About as far as the keys, so the framing measured from " +
                 "the strip is right where it matters (around the keyboard).")]
        public float distance = 0.6f;
        [Tooltip("Degrees above straight ahead. The Quest's 1920x1920 video reaches about 40 degrees up.")]
        public float elevation = 27f;
        [Tooltip("Width of the row of code squares (degrees).")]
        public float width = 30f;
        public int bits = 20;
        [Tooltip("Size of the coloured end squares (degrees).")]
        public float markerSize = 2.6f;
        [Tooltip("Gap between the code row and each end square (degrees).")]
        public float markerGap = 1.2f;

        /// <summary>Code squares: the frame number's bits (lowest first), then one parity square.</summary>
        public int Cells => bits + 1;
        public float CellDegrees => width / Cells;
        public uint Mask => bits >= 32 ? uint.MaxValue : (1u << bits) - 1u;

        /// <summary>Unit direction for an angle left / right (+ = right) and up / down (+ = up), centre-eye axes.</summary>
        public static Vector3 Direction(float azimuth, float elevationDegrees)
        {
            float az = azimuth * Mathf.Deg2Rad, el = elevationDegrees * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Cos(az) * Mathf.Cos(el));
        }

        public float CellAzimuth(int cell) => -width * 0.5f + (cell + 0.5f) * CellDegrees;
        public float MarkerAzimuth(int marker) => (marker == 0 ? -1f : 1f) * (width * 0.5f + markerGap + markerSize * 0.5f);

        /// <summary>Centre of a code square, in centre-eye space (meters).</summary>
        public Vector3 CellPosition(int cell) => Direction(CellAzimuth(cell), elevation) * distance;
        /// <summary>Centre of end square 0 (green, left) or 1 (magenta, right), in centre-eye space.</summary>
        public Vector3 MarkerPosition(int marker) => Direction(MarkerAzimuth(marker), elevation) * distance;

        /// <summary>Side of a square that covers <paramref name="degrees"/> seen from the eye (meters).</summary>
        public float Size(float degrees) => 2f * distance * Mathf.Tan(degrees * 0.5f * Mathf.Deg2Rad);

        /// <summary>The squares for a frame number: bit i = cell i is white; the last cell makes the count of white squares even.</summary>
        public bool[] Encode(int frame)
        {
            var on = new bool[Cells];
            uint code = (uint)frame & Mask;
            int ones = 0;
            for (int i = 0; i < bits; i++)
            {
                on[i] = ((code >> i) & 1u) != 0;
                if (on[i]) ones++;
            }
            on[bits] = (ones & 1) != 0;
            return on;
        }

        /// <summary>Reads the squares back; false if the parity doesn't match (a misread).</summary>
        public bool Decode(bool[] on, out uint code)
        {
            code = 0;
            int ones = 0;
            for (int i = 0; i < bits; i++)
            {
                if (!on[i]) continue;
                code |= 1u << i;
                ones++;
            }
            return ((ones & 1) != 0) == on[bits];
        }

        public static readonly Color[] MarkerColors = { new Color(0f, 1f, 0f), new Color(1f, 0f, 1f) };
    }
}
