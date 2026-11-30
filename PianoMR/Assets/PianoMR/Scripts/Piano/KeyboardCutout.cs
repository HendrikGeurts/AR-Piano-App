using System;
using System.Collections.Generic;
using UnityEngine;

namespace PianoMR
{
    /// <summary>
    /// Builds an invisible shape around the real keys that punches a hole into the virtual world,
    /// so passthrough shows your actual keys (and your hands over them) there and the environment
    /// everywhere else. Uses the PianoMR/PassthroughCutout shader, which draws only the shape's far
    /// faces: virtual things inside it stay visible, things behind it are hidden. Note bars are
    /// never hidden (their PianoMR/NoteBar shader marks them in the stencil).
    ///
    /// Two shapes: <see cref="CutoutShape.Box"/> (the default) is one box tightly around all keys;
    /// <see cref="CutoutShape.Keys"/> follows the keys exactly, with the black keys sticking up. Size and offset are adjusted in the Passthrough scene
    /// (main menu) and saved on the headset, so every scene uses them.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class KeyboardCutout : MonoBehaviour
    {
        public enum CutoutShape { Keys, Box }

        /// <summary>Everything adjustable, in meters, in the keyboard's local space.</summary>
        [Serializable]
        public struct Settings
        {
            public CutoutShape shape;
            [Tooltip("Extra width beside the keys (Keys shape: also around each black key).")]
            public float sideMargin;
            [Tooltip("How far the hole reaches towards you, past the front edge of the keys.")]
            public float frontMargin;
            [Tooltip("How far the hole reaches behind the back edge of the white keys.")]
            public float backMargin;
            [Tooltip("Height above the key tops. Raise it to see more of your hands, lower it to see more environment.")]
            public float heightAbove;
            [Tooltip("Depth below the key tops.")]
            public float depthBelow;
            [Tooltip("Moves the whole hole: x along the keys, y up, z away from you.")]
            public Vector3 offset;

            /// <summary>The app's starting values. Box = the values tuned by eye on the real piano in the headset.</summary>
            public static Settings DefaultFor(CutoutShape shape) => shape == CutoutShape.Keys
                ? new Settings { shape = shape, sideMargin = 0.002f, frontMargin = 0.004f, backMargin = 0f, heightAbove = 0f, depthBelow = 0.03f }
                : new Settings { shape = shape, sideMargin = 0.004f, frontMargin = -0.004f, backMargin = -0.002f, heightAbove = 0f, depthBelow = 0.028f };
        }

        [SerializeField] PianoKeyboard keyboard;
        [Tooltip("Used until you save your own in the Passthrough scene.")]
        [SerializeField] Settings settings = Settings.DefaultFor(CutoutShape.Box);

        const string PrefsKey = "PianoMR.Cutout.v1";

        Mesh _mesh;
        readonly List<Vector3> _vertices = new List<Vector3>();
        readonly List<int> _triangles = new List<int>();

        /// <summary>The current settings. Setting them rebuilds the shape; <see cref="Save"/> keeps them.</summary>
        public Settings Current
        {
            get => settings;
            set
            {
                settings = value;
                Rebuild();
            }
        }

        void Awake()
        {
            if (keyboard == null) keyboard = GetComponentInParent<PianoKeyboard>();
            Load();
        }

        void OnEnable()
        {
            keyboard.Changed += Rebuild;
            Rebuild();
        }

        void OnDisable() => keyboard.Changed -= Rebuild;

        void OnValidate()
        {
            if (keyboard != null && isActiveAndEnabled) Rebuild();
        }

        /// <summary>Loads the saved settings, if any. Returns true when there were some.</summary>
        public bool Load()
        {
            string json = PlayerPrefs.GetString(PrefsKey, "");
            if (string.IsNullOrEmpty(json)) return false;
            settings = JsonUtility.FromJson<Settings>(json);
            Rebuild();
            return true;
        }

        public void Save()
        {
            PlayerPrefs.SetString(PrefsKey, JsonUtility.ToJson(settings));
            PlayerPrefs.Save();
        }

        public void Rebuild()
        {
            if (keyboard == null) return;
            if (_mesh == null)
            {
                _mesh = new Mesh { name = "KeyboardCutout" };
                GetComponent<MeshFilter>().sharedMesh = _mesh;
            }
            transform.localPosition = settings.offset;
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one;

            var s = settings;
            _vertices.Clear();
            _triangles.Clear();

            // The white keys (or the whole box): one slab across the full width.
            AddBox(new Vector3(-s.sideMargin, -s.depthBelow, -s.frontMargin),
                   new Vector3(keyboard.TotalWidth + s.sideMargin, s.heightAbove, keyboard.whiteKeyLength + s.backMargin));

            // The black keys stick up out of the slab, so their raised fronts and sides show too.
            if (s.shape == CutoutShape.Keys)
            {
                float frontZ = keyboard.whiteKeyLength - keyboard.blackKeyLength - s.sideMargin;
                float topY = keyboard.blackKeyHeight + s.heightAbove;
                for (int note = keyboard.lowestNote; note <= keyboard.highestNote; note++)
                {
                    if (!KeyboardLayout.IsBlack(note)) continue;
                    float half = keyboard.KeyWidth(note) * 0.5f + s.sideMargin;
                    float x = keyboard.KeyCenterX(note);
                    AddBox(new Vector3(x - half, -s.depthBelow, frontZ),
                           new Vector3(x + half, topY, keyboard.whiteKeyLength + s.backMargin));
                }
            }

            _mesh.Clear();
            _mesh.SetVertices(_vertices);
            _mesh.SetTriangles(_triangles, 0);
            _mesh.RecalculateBounds();
        }

        // Outward-facing faces (clockwise seen from outside). The shader culls front faces.
        static readonly int[] BoxFaces =
        {
            0, 2, 3, 0, 3, 1, // front  (z min)
            5, 7, 6, 5, 6, 4, // back   (z max)
            4, 6, 2, 4, 2, 0, // left   (x min)
            1, 3, 7, 1, 7, 5, // right  (x max)
            2, 6, 7, 2, 7, 3, // top    (y max)
            4, 0, 1, 4, 1, 5, // bottom (y min)
        };

        void AddBox(Vector3 min, Vector3 max)
        {
            int start = _vertices.Count;
            for (int i = 0; i < 8; i++)
                _vertices.Add(new Vector3((i & 1) == 0 ? min.x : max.x, (i & 2) == 0 ? min.y : max.y, (i & 4) == 0 ? min.z : max.z));
            foreach (int i in BoxFaces) _triangles.Add(start + i);
        }
    }
}
