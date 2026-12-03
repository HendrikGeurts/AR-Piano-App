using UnityEngine;

namespace PianoMR
{
    /// <summary>
    /// Lights a thin see-through layer (snow painted over a floor or wall) with the baked light of the surface it lies
    /// on. Such a layer can't be baked itself: lying millimetres above the surface it would shadow the surface's own
    /// lightmap. So it stays out of the bake and borrows the surface's lightmap instead; its mesh's second UV set must
    /// map onto the surface's lightmap UVs (the environment's lighting setup menu makes that mesh).
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(Renderer))]
    public class SharedLightmap : MonoBehaviour
    {
        [Tooltip("The baked surface this layer lies on. Keep it out of static batching (that rewrites its lightmap UVs).")]
        public Renderer surface;

        void OnEnable()
        {
            Apply();
#if UNITY_EDITOR
            UnityEditor.Lightmapping.lightingDataUpdated -= Apply;
            UnityEditor.Lightmapping.lightingDataUpdated += Apply;
#endif
        }

        void OnDisable()
        {
#if UNITY_EDITOR
            UnityEditor.Lightmapping.lightingDataUpdated -= Apply;
#endif
        }

        void Start() => Apply();

        public void Apply()
        {
            if (this == null || surface == null) return;
            int index = surface.lightmapIndex;
            if (index < 0 || index >= 0xFFFE) return; // the surface isn't lightmapped (yet)
            var r = GetComponent<Renderer>();
            r.lightmapIndex = index;
            r.lightmapScaleOffset = surface.lightmapScaleOffset;
        }
    }
}
