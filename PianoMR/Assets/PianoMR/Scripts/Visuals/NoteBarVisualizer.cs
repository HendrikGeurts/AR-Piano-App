using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PianoMR
{
    /// <summary>
    /// The core effect: when a key goes down, a small bar appears at the back end of that key and
    /// grows upwards for as long as the key is held. On release the whole bar keeps rising and
    /// floats away. Bars live in a child "NoteBars" transform at the back edge of the keys, so
    /// tilting that transform (SongTheme.tiltAngle) tilts the whole stream.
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
            public float bottom, top;
            public bool held;
        }

        readonly List<Bar> _active = new List<Bar>();
        readonly Stack<Bar> _pool = new Stack<Bar>();
        readonly Bar[] _heldBars = new Bar[128];
        Transform _container;
        Mesh _mesh;
        MaterialPropertyBlock _props;

        void Awake()
        {
            if (midi == null) midi = FindAnyObjectByType<MidiInput>();
            if (keyboard == null) keyboard = GetComponentInParent<PianoKeyboard>();
            _mesh = BuildBottomPivotCube();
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
            if (theme == null || !keyboard.Contains(note)) return;
            if (_heldBars[note] != null) _heldBars[note].held = false;

            Bar bar = _pool.Count > 0 ? _pool.Pop() : CreateBar();
            bar.note = note;
            bar.bottom = 0f;
            bar.top = theme.initialLength;
            bar.held = true;
            bar.renderer.sharedMaterial = theme.barMaterial != null ? theme.barMaterial : defaultBarMaterial;
            _props.Clear();
            _props.SetColor(theme.colorProperty, theme.GetColor(note, velocity));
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

        void HandleNoteOff(int note)
        {
            if (_heldBars[note] == null) return;
            _heldBars[note].held = false;
            _heldBars[note] = null;
        }

        void Update()
        {
            if (theme == null) return;

            _container.localPosition = new Vector3(0f, 0f, keyboard.whiteKeyLength + behindKeysOffset + theme.barDepth * 0.5f);
            _container.localRotation = Quaternion.Euler(-theme.tiltAngle, 0f, 0f);

            float step = theme.riseSpeed * Time.deltaTime;
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                Bar bar = _active[i];
                bar.top += step;
                if (!bar.held) bar.bottom += step;

                if (bar.bottom > theme.maxHeight)
                {
                    Recycle(bar, i);
                    continue;
                }
                Place(bar);
            }
        }

        void Place(Bar bar)
        {
            bar.transform.localPosition = new Vector3(keyboard.KeyCenterX(bar.note), bar.bottom, 0f);
            bar.transform.localScale = new Vector3(
                keyboard.KeyWidth(bar.note) * theme.barWidthScale,
                Mathf.Max(0.001f, bar.top - bar.bottom),
                theme.barDepth);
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

        /// <summary>Unit cube from y = 0 to 1, so scaling Y grows it upwards from its base.</summary>
        static Mesh BuildBottomPivotCube()
        {
            var mesh = new Mesh { name = "NoteBarCube" };
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var t = new List<int>();
            void Face(Vector3 normal, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                for (int k = 0; k < 4; k++) n.Add(normal);
                t.Add(i); t.Add(i + 1); t.Add(i + 2);
                t.Add(i); t.Add(i + 2); t.Add(i + 3);
            }
            float h = 0.5f;
            Face(Vector3.back, new Vector3(-h, 0, -h), new Vector3(-h, 1, -h), new Vector3(h, 1, -h), new Vector3(h, 0, -h));
            Face(Vector3.forward, new Vector3(h, 0, h), new Vector3(h, 1, h), new Vector3(-h, 1, h), new Vector3(-h, 0, h));
            Face(Vector3.left, new Vector3(-h, 0, h), new Vector3(-h, 1, h), new Vector3(-h, 1, -h), new Vector3(-h, 0, -h));
            Face(Vector3.right, new Vector3(h, 0, -h), new Vector3(h, 1, -h), new Vector3(h, 1, h), new Vector3(h, 0, h));
            Face(Vector3.up, new Vector3(-h, 1, -h), new Vector3(-h, 1, h), new Vector3(h, 1, h), new Vector3(h, 1, -h));
            Face(Vector3.down, new Vector3(-h, 0, h), new Vector3(-h, 0, -h), new Vector3(h, 0, -h), new Vector3(h, 0, h));
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
