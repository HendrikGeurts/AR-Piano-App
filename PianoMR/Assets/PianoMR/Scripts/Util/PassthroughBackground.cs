using UnityEngine;

namespace PianoMR
{
    /// <summary>
    /// For scenes that show passthrough everywhere: makes every enabled camera under this object
    /// clear to transparent black, so the passthrough layer behind the app shows through
    /// wherever nothing virtual is drawn. Done at runtime as well as in the scene file, so a
    /// changed prefab or setup tool can't quietly turn the room grey.
    /// </summary>
    public class PassthroughBackground : MonoBehaviour
    {
        void Awake()
        {
            foreach (var cam in GetComponentsInChildren<Camera>(true))
            {
                if (!cam.enabled) continue;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            }
        }
    }
}
