using UnityEngine;

namespace PianoMR
{
    /// <summary>
    /// Keeps a world-space panel centred in front of the player's head. It follows head yaw and
    /// pitch smoothly (a stiff spring, not rigidly locked) so it stays readable and easy to point
    /// at while you look around. Roll is ignored, so the panel stays level.
    /// </summary>
    public class HeadFollow : MonoBehaviour
    {
        [Tooltip("The head / centre-eye camera. Uses Camera.main when empty.")]
        [SerializeField] Transform head;
        [Tooltip("Distance from the eyes to the panel (meters).")]
        [SerializeField] float distance = 1.1f;
        [Tooltip("Moves the panel up (+) or down (-) from the line of sight (meters).")]
        [SerializeField] float verticalOffset = -0.05f;
        [Tooltip("How quickly the panel catches up with the head. Higher = stiffer.")]
        [SerializeField] float followSpeed = 6f;
        [Tooltip("The panel only starts moving once the head has turned this far away from it. 0 = always centred.")]
        [SerializeField] float deadZoneDegrees = 0f;
        [Tooltip("How far the panel follows when you look down. Small values keep it at eye level " +
                 "while you look at the keys.")]
        [SerializeField] float maxPitchDown = 50f;
        [Tooltip("How far the panel follows when you look up.")]
        [SerializeField] float maxPitchUp = 50f;

        Vector3 _dir, _goal;
        bool _snap = true;

        void OnEnable() => _snap = true;

        void LateUpdate()
        {
            if (head == null)
            {
                var cam = Camera.main;
                if (cam == null) return;
                head = cam.transform;
            }

            Vector3 e = head.rotation.eulerAngles;
            float pitch = Mathf.Clamp(Mathf.DeltaAngle(0f, e.x), -maxPitchUp, maxPitchDown); // +x = looking down
            Vector3 target = Quaternion.Euler(pitch, e.y, 0f) * Vector3.forward;

            if (_snap)
            {
                _dir = _goal = target;
                _snap = false;
            }
            else
            {
                if (Vector3.Angle(_goal, target) > deadZoneDegrees) _goal = target;
                _dir = Vector3.Slerp(_dir, _goal, 1f - Mathf.Exp(-followSpeed * Time.unscaledDeltaTime));
            }

            Quaternion rot = Quaternion.LookRotation(_dir, Vector3.up);
            transform.SetPositionAndRotation(head.position + _dir * distance + rot * Vector3.up * verticalOffset, rot);
        }
    }
}
