using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.XR;

namespace PianoMR
{
    /// <summary>
    /// For takes played in room view: while a take records, shows the sync strip (<see cref="SyncStrip"/>)
    /// at the top of your view and writes down, for every app frame, its frame number, its time and where
    /// your eyes were relative to the keyboard. With the Quest's own video recording of the take, the PC
    /// can then render the virtual world from exactly the same eye, frame by frame (PianoMR > Render Take).
    /// <see cref="PlayMenu"/> drives it.
    /// </summary>
    public class TakeTracker : MonoBehaviour
    {
        public SyncStrip strip = new SyncStrip();

        PianoKeyboard _keyboard;
        Transform _head, _leftEye, _trackingSpace;
        GameObject _stripRoot;
        MeshRenderer[] _cells;
        Material _on, _off;
        bool _logging;
        string _eyeSource = "";
        readonly List<Row> _rows = new List<Row>();

        struct Row
        {
            public int frame;
            public double time;
            public Pose center, left;
        }

        public bool Logging => _logging;
        public int FrameCount => _rows.Count;

        void Awake() => _keyboard = FindAnyObjectByType<PianoKeyboard>();

        void OnEnable() => Application.onBeforeRender += OnBeforeRender;

        void OnDisable()
        {
            Application.onBeforeRender -= OnBeforeRender;
            if (_stripRoot != null) _stripRoot.SetActive(false);
        }

        void OnDestroy()
        {
            if (_stripRoot != null) Destroy(_stripRoot);
        }

        /// <summary>Shows the strip and starts writing down frames (from the countdown on).</summary>
        public bool Begin()
        {
            Camera cam = Camera.main;
            if (cam == null || _keyboard == null) return false;
            _head = cam.transform;
            if (_stripRoot == null || _stripRoot.transform.parent != _head) BuildStrip(_head);
            FindEyes();
            _rows.Clear();
            _logging = true;
            _stripRoot.SetActive(true);
            return true;
        }

        /// <summary>Hides the strip and stops; the frames are kept for <see cref="Save"/>.</summary>
        public void End()
        {
            _logging = false;
            if (_stripRoot != null) _stripRoot.SetActive(false);
        }

        /// <summary>Writes base.frames.csv (times relative to <paramref name="zeroTime"/>, the beep) and base.take.json.</summary>
        public void Save(string basePath, double zeroTime, TakeInfo info)
        {
            info.strip = strip;
            info.leftEyeSource = _eyeSource;
            var csv = new StringBuilder(_rows.Count * 160);
            csv.Append("frame,time,cx,cy,cz,cqx,cqy,cqz,cqw,lx,ly,lz,lqx,lqy,lqz,lqw\n");
            foreach (var r in _rows)
            {
                csv.Append(r.frame).Append(',');
                csv.Append((r.time - zeroTime).ToString("0.000000", CultureInfo.InvariantCulture));
                AppendPose(csv, r.center);
                AppendPose(csv, r.left);
                csv.Append('\n');
            }
            Directory.CreateDirectory(Path.GetDirectoryName(basePath));
            File.WriteAllText(basePath + TakeFiles.Frames, csv.ToString());
            File.WriteAllText(basePath + TakeFiles.Info, JsonUtility.ToJson(info, true));
        }

        static void AppendPose(StringBuilder sb, Pose p)
        {
            var c = CultureInfo.InvariantCulture;
            sb.Append(',').Append(p.position.x.ToString("0.000000", c))
              .Append(',').Append(p.position.y.ToString("0.000000", c))
              .Append(',').Append(p.position.z.ToString("0.000000", c))
              .Append(',').Append(p.rotation.x.ToString("0.0000000", c))
              .Append(',').Append(p.rotation.y.ToString("0.0000000", c))
              .Append(',').Append(p.rotation.z.ToString("0.0000000", c))
              .Append(',').Append(p.rotation.w.ToString("0.0000000", c));
        }

        // After the rig has moved the eyes to this frame's pose (Meta's camera rig updates in its own
        // before-render callback, order 0), right before the frame is drawn.
        [BeforeRenderOrder(1000)]
        void OnBeforeRender()
        {
            if (!_logging || this == null || _head == null || _keyboard == null) return;
            int frame = Time.frameCount;
            bool[] on = strip.Encode(frame);
            for (int i = 0; i < _cells.Length; i++) _cells[i].sharedMaterial = on[i] ? _on : _off;

            Transform kb = _keyboard.transform;
            Pose center = ToKeyboard(kb, _head.position, _head.rotation);
            Pose left = ToKeyboard(kb, LeftEye(out _), LeftEyeRotation());
            _rows.Add(new Row { frame = frame, time = Time.realtimeSinceStartupAsDouble, center = center, left = left });
        }

        static Pose ToKeyboard(Transform kb, Vector3 position, Quaternion rotation) =>
            new Pose(kb.InverseTransformPoint(position), Quaternion.Inverse(kb.rotation) * rotation);

        // ------------------------------------------------------------------ left eye

        // The Quest's video recording is a square cut from the left eye's picture.
        void FindEyes()
        {
            var anchor = GameObject.Find("LeftEyeAnchor");
            _leftEye = anchor != null ? anchor.transform : null;
            var ts = GameObject.Find("TrackingSpace");
            _trackingSpace = ts != null ? ts.transform : null;
            LeftEye(out _eyeSource);
            Debug.Log("[TakeTracker] Left eye from: " + _eyeSource);
        }

        Vector3 LeftEye(out string source)
        {
            if (_leftEye != null && (_leftEye.position - _head.position).sqrMagnitude > 1e-6f)
            {
                source = "LeftEyeAnchor";
                return _leftEye.position;
            }
            var device = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            if (_trackingSpace != null && device.isValid && device.TryGetFeatureValue(CommonUsages.leftEyePosition, out Vector3 p))
            {
                source = "XR left eye";
                return _trackingSpace.TransformPoint(p);
            }
            source = "centre eye + offset";
            return _head.TransformPoint(new Vector3(-0.032f, 0f, 0f));
        }

        Quaternion LeftEyeRotation()
        {
            if (_leftEye != null && (_leftEye.position - _head.position).sqrMagnitude > 1e-6f) return _leftEye.rotation;
            var device = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            if (_trackingSpace != null && device.isValid && device.TryGetFeatureValue(CommonUsages.leftEyeRotation, out Quaternion q))
                return _trackingSpace.rotation * q;
            return _head.rotation;
        }

        // ------------------------------------------------------------------ the strip

        void BuildStrip(Transform head)
        {
            if (_stripRoot != null) Destroy(_stripRoot);
            var source = Resources.Load<Material>("M_SyncStrip");
            if (source == null)
            {
                var shader = Shader.Find("PianoMR/SyncStrip");
                source = shader != null ? new Material(shader) : new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                Debug.LogWarning("[TakeTracker] Resources/M_SyncStrip not found; the strip may be hidden behind things.");
            }
            _on = Colored(source, Color.white, "Sync on");
            _off = Colored(source, Color.black, "Sync off");

            _stripRoot = new GameObject("Sync Strip");
            _stripRoot.transform.SetParent(head, false);
            Mesh quad = Quad();
            _cells = new MeshRenderer[strip.Cells];
            float cellSize = strip.Size(strip.CellDegrees);
            for (int i = 0; i < strip.Cells; i++)
                _cells[i] = Square("Cell " + i, strip.CellPosition(i), cellSize, quad, _off);
            float markerSize = strip.Size(strip.markerSize);
            for (int m = 0; m < 2; m++)
                Square(m == 0 ? "Marker green" : "Marker magenta", strip.MarkerPosition(m), markerSize, quad,
                    Colored(source, SyncStrip.MarkerColors[m], "Sync marker " + m));
            _stripRoot.SetActive(false);
        }

        MeshRenderer Square(string name, Vector3 position, float size, Mesh mesh, Material material)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(_stripRoot.transform, false);
            go.transform.localPosition = position;
            go.transform.localRotation = Quaternion.LookRotation(position.normalized, Vector3.up);
            go.transform.localScale = new Vector3(size, size, 1f);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }

        static Material Colored(Material source, Color color, string name)
        {
            var m = new Material(source) { name = name };
            m.SetColor("_Color", color);
            m.SetColor("_BaseColor", color);
            return m;
        }

        static Mesh Quad()
        {
            var mesh = new Mesh { name = "Sync square" };
            mesh.vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f) };
            mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
