using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Hands;

namespace PianoMR
{
    /// <summary>
    /// Lets your real hands show through the virtual world. Every frame it builds a rough 3D hand
    /// from the tracked hand joints (XR Hands): rounded tubes along the fingers and a filled palm
    /// (optionally a piece of forearm), slightly larger than the real hand (<see cref="Settings.margin"/>).
    /// The PianoMR/HandPassthrough shader turns that shape into a soft-edged hole, so passthrough
    /// (your real hand) shows there. Virtual things in front of your hand still cover it.
    ///
    /// Only works while hand tracking is active (controllers put down). <see cref="ThemeLoader"/>
    /// adds it to every song scene by itself; the settings are saved from the Passthrough scene.
    /// </summary>
    public class HandPassthrough : MonoBehaviour
    {
        [Serializable]
        public struct Settings
        {
            public bool enabled;
            [Tooltip("How much larger than the real hand the hole is (meters). Too small and the edges of " +
                     "your fingers get cut off when tracking lags; too big and a halo of room shows around them.")]
            public float margin;

            public static Settings Default => new Settings { enabled = true, margin = 0.006f };
        }

        [Tooltip("Uses Resources/M_HandPassthrough when empty.")]
        [SerializeField] Material material;
        [Tooltip("The rig's TrackingSpace: hand joints are relative to it. Found by name when empty.")]
        [SerializeField] Transform trackingSpace;
        [SerializeField] Settings settings = Settings.Default;
        [Tooltip("Also show a short piece of forearm behind the wrist.")]
        [SerializeField] bool forearm = false;
        [SerializeField] float forearmLength = 0.17f;
        [SerializeField] float forearmRadius = 0.032f;
        [Tooltip("Minimum thickness of the palm (radius, meters).")]
        [SerializeField] float palmRadius = 0.013f;
        [Range(6, 16)] [SerializeField] int sides = 10;

        const string PrefsKey = "PianoMR.Hands.v1";
        static readonly List<XRHandSubsystem> Subsystems = new List<XRHandSubsystem>();

        class HandMesh
        {
            public Mesh mesh;
            public MeshRenderer renderer;
            public readonly List<Vector3> vertices = new List<Vector3>();
            public readonly List<Vector3> normals = new List<Vector3>();
            public readonly List<int> triangles = new List<int>();
        }

        readonly HandMesh[] _hands = new HandMesh[2];
        readonly Vector3[] _pos = new Vector3[32];
        readonly float[] _radius = new float[32];
        readonly bool[] _has = new bool[32];
        Vector3[] _sphereDirs;
        int[] _sphereTris;
        Vector3[] _ring;

        public Settings Current
        {
            get => settings;
            set => settings = value;
        }

        void Awake()
        {
            if (material == null) material = Resources.Load<Material>("M_HandPassthrough");
            if (material == null)
            {
                var shader = Shader.Find("PianoMR/HandPassthrough");
                if (shader != null) material = new Material(shader) { name = "M_HandPassthrough (runtime)" };
            }
            if (trackingSpace == null)
            {
                var go = GameObject.Find("TrackingSpace");
                if (go != null) trackingSpace = go.transform;
            }
            Load();
            BuildTemplates();
            for (int h = 0; h < 2; h++) _hands[h] = CreateHand(h == 0 ? "Left Hand Passthrough" : "Right Hand Passthrough");
            if (material == null) Debug.LogWarning("[HandPassthrough] No material (Resources/M_HandPassthrough), so hands won't show through.", this);
        }

        void OnEnable() => Application.onBeforeRender += UpdateHands;

        void OnDisable()
        {
            Application.onBeforeRender -= UpdateHands;
            foreach (var hand in _hands)
                if (hand != null) hand.renderer.enabled = false;
        }

        public bool Load()
        {
            string json = PlayerPrefs.GetString(PrefsKey, "");
            if (string.IsNullOrEmpty(json)) return false;
            settings = JsonUtility.FromJson<Settings>(json);
            return true;
        }

        public void Save()
        {
            PlayerPrefs.SetString(PrefsKey, JsonUtility.ToJson(settings));
            PlayerPrefs.Save();
        }

        HandMesh CreateHand(string name)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform, false);
            var mesh = new Mesh { name = name };
            mesh.MarkDynamic();
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.enabled = false;
            return new HandMesh { mesh = mesh, renderer = r };
        }

        // Runs right before rendering, with the newest hand poses.
        [BeforeRenderOrder(200)]
        void UpdateHands()
        {
            if (this == null) return;
            // The vertices are in world space, so this object must sit at the origin.
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            transform.localScale = Vector3.one;

            XRHandSubsystem hands = null;
            SubsystemManager.GetSubsystems(Subsystems);
            foreach (var s in Subsystems)
                if (s.running) { hands = s; break; }

            for (int h = 0; h < 2; h++)
            {
                bool show = settings.enabled && material != null && hands != null &&
                            (h == 0 ? hands.leftHand : hands.rightHand).isTracked;
                if (show) show = Build(_hands[h], h == 0 ? hands.leftHand : hands.rightHand);
                _hands[h].renderer.enabled = show;
            }
        }

        // ------------------------------------------------------------------ shape

        bool Build(HandMesh m, XRHand hand)
        {
            Array.Clear(_has, 0, _has.Length);
            Read(hand, XRHandJointID.Wrist, 0.022f);
            Read(hand, XRHandJointID.ThumbMetacarpal, 0.016f);
            Read(hand, XRHandJointID.ThumbProximal, 0.0115f);
            Read(hand, XRHandJointID.ThumbDistal, 0.0095f);
            Read(hand, XRHandJointID.ThumbTip, 0.0085f);
            for (int f = 0; f < 4; f++)
            {
                var b = FingerBase(f);
                Read(hand, b, palmRadius);           // metacarpal
                Read(hand, b + 1, 0.0095f);          // proximal
                Read(hand, b + 2, 0.0085f);          // intermediate
                Read(hand, b + 3, 0.0075f);          // distal
                Read(hand, b + 4, 0.0065f);          // tip
            }
            if (!_has[(int)XRHandJointID.Wrist] || !_has[(int)XRHandJointID.MiddleProximal]) return false;

            m.vertices.Clear();
            m.normals.Clear();
            m.triangles.Clear();

            // Fingers and thumb.
            Chain(m, XRHandJointID.ThumbMetacarpal, XRHandJointID.ThumbProximal, XRHandJointID.ThumbDistal, XRHandJointID.ThumbTip);
            for (int f = 0; f < 4; f++)
            {
                var b = FingerBase(f);
                Chain(m, b + 1, b + 2, b + 3, b + 4);
            }

            // Palm: thick tubes along and across the metacarpals, from the wrist out to the knuckles.
            for (int f = 0; f < 4; f++)
            {
                var b = FingerBase(f);
                Segment(m, XRHandJointID.Wrist, b, palm: true);
                Segment(m, b, b + 1, palm: true);
                if (f < 3)
                {
                    Segment(m, b, FingerBase(f + 1), palm: true);
                    Segment(m, b + 1, FingerBase(f + 1) + 1, palm: true);
                    Segment(m, b, FingerBase(f + 1) + 1, palm: true);
                }
            }
            Segment(m, XRHandJointID.Wrist, XRHandJointID.ThumbMetacarpal, palm: true);
            Segment(m, XRHandJointID.ThumbMetacarpal, XRHandJointID.IndexMetacarpal, palm: true);
            Segment(m, XRHandJointID.ThumbProximal, XRHandJointID.IndexMetacarpal, palm: false);

            // A short piece of forearm behind the wrist.
            if (forearm)
            {
                Vector3 wrist = _pos[(int)XRHandJointID.Wrist];
                Vector3 back = (wrist - _pos[(int)XRHandJointID.MiddleProximal]).normalized;
                float r = forearmRadius + settings.margin;
                Tube(m, wrist, Mathf.Max(r * 0.85f, _radius[(int)XRHandJointID.Wrist] + settings.margin), wrist + back * forearmLength, r);
                Sphere(m, wrist + back * forearmLength, r);
            }

            m.mesh.Clear();
            m.mesh.SetVertices(m.vertices);
            m.mesh.SetNormals(m.normals);
            m.mesh.SetTriangles(m.triangles, 0);
            m.mesh.RecalculateBounds();
            return true;
        }

        static XRHandJointID FingerBase(int finger) => finger switch
        {
            0 => XRHandJointID.IndexMetacarpal,
            1 => XRHandJointID.MiddleMetacarpal,
            2 => XRHandJointID.RingMetacarpal,
            _ => XRHandJointID.LittleMetacarpal,
        };

        void Read(XRHand hand, XRHandJointID id, float fallbackRadius)
        {
            int i = (int)id;
            if (!hand.GetJoint(id).TryGetPose(out Pose pose)) return;
            _pos[i] = trackingSpace != null ? trackingSpace.TransformPoint(pose.position) : pose.position;
            _radius[i] = hand.GetJoint(id).TryGetRadius(out float r) && r > 0.002f ? r : fallbackRadius;
            _has[i] = true;
        }

        void Chain(HandMesh m, params XRHandJointID[] joints)
        {
            for (int i = 0; i + 1 < joints.Length; i++) Segment(m, joints[i], joints[i + 1], palm: false);
            foreach (var j in joints)
                if (_has[(int)j]) Sphere(m, _pos[(int)j], _radius[(int)j] + settings.margin);
        }

        void Segment(HandMesh m, XRHandJointID a, XRHandJointID b, bool palm)
        {
            int ia = (int)a, ib = (int)b;
            if (!_has[ia] || !_has[ib]) return;
            float ra = _radius[ia], rb = _radius[ib];
            if (palm)
            {
                ra = Mathf.Max(ra, palmRadius);
                rb = Mathf.Max(rb, palmRadius);
                Sphere(m, _pos[ia], ra + settings.margin);
                Sphere(m, _pos[ib], rb + settings.margin);
            }
            Tube(m, _pos[ia], ra + settings.margin, _pos[ib], rb + settings.margin);
        }

        // ------------------------------------------------------------------ mesh pieces

        void BuildTemplates()
        {
            int lat = 5, lon = sides;
            var dirs = new List<Vector3>();
            var tris = new List<int>();
            for (int y = 0; y <= lat; y++)
            {
                float theta = Mathf.PI * y / lat;
                for (int x = 0; x <= lon; x++)
                {
                    float phi = 2f * Mathf.PI * x / lon;
                    dirs.Add(new Vector3(Mathf.Sin(theta) * Mathf.Cos(phi), Mathf.Cos(theta), Mathf.Sin(theta) * Mathf.Sin(phi)));
                }
            }
            for (int y = 0; y < lat; y++)
                for (int x = 0; x < lon; x++)
                {
                    int a = y * (lon + 1) + x, b = a + lon + 1;
                    tris.Add(a); tris.Add(a + 1); tris.Add(b);
                    tris.Add(b); tris.Add(a + 1); tris.Add(b + 1);
                }
            _sphereDirs = dirs.ToArray();
            _sphereTris = tris.ToArray();

            _ring = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float phi = 2f * Mathf.PI * i / sides;
                _ring[i] = new Vector3(Mathf.Cos(phi), Mathf.Sin(phi), 0f);
            }
        }

        void Sphere(HandMesh m, Vector3 center, float radius)
        {
            int start = m.vertices.Count;
            foreach (var d in _sphereDirs)
            {
                m.vertices.Add(center + d * radius);
                m.normals.Add(d);
            }
            foreach (int t in _sphereTris) m.triangles.Add(start + t);
        }

        void Tube(HandMesh m, Vector3 a, float ra, Vector3 b, float rb)
        {
            Vector3 axis = b - a;
            if (axis.sqrMagnitude < 1e-8f) return;
            Quaternion rot = Quaternion.LookRotation(axis);
            int start = m.vertices.Count;
            for (int i = 0; i < sides; i++)
            {
                Vector3 n = rot * _ring[i];
                m.vertices.Add(a + n * ra);
                m.normals.Add(n);
                m.vertices.Add(b + n * rb);
                m.normals.Add(n);
            }
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                int a0 = start + i * 2, b0 = a0 + 1, a1 = start + j * 2, b1 = a1 + 1;
                m.triangles.Add(a0); m.triangles.Add(b0); m.triangles.Add(a1);
                m.triangles.Add(a1); m.triangles.Add(b0); m.triangles.Add(b1);
            }
        }
    }
}
