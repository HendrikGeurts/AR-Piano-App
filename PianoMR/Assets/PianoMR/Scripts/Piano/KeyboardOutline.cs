using System.Collections.Generic;
using UnityEngine;

namespace PianoMR
{
    /// <summary>
    /// Draws thin outlines of every key on the <see cref="PianoKeyboard"/>, so you can see over
    /// passthrough whether the virtual keys sit on the real ones. Played keys light up, and one
    /// key can be marked as the target ("press this one next"). Put it on a child of the keyboard.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class KeyboardOutline : MonoBehaviour
    {
        public enum HighlightShape
        {
            /// <summary>A smaller patch near the front of each key (calibration).</summary>
            Compact,
            /// <summary>The key's whole visible top: white keys in front of the black keys, black keys whole (alignment check).</summary>
            KeyShape,
        }

        [SerializeField] PianoKeyboard keyboard;
        [SerializeField] MidiInput midi;
        [SerializeField] Material highlightMaterial;
        [SerializeField] Material targetMaterial;
        [Tooltip("Line width (meters).")]
        [SerializeField] float lineWidth = 0.0012f;
        [Tooltip("How long a key stays lit after you let go (seconds).")]
        [SerializeField] float highlightHold = 0.3f;
        [SerializeField] HighlightShape highlightShape = HighlightShape.Compact;
        [Tooltip("Gap kept free around each lit key, so you can see the real key's edges next to it (meters).")]
        [SerializeField] float highlightInset = 0.0015f;
        [SerializeField] bool lightPlayedKeys = true;

        Mesh _mesh;
        readonly Dictionary<int, Renderer> _keys = new Dictionary<int, Renderer>();
        readonly Dictionary<int, float> _litUntil = new Dictionary<int, float>();
        int _target = -1;
        bool _visible = true;
        bool _outlinesVisible = true;

        /// <summary>Shows or hides everything: outlines and lit keys.</summary>
        public bool Visible
        {
            get => _visible;
            set
            {
                _visible = value;
                GetComponent<MeshRenderer>().enabled = value && _outlinesVisible;
                RefreshHighlights();
            }
        }

        /// <summary>Shows or hides only the outlines; lit keys still show.</summary>
        public bool OutlinesVisible
        {
            get => _outlinesVisible;
            set
            {
                _outlinesVisible = value;
                GetComponent<MeshRenderer>().enabled = _visible && value;
            }
        }

        /// <summary>Whether played keys light up. The target key shows either way.</summary>
        public bool LightPlayedKeys
        {
            get => lightPlayedKeys;
            set { lightPlayedKeys = value; RefreshHighlights(); }
        }

        /// <summary>Marks one key as the next to press; -1 clears it.</summary>
        public int TargetNote
        {
            get => _target;
            set { _target = value; RefreshHighlights(); }
        }

        void Awake()
        {
            if (keyboard == null) keyboard = GetComponentInParent<PianoKeyboard>();
            if (midi == null) midi = FindAnyObjectByType<MidiInput>();
            _mesh = new Mesh { name = "Key Outlines" };
            GetComponent<MeshFilter>().sharedMesh = _mesh;
        }

        void OnEnable()
        {
            keyboard.Changed += Rebuild;
            if (midi != null)
            {
                midi.NoteOn += OnNoteOn;
                midi.NoteOff += OnNoteOff;
            }
            Rebuild();
        }

        void OnDisable()
        {
            keyboard.Changed -= Rebuild;
            if (midi != null)
            {
                midi.NoteOn -= OnNoteOn;
                midi.NoteOff -= OnNoteOff;
            }
        }

        void OnNoteOn(int note, float velocity)
        {
            _litUntil[note] = float.MaxValue;
            RefreshHighlights();
        }

        void OnNoteOff(int note)
        {
            _litUntil[note] = Time.time + highlightHold;
        }

        void Update()
        {
            if (_litUntil.Count == 0) return;
            List<int> done = null;
            foreach (var kv in _litUntil)
                if (Time.time > kv.Value) (done ??= new List<int>()).Add(kv.Key);
            if (done == null) return;
            foreach (int note in done) _litUntil.Remove(note);
            RefreshHighlights();
        }

        void RefreshHighlights()
        {
            foreach (var kv in _keys)
            {
                bool lit = lightPlayedKeys && _litUntil.ContainsKey(kv.Key);
                bool target = kv.Key == _target;
                kv.Value.enabled = _visible && (lit || target);
                kv.Value.sharedMaterial = lit || targetMaterial == null ? highlightMaterial : targetMaterial;
            }
        }

        // ------------------------------------------------------------------ geometry

        void Rebuild()
        {
            if (keyboard == null || _mesh == null) return;
            var verts = new List<Vector3>();
            var tris = new List<int>();

            int lo = keyboard.lowestNote, hi = keyboard.highestNote;
            float w = keyboard.whiteKeyWidth, L = keyboard.whiteKeyLength;
            float bl = keyboard.blackKeyLength, bh = keyboard.blackKeyHeight;
            int whites = KeyboardLayout.WhiteKeyCount(lo, hi);
            const float lift = 0.0006f; // just above the key surface

            // White keys: a line on every gap, plus the front and back edges.
            for (int i = 0; i <= whites; i++)
                Line(verts, tris, new Vector3(i * w, lift, 0f), new Vector3(i * w, lift, L));
            Line(verts, tris, new Vector3(0f, lift, 0f), new Vector3(whites * w, lift, 0f));
            Line(verts, tris, new Vector3(0f, lift, L), new Vector3(whites * w, lift, L));

            // Black keys: a rectangle on their top.
            for (int note = lo; note <= hi; note++)
            {
                if (!KeyboardLayout.IsBlack(note)) continue;
                float c = keyboard.KeyCenterX(note), hw = keyboard.KeyWidth(note) * 0.5f;
                float y = bh + lift, z0 = L - bl;
                Line(verts, tris, new Vector3(c - hw, y, z0), new Vector3(c + hw, y, z0));
                Line(verts, tris, new Vector3(c - hw, y, z0), new Vector3(c - hw, y, L));
                Line(verts, tris, new Vector3(c + hw, y, z0), new Vector3(c + hw, y, L));
            }

            // Middle C: a short bar near the front edge to find your way.
            if (keyboard.Contains(60))
            {
                float c = keyboard.KeyCenterX(60);
                for (int i = -2; i <= 2; i++)
                    Line(verts, tris, new Vector3(c - w * 0.25f, lift, 0.012f + i * lineWidth * 0.8f),
                                      new Vector3(c + w * 0.25f, lift, 0.012f + i * lineWidth * 0.8f));
            }

            _mesh.Clear();
            _mesh.indexFormat = verts.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            _mesh.SetVertices(verts);
            _mesh.SetTriangles(tris, 0);
            _mesh.RecalculateBounds();

            RebuildKeyHighlights();
        }

        /// <summary>A flat ribbon from a to b, facing up.</summary>
        void Line(List<Vector3> verts, List<int> tris, Vector3 a, Vector3 b)
        {
            Vector3 side = Vector3.Cross(Vector3.up, (b - a).normalized) * (lineWidth * 0.5f);
            int i = verts.Count;
            verts.Add(a - side); verts.Add(a + side); verts.Add(b + side); verts.Add(b - side);
            // Both windings, so it shows whichever way the ribbon turned out.
            tris.Add(i); tris.Add(i + 1); tris.Add(i + 2); tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
            tris.Add(i); tris.Add(i + 2); tris.Add(i + 1); tris.Add(i); tris.Add(i + 3); tris.Add(i + 2);
        }

        void RebuildKeyHighlights()
        {
            for (int note = keyboard.lowestNote; note <= keyboard.highestNote; note++)
            {
                if (!_keys.TryGetValue(note, out Renderer r))
                {
                    var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    quad.name = "Key " + KeyboardLayout.NoteName(note);
                    Destroy(quad.GetComponent<Collider>());
                    quad.transform.SetParent(transform, false);
                    r = quad.GetComponent<Renderer>();
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    _keys[note] = r;
                }
                bool black = KeyboardLayout.IsBlack(note);
                float length = black ? keyboard.blackKeyLength : keyboard.whiteKeyLength;
                float width, litLength, zCenter;
                if (highlightShape == HighlightShape.KeyShape)
                {
                    // The part of the key you actually see from above.
                    width = keyboard.KeyWidth(note) - 2f * highlightInset;
                    litLength = black ? length - 2f * highlightInset
                                      : keyboard.whiteKeyLength - keyboard.blackKeyLength - 2f * highlightInset;
                    zCenter = black ? keyboard.whiteKeyLength - length * 0.5f : highlightInset + litLength * 0.5f;
                }
                else
                {
                    width = keyboard.KeyWidth(note) * 0.7f;
                    litLength = black ? length * 0.8f : length * 0.45f;
                    zCenter = black ? keyboard.whiteKeyLength - length * 0.5f : litLength * 0.5f + 0.01f;
                }
                var t = r.transform;
                t.localPosition = new Vector3(keyboard.KeyCenterX(note), keyboard.KeySurfaceHeight(note) + 0.001f, zCenter);
                t.localRotation = Quaternion.Euler(90f, 0f, 0f); // quad faces up
                t.localScale = new Vector3(width, litLength, 1f);
            }
            RefreshHighlights();
        }
    }
}
