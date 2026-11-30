using System.Collections.Generic;
using UnityEngine;

namespace PianoMR
{
    /// <summary>
    /// Fits the keyboard to fingertip samples taken while pressing known keys. Each key's
    /// position along the keyboard is known in white-key widths, so a straight-line least-squares
    /// fit of fingertip position against that number gives the keyboard's direction, origin and
    /// real white-key width at once. More keys average out hand-tracking noise.
    /// </summary>
    public static class KeyboardFit
    {
        public struct Sample
        {
            public int note;
            public Vector3 fingertip; // tracking space
        }

        public struct Result
        {
            public bool valid;
            public string problem;
            /// <summary>Keyboard origin (front-left corner of the lowest key's top) in tracking space, yaw only.</summary>
            public Pose pose;
            public float whiteKeyWidth;
            /// <summary>Root-mean-square distance between the samples and the fitted keys (meters).</summary>
            public float rmsError;
        }

        public const float MinWhiteKeyWidth = 0.018f;
        public const float MaxWhiteKeyWidth = 0.028f;

        /// <param name="depthFromFront">How far behind the keys' front edge the fingertip presses (meters).</param>
        /// <param name="heightOffset">Fingertip height to the key's resting top surface (meters).</param>
        public static Result Solve(IReadOnlyList<Sample> samples, int lowestNote, float depthFromFront, float heightOffset)
        {
            var r = new Result();
            int n = samples.Count;
            if (n < 2) { r.problem = "need at least two keys"; return r; }

            // k = key centre in white-key widths from the keyboard's left edge.
            double mk = 0, mx = 0, mz = 0, my = 0;
            var k = new double[n];
            for (int i = 0; i < n; i++)
            {
                k[i] = KeyboardLayout.KeyCenterX(lowestNote, samples[i].note, 1f);
                mk += k[i];
                mx += samples[i].fingertip.x;
                my += samples[i].fingertip.y;
                mz += samples[i].fingertip.z;
            }
            mk /= n; mx /= n; my /= n; mz /= n;

            double vk = 0, cx = 0, cz = 0;
            for (int i = 0; i < n; i++)
            {
                double dk = k[i] - mk;
                vk += dk * dk;
                cx += dk * (samples[i].fingertip.x - mx);
                cz += dk * (samples[i].fingertip.z - mz);
            }
            if (vk < 1e-6) { r.problem = "the keys are too close together"; return r; }

            // fingertip(k) ≈ a + b·k   (horizontal plane)
            var b = new Vector2((float)(cx / vk), (float)(cz / vk));
            var a = new Vector2((float)(mx - b.x * mk), (float)(mz - b.y * mk));
            float width = b.magnitude;
            r.whiteKeyWidth = width;

            Vector3 right = new Vector3(b.x, 0f, b.y) / width;
            Vector3 forward = Vector3.Cross(right, Vector3.up); // towards the fallboard
            Vector3 origin = new Vector3(a.x, (float)my + heightOffset, a.y) - forward * depthFromFront;
            r.pose = new Pose(origin, Quaternion.LookRotation(forward, Vector3.up));

            double err = 0;
            for (int i = 0; i < n; i++)
            {
                Vector3 predicted = new Vector3(a.x + b.x * (float)k[i], (float)my, a.y + b.y * (float)k[i]);
                err += (samples[i].fingertip - predicted).sqrMagnitude;
            }
            r.rmsError = Mathf.Sqrt((float)(err / n));

            if (width < MinWhiteKeyWidth || width > MaxWhiteKeyWidth)
                r.problem = $"measured key width {width * 1000f:F1} mm doesn't look like a piano";
            r.valid = r.problem == null;
            return r;
        }
    }
}
