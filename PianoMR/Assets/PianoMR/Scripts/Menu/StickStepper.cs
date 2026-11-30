using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PianoMR
{
    /// <summary>
    /// Turns thumbstick left / right (either controller, or the arrow keys in the editor) into value
    /// changes: one step on a tap, then a speed that grows while the stick is held. Used by the
    /// menu rows you edit with the stick. Call <see cref="Enable"/> / <see cref="Disable"/> from the
    /// owner's OnEnable / OnDisable and <see cref="Dispose"/> from OnDestroy.
    /// </summary>
    public class StickStepper : IDisposable
    {
        readonly InputAction _adjust;
        int _dir;
        float _since;

        public StickStepper()
        {
            _adjust = new InputAction("Adjust", InputActionType.Value, expectedControlType: "Vector2");
            _adjust.AddBinding("<XRController>{LeftHand}/{Primary2DAxis}");
            _adjust.AddBinding("<XRController>{RightHand}/{Primary2DAxis}");
            _adjust.AddBinding("<Gamepad>/leftStick");
            _adjust.AddCompositeBinding("2DVector").With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
        }

        public void Enable() => _adjust.Enable();
        public void Disable() => _adjust.Disable();
        public void Dispose() => _adjust.Dispose();

        /// <summary>Forget the current push (call when editing starts or stops).</summary>
        public void Reset() => _dir = 0;

        /// <summary>
        /// The change for this frame: ±<paramref name="step"/> when the stick is pushed, then, after
        /// <paramref name="holdDelay"/>, a speed going from holdSpeed.x to holdSpeed.y (per second).
        /// </summary>
        public float Read(float step, Vector2 holdSpeed, float holdDelay = 0.35f)
        {
            float x = _adjust.ReadValue<Vector2>().x;
            int dir = x > 0.6f ? 1 : x < -0.6f ? -1 : (Mathf.Abs(x) < 0.35f ? 0 : _dir);
            float delta = 0f;
            float now = Time.unscaledTime;
            if (dir != 0 && dir != _dir)
            {
                _since = now;
                delta = dir * step;
            }
            else if (dir != 0 && now - _since > holdDelay)
            {
                float t = Mathf.Clamp01((now - _since - holdDelay) / 2f);
                delta = dir * Mathf.Lerp(holdSpeed.x, holdSpeed.y, t) * Time.unscaledDeltaTime;
            }
            _dir = dir;
            return delta;
        }
    }
}
