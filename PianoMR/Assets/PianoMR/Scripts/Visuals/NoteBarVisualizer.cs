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

        public SongTheme Theme
        {
            get => theme;
            set => theme = value;
        }

        class Bar
        {
            public Transform transform;
            public MeshRenderer renderer;
            public int note;
            public float near, far; // distances from the back edge of the keys
            public bool held;
        }

        readonly List<Bar> _active = new List<Bar>();
        readonly Stack<Bar> _pool = new Stack<Bar>();
        readonly Bar[] _heldBars = new Bar[128];
        Transform _container;
        Mesh _mesh;
        MaterialPropertyBlock _props;
        bool _warnedNoTheme;
        Material _checkedMaterial;

        static readonly int CornerRadiusId = Shader.PropertyToID("_CornerRadius");
        const int CornerSegments = 6;

        void Awake()
        {
            if (midi == null) midi = FindAnyObjectByType<MidiInput>();
            if (keyboard == null) keyboard = GetComponentInParent<PianoKeyboard>();
            _mesh = BuildRoundedBar();
            _props = new MaterialPropertyBlock();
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
            bar.renderer.sharedMaterial = theme.barMaterial != null ? theme.barMaterial : defaultBarMaterial;
            CheckShape(bar.renderer.sharedMaterial);
            _props.Clear();
            _props.SetColor(theme.colorProperty, theme.GetColor(note, velocity));
            _props.SetFloat(CornerRadiusId, theme.cornerRadius);
            bar.renderer.SetPropertyBlock(_props);
            bar.transform.gameObject.SetActive(true);
            Place(bar);

            _heldBars[note] = bar;
            _active.Add(bar);

            if (theme.pressEffectPrefab != null)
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

        void HandleNoteOff(int note)
        {
            if (_heldBars[note] == null) return;
            _heldBars[note].held = false;
            _heldBars[note] = null;
        }

        void Update()
        {
            if (theme == null) return;

            _container.localPosition = new Vector3(0f, theme.streamHeight, keyboard.whiteKeyLength + behindKeysOffset);
            _container.localRotation = Quaternion.Euler(theme.slopeAngle, 0f, 0f);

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

        void Place(Bar bar)
        {
            bar.transform.localPosition = new Vector3(keyboard.KeyCenterX(bar.note), 0f, bar.near);
            bar.transform.localScale = new Vector3(
                keyboard.KeyWidth(bar.note) * theme.barWidthScale,
                1f,
                Mathf.Max(0.001f, bar.far - bar.near));
        }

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
            return new Bar { transform = go.transform, renderer = r };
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
        /// </summary>
        static Mesh BuildRoundedBar()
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

            // UV0 is the plain rectangle mapping; the NoteBar shader recomputes it from the real shape.
            var uvs = new List<Vector2>();
            foreach (var p in positions) uvs.Add(new Vector2(p.x + 0.5f, p.z));

            var tris = new List<int>();
            for (int i = 0; i < outline; i++)
            {
                int a = 1 + i, b = 1 + (i + 1) % outline;
                // Top face, seen from above, clockwise for Unity: centre, next, current.
                tris.Add(0); tris.Add(b); tris.Add(a);
                // Bottom face, reversed.
                tris.Add(count); tris.Add(count + a); tris.Add(count + b);
            }

            var mesh = new Mesh { name = "NoteBarRounded" };
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetUVs(1, anchors);
            mesh.SetUVs(2, dirs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
