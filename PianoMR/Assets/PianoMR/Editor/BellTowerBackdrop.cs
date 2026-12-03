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
    /// screen 60 m out, centred on the player's eye (the PlayerView object), so from the piano it fills the arch exactly
    /// as painted, its horizon at eye level. tools/blender/sky_backdrop.py makes the files: Backdrop/Backdrop_BellsOfMoscow.png
    /// and Sky/Sky_Backdrop360.png, a 360-degree sky from the same painting that lines up with the backdrop (it shows
    /// past the screen's edges and in reflections). Sets the sky to it and the fog to the painting's haze.
    /// Run Generate Lighting afterwards so the reflections pick up the new sky.
    /// </summary>
    public static class BellTowerBackdrop
    {
        const string BackdropTexture = "Backdrop/Backdrop_BellsOfMoscow.png";
        const string SkyTexture = "Sky/Sky_Backdrop360.png";
        const string BackdropMaterial = "Materials/M_BoM_Backdrop.mat";
        const string SkyMaterial = "Materials/M_BoM_Sky.mat";

        const string LayoutFile = "Backdrop/Backdrop_Layout.json";

        /// <summary>How the painting is framed; written by sky_backdrop.py, which lines the 360 sky up with it.</summary>
        [System.Serializable]
        class Layout
        {
            public float widthDeg = 70f;     // how wide it is, seen from the eye
            public float yawDeg = 0f;        // where its centre is, degrees right of straight ahead
            public float horizonDeg = 0f;   // where its horizon appears, degrees above eye level
            public float horizon = 0.35f;    // the horizon's height in the painting, from its bottom
        }

        const float Radius = 60f;
        const float Brightness = 0.9f;
        // The painting's haze just above the far skyline (#6457A7, printed by sky_backdrop.py), darkened: the fog
        // only has to tint the far end of the floor and the arch towards the backdrop, not light it up.
        static readonly Color Fog = new Color(0.393f, 0.342f, 0.653f) * 0.6f;

        [MenuItem("PianoMR/Environments/Bell Tower: Place Sky Backdrop")]
        public static void Place()
        {
            if (!BellTowerBlockout.OpenScene(out var scene, out var env)) return;
            string root = System.IO.Path.GetDirectoryName(scene.path).Replace('\\', '/');
            var painting = ImportPainting($"{root}/{BackdropTexture}");
            var sky = AssetDatabase.LoadAssetAtPath<Texture2D>($"{root}/{SkyTexture}");
            if (painting == null || sky == null)
            {
                Debug.LogError("[PianoMR] Backdrop files not found. Run tools/blender/sky_backdrop.py first.");
                return;
            }
            var world = env.transform.Find("World") ?? env.transform;
            var layout = new Layout();
            string layoutPath = $"{root}/{LayoutFile}";
            if (System.IO.File.Exists(layoutPath)) JsonUtility.FromJsonOverwrite(System.IO.File.ReadAllText(layoutPath), layout);

            // the material
            var shader = Shader.Find("PianoMR/Backdrop");
            var mat = AssetDatabase.LoadAssetAtPath<Material>($"{root}/{BackdropMaterial}");
            if (mat == null)
            {
                mat = new Material(shader) { name = "M_BoM_Backdrop" };
                mat.SetFloat("_Brightness", Brightness);
                AssetDatabase.CreateAsset(mat, $"{root}/{BackdropMaterial}");
            }
            mat.shader = shader;
            mat.SetTexture("_MainTex", painting);
            EditorUtility.SetDirty(mat);

            // the curved screen, centred on the eye
            var eye = world.root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "PlayerView");
            Vector3 centre = eye != null ? new Vector3(0f, eye.position.y, eye.position.z) : new Vector3(0f, 1.2f, 0f);
            var mesh = BuildScreen((float)painting.height / painting.width, layout);
            string meshFolder = root + "/Meshes";
            if (!AssetDatabase.IsValidFolder(meshFolder)) AssetDatabase.CreateFolder(root, "Meshes");
            string meshPath = meshFolder + "/SkyBackdrop.asset";
            var meshAsset = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (meshAsset == null) { AssetDatabase.CreateAsset(mesh, meshPath); meshAsset = mesh; }
            else { mesh.name = meshAsset.name; EditorUtility.CopySerialized(mesh, meshAsset); EditorUtility.SetDirty(meshAsset); }

            var go = world.Find("Sky Backdrop")?.gameObject;
            if (go == null)
            {
                go = new GameObject("Sky Backdrop");
                go.transform.SetParent(world, false);
                Undo.RegisterCreatedObjectUndo(go, "Sky backdrop");
            }
            Undo.RecordObject(go.transform, "Sky backdrop");
            go.transform.position = centre;
            go.transform.rotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            var mf = go.GetComponent<MeshFilter>();
            if (mf == null) mf = Undo.AddComponent<MeshFilter>(go);
            var mr = go.GetComponent<MeshRenderer>();
            if (mr == null) mr = Undo.AddComponent<MeshRenderer>(go);
            Undo.RecordObject(mf, "Sky backdrop"); Undo.RecordObject(mr, "Sky backdrop");
            mf.sharedMesh = meshAsset;
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            mr.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.ReflectionProbeStatic); // in reflections, not in the bake

            // the reflection probe has to see 60 m out
            var probe = world.Find("Reflection Probe")?.GetComponent<ReflectionProbe>();
            if (probe != null) { Undo.RecordObject(probe, "Sky backdrop"); probe.farClipPlane = Mathf.Max(probe.farClipPlane, Radius * 1.6f); }

            // the 360-degree sky from the same painting, lined up with the screen (Skybox/Panoramic, rotation 0 looks
            // at u = 0.25, which is where sky_backdrop.py put the painting's centre)
            var skyMat = AssetDatabase.LoadAssetAtPath<Material>($"{root}/{SkyMaterial}");
            if (skyMat == null)
            {
                skyMat = new Material(Shader.Find("Skybox/Panoramic")) { name = "M_BoM_Sky" };
                AssetDatabase.CreateAsset(skyMat, $"{root}/{SkyMaterial}");
            }
            Undo.RecordObject(skyMat, "Sky backdrop");
            skyMat.SetTexture("_MainTex", sky);
            skyMat.SetFloat("_Mapping", 1f);
            skyMat.SetFloat("_ImageType", 0f);
            skyMat.SetFloat("_Rotation", 0f);
            skyMat.SetFloat("_Exposure", mat.GetFloat("_Brightness"));  // the same brightness as the screen
            skyMat.SetColor("_Tint", new Color(0.5f, 0.5f, 0.5f, 0.5f));  // 0.5 = unchanged
            EditorUtility.SetDirty(skyMat);
            AssetDatabase.SaveAssets();

            var previous = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(scene);
            RenderSettings.skybox = skyMat;
            RenderSettings.fogColor = Fog;
            if (previous.IsValid() && previous != scene) SceneManager.SetActiveScene(previous);

            Selection.activeGameObject = go;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[PianoMR] Sky backdrop placed ({layout.widthDeg} deg wide, turned {layout.yawDeg}, horizon at " +
                      $"{layout.horizonDeg} deg, {Radius} m out, centred on {centre}); sky and fog " +
                      "set to match the painting. Scene saved. Run Generate Lighting so reflections show the new sky.");
        }

        /// <summary>A cylinder section round the origin facing it, widthDeg wide and centred yawDeg right of +Z, as tall as
        /// the painting's aspect asks, its horizon line (horizon up the painting) horizonDeg above the origin's height.
        /// UV (0,0) = the painting's bottom left.</summary>
        static Mesh BuildScreen(float aspect, Layout layout)
        {
            const int segments = 64;
            float theta = layout.widthDeg * Mathf.Deg2Rad;
            float height = Radius * theta * aspect;
            float yh = Radius * Mathf.Tan(layout.horizonDeg * Mathf.Deg2Rad);
            float y0 = yh - layout.horizon * height, y1 = yh + (1f - layout.horizon) * height;
            var verts = new Vector3[(segments + 1) * 2];
            var uvs = new Vector2[verts.Length];
            var tris = new int[segments * 6];
            for (int i = 0; i <= segments; i++)
            {
                float u = (float)i / segments;
                float a = (u - 0.5f) * theta + layout.yawDeg * Mathf.Deg2Rad;  // left (-X) to right (+X), seen from the eye
                var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * Radius;
                verts[i * 2] = dir + Vector3.up * y0; uvs[i * 2] = new Vector2(u, 0f);
                verts[i * 2 + 1] = dir + Vector3.up * y1; uvs[i * 2 + 1] = new Vector2(u, 1f);
                if (i == segments) break;
                int b = i * 2, t = i * 6;
                // faces the centre (clockwise seen from inside)
                tris[t] = b; tris[t + 1] = b + 1; tris[t + 2] = b + 2;
                tris[t + 3] = b + 2; tris[t + 4] = b + 1; tris[t + 5] = b + 3;
            }
            var mesh = new Mesh { name = "SkyBackdrop", vertices = verts, uv = uvs, triangles = tris };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>The painting: sharp, with mipmaps (it's seen at a distance), clamped at the edges, up to 2048 on the Quest.</summary>
        static Texture2D ImportPainting(string path)
        {
            if (AssetImporter.GetAtPath(path) is TextureImporter ti)
            {
                var android = ti.GetPlatformTextureSettings("Android");
                bool changed = !ti.mipmapEnabled || ti.wrapMode != TextureWrapMode.Clamp || !android.overridden ||
                               android.maxTextureSize != 2048 || ti.npotScale != TextureImporterNPOTScale.None;
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = true;
                ti.mipmapEnabled = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.anisoLevel = 4;
                ti.npotScale = TextureImporterNPOTScale.None;
                ti.maxTextureSize = 2048;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                android.overridden = true; android.maxTextureSize = 2048;
                android.format = TextureImporterFormat.ASTC_4x4; android.compressionQuality = 100;
                ti.SetPlatformTextureSettings(android);
                if (changed) ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
