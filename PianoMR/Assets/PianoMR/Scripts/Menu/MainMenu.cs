using UnityEngine;
using UnityEngine.SceneManagement;

namespace PianoMR
{
    /// <summary>
    /// The actions behind the main menu's buttons. Each button's onPressed calls
    /// <see cref="OpenScene"/> with a scene name, or <see cref="Quit"/>.
    /// </summary>
    public class MainMenu : MonoBehaviour
    {
        public const string MenuScene = "MainMenu";
        public const string SceneSelectionScene = "SceneSelection";
        public const string TestModeScene = "TestMode";
        public const string CalibrationScene = "Calibration";
        public const string PassthroughScene = "Passthrough";
        /// <summary>The scene every song plays in; it loads the song's environment on top.</summary>
        public const string PlayScene = "Core";

        [SerializeField] MenuController menu;

        void Awake()
        {
            if (menu == null) menu = GetComponent<MenuController>();
        }

        /// <summary>Loads a scene from the build list, or says so on the menu if it isn't built yet.</summary>
        public void OpenScene(string sceneName)
        {
            if (Application.CanStreamedLevelBeLoaded(sceneName))
            {
                SceneManager.LoadScene(sceneName);
                return;
            }
            string what = menu != null && menu.LastPressed != null ? menu.LastPressed.Label : sceneName;
            Debug.Log($"[PianoMR] Scene '{sceneName}' is not in the build yet.");
            if (menu != null) menu.ShowStatus($"\"{what}\" isn't built yet.");
        }

        public void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
