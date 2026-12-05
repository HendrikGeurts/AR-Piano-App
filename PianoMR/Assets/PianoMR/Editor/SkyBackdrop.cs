using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// A painted backdrop (ChatGPT, from an environment's concept image) on a curved screen round the player's eye
    /// (the PlayerView object), so from the piano it shows exactly as painted, its horizon at eye level, plus the 360-degree
    /// sky made from the same painting (it shows past the screen's edges and in reflections). tools/blender/sky_backdrop.py
    /// makes the files in Environments/&lt;Name&gt;/: Backdrop/Backdrop_&lt;name&gt;.png, Backdrop/Backdrop_Layout.json
    /// and Sky/Sky_Backdrop360.png. Used by each environment's "Place Sky Backdrop" menu.
    /// </summary>
    public static class SkyBackdrop
    {
        /// <summary>How the painting is framed; written by sky_backdrop.py, which lines the 360 sky up with it.</summary>
        [System.Serializable]
        public class Layout
        {
            public float widthDeg = 70f;     // how wide it is, seen from the eye
            public float yawDeg = 0f;        // where its centre is, degrees right of straight ahead
            public float horizonDeg = 0f;    // where its horizon appears, degrees above eye level
            public float horizon = 0.35f;    // the horizon's height in the painting, from its bottom
            public float[] haze;             // the painting's haze just above the horizon (sRGB), if measured
        }

        public class Settings
        {
            public string backdropTexture;   // relative to the environment folder, e.g. "Backdrop/Backdrop_X.png"
            public string skyTexture = "Sky/Sky_Backdrop360.png";
            public string layoutFile = "Backdrop/Backdrop_Layout.json";
            public string backdropMaterial;  // e.g. "Materials/M_X_Backdrop.mat"
            public string skyMaterial;       // e.g. "Materials/M_X_Sky.mat"
            public string meshFile = "Meshes/SkyBackdrop.asset";
            public float radius = 60f;
            public float brightness = 0.9f;  // only used when the material is first made; then it's yours
            public Color? fog;               // null = keep the scene's fog colour
        }

        /// <summary>Places (or updates) "Sky Backdrop" under <paramref name="world"/>, sets the scene's sky (and fog) and
        /// saves nothing: the caller saves the scene. Null if the files are missing.</summary>
        public static GameObject Place(Scene scene, Transform world, string root, Settings s, out Layout layout)
        {
            layout = new Layout();
            var painting = ImportPainting($"{root}/{s.backdropTexture}");
            var sky = AssetDatabase.LoadAssetAtPath<Texture2D>($"{root}/{s.skyTexture}");
            if (painting == null || sky == null)
            {
                Debug.LogError($"[PianoMR] Backdrop files not found in {root} ({s.backdropTexture}, {s.skyTexture}). " +
                               "Run tools/blender/sky_backdrop.py first.");
                return null;
            }
            string layoutPath = $"{root}/{s.layoutFile}";
            if (System.IO.File.Exists(layoutPath)) JsonUtility.FromJsonOverwrite(System.IO.File.ReadAllText(layoutPath), layout);

            // the material
            var shader = Shader.Find("PianoMR/Backdrop");
            var mat = AssetDatabase.LoadAssetAtPath<Material>($"{root}/{s.backdropMaterial}");
            if (mat == null)
            {
                EnsureFolder(root, s.backdropMaterial);
                mat = new Material(shader) { name = System.IO.Path.GetFileNameWithoutExtension(s.backdropMaterial) };
                mat.SetFloat("_Brightness", s.brightness);
                AssetDatabase.CreateAsset(mat, $"{root}/{s.backdropMaterial}");
            }
            mat.shader = shader;
            mat.SetTexture("_MainTex", painting);
            EditorUtility.SetDirty(mat);

            // the curved screen, centred on the eye
            var eye = world.root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "PlayerView");
            Vector3 centre = eye != null ? new Vector3(0f, eye.position.y, eye.position.z) : new Vector3(0f, 1.2f, 0f);
            var mesh = BuildScreen((float)painting.height / painting.width, layout, s.radius);
            EnsureFolder(root, s.meshFile);
            string meshPath = $"{root}/{s.meshFile}";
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

            // a reflection probe has to see the screen
            var probe = world.Find("Reflection Probe")?.GetComponent<ReflectionProbe>();
            if (probe != null) { Undo.RecordObject(probe, "Sky backdrop"); probe.farClipPlane = Mathf.Max(probe.farClipPlane, s.radius * 1.6f); }

            // the 360-degree sky from the same painting, lined up with the screen (Skybox/Panoramic, rotation 0 looks
            // at u = 0.25, which is where sky_backdrop.py put the painting's centre)
            var skyMat = AssetDatabase.LoadAssetAtPath<Material>($"{root}/{s.skyMaterial}");
            if (skyMat == null)
            {
                EnsureFolder(root, s.skyMaterial);
                skyMat = new Material(Shader.Find("Skybox/Panoramic")) { name = System.IO.Path.GetFileNameWithoutExtension(s.skyMaterial) };
                AssetDatabase.CreateAsset(skyMat, $"{root}/{s.skyMaterial}");
            }
            Undo.RecordObject(skyMat, "Sky backdrop");
            skyMat.shader = Shader.Find("Skybox/Panoramic");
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
            if (s.fog.HasValue) RenderSettings.fogColor = s.fog.Value;
            if (previous.IsValid() && previous != scene) SceneManager.SetActiveScene(previous);

            Selection.activeGameObject = go;
            Debug.Log($"[PianoMR] Sky backdrop placed ({layout.widthDeg} deg wide, turned {layout.yawDeg}, horizon at " +
                      $"{layout.horizonDeg} deg, {s.radius} m out, centred on {centre}); sky set to match the painting" +
                      (s.fog.HasValue ? ", fog too." : "."));
            return go;
        }

        /// <summary>A cylinder section round the origin facing it, widthDeg wide and centred yawDeg right of +Z, as tall as
        /// the painting's aspect asks, its horizon line (horizon up the painting) horizonDeg above the origin's height.
        /// UV (0,0) = the painting's bottom left.</summary>
        static Mesh BuildScreen(float aspect, Layout layout, float radius)
        {
            const int segments = 64;
            float theta = layout.widthDeg * Mathf.Deg2Rad;
            float height = radius * theta * aspect;
            float yh = radius * Mathf.Tan(layout.horizonDeg * Mathf.Deg2Rad);
            float y0 = yh - layout.horizon * height, y1 = yh + (1f - layout.horizon) * height;
            var verts = new Vector3[(segments + 1) * 2];
            var uvs = new Vector2[verts.Length];
            var tris = new int[segments * 6];
            for (int i = 0; i <= segments; i++)
            {
                float u = (float)i / segments;
                float a = (u - 0.5f) * theta + layout.yawDeg * Mathf.Deg2Rad;  // left (-X) to right (+X), seen from the eye
                var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * radius;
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

        static void EnsureFolder(string root, string file)
        {
            string dir = System.IO.Path.GetDirectoryName(file)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(dir) || AssetDatabase.IsValidFolder($"{root}/{dir}")) return;
            AssetDatabase.CreateFolder(root, dir);
        }
    }
}
