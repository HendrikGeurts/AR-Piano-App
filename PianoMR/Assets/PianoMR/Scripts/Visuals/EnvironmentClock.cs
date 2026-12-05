using UnityEngine;

namespace PianoMR
{
    /// <summary>
    /// The clock that an environment's moving things (grass in the wind, ...) run on, in seconds, given to shaders
    /// as the global <c>_PianoMRTime</c>. Normally game time; Render Take sets <see cref="Override"/> to the take's
    /// clip time, so a frame of a take always looks the same (in Preview, after a seek and in the final render).
    /// Whatever uses it calls <see cref="Push"/> each frame (it's cheap and idempotent).
    /// </summary>
    public static class EnvironmentClock
    {
        public static readonly int ShaderTime = Shader.PropertyToID("_PianoMRTime");

        /// <summary>Seconds to use instead of game time; -1 = game time.</summary>
        public static float Override = -1f;

        public static float Now
        {
            get
            {
                if (Override >= 0f) return Override;
#if UNITY_EDITOR
                if (!Application.isPlaying) return (float)UnityEditor.EditorApplication.timeSinceStartup;
#endif
                return Time.time;
            }
        }

        public static void Push() => Shader.SetGlobalFloat(ShaderTime, Now);
    }
}
