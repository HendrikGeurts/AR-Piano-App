using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// The Bells of Moscow note particles: a gold flash where a bar starts, and while the key is held a rising
    /// column of twinkling sparkles and blue smoke wisps. Builds three greyscale textures (Textures/Particles), three
    /// materials on PianoMR/NoteParticleGlow, the prefab Prefabs/BoM_NoteParticles.prefab (a NoteParticles with
    /// the systems Glow, Sparkles and Wisps) and sets it as Theme_BellTower's noteParticles. It doesn't touch the
    /// scene. Rerun to reset the prefab; tune afterwards on the prefab (the NoteParticles rates, colours and sizes,
    /// and each system's Noise module for how much they swirl).
    /// </summary>
    public static class BellTowerNoteParticles
    {
        const string Root = "Assets/PianoMR/Environments/BellsOfMoscow";
        const string ThemePath = "Assets/PianoMR/Themes/Theme_BellTower.asset";

        [MenuItem("PianoMR/Environments/Bell Tower: Build Note Particles")]
        public static void Build()
        {
            var shader = Shader.Find("PianoMR/NoteParticleGlow");
            if (shader == null) { Debug.LogError("[PianoMR] Shader PianoMR/NoteParticleGlow not found."); return; }
            var glowTex = MakeTexture($"{Root}/Textures/Particles/Glow.png", 64, 64, GlowPixel);
            var starTex = MakeTexture($"{Root}/Textures/Particles/Sparkle.png", 64, 64, StarPixel);
            var wispTex = MakeTexture($"{Root}/Textures/Particles/Wisp.png", 128, 64, WispPixel);
            var glowMat = MakeMaterial($"{Root}/Materials/M_BoM_NoteGlow.mat", shader, glowTex, 1.2f, 0f);
            glowMat.SetFloat("_CameraOffset", 0.05f);     // the flash sits on the deck: keep it in front of it
            EditorUtility.SetDirty(glowMat);
            var starMat = MakeMaterial($"{Root}/Materials/M_BoM_NoteSparkle.mat", shader, starTex, 1.8f, 1f);
            var wispMat = MakeMaterial($"{Root}/Materials/M_BoM_NoteWisp.mat", shader, wispTex, 1.0f, 0f);
            AssetDatabase.SaveAssets();

            var root = new GameObject("BoM_NoteParticles");
            var np = root.AddComponent<NoteParticles>();

            // ---- the flash where the bar starts (and its softer glow while held)
            np.glow = NewSystem(root.transform, "Glow", 64);
            {
                var ps = np.glow;
                Fade(ps, new[] { (0f, 0f), (0.1f, 1f), (1f, 0f) }, Color.white, Color.white);
                var size = ps.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 1.25f)));
                Renderer(ps, glowMat, false);
            }

            // ---- sparkles: rise, swirl a little, turn from gold-white to blue, twinkle and fade
            np.sparkles = NewSystem(root.transform, "Sparkles", 2000);
            {
                var ps = np.sparkles;
                Noise(ps, 0.09f, 2.5f, 0.6f);
                Fade(ps, new[] { (0f, 0f), (0.06f, 1f), (0.6f, 0.9f), (1f, 0f) },
                     Color.white, new Color(0.55f, 0.65f, 1f));
                var size = ps.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.55f)));
                var drag = ps.limitVelocityOverLifetime;            // the press sparks slow down instead of flying off
                drag.enabled = true;
                drag.drag = 1.2f;
                drag.multiplyDragByParticleSize = false;
                drag.multiplyDragByParticleVelocity = false;
                Renderer(ps, starMat, true);
            }

            // ---- smoke wisps: only their trails are drawn, swirled by strong slow noise into ribbons
            np.wisps = NewSystem(root.transform, "Wisps", 100);
            {
                var ps = np.wisps;
                Noise(ps, 0.28f, 1.3f, 0.45f);
                Fade(ps, new[] { (0f, 0f), (0.15f, 1f), (0.65f, 0.8f), (1f, 0f) },
                     Color.white, new Color(0.7f, 0.6f, 1f));
                var trails = ps.trails;
                trails.enabled = true;
                trails.mode = ParticleSystemTrailMode.PerParticle;
                trails.ratio = 1f;
                trails.lifetime = 0.32f;
                trails.minVertexDistance = 0.01f;
                trails.worldSpace = true;
                trails.dieWithParticles = false;
                trails.textureMode = ParticleSystemTrailTextureMode.Stretch;
                trails.sizeAffectsWidth = true;
                trails.sizeAffectsLifetime = false;
                trails.inheritParticleColor = true;
                trails.widthOverTrail = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                    new Keyframe(0f, 0.25f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0.35f)));
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                          new[] { new GradientAlphaKey(0.3f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0f, 1f) });
                trails.colorOverTrail = g;
                var r = Renderer(ps, wispMat, false);
                r.renderMode = ParticleSystemRenderMode.None;
                r.trailMaterial = wispMat;
            }

            Directory.CreateDirectory($"{Root}/Prefabs");
            string path = $"{Root}/Prefabs/BoM_NoteParticles.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);

            var theme = AssetDatabase.LoadAssetAtPath<SongTheme>(ThemePath);
            if (theme != null)
            {
                Undo.RecordObject(theme, "Note particles");
                theme.noteParticles = prefab.GetComponent<NoteParticles>();
                EditorUtility.SetDirty(theme);
                AssetDatabase.SaveAssets();
            }
            else Debug.LogWarning($"[PianoMR] {ThemePath} not found: set the prefab as a theme's Note Particles yourself.");
            Selection.activeObject = prefab;
            Debug.Log($"[PianoMR] Note particles built: {path}, set on Theme_BellTower. Play the Bell Tower (or Test Mode " +
                      "with that theme) and press keys to see them. Tune them on the prefab.");
        }

        static ParticleSystem NewSystem(Transform parent, string name, int max)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.duration = 5f;
            main.playOnAwake = true;
            main.startSpeed = 0f;
            main.gravityModifier = 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = max;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var emission = ps.emission;
            emission.enabled = false;                                 // NoteParticles emits from code
            var shape = ps.shape;
            shape.enabled = false;
            return ps;
        }

        static void Noise(ParticleSystem ps, float strength, float frequency, float scroll)
        {
            var n = ps.noise;
            n.enabled = true;
            n.strength = strength;
            n.frequency = frequency;
            n.scrollSpeed = scroll;
            n.damping = true;
            n.octaveCount = 2;
            n.quality = ParticleSystemNoiseQuality.Medium;
        }

        /// <summary>Colour over lifetime: alpha keys (time, alpha), tint going from one colour to another.</summary>
        static void Fade(ParticleSystem ps, (float t, float a)[] alpha, Color from, Color to)
        {
            var c = ps.colorOverLifetime;
            c.enabled = true;
            var keys = new List<GradientAlphaKey>();
            foreach (var (t, a) in alpha) keys.Add(new GradientAlphaKey(a, t));
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(from, 0f), new GradientColorKey(to, 1f) }, keys.ToArray());
            c.color = g;
        }

        static ParticleSystemRenderer Renderer(ParticleSystem ps, Material material, bool twinkle)
        {
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.sortMode = ParticleSystemSortMode.None;
            r.minParticleSize = 0f;
            r.maxParticleSize = 0.25f;
            if (twinkle)       // each particle's own random number rides in TEXCOORD0.z for the twinkle
                r.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
                {
                    ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Color,
                    ParticleSystemVertexStream.UV, ParticleSystemVertexStream.StableRandomX,
                });
            return r;
        }

        static Material MakeMaterial(string path, Shader shader, Texture2D tex, float intensity, float twinkle)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader) { name = Path.GetFileNameWithoutExtension(path) };
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = shader;
            m.SetTexture("_MainTex", tex);
            m.SetFloat("_Intensity", intensity);
            m.SetFloat("_Twinkle", twinkle);
            m.SetFloat("_TwinkleSpeed", 7f);
            m.enableInstancing = false;
            EditorUtility.SetDirty(m);
            return m;
        }

        // ---- textures: greyscale (red channel used), black at the borders

        static float GlowPixel(float u, float v)
        {
            float dx = u * 2f - 1f, dy = v * 2f - 1f, r2 = dx * dx + dy * dy;
            float edge = Mathf.Clamp01(1f - Mathf.Sqrt(r2));
            return Mathf.Clamp01(Mathf.Exp(-r2 / 0.06f) * 0.75f + Mathf.Exp(-r2 / 0.3f) * 0.35f) * edge * edge;
        }

        static float StarPixel(float u, float v)
        {
            float dx = Mathf.Abs(u * 2f - 1f), dy = Mathf.Abs(v * 2f - 1f), r2 = dx * dx + dy * dy;
            float edge = Mathf.Clamp01(1f - Mathf.Sqrt(r2));
            float core = Mathf.Exp(-r2 / 0.012f);
            float spikes = 0.7f * (Mathf.Exp(-dx / 0.035f - dy / 0.45f) + Mathf.Exp(-dy / 0.035f - dx / 0.45f));
            float halo = 0.22f * Mathf.Exp(-r2 / 0.12f);
            return Mathf.Clamp01(core + spikes + halo) * edge * edge;
        }

        /// <summary>u along the trail (0 at the particle), v across it: a soft band of fine smoky strands.</summary>
        static float WispPixel(float u, float v)
        {
            float across = v - 0.5f;
            float band = Mathf.Exp(-across * across / 0.045f);
            float strands = 0f;
            for (int i = 0; i < 4; i++)
            {
                float c = 0.22f * Mathf.Sin(u * (5f + 3f * i) + i * 1.9f) * (0.4f + 0.6f * u);
                float d = across - c * 0.6f;
                strands += Mathf.Exp(-d * d / (0.0012f + 0.0025f * i)) * (0.5f - 0.08f * i);
            }
            float smoke = 0.6f + 0.4f * Mathf.PerlinNoise(u * 9f, v * 5f);
            float ends = Mathf.SmoothStep(0f, 1f, u / 0.08f) * Mathf.SmoothStep(0f, 1f, (1f - u) / 0.25f);
            float sides = Mathf.SmoothStep(0f, 1f, Mathf.Min(v, 1f - v) / 0.15f);
            return Mathf.Clamp01((band * 0.45f + strands) * smoke) * ends * sides;
        }

        static Texture2D MakeTexture(string path, int w, int h, System.Func<float, float, float> pixel)
        {
            if (!File.Exists(path))
            {
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float g = pixel((x + 0.5f) / w, (y + 0.5f) / h);
                    tex.SetPixel(x, y, new Color(g, g, g, g));
                }
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);
            }
            if (AssetImporter.GetAtPath(path) is TextureImporter ti &&
                (ti.sRGBTexture || ti.wrapMode != TextureWrapMode.Clamp || ti.textureCompression != TextureImporterCompression.Uncompressed))
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = false;
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.mipmapEnabled = true;
                ti.textureCompression = TextureImporterCompression.Uncompressed;   // tiny; keeps the soft gradients clean
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
