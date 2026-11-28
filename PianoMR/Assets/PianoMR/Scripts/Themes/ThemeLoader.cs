using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PianoMR
{
    /// <summary>
    /// Loads the active song's environment scene next to the core scene and lines the worlds up:
    /// the virtual environment stays where it was built, and the camera rig (tracking space) is
    /// moved so the calibrated real piano lands exactly on the environment's PianoMount.
    ///
    /// To switch songs, assign a different SongTheme here. In the editor you can also open the
    /// environment scene additively yourself; it is used as is.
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

        public SongTheme Theme => theme;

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
                }
                // The environment's skybox, fog and ambient light come from the active scene.
                SceneManager.SetActiveScene(scene);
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
        }

        void OnDestroy()
        {
            if (calibration != null) calibration.Calibrated -= Align;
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
