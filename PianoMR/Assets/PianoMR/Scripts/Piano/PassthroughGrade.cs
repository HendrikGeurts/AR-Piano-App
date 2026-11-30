using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PianoMR
{
    /// <summary>
    /// Colour-grades the passthrough image (your real keys and hands) so it fits the virtual scene.
    /// The Quest applies a colour lookup table (LUT) to the camera image before it is mixed with
    /// the virtual world, so this changes how the real keys look in the headset and in recordings.
    ///
    /// Two parts:
    /// - Match scene lighting (automatic): measures the light a white, upward-facing surface gets
    ///   in the active environment (ambient light + the sun) and tints and brightens or darkens the
    ///   passthrough the same way. So keys look warm at a sunset and dim at night, by themselves.
    /// - Fixed corrections for the Quest camera (brightness, contrast, saturation, warmth): the
    ///   camera image is darker, flatter, less saturated and warmer than the virtual world. The
    ///   defaults correct that; tune them in the Passthrough scene.
    ///
    /// <see cref="ThemeLoader"/> adds it to every song scene. It re-measures whenever the active
    /// scene changes (an environment finished loading). The only script besides
    /// <see cref="KeyboardAnchor"/> that uses Meta SDK types (OVRPassthroughLayer / LUT).
    /// </summary>
    public class PassthroughGrade : MonoBehaviour
    {
        [Serializable]
        public struct Settings
        {
            [Tooltip("Tint and brighten / darken the passthrough to match the environment's light.")]
            public bool matchScene;
            [Tooltip("Exposure change in stops (+1 = twice as bright).")]
            public float brightness;
            [Tooltip("-1 .. 1. Positive = more contrast.")]
            public float contrast;
            [Tooltip("-1 .. 1. Positive = more colourful, -1 = black and white.")]
            public float saturation;
            [Tooltip("-1 .. 1. Negative = cooler (bluer), positive = warmer. The Quest camera looks warm indoors.")]
            public float warmth;

            /// <summary>Corrects the Quest camera look seen in the first Default-scene recording.</summary>
            public static Settings Default => new Settings
            {
                matchScene = true, brightness = 0.3f, contrast = 0.15f, saturation = 0.15f, warmth = -0.3f,
            };
        }

        [SerializeField] Settings settings = Settings.Default;
        [Tooltip("How strongly the colour of the scene's light tints the real keys (0 = not at all).")]
        [Range(0f, 1f)] [SerializeField] float sceneTintStrength = 0.6f;
        [Tooltip("Light on a white surface that needs no exposure change: about the Default scene " +
                 "(soft sky + sun). Darker scenes darken the passthrough relative to this.")]
        [SerializeField] float referenceLight = 1.15f;
        [Tooltip("Limits of the automatic exposure change, in stops.")]
        [SerializeField] Vector2 sceneExposureRange = new Vector2(-1.5f, 0.5f);

        const int Resolution = 32; // LUT size per channel (power of two)
        const string PrefsKey = "PianoMR.PassthroughGrade.v1";

        OVRPassthroughLayer _layer;
        OVRPassthroughColorLut _lut;
        Color32[] _colors;
        int _sceneHandle = int.MinValue;
        bool _dirty = true;
        Color _sceneTint = Color.white;
        float _sceneStops;

        public Settings Current
        {
            get => settings;
            set
            {
                settings = value;
                _dirty = true;
            }
        }

        /// <summary>The measured tint and exposure (stops) of the active scene's light, for display.</summary>
        public (Color tint, float stops) SceneLight => (_sceneTint, _sceneStops);

        void Awake() => Load();

        void OnDestroy()
        {
            if (_layer != null) _layer.DisableColorMap();
            _lut?.Dispose();
        }

        public bool Load()
        {
            string json = PlayerPrefs.GetString(PrefsKey, "");
            if (string.IsNullOrEmpty(json)) return false;
            settings = JsonUtility.FromJson<Settings>(json);
            _dirty = true;
            return true;
        }

        public void Save()
        {
            PlayerPrefs.SetString(PrefsKey, JsonUtility.ToJson(settings));
            PlayerPrefs.Save();
        }

        void Update()
        {
            Scene active = SceneManager.GetActiveScene();
            if (active.handle != _sceneHandle)
            {
                _sceneHandle = active.handle;
                MeasureScene();
                _dirty = true;
            }
            if (_dirty) Apply();
        }

        /// <summary>The light a white surface facing up (the keys) would get in the active scene.</summary>
        void MeasureScene()
        {
            var probe = new Color[1];
            RenderSettings.ambientProbe.Evaluate(new[] { Vector3.up }, probe);
            Color light = probe[0];

            Light sun = RenderSettings.sun;
            if (sun == null)
                foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (l.type == LightType.Directional && l.isActiveAndEnabled) { sun = l; break; }
            if (sun != null && sun.isActiveAndEnabled)
                light += sun.color.linear * sun.intensity * Mathf.Max(0f, Vector3.Dot(Vector3.up, -sun.transform.forward));

            float lum = Luma(light);
            if (lum < 1e-4f)
            {
                _sceneTint = Color.white;
                _sceneStops = sceneExposureRange.x;
                return;
            }
            _sceneTint = light / lum;
            _sceneStops = Mathf.Clamp(Mathf.Log(lum / referenceLight, 2f), sceneExposureRange.x, sceneExposureRange.y);
        }

        void Apply()
        {
            if (_layer == null) _layer = FindAnyObjectByType<OVRPassthroughLayer>();
            if (_layer == null) { _dirty = false; return; }  // no passthrough in this scene
            if (!OVRManager.IsInsightPassthroughInitialized()) return; // try again next frame

            BuildLut();
            try
            {
                if (_lut == null || !_lut.IsValid)
                {
                    _lut?.Dispose();
                    _lut = new OVRPassthroughColorLut(_colors, OVRPassthroughColorLut.ColorChannels.Rgb);
                }
                else
                {
                    _lut.UpdateFrom(_colors);
                }
                _layer.SetColorLut(_lut, 1f);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PassthroughGrade] Could not apply the passthrough colour LUT: " + e.Message);
            }
            _dirty = false;
        }

        // ------------------------------------------------------------------ menu rows

        /// <summary>The colour settings as menu rows (Passthrough scene and the in-song menu).</summary>
        public enum Item { MatchScene, Brightness, Contrast, Saturation, Warmth }

        public static bool IsToggle(Item item) => item == Item.MatchScene;

        /// <summary>Flips a toggle row, or changes a value row by <paramref name="delta"/> (within its limits).</summary>
        public void Change(Item item, float delta)
        {
            var g = settings;
            switch (item)
            {
                case Item.MatchScene: g.matchScene = !g.matchScene; break;
                case Item.Brightness: g.brightness = Mathf.Clamp(g.brightness + delta, -2f, 2f); break;
                case Item.Contrast: g.contrast = Mathf.Clamp(g.contrast + delta, -0.8f, 1f); break;
                case Item.Saturation: g.saturation = Mathf.Clamp(g.saturation + delta, -1f, 1f); break;
                case Item.Warmth: g.warmth = Mathf.Clamp(g.warmth + delta, -1f, 1f); break;
            }
            Current = g;
        }

        /// <summary>The row's label, e.g. "Brightness:  +0.30".</summary>
        public string Describe(Item item)
        {
            var g = settings;
            static string Signed(float v, string format) => (v > 0.005f ? "+" : "") + v.ToString(format);
            switch (item)
            {
                case Item.MatchScene: return "Match scene lighting:  " + (g.matchScene ? "on (" + Signed(_sceneStops, "0.00") + ")" : "off");
                case Item.Brightness: return "Brightness:  " + Signed(g.brightness, "0.00");
                case Item.Contrast: return "Contrast:  " + Signed(g.contrast * 100f, "0") + "%";
                case Item.Saturation: return "Saturation:  " + Signed(g.saturation * 100f, "0") + "%";
                default:
                    return "Warmth:  " + (Mathf.Abs(g.warmth) < 0.005f ? "neutral"
                        : (g.warmth < 0f ? "cooler " : "warmer ") + Mathf.Abs(g.warmth * 100f).ToString("0") + "%");
            }
        }

        // ------------------------------------------------------------------ the grade

        void BuildLut()
        {
            int n = Resolution;
            if (_colors == null) _colors = new Color32[n * n * n];

            var s = settings;
            Color tint = s.matchScene ? Color.Lerp(Color.white, _sceneTint, sceneTintStrength) : Color.white;
            float stops = s.brightness + (s.matchScene ? _sceneStops : 0f);
            float exposure = Mathf.Pow(2f, stops);
            var gain = new Vector3(
                tint.r * (1f + 0.2f * s.warmth) * exposure,
                tint.g * (1f + 0.03f * s.warmth) * exposure,
                tint.b * (1f - 0.2f * s.warmth) * exposure);

            // Index order of the Meta LUT: blue slowest, red fastest.
            for (int b = 0; b < n; b++)
                for (int g = 0; g < n; g++)
                    for (int r = 0; r < n; r++)
                    {
                        var c = new Vector3(r, g, b) / (n - 1);
                        _colors[(b * n + g) * n + r] = Grade(c, gain, s.contrast, s.saturation);
                    }
        }

        static Color32 Grade(Vector3 srgb, Vector3 gain, float contrast, float saturation)
        {
            // Light (exposure, tint, warmth) works on linear values, like real light.
            var lin = new Vector3(Mathf.GammaToLinearSpace(srgb.x), Mathf.GammaToLinearSpace(srgb.y), Mathf.GammaToLinearSpace(srgb.z));
            lin = Vector3.Scale(lin, gain);
            var c = new Vector3(Shoulder(Mathf.LinearToGammaSpace(lin.x)), Shoulder(Mathf.LinearToGammaSpace(lin.y)),
                                Shoulder(Mathf.LinearToGammaSpace(lin.z)));

            // Contrast and saturation work on the display values, like a photo editor.
            c = (c - Vector3.one * 0.5f) * (1f + contrast) + Vector3.one * 0.5f;
            float l = Vector3.Dot(c, new Vector3(0.2126f, 0.7152f, 0.0722f));
            c = Vector3.LerpUnclamped(Vector3.one * l, c, 1f + saturation);

            return new Color32(ToByte(c.x), ToByte(c.y), ToByte(c.z), 255);
        }

        /// <summary>Rolls bright values off softly instead of clipping them (white keys keep detail).</summary>
        static float Shoulder(float x) => x < 0.8f ? x : 0.8f + 0.2f * (1f - Mathf.Exp(-(x - 0.8f) / 0.2f));

        static byte ToByte(float x) => (byte)Mathf.RoundToInt(Mathf.Clamp01(x) * 255f);

        static float Luma(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
    }
}
