using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.XR.Hands;

namespace PianoMR
{
    /// <summary>
    /// Lets your real hands and arms show through the virtual world. Every frame it builds a rough 3D
    /// hand from the tracked hand joints (XR Hands): rounded tubes along the fingers and a filled palm,
    /// slightly larger than the real hand (<see cref="Settings.margin"/>), plus a forearm and upper arm.
    /// The PianoMR/HandPassthrough shader turns that shape into a soft-edged hole, so passthrough
    /// (your real hand) shows there. Virtual things in front of your hand still cover it.
    ///
    /// Hand tracking lags behind the real hand, so the shape grows while the fingers move fast
    /// (<see cref="speedMargin"/>), and can be moved ahead along each joint's motion (<see cref="prediction"/>,
    /// off by default: the runtime already predicts, and more made the holes jump around).
    /// Hand tracking has no elbows, so the arms are estimated: the shoulders sit at a fixed offset from
    /// the headset and the elbow bends like a real arm between shoulder and wrist.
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
        [Tooltip("Minimum thickness of the palm (radius, meters).")]
        [SerializeField] float palmRadius = 0.013f;
        [Range(6, 16)] [SerializeField] int sides = 10;

        [Header("Tracking lag")]
        [Tooltip("Asks the Meta runtime for Fast Motion Mode (hand tracking at a higher rate, better with fast fingers).")]
        [SerializeField] bool fastMotionMode = true;
        [Tooltip("How far ahead (seconds) each joint's hole is moved along its motion, on top of the runtime's " +
                 "own prediction. 0 = off (the runtime already predicts; more makes the hole jump around).")]
        [Range(0f, 0.1f)] [SerializeField] float prediction = 0f;
        [Tooltip("Extra margin per meter per second of joint speed (seconds): the hole grows while a finger " +
                 "moves and is tight again once it is still.")]
        [Range(0f, 0.05f)] [SerializeField] float speedMargin = 0.01f;
        [Tooltip("Speeds below this (m/s) add no margin, so tracking jitter doesn't make the hole pulse.")]
        [SerializeField] float speedDeadZone = 0.25f;
        [Tooltip("The most the speed can add to the margin (meters).")]
        [SerializeField] float maxSpeedMargin = 0.008f;
        [Tooltip("How far the prediction may move a joint at most (meters).")]
        [SerializeField] float maxPredictionOffset = 0.02f;
        [Tooltip("Joint speed is measured over this long (seconds). Longer is steadier but reacts later.")]
        [SerializeField] float speedWindow = 0.06f;

        [Header("Arms (estimated)")]
        [Tooltip("Show the forearms, from the wrist to an estimated elbow.")]
        [SerializeField] bool arms = true;
        [Tooltip("Also show the upper arms, from the elbow to an estimated shoulder.")]
        [SerializeField] bool upperArms = true;
        [Tooltip("Wrist to elbow (meters).")]
        [SerializeField] float forearmLength = 0.26f;
        [Tooltip("Elbow to shoulder (meters).")]
        [SerializeField] float upperArmLength = 0.30f;
        [Tooltip("Thickness of the arm (radius, meters) at the wrist, the elbow and the shoulder. " +
                 "Make them larger for loose sleeves.")]
        [SerializeField] float wristArmRadius = 0.030f;
        [SerializeField] float elbowRadius = 0.042f;
        [SerializeField] float shoulderRadius = 0.055f;
        [Tooltip("Where the shoulders are, from the eyes (meters): x = out to each side, y = down, z = back. " +
                 "Uses only the head's position and which way it faces, not its tilt.")]
        [SerializeField] Vector3 shoulderOffset = new Vector3(0.18f, 0.24f, 0.08f);
        [Tooltip("Which way the elbows bend out: x = out to the side, y = down, z = back.")]
        [SerializeField] Vector3 elbowDirection = new Vector3(0.6f, 1f, 0.5f);

        const string PrefsKey = "PianoMR.Hands.v1";
        const int JointCount = 32;
        static readonly List<XRHandSubsystem> Subsystems = new List<XRHandSubsystem>();

        class HandMesh
        {
            public Mesh mesh;
            public MeshRenderer renderer;
            public readonly List<Vector3> vertices = new List<Vector3>();
            public readonly List<Vector3> normals = new List<Vector3>();
            public readonly List<int> triangles = new List<int>();
        }

        // The last few frames of a hand, to work out how fast each joint moves. The speed is measured
        // over several frames (speedWindow): frame to frame, tracking jitter looks like fast motion.
        class Motion
        {
            public const int Frames = 16;
            public bool tracked;
            public int count, newest;
            public readonly float[] time = new float[Frames];
            public readonly Vector3[,] pos = new Vector3[Frames, JointCount];
            public readonly bool[,] has = new bool[Frames, JointCount];
        }

        readonly HandMesh[] _hands = new HandMesh[2];
        readonly Motion[] _motion = { new Motion(), new Motion() };
        readonly Vector3[] _pos = new Vector3[JointCount];
        readonly float[] _radius = new float[JointCount];
        readonly float[] _extra = new float[JointCount];
        readonly bool[] _has = new bool[JointCount];
        Vector3[] _sphereDirs;
        int[] _sphereTris;
        Vector3[] _ring;
        bool _fastMotionRequested;
        float _nextFastMotionTry;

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
            foreach (var motion in _motion) motion.tracked = false;
        }

        void Update()
        {
            if (fastMotionMode && !_fastMotionRequested && Time.unscaledTime >= _nextFastMotionTry)
            {
                _nextFastMotionTry = Time.unscaledTime + 1f;
                _fastMotionRequested = RequestFastMotionMode();
            }
        }

        // OVRManager (Meta SDK) has the switch for Fast Motion Mode and applies it in its own Update.
        // It is found by name, so this script doesn't depend on the Meta SDK.
        static bool RequestFastMotionMode()
        {
            var type = Type.GetType("OVRManager, Oculus.VR");
            var field = type?.GetField("fastMotionModeHandPosesEnabled", BindingFlags.Public | BindingFlags.Instance);
            var instance = type?.GetProperty("instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
            if (field == null || instance == null) return false;
            field.SetValue(instance, true);
            Debug.Log("[HandPassthrough] Asked for hand tracking Fast Motion Mode.");
            return true;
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
                if (show) show = Build(h, h == 0 ? hands.leftHand : hands.rightHand);
                if (!show) _motion[h].tracked = false;
                _hands[h].renderer.enabled = show;
            }
        }

        // ------------------------------------------------------------------ shape

        bool Build(int h, XRHand hand)
        {
            HandMesh m = _hands[h];
            Motion motion = _motion[h];
            float now = Time.unscaledTime;
            // After a gap (hand lost, app paused) the old positions say nothing about the speed.
            if (!motion.tracked || motion.count == 0 || now - motion.time[motion.newest] > 0.1f) motion.count = 0;
            if (motion.count == 0 || now > motion.time[motion.newest])
            {
                motion.newest = (motion.newest + 1) % Motion.Frames;
                motion.count = Mathf.Min(motion.count + 1, Motion.Frames);
            }
            motion.time[motion.newest] = now;
            motion.tracked = true;

            Array.Clear(_has, 0, _has.Length);
            Read(hand, motion, XRHandJointID.Wrist, 0.022f);
            Read(hand, motion, XRHandJointID.ThumbMetacarpal, 0.016f);
            Read(hand, motion, XRHandJointID.ThumbProximal, 0.0115f);
            Read(hand, motion, XRHandJointID.ThumbDistal, 0.0095f);
            Read(hand, motion, XRHandJointID.ThumbTip, 0.0085f);
            for (int f = 0; f < 4; f++)
            {
                var b = FingerBase(f);
                Read(hand, motion, b, palmRadius);           // metacarpal
                Read(hand, motion, b + 1, 0.0095f);          // proximal
                Read(hand, motion, b + 2, 0.0085f);          // intermediate
                Read(hand, motion, b + 3, 0.0075f);          // distal
                Read(hand, motion, b + 4, 0.0065f);          // tip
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

            if (arms) Arm(m, left: h == 0);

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

        // Reads one joint into _pos / _radius / _extra: moved ahead along its motion, with extra margin
        // for its speed.
        void Read(XRHand hand, Motion motion, XRHandJointID id, float fallbackRadius)
        {
            int i = (int)id, slot = motion.newest;
            XRHandJoint joint = hand.GetJoint(id);
            if (!joint.TryGetPose(out Pose pose))
            {
                motion.has[slot, i] = false;
                return;
            }
            Vector3 p = trackingSpace != null ? trackingSpace.TransformPoint(pose.position) : pose.position;
            motion.pos[slot, i] = p;
            motion.has[slot, i] = true;

            Vector3 velocity = Velocity(motion, i);
            float speed = Mathf.Max(0f, velocity.magnitude - speedDeadZone);
            _pos[i] = prediction > 0f ? p + Vector3.ClampMagnitude(velocity * prediction, maxPredictionOffset) : p;
            _extra[i] = Mathf.Min(speed * speedMargin, maxSpeedMargin);
            _radius[i] = joint.TryGetRadius(out float r) && r > 0.002f ? r : fallbackRadius;
            _has[i] = true;
        }

        // How fast a joint moves: from its oldest position within speedWindow to the newest one.
        Vector3 Velocity(Motion motion, int joint)
        {
            float now = motion.time[motion.newest];
            int oldest = -1;
            for (int k = 1; k < motion.count; k++)
            {
                int slot = (motion.newest - k + Motion.Frames) % Motion.Frames;
                if (!motion.has[slot, joint]) break;
                oldest = slot;
                if (now - motion.time[slot] >= speedWindow) break;
            }
            if (oldest < 0) return Vector3.zero;
            float elapsed = now - motion.time[oldest];
            if (elapsed < speedWindow * 0.5f) return Vector3.zero; // too little history yet
            Vector3 v = (motion.pos[motion.newest, joint] - motion.pos[oldest, joint]) / elapsed;
            return Vector3.ClampMagnitude(v, 4f); // a jump (rig moved, tracking glitch) is not a real speed
        }

        // Radius of the hole around a joint: its own size, the margin and the extra for its speed.
        float Hole(int joint, float minRadius = 0f) =>
            Mathf.Max(_radius[joint], minRadius) + settings.margin + _extra[joint];

        void Chain(HandMesh m, params XRHandJointID[] joints)
        {
            for (int i = 0; i + 1 < joints.Length; i++) Segment(m, joints[i], joints[i + 1], palm: false);
            foreach (var j in joints)
                if (_has[(int)j]) Sphere(m, _pos[(int)j], Hole((int)j));
        }

        void Segment(HandMesh m, XRHandJointID a, XRHandJointID b, bool palm)
        {
            int ia = (int)a, ib = (int)b;
            if (!_has[ia] || !_has[ib]) return;
            float ra = Hole(ia, palm ? palmRadius : 0f);
            float rb = Hole(ib, palm ? palmRadius : 0f);
            if (palm)
            {
                Sphere(m, _pos[ia], ra);
                Sphere(m, _pos[ib], rb);
            }
            Tube(m, _pos[ia], ra, _pos[ib], rb);
        }

        // ------------------------------------------------------------------ arms

        // Forearm from the wrist to an estimated elbow, and upper arm on to an estimated shoulder.
        void Arm(HandMesh m, bool left)
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            Transform head = cam.transform;

            // Only which way the head faces counts, not how far it looks down.
            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.ProjectOnPlane(head.up, Vector3.up);
            forward.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            float side = left ? -1f : 1f;

            Vector3 shoulder = head.position + right * (side * shoulderOffset.x)
                               - Vector3.up * shoulderOffset.y - forward * shoulderOffset.z;
            Vector3 bend = right * (side * elbowDirection.x) - Vector3.up * elbowDirection.y - forward * elbowDirection.z;

            int w = (int)XRHandJointID.Wrist;
            Vector3 wrist = _pos[w];
            Vector3 elbow = Elbow(shoulder, wrist, upperArmLength, forearmLength, bend);

            float wristR = Hole(w, wristArmRadius);
            float elbowR = elbowRadius + settings.margin + _extra[w] * 0.5f;
            Tube(m, wrist, wristR, elbow, elbowR);
            Sphere(m, elbow, elbowR);
            if (upperArms)
            {
                float shoulderR = shoulderRadius + settings.margin;
                Tube(m, elbow, elbowR, shoulder, shoulderR);
                Sphere(m, shoulder, shoulderR);
            }
        }

        // Two-bone arm: the elbow that is upperArm from the shoulder and forearm from the wrist,
        // bent out towards bendDirection.
        static Vector3 Elbow(Vector3 shoulder, Vector3 wrist, float upperArm, float forearm, Vector3 bendDirection)
        {
            Vector3 toWrist = wrist - shoulder;
            float distance = toWrist.magnitude;
            Vector3 bend = bendDirection.sqrMagnitude > 1e-6f ? bendDirection.normalized : Vector3.down;
            if (distance < 1e-4f) return shoulder + bend * upperArm;
            Vector3 dir = toWrist / distance;

            // Out of reach (the shoulder guess is off): keep the arm straight towards the wrist.
            distance = Mathf.Clamp(distance, Mathf.Abs(upperArm - forearm) + 1e-3f, upperArm + forearm - 1e-3f);
            float cos = (upperArm * upperArm + distance * distance - forearm * forearm) / (2f * upperArm * distance);
            float sin = Mathf.Sqrt(Mathf.Max(0f, 1f - cos * cos));

            Vector3 outward = Vector3.ProjectOnPlane(bend, dir);
            if (outward.sqrMagnitude < 1e-6f) outward = Vector3.ProjectOnPlane(Vector3.down, dir);
            if (outward.sqrMagnitude < 1e-6f) return shoulder + dir * upperArm;
            outward.Normalize();
            return shoulder + dir * (upperArm * cos) + outward * (upperArm * sin);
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
