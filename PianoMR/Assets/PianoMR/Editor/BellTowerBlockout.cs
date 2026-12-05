using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Places the grey-box blockout of the snowstorm bell tower (step 2 of the build guide, layout v2 from the
    /// second concept image, fitted to the real recording frame) into
    /// Env_BellTower: plain cubes and cylinders at real size under Environment/World/Blockout, so
    /// scale and distances can be checked in the headset before anything is modelled. Only adds
    /// that one object (plus three grey materials); the user builds the real scene by hand.
    /// Undo (Ctrl+Z) removes it again. World space: origin = floor under the middle of the keys,
    /// +Z straight ahead, +Y up, meters; the keys' front edge is at z = 0.35, 0.74 m up.
    /// </summary>
    public static class BellTowerBlockout
    {
        internal const string SceneName = "Env_BellTower";

        /// <summary>Env_BellTower, opened if it isn't loaded yet, with its EnvironmentRoot. False if missing or cancelled.</summary>
        internal static bool OpenScene(out Scene scene, out EnvironmentRoot env)
        {
            env = null;
            scene = SceneManager.GetSceneByName(SceneName);
            if (!scene.isLoaded)
            {
                string path = AssetDatabase.FindAssets(SceneName + " t:Scene")
                    .Select(AssetDatabase.GUIDToAssetPath)
                    .FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == SceneName);
                if (path == null) { Debug.LogError("[PianoMR] " + SceneName + ".unity not found."); return false; }
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
                scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            }

            env = scene.GetRootGameObjects()
                .Select(g => g.GetComponentInChildren<EnvironmentRoot>(true)).FirstOrDefault(e => e != null);
            if (env == null) { Debug.LogError("[PianoMR] No EnvironmentRoot in " + SceneName + "."); return false; }
            return true;
        }

        [MenuItem("PianoMR/Environments/Bell Tower/Build Blockout", false, 1)]
        public static void Build()
        {
            if (!OpenScene(out var scene, out var env)) return;

            var world = env.transform.Find("World");
            if (world == null)
            {
                world = new GameObject("World").transform;
                world.SetParent(env.transform, false);
                Undo.RegisterCreatedObjectUndo(world.gameObject, "Bell Tower blockout");
            }

            var old = world.Find("Blockout");
            if (old != null)
            {
                if (!EditorUtility.DisplayDialog("Replace the blockout?",
                        "Env_BellTower already has a Blockout. Replace it with a fresh one? Your changes inside it are lost (Ctrl+Z brings it back).",
                        "Replace", "Cancel"))
                    return;
                Undo.DestroyObjectImmediate(old.gameObject);
            }

            // The Default world's floor and platform would sit inside the belfry floor.
            foreach (var leftover in new[] { "Floor", "Platform" })
            {
                var t = world.Find(leftover);
                if (t != null) Undo.DestroyObjectImmediate(t.gameObject);
            }

            string dir = Path.GetDirectoryName(scene.path).Replace('\\', '/') + "/Materials";
            Directory.CreateDirectory(dir);
            AssetDatabase.Refresh();
            var stone = GreyMaterial(dir, "M_Block_Stone", new Color(0.50f, 0.50f, 0.50f));
            var bronze = GreyMaterial(dir, "M_Block_Bronze", new Color(0.25f, 0.17f, 0.10f));
            var city = GreyMaterial(dir, "M_Block_City", new Color(0.18f, 0.20f, 0.27f));
            var snow = GreyMaterial(dir, "M_Block_Snow", new Color(0.85f, 0.86f, 0.92f));

            var root = new GameObject("Blockout").transform;
            root.SetParent(world, false);

            // Layout v2, measured from the second concept image for the real recording frame (head ~30 deg down,
            // ~80 deg FOV, top edge only ~10 deg above eye level). Percentages = where it lands in that frame.
            // ---- Belfry: 6.2 m wide inside, open along the whole front, floor edge 8 m ahead (27% from top).
            var belfry = Group(root, "Belfry");
            Cube(belfry, "Floor", stone, new Vector3(0f, -0.15f, 2.1f), new Vector3(7.8f, 0.3f, 11.8f));
            Cube(belfry, "Ceiling", stone, new Vector3(0f, 7.2f, 2.5f), new Vector3(7.8f, 0.4f, 12.6f));
            Cube(belfry, "Rear_Wall", stone, new Vector3(0f, 3.5f, -3.4f), new Vector3(7.8f, 7f, 0.8f));
            Cube(belfry, "Side_Wall_L", stone, new Vector3(-3.5f, 3.5f, 2.5f), new Vector3(0.8f, 7f, 12.6f));
            Cube(belfry, "Side_Wall_R", stone, new Vector3(3.5f, 3.5f, 2.5f), new Vector3(0.8f, 7f, 12.6f));
            // The top of the front opening: only seen when you look up, never in the recording.
            Cube(belfry, "Front_Lintel", stone, new Vector3(0f, 6.25f, 8.4f), new Vector3(6.2f, 1.5f, 0.8f));
            // Snowdrifts along both walls, running out to the open edge.
            Cube(belfry, "Drift_L", snow, new Vector3(-2.75f, 0.15f, 4.25f), new Vector3(0.7f, 0.3f, 7.5f));
            Cube(belfry, "Drift_R", snow, new Vector3(2.75f, 0.15f, 4.25f), new Vector3(0.7f, 0.3f, 7.5f));

            // ---- Bells hang low, so their rims just show along the top edge (5-11% from top).
            // Main bell 2.4 m wide, rim 1.6 m up; side bells 1.2 m wide, rim 1.45 m up. The bars pass under them at 0.74 m.
            var bells = Group(root, "Bells");
            Cylinder(bells, "Bell_Main", bronze, new Vector3(0f, 2.8f, 4.8f), 2.4f, 2.4f);
            Cylinder(bells, "Bell_L", bronze, new Vector3(-1.75f, 2.05f, 4.0f), 1.2f, 1.2f);
            Cylinder(bells, "Bell_R", bronze, new Vector3(1.75f, 2.05f, 4.0f), 1.2f, 1.2f);
            Cube(bells, "Beam_Main", bronze, new Vector3(0f, 4.3f, 4.8f), new Vector3(7.8f, 0.35f, 0.35f));
            Cube(bells, "Beam_Side", bronze, new Vector3(0f, 4.3f, 4.0f), new Vector3(7.8f, 0.35f, 0.35f));
            Cylinder(bells, "Hanger_L", bronze, new Vector3(-1.75f, 3.39f, 4.0f), 0.08f, 1.475f);
            Cylinder(bells, "Hanger_R", bronze, new Vector3(1.75f, 3.39f, 4.0f), 0.08f, 1.475f);
            // Bell ropes down to 0.4 m with the knot at the bottom, beside the lanterns (left/right ~19%, bottom ~27%).
            Cylinder(bells, "Rope_L", bronze, new Vector3(-2.45f, 2.26f, 4.8f), 0.06f, 3.725f);
            Cylinder(bells, "Rope_R", bronze, new Vector3(2.45f, 2.26f, 4.8f), 0.06f, 3.725f);

            // ---- Lanterns on the side walls, low enough to be in the shot (~12% from the sides, 7-16% from top).
            var lanterns = Group(root, "Lanterns");
            Cube(lanterns, "Lantern_L", stone, new Vector3(-2.95f, 1.45f, 5.5f), new Vector3(0.3f, 0.6f, 0.3f));
            Cube(lanterns, "Lantern_R", stone, new Vector3(2.95f, 1.45f, 5.5f), new Vector3(0.3f, 0.6f, 0.3f));

            // ---- City: ground 25 m below the belfry floor; cathedral ahead-right (~72% across, dome top ~6% from top).
            var landmark = Group(root, "City");
            Cube(landmark, "City_Ground", city, new Vector3(0f, -25.5f, 258f), new Vector3(600f, 1f, 500f));
            Cube(landmark, "Cathedral_Body", city, new Vector3(35f, -15f, 110f), new Vector3(25f, 20f, 25f));
            Cylinder(landmark, "Cathedral_Drum", city, new Vector3(35f, -1f, 110f), 10f, 8f);
            var dome = Primitive(PrimitiveType.Sphere, landmark, "Cathedral_Dome", city);
            dome.localPosition = new Vector3(35f, 7f, 110f);
            dome.localScale = new Vector3(12f, 14f, 12f);

            Undo.RegisterCreatedObjectUndo(root.gameObject, "Bell Tower blockout");
            Selection.activeGameObject = root.gameObject;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            LetBarsReachTheArch();
            Debug.Log("[PianoMR] Bell Tower blockout placed under Environment/World/Blockout and the scene saved.");
        }

        /// <summary>Temporary bar motion so the bars visibly fly off the open edge 8 m ahead (tuned for real in step 8).</summary>
        static void LetBarsReachTheArch()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:SongTheme"))
            {
                var theme = AssetDatabase.LoadAssetAtPath<SongTheme>(AssetDatabase.GUIDToAssetPath(guid));
                if (theme == null || theme.environmentScene != SceneName || theme.maxDistance >= 15f) continue;
                Undo.RecordObject(theme, "Bell Tower blockout");
                theme.maxDistance = 15f;
                theme.speed = Mathf.Max(theme.speed, 0.6f);
                EditorUtility.SetDirty(theme);
                AssetDatabase.SaveAssets();
                Debug.Log($"[PianoMR] {theme.name}: Max Distance 15, Speed {theme.speed} (temporary, so bars fly off the open edge).");
            }
        }

        static Transform Group(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        static Transform Primitive(PrimitiveType type, Transform parent, string name, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            go.isStatic = true;
            return go.transform;
        }

        static void Cube(Transform parent, string name, Material mat, Vector3 center, Vector3 size)
        {
            var t = Primitive(PrimitiveType.Cube, parent, name, mat);
            t.localPosition = center;
            t.localScale = size;
        }

        /// <summary>Unity's cylinder is 1 m wide and 2 m tall, so its y scale is half the height.</summary>
        static void Cylinder(Transform parent, string name, Material mat, Vector3 center, float diameter, float height)
        {
            var t = Primitive(PrimitiveType.Cylinder, parent, name, mat);
            t.localPosition = center;
            t.localScale = new Vector3(diameter, height * 0.5f, diameter);
        }

        static Material GreyMaterial(string dir, string name, Color color)
        {
            string path = $"{dir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat; // keep any colour you changed
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", 0.1f);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }
    }
}
