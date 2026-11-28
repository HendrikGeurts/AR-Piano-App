using UnityEngine;

namespace PianoMR
{
    /// <summary>
    /// Everything that changes from one song/video to the next: which environment scene to load
    /// and how the note bars look. Make one per upload (right-click > Create > PianoMR > Song Theme).
    /// </summary>
    [CreateAssetMenu(menuName = "PianoMR/Song Theme", fileName = "Theme_NewSong")]
    public class SongTheme : ScriptableObject
    {
        [Header("Environment")]
        [Tooltip("Scene with the world and the piano frame. It must contain an EnvironmentRoot and be in Build Settings.")]
        public string environmentScene = "Env_Template";

        [Header("Note bar look")]
        [Tooltip("Leave empty to use the default unlit material.")]
        public Material barMaterial;
        [Tooltip("Colour property of the bar shader (_BaseColor for URP shaders).")]
        public string colorProperty = "_BaseColor";
        public Color rightHandColor = new Color(0.25f, 0.85f, 1f);
        public Color leftHandColor = new Color(1f, 0.55f, 0.2f);
        [Tooltip("Notes below this count as left hand. 60 = middle C.")]
        [Range(21, 108)] public int splitNote = 60;
        [Tooltip("Harder key strikes blend the bar towards this colour.")]
        public Color velocityHighlight = Color.white;
        [Range(0f, 1f)] public float velocityInfluence = 0.3f;

        [Header("Note bar motion (meters, meters per second)")]
        public float riseSpeed = 0.25f;
        [Tooltip("Length of the small rectangle that appears the moment a key goes down.")]
        public float initialLength = 0.01f;
        [Tooltip("Bars are recycled once their bottom is this high above the keys.")]
        public float maxHeight = 2.5f;
        [Range(0.2f, 1f)] public float barWidthScale = 0.85f;
        public float barDepth = 0.015f;
        [Tooltip("Tilt of the bar stream, in degrees. 0 = straight up, positive = leaning away from you.")]
        [Range(-45f, 80f)] public float tiltAngle = 0f;

        [Header("Optional extras")]
        [Tooltip("Spawned where a bar starts, e.g. a particle burst. Destroyed after its lifetime.")]
        public GameObject pressEffectPrefab;
        public float pressEffectLifetime = 2f;

        public Color GetColor(int note, float velocity)
        {
            Color baseColor = note < splitNote ? leftHandColor : rightHandColor;
            return Color.Lerp(baseColor, velocityHighlight, velocity * velocityInfluence);
        }
    }
}
