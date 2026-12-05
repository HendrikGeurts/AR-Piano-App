using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Renders an environment from the seat, to check the composition without the headset: the scene
    /// plus stand-in keys and a few note bars in the theme's colours (not saved). Writes PNGs to
    /// tools/previews/ in the repo: <c>&lt;prefix&gt;_seat</c> (looking at the keys, roughly what the
    /// recording shows), <c>_ahead</c> (looking up and out) and <c>_overview</c> (from above, behind).
    /// Works headless:
    ///   Unity.exe -batchmode -quit -projectPath ... -executeMethod PianoMR.EditorTools.ScenePreview.BuildAndRenderClairDeLune
    /// </summary>
    public static class ScenePreview
    {
        const int Size = 1200;

        [MenuItem("PianoMR/Environments/Clair de Lune/Render Previews", false, 2)]
        public static void RenderClairDeLune() =>
            Render("Assets/PianoMR/Environments/ClairDeLune/Env_ClairDeLune.unity",
                "Assets/PianoMR/Themes/Theme_ClairDeLune.asset", "clairdelune");

        /// <summary>Headless: builds the Clair de Lune blockout and Scene Selection, then renders the previews.</summary>
        public static void BuildAndRenderClairDeLune()
        {
            ClairDeLuneSetup.Build();
            RenderClairDeLune();
        }

        public static void Render(string scenePath, string themePath, string prefix)
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            var env = Object.FindAnyObjectByType<EnvironmentRoot>();
            if (env == null || env.pianoMount == null)
            {
                Debug.LogError("[PianoMR] " + scenePath + " has no EnvironmentRoot with a PianoMount.");
                return;
            }
            Transform mount = env.pianoMount;
            var theme = AssetDatabase.LoadAssetAtPath<SongTheme>(themePath);
            var temp = new GameObject("Preview Only");
            AddKeysAndBars(temp.transform, mount, theme);

            string outDir = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(Application.dataPath)), "tools", "previews");
            Directory.CreateDirectory(outDir);
            float w = 52 * KeyboardLayout.StandardWhiteKeyWidth;
            Vector3 eye = mount.TransformPoint(ClairDeLuneSetup.EyeInKeyboard);
            Shoot(Path.Combine(outDir, prefix + "_seat.png"), eye, mount.TransformPoint(new Vector3(w / 2, -0.06f, 0.42f)), 90f);
            Shoot(Path.Combine(outDir, prefix + "_ahead.png"), eye, eye + ClairDeLuneSetup.Direction(0f, 4f), 90f);
            Shoot(Path.Combine(outDir, prefix + "_overview.png"), new Vector3(-6.5f, 6.5f, -7.5f), new Vector3(0.8f, 0f, 1.6f), 60f);

            Object.DestroyImmediate(temp);
            Debug.Log("[PianoMR] Previews written to " + outDir);
        }

        static void Shoot(string path, Vector3 eye, Vector3 target, float fov)
        {
            var go = new GameObject("Preview Camera");
            var cam = go.AddComponent<Camera>();
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.02f;
            cam.farClipPlane = 1000f;
            cam.clearFlags = CameraClearFlags.Skybox;

            var rt = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            var resolved = new RenderTexture(Size, Size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var request = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, request)) RenderPipeline.SubmitRenderRequest(cam, request);
            else
            {
                cam.targetTexture = rt;
                cam.Render();
                cam.targetTexture = null;
            }
            Graphics.Blit(rt, resolved);

            var previous = RenderTexture.active;
            RenderTexture.active = resolved;
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
            tex.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(path, tex.EncodeToPNG());

            Object.DestroyImmediate(tex);
            rt.Release();
            resolved.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(resolved);
            Object.DestroyImmediate(go);
            Debug.Log("[PianoMR] Preview: " + path);
        }

        /// <summary>Stand-in keys at the mount and a handful of note bars sliding out.</summary>
        static void AddKeysAndBars(Transform parent, Transform mount, SongTheme theme)
        {
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var white = new Material(lit) { color = new Color(0.86f, 0.86f, 0.84f) };
            var black = new Material(lit) { color = new Color(0.03f, 0.03f, 0.03f) };
            white.SetFloat("_Smoothness", 0.4f);
            black.SetFloat("_Smoothness", 0.5f);
            var keys = new GameObject("Keys").transform;
            keys.SetParent(mount, false);
            keys.SetParent(parent, true);

            float ww = KeyboardLayout.StandardWhiteKeyWidth;
            for (int note = KeyboardLayout.A0; note <= KeyboardLayout.C8; note++)
            {
                bool isBlack = KeyboardLayout.IsBlack(note);
                float x = KeyboardLayout.KeyCenterX(KeyboardLayout.A0, note, ww);
                float width = isBlack ? ww * KeyboardLayout.BlackKeyWidthRatio : ww - 0.001f;
                float len = isBlack ? KeyboardLayout.StandardBlackKeyLength : KeyboardLayout.StandardWhiteKeyLength;
                float top = isBlack ? KeyboardLayout.StandardBlackKeyHeight : 0f;
                var k = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(k.GetComponent<Collider>());
                k.transform.SetParent(keys, false);
                k.transform.localPosition = new Vector3(x, top - 0.01f, KeyboardLayout.StandardWhiteKeyLength - len / 2f);
                k.transform.localScale = new Vector3(width, 0.02f, len);
                k.GetComponent<MeshRenderer>().sharedMaterial = isBlack ? black : white;
            }

            if (theme == null) return;
            var bars = new GameObject("Bars").transform;
            bars.SetParent(mount, false);
            bars.localPosition = new Vector3(0f, theme.streamHeight, KeyboardLayout.StandardWhiteKeyLength + 0.004f);
            bars.SetParent(parent, true);
            var rnd = new System.Random(3);
            int[] melody = { 64, 68, 71, 73, 76, 75, 73, 71, 68, 66, 64, 61, 63, 64 };
            int[] bass = { 37, 44, 49, 52, 56, 40, 47, 52 };
            for (int i = 0; i < melody.Length + bass.Length; i++)
            {
                int note = i < melody.Length ? melody[i] : bass[i - melody.Length];
                float near = i < melody.Length ? i * 0.42f : (i - melody.Length) * 0.75f + 0.1f;
                float length = 0.08f + (float)rnd.NextDouble() * (i < melody.Length ? 0.35f : 0.6f);
                var mat = new Material(unlit) { color = theme.GetColor(note, 0.4f + 0.6f * (float)rnd.NextDouble()) };
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Object.DestroyImmediate(q.GetComponent<Collider>());
                q.transform.SetParent(bars, false);
                q.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                q.transform.localPosition = new Vector3(KeyboardLayout.KeyCenterX(KeyboardLayout.A0, note, ww), 0f, near + length / 2f);
                q.transform.localScale = new Vector3(KeyboardLayout.KeyWidth(note, ww) * theme.barWidthScale, length, 1f);
                q.GetComponent<MeshRenderer>().sharedMaterial = mat;
            }
        }
    }
}
