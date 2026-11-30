using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace PianoMR
{
    /// <summary>
    /// Leaves a song scene for the main menu: hold B or Y on a controller for a moment (so a
    /// bump while playing does nothing), or press Escape in the editor. <see cref="ThemeLoader"/>
    /// adds it to Core by itself.
    /// </summary>
    public class BackToMenuShortcut : MonoBehaviour
    {
        [Tooltip("How long B / Y must be held (seconds).")]
        [SerializeField] float holdTime = 1f;

        InputAction _hold, _escape;
        float _heldSince = -1f;

        void Awake()
        {
            _hold = new InputAction("BackToMenu", InputActionType.Button);
            _hold.AddBinding("<XRController>{LeftHand}/{SecondaryButton}");  // Y
            _hold.AddBinding("<XRController>{RightHand}/{SecondaryButton}"); // B
            _hold.AddBinding("<Gamepad>/buttonEast");
            _escape = new InputAction("BackToMenuKey", InputActionType.Button, "<Keyboard>/escape");
        }

        void OnEnable()
        {
            _hold.Enable();
            _escape.Enable();
        }

        void OnDisable()
        {
            _hold.Disable();
            _escape.Disable();
        }

        void OnDestroy()
        {
            _hold.Dispose();
            _escape.Dispose();
        }

        void Update()
        {
            if (_escape.WasPressedThisFrame())
            {
                Leave();
                return;
            }
            if (!_hold.IsPressed()) _heldSince = -1f;
            else if (_heldSince < 0f) _heldSince = Time.unscaledTime;
            else if (Time.unscaledTime - _heldSince >= holdTime) Leave();
        }

        void Leave()
        {
            enabled = false;
            if (Application.CanStreamedLevelBeLoaded(MainMenu.MenuScene)) SceneManager.LoadScene(MainMenu.MenuScene);
        }
    }
}
