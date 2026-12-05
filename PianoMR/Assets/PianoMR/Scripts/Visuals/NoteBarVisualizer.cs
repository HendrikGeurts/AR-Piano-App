using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PianoMR
{
    /// <summary>
    /// The core effect: when a key goes down, a flat (2D) rectangle appears just behind that key,
    /// lying parallel to the floor, and grows away from the player for as long as the key is held.
    /// On release the whole rectangle keeps sliding away into the distance. Bars live in a child
    /// "NoteBars" transform behind the keys, so SongTheme.streamHeight and slopeAngle move and
    /// tilt the whole stream. The corners are rounded by the PianoMR/NoteBar shader
    /// (SongTheme.cornerRadius), which keeps the radius the same however long a bar grows.
    /// A theme can add a halo (SongTheme.barGlowMaterial, e.g. PianoMR/NoteBarGlow), drawn on the
    /// mesh's second submesh: a ring around the bar's outline. And fake light on the floor
    /// (SongTheme.lightPoolMaterial, e.g. PianoMR/NoteBarLightPool): each bar has a child lying on the
    /// floor that draws a widened copy of the bar there. Or light on what stands below the bars
    /// (SongTheme.barLightMapMaterial, e.g. PianoMR/NoteBarLightMap): a top-down map of the bars' light
    /// (NoteBarLightMap), redrawn every frame, that shaders like PianoMR/Grass read.
    /// </summary>
    public class NoteBarVisualizer : MonoBehaviour
    {
        [SerializeField] MidiInput midi;
        [SerializeField] PianoKeyboard keyboard;
        [SerializeField] SongTheme theme;
        [Tooltip("Used when the theme has no bar material.")]
        [SerializeField] Material defaultBarMaterial;
        [Tooltip("Gap between the back edge of the keys and the bars (meters).")]
        [SerializeField] float behindKeysOffset = 0.004f;
        [Tooltip("Black-key bars sit this much higher than white-key bars (meters), so neighbouring bars that " +
                 "overlap (a white and a black key a half step apart) don't flicker into one another.")]
        [SerializeField] float blackBarLift = 0.004f;

        public SongTheme Theme
        {
            get => theme;
            set => theme = value;
        }

        /// <summary>Hides the bars, their particles and press effects (room view); they keep running unseen.</summary>
        public bool Hidden
        {
            get => _hidden;
            set
            {
                _hidden = value;
                if (_container != null) _container.gameObject.SetActive(!value);
            }
        }
        bool _hidden;

        class Bar
        {
            public Transform transform;
            public MeshRenderer renderer;
            public MeshFilter filter;
            public MeshRenderer lightPool;
            public int note;
            public Color color;
            public float near, far; // distances from the back edge of the keys
            public bool held;
        }

        readonly List<Bar> _active = new List<Bar>();
        readonly Stack<Bar> _pool = new Stack<Bar>();
        readonly Bar[] _heldBars = new Bar[128];
        Transform _container;
        Mesh _mesh, _poolMesh, _overlayMesh;
        MaterialPropertyBlock _props, _mapProps;
        bool _mapOn;
        bool _warnedNoTheme;
        Material _checkedMaterial;
        readonly Material[] _oneMaterial = new Material[1];
        readonly Material[] _twoMaterials = new Material[2];
        readonly Material[] _threeMaterials = new Material[3];
        NoteParticles _particles, _particlesSource;

        static readonly int CornerRadiusId = Shader.PropertyToID("_CornerRadius");
        static readonly int StreamWorldToLocalId = Shader.PropertyToID("_NoteBarStreamWorldToLocal");
        // Light pools sit this far above the floor, so they never sink into it.
        const float LightPoolLift = 0.003f;
        const int CornerSegments = 6;

        void Awake()
        {
            if (midi == null) midi = FindAnyObjectByType<MidiInput>();
            if (keyboard == null) keyboard = GetComponentInParent<PianoKeyboard>();
            _mesh = BuildRoundedBar(false);
            _poolMesh = BuildRoundedBar(true);
            _props = new MaterialPropertyBlock();
            _mapProps = new MaterialPropertyBlock();
            _container = new GameObject("NoteBars").transform;
            _container.SetParent(keyboard.transform, false);
        }

        void OnEnable()
        {
            midi.NoteOn += HandleNoteOn;
            midi.NoteOff += HandleNoteOff;
        }

        void OnDisable()
        {
            midi.NoteOn -= HandleNoteOn;
            midi.NoteOff -= HandleNoteOff;
            if (_particles != null) _particles.ReleaseAll();
        }

        void HandleNoteOn(int note, float velocity)
        {
            if (theme == null)
            {
                if (!_warnedNoTheme) Debug.LogWarning("[NoteBarVisualizer] Notes arrive but no SongTheme is set, so no bars are drawn.", this);
                _warnedNoTheme = true;
                return;
            }
            if (!keyboard.Contains(note)) return;
            if (_heldBars[note] != null) _heldBars[note].held = false;

            Bar bar = _pool.Count > 0 ? _pool.Pop() : CreateBar();
            bar.note = note;
            bar.near = 0f;
            bar.far = theme.initialLength;
            bar.held = true;
            Material body = theme.barMaterial != null ? theme.barMaterial : defaultBarMaterial;
            if (theme.barOverlayMaterial != null && theme.barGlowMaterial != null)
            {
                // see-through bars: the body only marks the stencil, the overlay draws the glass after the world
                if (_overlayMesh == null) _overlayMesh = BuildRoundedBar(false, true);
                bar.filter.sharedMesh = _overlayMesh;
                _threeMaterials[0] = body;
                _threeMaterials[1] = theme.barGlowMaterial;
                _threeMaterials[2] = theme.barOverlayMaterial;
                bar.renderer.sharedMaterials = _threeMaterials;
            }
            else if (theme.barGlowMaterial != null)
            {
                bar.filter.sharedMesh = _mesh;
                _twoMaterials[0] = body;
                _twoMaterials[1] = theme.barGlowMaterial;
                bar.renderer.sharedMaterials = _twoMaterials;
            }
            else
            {
                bar.filter.sharedMesh = _mesh;
                _oneMaterial[0] = body;
                bar.renderer.sharedMaterials = _oneMaterial;
            }
            CheckShape(body);
            _props.Clear();
            bar.color = theme.GetColor(note, velocity);
            _props.SetColor(theme.colorProperty, bar.color);
            _props.SetFloat(CornerRadiusId, theme.cornerRadius);
            bar.renderer.SetPropertyBlock(_props);
            bool pool = theme.lightPoolMaterial != null;
            bar.lightPool.gameObject.SetActive(pool);
            if (pool)
            {
                bar.lightPool.sharedMaterial = theme.lightPoolMaterial;
                bar.lightPool.SetPropertyBlock(_props);
                bar.lightPool.transform.localPosition =
                    new Vector3(0f, theme.lightPoolFloorHeight - theme.streamHeight + LightPoolLift - BarLift(note), 0f);
            }
            bar.transform.gameObject.SetActive(true);
            Place(bar);

            _heldBars[note] = bar;
            _active.Add(bar);

            UpdateParticlesInstance();
            if (_particles != null)
                _particles.NoteOn(note, new Vector3(keyboard.KeyCenterX(note), BarLift(note), 0f), keyboard.KeyWidth(note), velocity);

            if (theme.pressEffectPrefab != null && !_hidden)
            {
                var fx = Instantiate(theme.pressEffectPrefab, bar.transform.position, _container.rotation);
                Destroy(fx, theme.pressEffectLifetime);
            }
        }

        /// <summary>
        /// Every bar shader must include NoteBarShape.hlsl (which needs _CornerRadius). Without it
        /// the bars still draw, but as plain rectangles, so say why once per material.
        /// </summary>
        void CheckShape(Material material)
        {
            if (material == null || material == _checkedMaterial) return;
            _checkedMaterial = material;
            if (!material.HasProperty(CornerRadiusId))
                Debug.LogWarning($"[NoteBarVisualizer] Bar material '{material.name}' uses shader '{material.shader.name}', " +
                                 "which doesn't include NoteBarShape.hlsl, so its bars have square corners. " +
                                 "Start bar shaders from a copy of NoteBar.shader.", this);
        }

        /// <summary>One instance of the theme's NoteParticles prefab, under the bar stream; replaced when the theme changes.</summary>
        void UpdateParticlesInstance()
        {
            if (_particlesSource == theme.noteParticles) return;
            if (_particles != null) Destroy(_particles.gameObject);
            _particles = null;
            _particlesSource = theme.noteParticles;
            if (_particlesSource != null) _particles = Instantiate(_particlesSource, _container, false);
        }

        void HandleNoteOff(int note)
        {
            if (_particles != null) _particles.NoteOff(note);
            if (_heldBars[note] == null) return;
            _heldBars[note].held = false;
            _heldBars[note] = null;
        }

        void Update()
        {
            if (theme == null) return;

            _container.localPosition = new Vector3(0f, theme.streamHeight, keyboard.whiteKeyLength + behindKeysOffset);
            _container.localRotation = Quaternion.Euler(theme.slopeAngle, 0f, 0f);
            Shader.SetGlobalMatrix(StreamWorldToLocalId, _container.worldToLocalMatrix);

            float step = theme.speed * Time.deltaTime;
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                Bar bar = _active[i];
                bar.far += step;
                if (!bar.held) bar.near += step;

                if (bar.near > theme.maxDistance)
                {
                    Recycle(bar, i);
                    continue;
                }
                Place(bar);
            }
        }

        /// <summary>The bars' light map (SongTheme.barLightMapMaterial), after the bars have moved.</summary>
        void LateUpdate()
        {
            bool map = theme != null && theme.barLightMapMaterial != null && !_hidden;
            if (!map)
            {
                if (_mapOn) NoteBarLightMap.Off();
                _mapOn = false;
                return;
            }
            NoteBarLightMap.Begin(_container, keyboard.TotalWidth, theme.barLightMapLength);
            foreach (Bar bar in _active)
            {
                if (bar.near > theme.barLightMapLength) continue;
                _mapProps.SetColor(theme.colorProperty, bar.color);
                _mapProps.SetFloat(CornerRadiusId, theme.cornerRadius);
                NoteBarLightMap.Draw(_poolMesh, bar.transform.localToWorldMatrix, theme.barLightMapMaterial, _mapProps);
            }
            NoteBarLightMap.End();
            _mapOn = true;
        }

        void OnDestroy()
        {
            if (_mapOn) NoteBarLightMap.Off();
        }

        void Place(Bar bar)
        {
            bar.transform.localPosition = new Vector3(keyboard.KeyCenterX(bar.note), BarLift(bar.note), bar.near);
            bar.transform.localScale = new Vector3(
                keyboard.KeyWidth(bar.note) * theme.barWidthScale,
                1f,
                Mathf.Max(0.001f, bar.far - bar.near));
        }

        /// <summary>Height of a note's bar above the stream: black-key bars lie just above white-key ones.</summary>
        float BarLift(int note) => KeyboardLayout.IsBlack(note) ? blackBarLift : 0f;

        void Recycle(Bar bar, int index)
        {
            if (_heldBars[bar.note] == bar) _heldBars[bar.note] = null;
            bar.transform.gameObject.SetActive(false);
            _active.RemoveAt(index);
            _pool.Push(bar);
        }

        Bar CreateBar()
        {
            var go = new GameObject("NoteBar");
            go.transform.SetParent(_container, false);
            go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;

            var poolGo = new GameObject("LightPool");
            poolGo.transform.SetParent(go.transform, false);
            poolGo.AddComponent<MeshFilter>().sharedMesh = _poolMesh;
            var pool = poolGo.AddComponent<MeshRenderer>();
            pool.shadowCastingMode = ShadowCastingMode.Off;
            pool.receiveShadows = false;
            poolGo.SetActive(false);
            return new Bar { transform = go.transform, renderer = r, filter = go.GetComponent<MeshFilter>(), lightPool = pool };
        }

        /// <summary>
        /// Flat unit rectangle in the XZ plane, x from -0.5 to 0.5 and z from 0 to 1, so scaling Z
        /// stretches it away from the keys. Both faces are built so it shows from above and below.
        ///
        /// The outline has a quarter circle of vertices at every corner, all sitting on that corner
        /// in the mesh itself (so any other shader just draws a plain rectangle). The NoteBar shader
        /// moves them onto the rounded outline using the bar's real size: uv1 holds where a vertex
        /// is anchored (x: -1 left, 1 right, 0 middle; y: 0 near end, 1 far end, 0.5 middle) and
        /// uv2 the direction from the corner circle's centre.
        ///
        /// Submesh 1 is the halo ring: the top outline once more, and a third copy of it with uv3.x = 1,
        /// which a glow shader pushes out by its halo width (GetNoteBarVertexPadded). Renderers with
        /// only one material never draw it.
        ///
        /// With lightPool, one submesh instead: the top face and the ring together (a light pool shader
        /// pushes the ring out far and lights the whole area).
        ///
        /// With overlay, a third submesh: the top face once more, for SongTheme.barOverlayMaterial (a
        /// see-through bar drawn after the world; the first material then only marks the stencil).
        /// </summary>
        public static Mesh BuildRoundedBar(bool lightPool, bool overlay = false)
        {
            var positions = new List<Vector3>();
            var anchors = new List<Vector2>();
            var dirs = new List<Vector2>();

            // Centre of the fan.
            positions.Add(new Vector3(0f, 0f, 0.5f));
            anchors.Add(new Vector2(0f, 0.5f));
            dirs.Add(Vector2.zero);

            // Outline, going round counter-clockwise seen from above (x right, z away):
            // near-right, far-right, far-left, near-left.
            var corners = new[]
            {
                (side: 1f, end: 0f, from: -90f),
                (side: 1f, end: 1f, from: 0f),
                (side: -1f, end: 1f, from: 90f),
                (side: -1f, end: 0f, from: 180f),
            };
            foreach (var c in corners)
            {
                for (int i = 0; i <= CornerSegments; i++)
                {
                    float a = (c.from + 90f * i / CornerSegments) * Mathf.Deg2Rad;
                    positions.Add(new Vector3(c.side * 0.5f, 0f, c.end));
                    anchors.Add(new Vector2(c.side, c.end));
                    dirs.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)));
                }
            }
            int outline = positions.Count - 1;

            // Second copy for the bottom face.
            int count = positions.Count;
            var normals = new List<Vector3>();
            for (int i = 0; i < count; i++) normals.Add(Vector3.up);
            for (int i = 0; i < count; i++)
            {
                positions.Add(positions[i]);
                anchors.Add(anchors[i]);
                dirs.Add(dirs[i]);
                normals.Add(Vector3.down);
            }

            // Third copy of the outline: the halo ring's outer edge.
            int ring = positions.Count;
            for (int i = 1; i <= outline; i++)
            {
                positions.Add(positions[i]);
                anchors.Add(anchors[i]);
                dirs.Add(dirs[i]);
                normals.Add(Vector3.up);
            }
            var ringFlags = new List<Vector2>();
            for (int i = 0; i < positions.Count; i++) ringFlags.Add(new Vector2(i >= ring ? 1f : 0f, 0f));

            // UV0 is the plain rectangle mapping; the NoteBar shader recomputes it from the real shape.
            var uvs = new List<Vector2>();
            foreach (var p in positions) uvs.Add(new Vector2(p.x + 0.5f, p.z));

            var tris = new List<int>();
            var topTris = new List<int>();
            for (int i = 0; i < outline; i++)
            {
                int a = 1 + i, b = 1 + (i + 1) % outline;
                // Top face, seen from above, clockwise for Unity: centre, next, current.
                tris.Add(0); tris.Add(b); tris.Add(a);
                topTris.Add(0); topTris.Add(b); topTris.Add(a);
                if (lightPool) continue;
                // Bottom face, reversed.
                tris.Add(count); tris.Add(count + a); tris.Add(count + b);
            }

            var ringTris = new List<int>();
            for (int i = 0; i < outline; i++)
            {
                int a = 1 + i, b = 1 + (i + 1) % outline;
                int outerA = ring + i, outerB = ring + (i + 1) % outline;
                ringTris.Add(a); ringTris.Add(outerB); ringTris.Add(b);
                ringTris.Add(a); ringTris.Add(outerA); ringTris.Add(outerB);
            }

            if (lightPool)
            {
                tris.AddRange(ringTris);
                ringTris.Clear();
            }

            overlay &= !lightPool;
            var mesh = new Mesh { name = lightPool ? "NoteBarLightPool" : overlay ? "NoteBarRoundedOverlay" : "NoteBarRounded" };
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetUVs(1, anchors);
            mesh.SetUVs(2, dirs);
            mesh.SetUVs(3, ringFlags);
            mesh.subMeshCount = lightPool ? 1 : overlay ? 3 : 2;
            mesh.SetTriangles(tris, 0);
            if (overlay) mesh.SetTriangles(topTris, 2);
            if (!lightPool) mesh.SetTriangles(ringTris, 1);
            // The shader moves vertices out to the real outline and the halo past the unit rectangle
            // (most on short or narrow bars), so give culling room around it. A light pool spreads
            // tens of bar widths around a narrow, short bar.
            float room = lightPool ? 80f : 3f;
            mesh.bounds = new Bounds(new Vector3(0f, 0f, 0.5f), new Vector3(room, 0.02f, room));
            return mesh;
        }
    }
}
