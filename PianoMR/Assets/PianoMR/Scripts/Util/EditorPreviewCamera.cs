using UnityEngine;
using UnityEngine.XR;

namespace PianoMR
{
    /// <summary>
    /// A plain camera for pressing Play without a headset: it sits where a player would and looks
    /// at the keyboard, so you can play notes on the computer keyboard and watch the bars.
    /// Turns itself off as soon as a headset is active.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class EditorPreviewCamera : MonoBehaviour
    {
        [SerializeField] PianoKeyboard keyboard;
        [Tooltip("Head position relative to the middle of the keyboard's front edge (meters).")]
        [SerializeField] Vector3 headOffset = new Vector3(0f, 0.45f, -0.45f);
        [SerializeField] Vector3 lookOffset = new Vector3(0f, 0.35f, 0.3f);

        void Start()
        {
            if (XRSettings.isDeviceActive)
            {
                gameObject.SetActive(false);
                return;
            }
            GetComponent<Camera>().depth = 10; // render on top of a rig camera that isn't tracking
        }

        void LateUpdate()
        {
            if (keyboard == null) return;
            Transform k = keyboard.transform;
            Vector3 center = new Vector3(keyboard.TotalWidth * 0.5f, 0f, 0f);
            transform.position = k.TransformPoint(center + headOffset);
            transform.rotation = Quaternion.LookRotation(k.TransformPoint(center + lookOffset) - transform.position, k.up);
        }
    }
}
