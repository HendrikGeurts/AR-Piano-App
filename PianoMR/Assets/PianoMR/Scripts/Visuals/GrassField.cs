using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace PianoMR
{
    /// <summary>
    /// A meadow of grass and weeds, built from baked placements (a "PMRG" file the environment's editor menu writes:
    /// where each plant stands on the ground, its kind, which way it faces, its size, lean and colour) into meshes when
    /// it's enabled, in the editor and in play, in square chunks so the camera skips the ones out of view.
    /// Drawn with PianoMR/Grass, which bends everything in the wind on <see cref="EnvironmentClock"/>.
    /// The plants are built in world space: keep this object at the origin, unrotated, unscaled (environments
    /// never move). Nothing it builds is saved with the scene.
    /// Kinds (<see cref="Kind"/>): a grass blade (its colour multiplies the shader's root-to-tip green); a seed grass (a
    /// thin stem with an airy head of drooping spikelets); a spike grass (a stem with a dense seed spike on top:
    /// foxtail, timothy, plantain); a rosette (broad leaves flat round the root: dandelion, plantain); a dock (a tall
    /// stalk with a long rusty seed head). Every kind but the blade carries its own colour (sRGB) for its head or leaves.
    /// Flowers (GrassField.Flowers.cs): cosmos, daisy, poppy, lupine, dandelion clock and small flower clusters, on a
    /// stem, their faces turned partly towards <see cref="faceTowards"/>.
    /// </summary>
    [ExecuteAlways]
    public partial class GrassField : MonoBehaviour
    {
        public enum Kind
        {
            Blade = 0, SeedGrass = 1, Spike = 2, Rosette = 3, Dock = 4,
            Cosmos = 5, Daisy = 6, Poppy = 7, Lupine = 8, Dandelion = 9, Cluster = 10,
        }

        [Tooltip("Plant placements (PMRG), written by the environment's Grass menu.")]
        public TextAsset data;
        public Material material;
        [Tooltip("Share of the plants to build (1 = all). Lower it to see how sparse is still fine.")]
        [Range(0f, 1f)] public float density = 1f;
        [Tooltip("Share of the plants on the Quest (player builds for Android): the PC renders take them all.")]
        [Range(0f, 1f)] public float questDensity = 0.3f;
        [Tooltip("Rows of two vertices up each blade, then the tip (3 = 7 vertices, 5 triangles a blade).")]
        [Range(1, 6)] public int levels = 3;
        [Tooltip("Chunk size in meters (each chunk is one mesh, culled on its own).")]
        public float chunkSize = 4f;
        [Tooltip("Flowers turn their faces partly towards this point (world space): where the player sits.")]
        public Vector3 faceTowards = new Vector3(0f, 1.2f, -0.4f);
        [Tooltip("How far flowers turn towards faceTowards (0 = straight up).")]
        [Range(0f, 1f)] public float faceBias = 0.5f;

        readonly List<GameObject> _chunks = new List<GameObject>();
        public int BladeCount { get; private set; }

        struct Plant { public Vector3 p; public float yaw, height, width, lean; public Color32 tint; public Kind kind; }

        void OnEnable() => Build();
        void OnDisable() => Clear();
        void Update() => EnvironmentClock.Push();

#if UNITY_EDITOR
        void OnValidate()
        {
            if (!isActiveAndEnabled) return;
            UnityEditor.EditorApplication.delayCall += () => { if (this != null && isActiveAndEnabled) Build(); };
        }
#endif

        public void Build()
        {
            Clear();
            EnvironmentClock.Push();
            if (data == null || material == null) return;
            var plants = Read(data.bytes);
            if (plants == null) return;
            float keep = density;
#if UNITY_ANDROID && !UNITY_EDITOR
            keep *= questDensity;
#endif
            var cells = new Dictionary<Vector2Int, List<int>>();
            for (int i = 0; i < plants.Length; i++)
            {
                if (keep < 1f && (i * 0.6180339f) % 1f >= keep) continue;   // an even, repeatable thinning
                var c = new Vector2Int(Mathf.FloorToInt(plants[i].p.x / chunkSize), Mathf.FloorToInt(plants[i].p.z / chunkSize));
                if (!cells.TryGetValue(c, out var list)) cells[c] = list = new List<int>();
                list.Add(i);
            }
            BladeCount = 0;
            foreach (var kv in cells)
            {
                var go = new GameObject($"Grass {kv.Key.x},{kv.Key.y}")
                {
                    hideFlags = HideFlags.DontSave | HideFlags.NotEditable | HideFlags.HideInHierarchy,
                    layer = gameObject.layer,
                };
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = BuildMesh(plants, kv.Value);
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = material;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = true;
                r.lightProbeUsage = LightProbeUsage.Off;        // the scene's ambient, like the open meadow it is
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                _chunks.Add(go);
                BladeCount += kv.Value.Count;
            }
        }

        void Clear()
        {
            foreach (var go in _chunks)
            {
                if (go == null) continue;
                var mf = go.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null) DestroyImmediate(mf.sharedMesh);
                DestroyImmediate(go);
            }
            _chunks.Clear();
            // chunks left from before a script reload (they aren't saved, but may still be there)
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var c = transform.GetChild(i).gameObject;
                if ((c.hideFlags & HideFlags.DontSave) != 0 && c.name.StartsWith("Grass ")) DestroyImmediate(c);
            }
        }

        static Plant[] Read(byte[] bytes)
        {
            using var r = new BinaryReader(new MemoryStream(bytes));
            int version = bytes.Length >= 12 && new string(r.ReadChars(4)) == "PMRG" ? r.ReadInt32() : 0;
            if (version != 1 && version != 2)
            {
                Debug.LogError("[GrassField] Not a grass placement file (PMRG v1 or v2).");
                return null;
            }
            int n = r.ReadInt32();
            var plants = new Plant[n];
            for (int i = 0; i < n; i++)
            {
                plants[i].p = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                plants[i].yaw = r.ReadSingle();
                plants[i].height = r.ReadSingle();
                plants[i].width = r.ReadSingle();
                plants[i].lean = r.ReadSingle();
                uint c = r.ReadUInt32();
                plants[i].tint = new Color32((byte)c, (byte)(c >> 8), (byte)(c >> 16), (byte)(c >> 24));
                plants[i].kind = version >= 2 ? (Kind)r.ReadInt32() : Kind.Blade;
            }
            return plants;
        }

        // ---- geometry ----
        // Every vertex: uv0 = (across -1..1, t = how far up the plant, for the wind), uv1 = (the plant's height for the
        // wind, 1 = the colour is the vertex's own (sRGB -> linear here) rather than the shader's green times it).

        class MeshData
        {
            public readonly List<Vector3> pos = new List<Vector3>(), nrm = new List<Vector3>();
            public readonly List<Color32> col = new List<Color32>();
            public readonly List<Vector2> uv0 = new List<Vector2>(), uv1 = new List<Vector2>();
            public readonly List<int> idx = new List<int>();
            public float maxH;

            public int V(Vector3 p, Vector3 n, Color32 c, float across, float t, float h, float own)
            {
                pos.Add(p); nrm.Add(n); col.Add(c); uv0.Add(new Vector2(across, t)); uv1.Add(new Vector2(h, own));
                return pos.Count - 1;
            }

            /// <summary>A ribbon through centre points: two vertices a row (one where the width is 0), t per row.</summary>
            public void Strip(Vector3[] centre, float[] width, float[] t, Vector3 across, Vector3 normal, Color32 c, float h, float own)
                => Strip(centre, width, t, across, normal, null, c, h, own);

            /// <summary>The same with a colour per row (null = c everywhere).</summary>
            public void Strip(Vector3[] centre, float[] width, float[] t, Vector3 across, Vector3 normal, Color32[] rowColour, Color32 c, float h, float own)
            {
                int prevA = -1, prevB = -1;
                for (int i = 0; i < centre.Length; i++)
                {
                    int a, b;
                    var ci = rowColour != null ? rowColour[i] : c;
                    if (width[i] <= 0f) a = b = V(centre[i], normal, ci, 0f, t[i], h, own);
                    else
                    {
                        var side = across * (0.5f * width[i]);
                        a = V(centre[i] - side, (normal - across * 0.35f).normalized, ci, -1f, t[i], h, own);
                        b = V(centre[i] + side, (normal + across * 0.35f).normalized, ci, 1f, t[i], h, own);
                    }
                    if (i > 0)
                    {
                        if (prevA != prevB)
                        {
                            idx.Add(prevA); idx.Add(a); idx.Add(prevB);                 // a single vertex closes the ribbon
                            if (a != b) { idx.Add(prevB); idx.Add(a); idx.Add(b); }
                        }
                        else if (a != b) { idx.Add(prevA); idx.Add(a); idx.Add(b); }
                    }
                    prevA = a; prevB = b;
                }
                maxH = Mathf.Max(maxH, h);
            }
        }

        static float Hash(int i, int k)
        {
            float x = Mathf.Sin(i * 12.9898f + k * 78.233f) * 43758.5453f;
            return x - Mathf.Floor(x);
        }

        static Color32 Linear(Color32 srgb)
        {
            var l = ((Color)srgb).linear;
            return new Color32((byte)(l.r * 255f + 0.5f), (byte)(l.g * 255f + 0.5f), (byte)(l.b * 255f + 0.5f), srgb.a);
        }

        Mesh BuildMesh(Plant[] plants, List<int> which)
        {
            var m = new MeshData();
            foreach (int i in which)
            {
                var pl = plants[i];
                int first = m.col.Count;
                switch (pl.kind)
                {
                    case Kind.Blade: Blade(m, pl, pl.width, pl.tint, 0f, 1f); break;
                    case Kind.SeedGrass: SeedGrass(m, pl, i); break;
                    case Kind.Spike: Spike(m, pl, i, 0.2f); break;
                    case Kind.Dock: Spike(m, pl, i, 0.45f); break;
                    case Kind.Rosette: Rosette(m, pl, i); break;
                    default: Flower(m, pl, i); break;
                }
                // colour.a is the plant's random number (its flutter's phase): the same on all of it, or its parts
                // flutter apart and the wind smears it
                for (int j = first; j < m.col.Count; j++) { var c = m.col[j]; c.a = pl.tint.a; m.col[j] = c; }
            }
            int count = m.pos.Count;
            var mesh = new Mesh { name = "Grass", hideFlags = HideFlags.DontSave };
            mesh.indexFormat = count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(m.pos);
            mesh.SetNormals(m.nrm);
            mesh.SetColors(m.col);
            mesh.SetUVs(0, m.uv0);
            mesh.SetUVs(1, m.uv1);
            mesh.SetTriangles(m.idx, 0, false);
            mesh.RecalculateBounds();
            var bounds = mesh.bounds;
            bounds.Expand(m.maxH * 1.5f);                               // room for the wind's bend
            mesh.bounds = bounds;
            mesh.UploadMeshData(true);
            return mesh;
        }

        static void Axes(Plant pl, out Vector3 across, out Vector3 face)
        {
            across = new Vector3(Mathf.Cos(pl.yaw), 0f, Mathf.Sin(pl.yaw));
            face = new Vector3(-across.z, 0f, across.x);
        }

        /// <summary>A point up a plant's curved stem: it rises, leaning out along its face more and more to the top.</summary>
        static Vector3 Up(Plant pl, Vector3 face, float t) => pl.p + Vector3.up * (pl.height * t) + face * (pl.lean * t * t * pl.height);

        /// <summary>A blade (or a stem, up to tTop): tapers to a point at the top.</summary>
        void Blade(MeshData m, Plant pl, float width, Color32 c, float own, float tTop, bool pointed = true)
        {
            Axes(pl, out var across, out var face);
            int rows = levels + 1;
            var centre = new Vector3[rows]; var w = new float[rows]; var t = new float[rows];
            for (int l = 0; l < rows; l++)
            {
                float u = l / (float)levels;
                t[l] = u * tTop;
                centre[l] = Up(pl, face, t[l]);
                w[l] = pointed ? width * Mathf.Pow(1f - u, 0.6f) : width * Mathf.Lerp(1f, 0.6f, u);
            }
            var n = (face - Vector3.up * (2f * pl.lean * tTop)).normalized;
            m.Strip(centre, w, t, across, n, c, pl.height, own);
        }

        static readonly Color32 StemTint = new Color32(235, 225, 175, 255);   // stems: the grass green, a little straw

        /// <summary>Seed grass: a thin stem with an airy head of small spikelets on drooping branches.</summary>
        void SeedGrass(MeshData m, Plant pl, int seed)
        {
            var stem = pl; stem.tint = new Color32(StemTint.r, StemTint.g, StemTint.b, pl.tint.a);
            Blade(m, stem, pl.width, stem.tint, 0f, 0.98f, pointed: false);
            Axes(pl, out _, out var face);
            var head = Linear(pl.tint);
            int branches = 7 + (int)(Hash(seed, 1) * 6f);
            float spike = 0.004f + 0.002f * Hash(seed, 2);
            for (int b = 0; b < branches; b++)
            {
                float tb = Mathf.Lerp(0.62f, 0.98f, (b + Hash(seed, 10 + b) * 0.8f) / branches);
                var start = Up(pl, face, tb);
                float a = pl.yaw + b * 2.4f + Hash(seed, 30 + b);               // spiralling round the stem
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float len = pl.height * Mathf.Lerp(0.06f, 0.14f, Hash(seed, 50 + b)) * (1.2f - 0.5f * (tb - 0.62f) / 0.36f);
                var centre = new[] { start, start + dir * (len * 0.5f) + Vector3.up * (len * 0.1f), start + dir * len - Vector3.up * (len * 0.35f) };
                var across = Vector3.Cross(Vector3.up, dir).normalized;
                m.Strip(centre, new[] { 0.0015f, spike, 0f }, new[] { tb, tb, tb }, across, Vector3.Cross(dir, across).normalized, head, pl.height, 1f);
            }
        }

        /// <summary>A stem with a dense spike on top (headFrac of the height): two crossed spindles.</summary>
        void Spike(MeshData m, Plant pl, int seed, float headFrac)
        {
            var stemTint = new Color32(StemTint.r, StemTint.g, StemTint.b, pl.tint.a);
            float t0 = 1f - headFrac;
            Blade(m, pl, Mathf.Min(pl.width * 0.35f, 0.003f), stemTint, 0f, t0, pointed: false);
            Axes(pl, out var across, out var face);
            var head = Linear(pl.tint);
            float[] us = { 0f, 0.15f, 0.55f, 0.85f, 1f };
            float[] ws = { 0.45f, 0.95f, 1f, 0.7f, 0f };
            var centre = new Vector3[us.Length]; var w = new float[us.Length]; var t = new float[us.Length];
            for (int i = 0; i < us.Length; i++)
            {
                t[i] = Mathf.Lerp(t0, 1f, us[i]);
                centre[i] = Up(pl, face, t[i]);
                w[i] = pl.width * ws[i] * (headFrac > 0.3f ? Mathf.Lerp(0.8f, 1.3f, Hash(seed, i)) : 1f);   // a dock's head is rough
            }
            m.Strip(centre, w, t, across, face, head, pl.height, 1f);
            m.Strip(centre, w, t, face, across, head, pl.height, 1f);
        }

        /// <summary>A rosette of broad leaves round the root (height = leaf length, width = leaf width, lean = rise).</summary>
        void Rosette(MeshData m, Plant pl, int seed)
        {
            var c = Linear(pl.tint);
            int leaves = 5 + (int)(Hash(seed, 1) * 5f);
            float[] us = { 0f, 0.3f, 0.7f, 1f };
            float[] ws = { 0.2f, 1f, 0.75f, 0f };
            for (int k = 0; k < leaves; k++)
            {
                float a = pl.yaw + k * (Mathf.PI * 2f / leaves) + (Hash(seed, 10 + k) - 0.5f) * 0.6f;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                var across = Vector3.Cross(Vector3.up, dir).normalized;
                float len = pl.height * Mathf.Lerp(0.7f, 1.15f, Hash(seed, 20 + k));
                float rise = pl.lean * Mathf.Lerp(0.6f, 1.3f, Hash(seed, 30 + k));
                var centre = new Vector3[us.Length]; var w = new float[us.Length]; var t = new float[us.Length];
                for (int i = 0; i < us.Length; i++)
                {
                    float u = us[i];
                    centre[i] = pl.p + Vector3.up * 0.012f + dir * (len * u) + Vector3.up * (len * rise * (u - 0.45f * u * u));
                    w[i] = pl.width * ws[i];
                    t[i] = 0.2f + 0.5f * u;                                         // the leaf tips flutter a little
                }
                m.Strip(centre, w, t, across, (Vector3.up - dir * rise).normalized, c, len, 1f);
            }
        }
    }
}
