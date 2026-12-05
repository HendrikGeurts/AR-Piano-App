using UnityEngine;
using UnityEngine.Serialization;

namespace PianoMR
{
    /// <summary>
    /// Everything that changes from one song/video to the next: which environment scene to load
    /// and how the note bars look. Make one per upload (right-click > Create > PianoMR > Song Theme).
    /// </summary>
    [CreateAssetMenu(menuName = "PianoMR/Song Theme", fileName = "Theme_NewSong")]
    public class SongTheme : ScriptableObject
    {
        [Header("Scene Selection")]
        [Tooltip("Name shown in the Scene Selection list. Empty = the asset name without \"Theme_\".")]
        public string displayName;

        [Header("Environment")]
        [Tooltip("Scene with the world and the piano frame. It must contain an EnvironmentRoot and be in Build Settings.")]
        public string environmentScene = "Env_Template";

        [Header("Note bar look")]
        [Tooltip("Leave empty to use the default material. For a song's own look, use a copy of the PianoMR/NoteBar " +
                 "shader: it includes NoteBarShape.hlsl (the rounded bar shape) and the stencil that keeps bars " +
                 "visible over the passthrough box around the keys.")]
        public Material barMaterial;
        [Tooltip("Optional halo drawn around every bar, as a second material on the bar mesh's halo ring " +
                 "(e.g. the PianoMR/NoteBarGlow shader). Empty = no halo.")]
        public Material barGlowMaterial;
        [Tooltip("Optional see-through bar (glass), drawn on the bar's shape after the world (e.g. PianoMR/NoteBarGlass). " +
                 "Needs a halo material. The bar material then only marks the bars for the passthrough cutout " +
                 "(e.g. PianoMR/NoteBarStencil), so the cutout never hides them.")]
        public Material barOverlayMaterial;
        [Tooltip("Colour property of the bar shader (_BaseColor for URP shaders).")]
        public string colorProperty = "_BaseColor";
        [Tooltip("The one colour every bar has (no left/right hand split).")]
        [FormerlySerializedAs("rightHandColor")] public Color barColor = new Color(0.25f, 0.85f, 1f);
        [Tooltip("Harder key strikes blend the bar towards this colour.")]
        public Color velocityHighlight = Color.white;
        [Range(0f, 1f)] public float velocityInfluence = 0.3f;
        [Tooltip("Radius of the bars' rounded corners (meters). 0 = square corners; large values give round " +
                 "ends (capped at half the bar width). Needs the PianoMR/NoteBar shader.")]
        [Range(0f, 0.015f)] public float cornerRadius = 0.004f;

        [Tooltip("Optional fake light the bars cast on the floor below them (e.g. the PianoMR/NoteBarLightPool " +
                 "shader, which also sets where the floor is lit). Empty = none.")]
        public Material lightPoolMaterial;
        [Tooltip("Height of the environment's floor in keyboard space (meters, below the key tops = negative).")]
        public float lightPoolFloorHeight = -0.74f;
        [Tooltip("Optional light the bars throw on things below them whose shader reads it (PianoMR/Grass: a meadow's " +
                 "grass and flowers): a small top-down map of the bars' light (NoteBarLightMap), drawn every frame with " +
                 "this material (e.g. PianoMR/NoteBarLightMap).")]
        public Material barLightMapMaterial;
        [Tooltip("How far ahead of the keys the bar light map reaches (meters).")]
        public float barLightMapLength = 12f;

        [Header("Note bar motion (meters, meters per second)")]
        [Tooltip("How fast the flat bars slide away from the keys.")]
        [FormerlySerializedAs("riseSpeed")] public float speed = 0.25f;
        [Tooltip("Length of the small rectangle that appears the moment a key goes down.")]
        public float initialLength = 0.01f;
        [Tooltip("Bars are recycled once their near end is this far behind the keys.")]
        [FormerlySerializedAs("maxHeight")] public float maxDistance = 2.5f;
        [Range(0.2f, 1f)] public float barWidthScale = 0.85f;
        [Tooltip("Height of the flat bar stream above the key tops. 0 = level with the keys. Keep the virtual " +
                 "frame behind the keys below this, or the bars slide into it.")]
        public float streamHeight = 0f;
        [Tooltip("Slope of the bar stream, in degrees. 0 = flat, parallel to the floor; positive = dipping down into the distance; negative = climbing.")]
        [Range(-80f, 80f)] public float slopeAngle = 0f;

        [Header("Optional extras")]
        [Tooltip("Particles for every note (a NoteParticles prefab): a flash where the bar starts when a key goes " +
                 "down, and a column rising from there while it's held. Empty = none.")]
        public NoteParticles noteParticles;
        [Tooltip("Spawned where a bar starts, e.g. a particle burst. Destroyed after its lifetime.")]
        public GameObject pressEffectPrefab;
        public float pressEffectLifetime = 2f;

        public string DisplayName => !string.IsNullOrEmpty(displayName) ? displayName
            : name.StartsWith("Theme_") ? name.Substring("Theme_".Length) : name;

        public Color GetColor(int note, float velocity)
        {
            return Color.Lerp(barColor, velocityHighlight, velocity * velocityInfluence);
        }
    }
}
