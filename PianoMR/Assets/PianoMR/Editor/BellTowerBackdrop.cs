using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// The view through the Bell Tower's arch: the painted backdrop (ChatGPT, from the concept image) on a curved
    /// screen 60 m out (SkyBackdrop does the work), centred on the player's eye (the PlayerView object), so from the piano it fills the arch exactly
    /// as painted, its horizon at eye level. tools/blender/sky_backdrop.py makes the files: Backdrop/Backdrop_BellsOfMoscow.png
    /// and Sky/Sky_Backdrop360.png, a 360-degree sky from the same painting that lines up with the backdrop (it shows
    /// past the screen's edges and in reflections). Sets the sky to it and the fog to the painting's haze.
    /// Run Generate Lighting afterwards so the reflections pick up the new sky.
    /// </summary>
    public static class BellTowerBackdrop
    {
        const float Radius = 60f;
        const float Brightness = 0.9f;
        // The painting's haze just above the far skyline (#6457A7, printed by sky_backdrop.py), darkened: the fog
        // only has to tint the far end of the floor and the arch towards the backdrop, not light it up.
        static readonly Color Fog = new Color(0.393f, 0.342f, 0.653f) * 0.6f;

        [MenuItem("PianoMR/Environments/Bell Tower/Place Sky Backdrop", false, 3)]
        public static void Place()
        {
            if (!BellTowerBlockout.OpenScene(out var scene, out var env)) return;
            string root = System.IO.Path.GetDirectoryName(scene.path).Replace('\\', '/');
            var world = env.transform.Find("World") ?? env.transform;
            var go = SkyBackdrop.Place(scene, world, root, new SkyBackdrop.Settings
            {
                backdropTexture = "Backdrop/Backdrop_BellsOfMoscow.png",
                backdropMaterial = "Materials/M_BoM_Backdrop.mat",
                skyMaterial = "Materials/M_BoM_Sky.mat",
                radius = Radius,
                brightness = Brightness,
                fog = Fog,
            }, out _);
            if (go == null) return;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[PianoMR] Bell Tower sky backdrop placed and the scene saved. Run Generate Lighting so reflections show the new sky.");
        }
    }
}
