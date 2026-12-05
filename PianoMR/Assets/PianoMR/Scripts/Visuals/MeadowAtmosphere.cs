using UnityEngine;

namespace PianoMR
{
    /// <summary>
    /// The air of Mrs Magic's meadow: rising golden glows, drifting petals, drawn wind and a lens flare from the sun,
    /// all moved by their shaders on the environment's clock (<see cref="EnvironmentClock"/>), so a frame of a take
    /// always looks the same. This keeps the clock pushed and switches the lens flare off in the headset (a lens flare
    /// belongs to a camera; the videos are rendered on the PC). Built by Editor/MrsMagicAtmosphere.cs.
    /// </summary>
    [ExecuteAlways]
    public class MeadowAtmosphere : MonoBehaviour
    {
        [Tooltip("The lens flare's renderer: off on Android (the Quest), on in the editor and the PC renders.")]
        public Renderer sunFlare;

        void OnEnable()
        {
            if (sunFlare != null) sunFlare.enabled = Application.platform != RuntimePlatform.Android;
            EnvironmentClock.Push();
        }

        void Update() => EnvironmentClock.Push();
    }
}
