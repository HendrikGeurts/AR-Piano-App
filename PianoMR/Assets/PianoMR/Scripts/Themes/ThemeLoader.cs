using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PianoMR
{
    /// <summary>
    /// Loads the active song's environment scene next to the core scene and lines the worlds up:
    /// the virtual environment stays where it was built, and the camera rig (tracking space) is
    /// moved so the calibrated real piano lands exactly on the environment's PianoMount.
    ///
    /// Scene Selection sets <see cref="Requested"/> before it loads Core; otherwise the theme
    /// assigned here is used (handy when pressing Play on Core in the editor). You can also open
    /// the environment scene additively yourself; it is used as is.
    /// </summary>
    public class ThemeLoader : MonoBehaviour
    {
        [SerializeField] SongTheme theme;
        [SerializeField] PianoKeyboard keyboard;
        [SerializeField] PianoCalibration calibration;
        [SerializeField] NoteBarVisualizer visualizer;
        [Tooltip("The rig's TrackingSpace. Found by name when empty (OVRCameraRig uses \"TrackingSpace\").")]
        [SerializeField] Transform trackingSpace;

        EnvironmentRoot _environment;

        /// <summary>The scene picked in Scene Selection. Wins over the theme assigned in the inspector.</summary>
        public static SongTheme Requested { get; set; }

        // Editor play sessions without a domain reload would otherwise keep the last pick.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetRequested()
        {
            Requested = null;
            RoomViewWanted = false;
        }

        public SongTheme Theme => theme;

        void Awake()
        {
            if (Requested != null) theme = Requested;
            // Hold B / Y (or press Escape in the editor) to leave the song scene.
            if (GetComponent<BackToMenuShortcut>() == null) gameObject.AddComponent<BackToMenuShortcut>();
            // Your real hands show through the virtual world while hand tracking is on.
            if (FindAnyObjectByType<HandPassthrough>() == null) new GameObject("Hand Passthrough").AddComponent<HandPassthrough>();
            // Colour-grade the passthrough (real keys and hands) to fit the environment.
            if (FindAnyObjectByType<PassthroughGrade>() == null) gameObject.AddComponent<PassthroughGrade>();
            // The in-song menu (trigger to open): colour grading and MIDI takes. Not in scenes that
            // have their own menu panel (the Passthrough scene).
            if (FindAnyObjectByType<MenuController>() == null)
            {
                var playMenu = Resources.Load<GameObject>("PlayMenu");
                if (playMenu != null) Instantiate(playMenu).name = "Play Menu";
                else Debug.LogWarning("[ThemeLoader] Resources/PlayMenu not found. Run PianoMR > Build Play Menu.");
            }
        }

        IEnumerator Start()
        {
            if (trackingSpace == null)
            {
                var go = GameObject.Find("TrackingSpace");
                if (go != null) trackingSpace = go.transform;
            }
            if (theme == null)
            {
                Debug.LogWarning("[ThemeLoader] No SongTheme assigned.");
                yield break;
            }
            visualizer.Theme = theme;

            if (!string.IsNullOrEmpty(theme.environmentScene))
            {
                Scene scene = SceneManager.GetSceneByName(theme.environmentScene);
                if (!scene.isLoaded)
                {
                    var op = SceneManager.LoadSceneAsync(theme.environmentScene, LoadSceneMode.Additive);
                    if (op == null)
                    {
                        Debug.LogError($"[ThemeLoader] Scene '{theme.environmentScene}' is not in Build Settings.");
                        yield break;
                    }
                    yield return op;
                    scene = SceneManager.GetSceneByName(theme.environmentScene);
                    // Additively loaded light probes only light objects once the probe set is rebuilt.
                    LightProbes.Tetrahedralize();
                }
                // The environment's skybox, fog and ambient light come from the active scene.
                SceneManager.SetActiveScene(scene);
                UseEnvironmentSky();
                foreach (var root in scene.GetRootGameObjects())
                {
                    _environment = root.GetComponentInChildren<EnvironmentRoot>();
                    if (_environment != null) break;
                }
                if (_environment == null)
                    Debug.LogWarning($"[ThemeLoader] '{theme.environmentScene}' has no EnvironmentRoot.");
            }

            calibration.Calibrated += Align;
            Align();
            // Room view switched on in an earlier song scene of this session.
            if (RoomViewWanted) SetRoomView(true);
        }

        void OnDestroy()
        {
            if (calibration != null) calibration.Calibrated -= Align;
            // Back to normal for the menus, which show the room everywhere anyway.
            UnityEngine.Rendering.XRSRPSettings.occlusionMeshScale = 1f;
        }

        /// <summary>
        /// Makes the headset camera draw the environment's sky, so passthrough shows only through
        /// the holes for the keys and hands. Meta's Project Setup Tool switches passthrough cameras
        /// to a transparent background, which would show the real room wherever the sky should be.
        /// Without a skybox, the background is the (opaque) fog colour.
        /// </summary>
        static void UseEnvironmentSky()
        {
            // The lens hides the corners of each eye image, so URP masks them with the XR occlusion
            // mesh: depth only, no sky. They keep the clear colour, alpha 0 here, which lets the real
            // room through in the Quest's recordings (a 1920x1920 capture reaches into the top-right,
            // nose-side corner of the left eye). Drawing the sky there too costs a few pixels.
            UnityEngine.Rendering.XRSRPSettings.occlusionMeshScale = 0f;
            UseEnvironmentSkyOn(Camera.main);
        }

        /// <summary>Makes <paramref name="cam"/> clear to the environment's sky (or opaque fog colour).</summary>
        internal static void UseEnvironmentSkyOn(Camera cam)
        {
            if (cam == null) return;
            if (RenderSettings.skybox != null)
            {
                cam.clearFlags = CameraClearFlags.Skybox;
                // Opaque, in case anything still leaves a pixel to the clear colour.
                Color bg = RenderSettings.fog ? RenderSettings.fogColor : Color.black;
                bg.a = 1f;
                cam.backgroundColor = bg;
            }
            else
            {
                Color c = RenderSettings.fog ? RenderSettings.fogColor : Color.black;
                c.a = 1f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = c;
            }
        }

        /// <summary>
        /// Room view stays on for the rest of the session once switched on (also in other song scenes),
        /// so a recording session isn't interrupted when you change songs.
        /// </summary>
        public static bool RoomViewWanted { get; private set; }

        /// <summary>True while the environment and the note bars are hidden and the real room shows instead.</summary>
        public bool RoomView { get; private set; }
        readonly List<GameObject> _hiddenForRoomView = new List<GameObject>();

        /// <summary>
        /// Room view: hides the environment and the note bars and lets passthrough show everywhere, so you
        /// see your real hands with no delay. For takes filmed this way the virtual world is rendered on the
        /// PC afterwards from the same head movement (PianoMR > Render Take).
        /// </summary>
        public void SetRoomView(bool on)
        {
            RoomViewWanted = on;
            if (on == RoomView) return;
            RoomView = on;
            if (visualizer != null) visualizer.Hidden = on;
            if (on)
            {
                _hiddenForRoomView.Clear();
                Scene scene = theme != null ? SceneManager.GetSceneByName(theme.environmentScene) : default;
                if (scene.IsValid() && scene.isLoaded)
                {
                    foreach (var root in scene.GetRootGameObjects())
                    {
                        if (!root.activeSelf) continue;
                        root.SetActive(false);
                        _hiddenForRoomView.Add(root);
                    }
                }
                UnityEngine.Rendering.XRSRPSettings.occlusionMeshScale = 1f;
                Camera cam = Camera.main;
                if (cam != null)
                {
                    cam.clearFlags = CameraClearFlags.SolidColor;
                    cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                }
            }
            else
            {
                foreach (var go in _hiddenForRoomView)
                    if (go != null) go.SetActive(true);
                _hiddenForRoomView.Clear();
                UseEnvironmentSky();
            }
        }

        /// <summary>Moves the rig so the real keyboard sits on the mount, then the virtual keyboard onto it.</summary>
        public void Align()
        {
            Transform mount = _environment != null ? _environment.pianoMount : null;

            if (!calibration.HasCalibration || trackingSpace == null)
            {
                // Nothing to line up with (editor without headset): just show the keyboard at the mount.
                if (mount != null) keyboard.transform.SetPositionAndRotation(mount.position, mount.rotation);
                return;
            }

            Pose calib = calibration.TrackingPose;
            if (mount != null)
            {
                Transform rigRoot = trackingSpace.root;
                // Want: rigRoot * (rigRoot⁻¹ * trackingSpace) * calib = mount.
                Matrix4x4 rootToTracking = rigRoot.worldToLocalMatrix * trackingSpace.localToWorldMatrix;
                Matrix4x4 calibM = Matrix4x4.TRS(calib.position, calib.rotation, Vector3.one);
                Matrix4x4 mountM = Matrix4x4.TRS(mount.position, mount.rotation, Vector3.one);
                Matrix4x4 root = mountM * calibM.inverse * rootToTracking.inverse;
                rigRoot.SetPositionAndRotation(root.GetColumn(3), root.rotation);
            }
            keyboard.transform.SetPositionAndRotation(
                trackingSpace.TransformPoint(calib.position),
                trackingSpace.rotation * calib.rotation);
        }
    }
}
