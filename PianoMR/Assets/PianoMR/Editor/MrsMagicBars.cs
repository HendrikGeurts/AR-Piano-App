using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Mrs Magic step 9, the note bars: see-through glass with bright glowing edges, a hot golden glow where the bar
    /// leaves its key, pink fading to lilac and a golden cap at the far end (M_MM_NoteBarGlass, PianoMR/NoteBarGlass,
    /// the theme's overlay; M_MM_NoteBarStencil, PianoMR/NoteBarStencil, only marks the bars for the passthrough
    /// cutout); a soft halo with a few golden twinkles
    /// (M_MM_NoteBarGlow, PianoMR/NoteBarGlow); their light on the grass and flowers below (M_MM_NoteBarLight,
    /// PianoMR/NoteBarLightMap, read by the grass shader); and a golden flash with sparkles rising where a bar leaves
    /// its key (Prefabs/MM_NoteParticles). Sets them all on Theme_MrsMagic.
    /// The materials and the prefab are made once and then kept, so tune them on the assets (Environments/MrsMagic/
    /// Materials, Prefabs); "Reset Note Bars" makes them afresh. "Render Bar Previews" shows a phrase of bars from
    /// the seat and two other angles (mrsmagic_bars_*.png in tools/blender/previews) without playing.
    /// </summary>
    public static class MrsMagicBars
    {
        const string Root = "Assets/PianoMR/Environments/MrsMagic";
        const string ThemePath = "Assets/PianoMR/Themes/Theme_MrsMagic.asset";

        static readonly Color Pink = new Color(0.95f, 0.52f, 0.80f);
        static readonly Color Lilac = new Color(0.62f, 0.50f, 0.98f);
        static readonly Color Gold = new Color(1.0f, 0.70f, 0.38f);
        static readonly Color Warm = new Color(1.0f, 0.93f, 0.82f);

        [MenuItem("PianoMR/Environments/Mrs Magic/Note Bars", false, 12)]
        public static void Build() => Build(false);

        [MenuItem("PianoMR/Environments/Mrs Magic/Reset Note Bars", false, 13)]
        public static void Reset() => Build(true);

        static void Build(bool reset)
        {
            var body = Mat("M_MM_NoteBarStencil", "PianoMR/NoteBarStencil", reset, m => { });
            var glass = Mat("M_MM_NoteBarGlass", "PianoMR/NoteBarGlass", reset, m =>
            {
                m.SetColor("_BaseColor", Pink);
                m.SetColor("_FarColor", Lilac);
                m.SetColor("_GoldColor", Gold);
                m.SetColor("_CoreColor", Warm);
                m.SetFloat("_Opacity", 0.07f);        // clear glass: the lid and flowers show through
                m.SetFloat("_Body", 0.22f);
                m.SetFloat("_Hot", 3f);               // brightest where it leaves the key
                m.SetFloat("_HotLength", 0.08f);
                m.SetFloat("_WarmLength", 0.45f);
            });
            var glow = Mat("M_MM_NoteBarGlow", "PianoMR/NoteBarGlow", reset, m =>
            {
                m.SetColor("_BaseColor", Pink);
                m.SetColor("_GoldColor", Gold);
                m.SetColor("_CoreColor", new Color(1f, 0.88f, 0.62f));
                m.SetFloat("_GlowPad", 0.014f);
                m.SetFloat("_GlowPadNear", 0.002f);
                m.SetFloat("_GlowFalloff", 0.0045f);
                m.SetFloat("_GlowStrength", 0.8f);
                m.SetFloat("_RibbonStrength", 0f);      // the aurora's ribbons are Bell Tower's
                m.SetFloat("_DustStrength", 0.6f);      // a few golden twinkles round the bar
                m.SetFloat("_AnimSpeed", 0.6f);
            });
            var light = Mat("M_MM_NoteBarLight", "PianoMR/NoteBarLightMap", reset, m =>
            {
                m.SetColor("_GoldColor", Gold);
                m.SetFloat("_PoolStrength", 4f);
            });
            var particles = Particles(reset);
            if (body == null || glass == null || glow == null || light == null) return;

            var theme = AssetDatabase.LoadAssetAtPath<SongTheme>(ThemePath);
            if (theme == null) { Debug.LogError($"[PianoMR] {ThemePath} not found."); return; }
            Undo.RecordObject(theme, "Note bars");
            theme.barMaterial = body;
            theme.barGlowMaterial = glow;
            theme.barOverlayMaterial = glass;
            theme.barLightMapMaterial = light;
            theme.lightPoolMaterial = null;             // the grass hides the ground: the light goes on the grass instead
            theme.barLightMapLength = 12f;
            theme.colorProperty = "_BaseColor";
            if (reset || theme.noteParticles == null)
            {
                theme.barColor = Pink;
                theme.velocityHighlight = new Color(1f, 0.86f, 0.72f);
                theme.velocityInfluence = 0.35f;
                theme.cornerRadius = 0.005f;
                theme.barWidthScale = 0.9f;
            }
            theme.noteParticles = particles;
            EditorUtility.SetDirty(theme);
            AssetDatabase.SaveAssets();
            Debug.Log("[PianoMR] Mrs Magic note bars set on Theme_MrsMagic: M_MM_NoteBarGlass (+ M_MM_NoteBarStencil), M_MM_NoteBarGlow, " +
                      "M_MM_NoteBarLight (light on the grass and flowers), Prefabs/MM_NoteParticles.");
            RenderPreviews();
        }

        static Material Mat(string name, string shaderName, bool reset, System.Action<Material> init)
        {
            var shader = Shader.Find(shaderName);
            if (shader == null) { Debug.LogError($"[PianoMR] Shader {shaderName} not found."); return null; }
            string path = $"{Root}/Materials/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool fresh = m == null;
            if (fresh) { m = new Material(shader) { name = name }; AssetDatabase.CreateAsset(m, path); }
            if (fresh || reset)
            {
                m.shader = shader;
                foreach (var p in new[] { "_GlowPad", "_GlowStrength", "_PoolStrength" })   // back to the shader's defaults first
                    if (m.HasProperty(p)) m.SetFloat(p, shader.GetPropertyDefaultFloatValue(shader.FindPropertyIndex(p)));
                init(m);
                m.enableInstancing = true;
                EditorUtility.SetDirty(m);
            }
            return m;
        }

        /// <summary>Prefabs/MM_NoteParticles: a golden flash where a bar starts and, while the key is held, a few
        /// golden and pale pink sparkles drifting up (no smoke: a light, airy meadow).</summary>
        static NoteParticles Particles(bool reset)
        {
            string path = $"{Root}/Prefabs/MM_NoteParticles.prefab";
            var existing = AssetDatabase.LoadAssetAtPath<NoteParticles>(path);
            if (existing != null && !reset) return existing;
            var shader = Shader.Find("PianoMR/NoteParticleGlow");
            if (shader == null) { Debug.LogError("[PianoMR] Shader PianoMR/NoteParticleGlow not found."); return null; }
            var glowTex = BellTowerNoteParticles.MakeTexture($"{Root}/Textures/Particles/Glow.png", 64, 64, BellTowerNoteParticles.GlowPixel);
            var starTex = BellTowerNoteParticles.MakeTexture($"{Root}/Textures/Particles/Sparkle.png", 64, 64, BellTowerNoteParticles.StarPixel);
            var glowMat = BellTowerNoteParticles.MakeMaterial($"{Root}/Materials/M_MM_NoteGlow.mat", shader, glowTex, 1.0f, 0f);
            glowMat.SetFloat("_CameraOffset", 0.05f);     // the flash sits at the deck's edge: keep it in front of it
            EditorUtility.SetDirty(glowMat);
            var starMat = BellTowerNoteParticles.MakeMaterial($"{Root}/Materials/M_MM_NoteSparkle.mat", shader, starTex, 4.5f, 1f);
            AssetDatabase.SaveAssets();

            var root = new GameObject("MM_NoteParticles");
            var np = root.AddComponent<NoteParticles>();
            np.glow = BellTowerNoteParticles.NewSystem(root.transform, "Glow", 64);
            {
                var ps = np.glow;
                BellTowerNoteParticles.Fade(ps, new[] { (0f, 0f), (0.12f, 1f), (1f, 0f) }, Color.white, Color.white);
                var size = ps.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 1.3f)));
                BellTowerNoteParticles.Renderer(ps, glowMat, false);
            }
            np.sparkles = BellTowerNoteParticles.NewSystem(root.transform, "Sparkles", 3000);
            {
                var ps = np.sparkles;
                BellTowerNoteParticles.Noise(ps, 0.06f, 1.8f, 0.4f);
                BellTowerNoteParticles.Fade(ps, new[] { (0f, 0f), (0.08f, 1f), (0.6f, 0.85f), (1f, 0f) },
                                            Color.white, new Color(0.85f, 0.75f, 1f));      // drifting off lilac
                var size = ps.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.5f)));
                var drag = ps.limitVelocityOverLifetime;
                drag.enabled = true;
                drag.drag = 1.5f;
                drag.multiplyDragByParticleSize = false;
                drag.multiplyDragByParticleVelocity = false;
                BellTowerNoteParticles.Renderer(ps, starMat, true);
            }
            np.wisps = null;
            // plenty of them, big enough to read in the video, starting along the bar and drifting out with it
            np.pressColor = new Color(1f, 0.8f, 0.55f);
            np.pressGlowSize = 0.12f;
            np.pressSparks = 45;
            np.pressSparkSpeed = 0.35f;
            np.sparkleRate = 170f;
            np.heldGlowRate = 20f;
            np.heldGlowSize = 0.07f;
            np.riseSpeed = new Vector2(0.03f, 0.12f);
            np.sparkleLifetime = new Vector2(2f, 3.5f);
            np.sparkleSize = new Vector2(0.006f, 0.02f);
            np.sparkleColor = new Color(1f, 0.88f, 0.9f);
            np.goldColor = new Color(1f, 0.78f, 0.4f);
            np.goldShare = 0.75f;
            np.wispRate = 0f;
            np.spawnLength = 0.4f;
            np.streamDrift = 0.35f;

            Directory.CreateDirectory($"{Root}/Prefabs");
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab.GetComponent<NoteParticles>();
        }

        // ------------------------------------------------------------------ previews

        /// <summary>One bar of the preview phrase: the note, where its near and far ends are (m behind the keys),
        /// how hard it was struck, and whether its key is still down.</summary>
        struct PreviewBar
        {
            public int note; public float near, far, velocity; public bool held;
            public PreviewBar(int n, float a, float b, float v, bool h = false) { note = n; near = a; far = b; velocity = v; held = h; }
        }

        // A phrase played over the last ~15 s at 0.8 m/s: a chord still held at the keys, a melody running out over
        // the meadow, slow bass notes, the oldest bars far out over the clouds.
        static readonly PreviewBar[] Phrase =
        {
            new PreviewBar(60, 0f, 0.42f, 0.7f, true), new PreviewBar(64, 0f, 0.42f, 0.6f, true),
            new PreviewBar(67, 0f, 0.42f, 0.65f, true), new PreviewBar(72, 0f, 0.18f, 0.9f, true),
            new PreviewBar(48, 0.25f, 1.35f, 0.6f),
            new PreviewBar(76, 0.55f, 0.85f, 0.75f), new PreviewBar(74, 0.95f, 1.2f, 0.6f),
            new PreviewBar(72, 1.3f, 1.62f, 0.7f), new PreviewBar(71, 1.75f, 1.95f, 0.5f),
            new PreviewBar(69, 2.05f, 2.6f, 0.8f), new PreviewBar(65, 2.1f, 2.6f, 0.55f), new PreviewBar(41, 1.9f, 3.4f, 0.6f),
            new PreviewBar(77, 2.9f, 3.2f, 0.7f), new PreviewBar(79, 3.4f, 3.75f, 0.85f), new PreviewBar(81, 3.9f, 4.5f, 0.9f),
            new PreviewBar(53, 3.8f, 5.0f, 0.5f), new PreviewBar(84, 4.8f, 5.05f, 0.6f), new PreviewBar(83, 5.2f, 5.45f, 0.55f),
            new PreviewBar(79, 5.6f, 6.3f, 0.7f), new PreviewBar(76, 5.7f, 6.3f, 0.6f), new PreviewBar(43, 5.5f, 7.2f, 0.6f),
            new PreviewBar(72, 6.7f, 7.0f, 0.6f), new PreviewBar(74, 7.3f, 7.7f, 0.65f), new PreviewBar(67, 8.0f, 8.9f, 0.7f),
            new PreviewBar(64, 9.2f, 9.6f, 0.5f), new PreviewBar(60, 9.9f, 10.8f, 0.6f), new PreviewBar(36, 9.0f, 11.5f, 0.5f),
            new PreviewBar(71, 11.4f, 11.8f, 0.6f), new PreviewBar(69, 12.2f, 12.9f, 0.6f),
        };

        [MenuItem("PianoMR/Environments/Mrs Magic/Render Bar Previews", false, 14)]
        public static void RenderPreviews()
        {
            if (!MrsMagicBlockout.OpenScene(out _, out var env) || env.pianoMount == null) return;
            var theme = AssetDatabase.LoadAssetAtPath<SongTheme>(ThemePath);
            if (theme == null || theme.barMaterial == null) { Debug.LogError("[PianoMR] Run Mrs Magic > Note Bars first."); return; }
            var mount = env.pianoMount;
            var temp = new GameObject("Bar Preview (temp)") { hideFlags = HideFlags.DontSave };
            try
            {
                temp.transform.SetParent(mount, false);
                StandInKeys(temp.transform);
                var stream = new GameObject("NoteBars").transform;
                stream.SetParent(temp.transform, false);
                stream.localPosition = new Vector3(0f, theme.streamHeight, KeyboardLayout.StandardWhiteKeyLength + 0.004f);
                stream.localRotation = Quaternion.Euler(theme.slopeAngle, 0f, 0f);

                bool overlay = theme.barOverlayMaterial != null && theme.barGlowMaterial != null;
                var mesh = NoteBarVisualizer.BuildRoundedBar(false, overlay);
                var poolMesh = NoteBarVisualizer.BuildRoundedBar(true);
                var props = new MaterialPropertyBlock();
                var bars = new List<(Transform t, Color c)>();
                float ww = KeyboardLayout.StandardWhiteKeyWidth;
                foreach (var b in Phrase)
                {
                    var go = new GameObject("Bar " + b.note) { hideFlags = HideFlags.DontSave };
                    go.transform.SetParent(stream, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var r = go.AddComponent<MeshRenderer>();
                    r.sharedMaterials = overlay ? new[] { theme.barMaterial, theme.barGlowMaterial, theme.barOverlayMaterial }
                        : theme.barGlowMaterial != null ? new[] { theme.barMaterial, theme.barGlowMaterial } : new[] { theme.barMaterial };
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    Color c = theme.GetColor(b.note, b.velocity);
                    props.Clear();
                    props.SetColor(theme.colorProperty, c);
                    props.SetFloat("_CornerRadius", theme.cornerRadius);
                    r.SetPropertyBlock(props);
                    float lift = KeyboardLayout.IsBlack(b.note) ? 0.004f : 0f;
                    go.transform.localPosition = new Vector3(KeyboardLayout.KeyCenterX(KeyboardLayout.A0, b.note, ww), lift, b.near);
                    go.transform.localScale = new Vector3(KeyboardLayout.KeyWidth(b.note, ww) * theme.barWidthScale, 1f, b.far - b.near);
                    bars.Add((go.transform, c));
                }

                if (theme.barLightMapMaterial != null)
                {
                    NoteBarLightMap.Begin(stream, 52 * ww, theme.barLightMapLength);
                    var mp = new MaterialPropertyBlock();
                    foreach (var (t, c) in bars)
                    {
                        mp.SetColor(theme.colorProperty, c);
                        mp.SetFloat("_CornerRadius", theme.cornerRadius);
                        NoteBarLightMap.Draw(poolMesh, t.localToWorldMatrix, theme.barLightMapMaterial, mp);
                    }
                    NoteBarLightMap.End();
                    SaveMap(NoteBarLightMap.Map);
                }

                if (theme.noteParticles != null)
                {
                    var np = Object.Instantiate(theme.noteParticles, stream, false);
                    np.gameObject.hideFlags = HideFlags.DontSave;
                    foreach (var b in Phrase)
                        if (b.held) np.NoteOn(b.note, new Vector3(KeyboardLayout.KeyCenterX(KeyboardLayout.A0, b.note, ww), 0f, 0f),
                                              KeyboardLayout.KeyWidth(b.note, ww), b.velocity);
                    // 1.5 s of the chord held: the strike's sparks and the sparkles rising off the bars since
                    var systems = np.GetComponentsInChildren<ParticleSystem>();
                    const float dt = 1f / 30f;
                    for (int i = 0; i < 45; i++)
                    {
                        np.Advance(dt);
                        foreach (var ps in systems) ps.Simulate(dt, false, false, false);
                    }
                }

                MrsMagicVolumetricClouds.RenderPreviews("bars");
                Vector3 P(float x, float y, float z) => mount.TransformPoint(new Vector3(x, y, z));
                Quaternion Look(Vector3 from, Vector3 to) => Quaternion.LookRotation(to - from, Vector3.up);
                var eye = P(0.35f, 0.32f, -0.2f);
                MrsMagicVolumetricClouds.RenderShot("bars_close", eye, Look(eye, P(0.62f, -0.12f, 1.2f)), 60f);
                eye = P(-1.4f, 0.15f, 1.2f);
                MrsMagicVolumetricClouds.RenderShot("bars_meadow", eye, Look(eye, P(0.7f, -0.35f, 3.5f)), 60f);
            }
            finally
            {
                Object.DestroyImmediate(temp);
                NoteBarLightMap.Off();
            }
        }

        /// <summary>Plain keys where the real ones are (in the video passthrough shows them), so the bars read.</summary>
        static void StandInKeys(Transform parent)
        {
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var white = new Material(lit) { color = new Color(0.9f, 0.89f, 0.86f), hideFlags = HideFlags.DontSave };
            var black = new Material(lit) { color = new Color(0.03f, 0.03f, 0.03f), hideFlags = HideFlags.DontSave };
            white.SetFloat("_Smoothness", 0.45f);
            black.SetFloat("_Smoothness", 0.55f);
            float ww = KeyboardLayout.StandardWhiteKeyWidth;
            for (int note = KeyboardLayout.A0; note <= KeyboardLayout.C8; note++)
            {
                bool isBlack = KeyboardLayout.IsBlack(note);
                float x = KeyboardLayout.KeyCenterX(KeyboardLayout.A0, note, ww);
                float width = isBlack ? ww * KeyboardLayout.BlackKeyWidthRatio : ww - 0.001f;
                float len = isBlack ? KeyboardLayout.StandardBlackKeyLength : KeyboardLayout.StandardWhiteKeyLength;
                float top = isBlack ? KeyboardLayout.StandardBlackKeyHeight : 0f;
                var k = GameObject.CreatePrimitive(PrimitiveType.Cube);
                k.hideFlags = HideFlags.DontSave;
                Object.DestroyImmediate(k.GetComponent<Collider>());
                k.transform.SetParent(parent, false);
                k.transform.localPosition = new Vector3(x, top - 0.01f, KeyboardLayout.StandardWhiteKeyLength - len / 2f);
                k.transform.localScale = new Vector3(width, 0.02f, len);
                k.GetComponent<MeshRenderer>().sharedMaterial = isBlack ? black : white;
            }
        }

        /// <summary>The light map as a picture (mrsmagic_bars_lightmap.png; the keys at the bottom), to check it.</summary>
        static void SaveMap(RenderTexture map)
        {
            if (map == null) return;
            var rt = RenderTexture.GetTemporary(map.width, map.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(map, rt);
            var was = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(map.width, map.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, map.width, map.height), 0, 0);
            tex.Apply();
            RenderTexture.active = was;
            RenderTexture.ReleaseTemporary(rt);
            string dir = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(Application.dataPath)), "tools", "blender", "previews");
            File.WriteAllBytes(Path.Combine(dir, "mrsmagic_bars_lightmap.png"), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }
    }
}
