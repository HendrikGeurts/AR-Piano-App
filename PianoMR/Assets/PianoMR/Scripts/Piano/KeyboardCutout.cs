using UnityEngine;

namespace PianoMR
{
    /// <summary>
    /// Builds an invisible box around the real keys that punches a hole into the virtual world,
    /// so passthrough shows your actual keys and hands there and the environment everywhere else.
    /// Uses the PianoMR/PassthroughCutout shader, which draws only the box's far faces: virtual
    /// things inside the box (the note bars as they start) stay visible, things behind it are hidden.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class KeyboardCutout : MonoBehaviour
    {
        [SerializeField] PianoKeyboard keyboard;

        [Header("Box around the keys (meters)")]
        [SerializeField] float sideMargin = 0.01f;
        [Tooltip("How far the box reaches towards you, so the front of your fingers stays visible.")]
        [SerializeField] float frontMargin = 0.06f;
        [SerializeField] float backMargin = 0.0f;
        [Tooltip("Height above the keys. Raise it to see more of your hands, lower it to see more environment.")]
        [SerializeField] float heightAbove = 0.12f;
        [SerializeField] float depthBelow = 0.03f;

        Mesh _mesh;

        void Awake()
        {
            if (keyboard == null) keyboard = GetComponentInParent<PianoKeyboard>();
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

        public void Rebuild()
        {
            if (_mesh == null)
            {
                _mesh = new Mesh { name = "KeyboardCutout" };
                GetComponent<MeshFilter>().sharedMesh = _mesh;
            }
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one;

            var min = new Vector3(-sideMargin, -depthBelow, -frontMargin);
            var max = new Vector3(keyboard.TotalWidth + sideMargin, heightAbove, keyboard.whiteKeyLength + backMargin);

            var v = new Vector3[8];
            for (int i = 0; i < 8; i++)
                v[i] = new Vector3((i & 1) == 0 ? min.x : max.x, (i & 2) == 0 ? min.y : max.y, (i & 4) == 0 ? min.z : max.z);
            // Outward-facing faces (clockwise seen from outside). The shader culls front faces.
            int[] t =
            {
                0, 2, 3, 0, 3, 1, // front  (z min)
                5, 7, 6, 5, 6, 4, // back   (z max)
                4, 6, 2, 4, 2, 0, // left   (x min)
                1, 3, 7, 1, 7, 5, // right  (x max)
                2, 6, 7, 2, 7, 3, // top    (y max)
                4, 0, 1, 4, 1, 5, // bottom (y min)
            };
            _mesh.Clear();
            _mesh.vertices = v;
            _mesh.triangles = t;
            _mesh.RecalculateBounds();
        }
    }
}
