using System;
using UnityEngine;

namespace PianoMR
{
    /// <summary>
    /// The virtual stand-in for the real keyboard. Its transform sits on the front-left corner of
    /// the lowest key's top surface (see <see cref="KeyboardLayout"/> for the axes). Calibration
    /// moves this transform onto the real piano; everything that must line up with the real keys
    /// (note bars, passthrough cutout) is a child of it.
    /// </summary>
    public class PianoKeyboard : MonoBehaviour
    {
        [Header("Range (88 keys = A0 21 to C8 108)")]
        public int lowestNote = KeyboardLayout.A0;
        public int highestNote = KeyboardLayout.C8;

        [Header("Dimensions (meters)")]
        [Tooltip("Calibration measures this on your real piano.")]
        public float whiteKeyWidth = KeyboardLayout.StandardWhiteKeyWidth;
        public float whiteKeyLength = KeyboardLayout.StandardWhiteKeyLength;
        public float blackKeyLength = KeyboardLayout.StandardBlackKeyLength;
        public float blackKeyHeight = KeyboardLayout.StandardBlackKeyHeight;

        /// <summary>Raised when the size of the keyboard changes (e.g. after calibration).</summary>
        public event Action Changed;

        public float TotalWidth => KeyboardLayout.WhiteKeyCount(lowestNote, highestNote) * whiteKeyWidth;

        public bool Contains(int note) => note >= lowestNote && note <= highestNote;

        public float KeyCenterX(int note) => KeyboardLayout.KeyCenterX(lowestNote, note, whiteKeyWidth);

        public float KeyWidth(int note) => KeyboardLayout.KeyWidth(note, whiteKeyWidth);

        public float KeySurfaceHeight(int note) => KeyboardLayout.IsBlack(note) ? blackKeyHeight : 0f;

        /// <summary>Local position of the middle of a key's top surface.</summary>
        public Vector3 KeyTopCenter(int note)
        {
            bool black = KeyboardLayout.IsBlack(note);
            float length = black ? blackKeyLength : whiteKeyLength;
            return new Vector3(KeyCenterX(note), KeySurfaceHeight(note), whiteKeyLength - length * 0.5f);
        }

        public void SetWhiteKeyWidth(float width)
        {
            whiteKeyWidth = width;
            NotifyChanged();
        }

        public void NotifyChanged() => Changed?.Invoke();

        void OnValidate() => NotifyChanged();

        void OnDrawGizmos()
        {
            DrawKeysGizmo(transform.localToWorldMatrix, lowestNote, highestNote, whiteKeyWidth,
                whiteKeyLength, blackKeyLength, blackKeyHeight);
        }

        /// <summary>Draws key outlines. Also used by environment scenes to show where the piano goes.</summary>
        public static void DrawKeysGizmo(Matrix4x4 matrix, int lowest, int highest, float whiteWidth,
            float whiteLength, float blackLength, float blackHeight)
        {
            Gizmos.matrix = matrix;
            for (int note = lowest; note <= highest; note++)
            {
                bool black = KeyboardLayout.IsBlack(note);
                float x = KeyboardLayout.KeyCenterX(lowest, note, whiteWidth);
                float w = KeyboardLayout.KeyWidth(note, whiteWidth);
                if (black)
                {
                    Gizmos.color = new Color(0.1f, 0.1f, 0.1f, 0.9f);
                    Gizmos.DrawCube(new Vector3(x, blackHeight * 0.5f, whiteLength - blackLength * 0.5f),
                        new Vector3(w, blackHeight, blackLength));
                }
                else
                {
                    Gizmos.color = new Color(1f, 1f, 1f, 0.8f);
                    Gizmos.DrawWireCube(new Vector3(x, -0.005f, whiteLength * 0.5f),
                        new Vector3(w, 0.01f, whiteLength));
                }
            }
            // Mark middle C so you can orient yourself.
            if (60 >= lowest && 60 <= highest)
            {
                Gizmos.color = Color.cyan;
                Gizmos.DrawSphere(new Vector3(KeyboardLayout.KeyCenterX(lowest, 60, whiteWidth), 0.005f, 0.02f), 0.006f);
            }
            Gizmos.matrix = Matrix4x4.identity;
        }
    }
}
