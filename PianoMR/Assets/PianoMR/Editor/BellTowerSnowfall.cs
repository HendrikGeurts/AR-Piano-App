using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Step 7 of the Bell Tower build: snow in the air, all on one wind blowing in from the arch (from +Z, a little
    /// from the right), in gusts. Three particle systems under World/Weather:
    /// <list type="bullet">
    /// <item>Snow Outside: falling past the tower between the arch and the painted city (9-30 m out), so the view has
    /// depth. Unlit and fogged, like the distance.</item>
    /// <item>Snow Blowing In: flakes coming in through the arch, drifting and sinking; lit by the lanterns. They stop
    /// at z = 3 m (an invisible plane) and fade before that, so nothing flies over the keys or your hands.</item>
    /// <item>Ground Drift: faint wisps of powder skimming the floor in from the arch.</item>
    /// </list>
    /// About 1,800 particles at most; fine on the Quest. Rerun to reset them; tweak counts and speeds afterwards
    /// in each system's inspector (Emission > Rate over Time, Velocity over Lifetime).
    /// </summary>
    public static class BellTowerSnowfall
    {
        const string FlakePath = "Textures/Snow/Flake.png";

        [MenuItem("PianoMR/Environments/Bell Tower/Place Falling Snow", false, 11)]
        public static void Place()
        {
            if (!BellTowerBlockout.OpenScene(out var scene, out var env)) return;
            string root = Path.GetDirectoryName(scene.path).Replace('\\', '/');
            var flake = FlakeTexture($"{root}/{FlakePath}");
            var unlit = ParticleMaterial($"{root}/Materials/M_BoM_SnowflakeFar.mat", "Universal Render Pipeline/Particles/Unlit", flake);
            var lit = ParticleMaterial($"{root}/Materials/M_BoM_Snowflake.mat", "Universal Render Pipeline/Particles/Simple Lit", flake);
            if (unlit == null || lit == null) return;
            AssetDatabase.SaveAssets();

            var world = env.transform.Find("World") ?? env.transform;
            var weather = world.Find("Weather");
            if (weather == null)
            {
                weather = new GameObject("Weather").transform;
                weather.SetParent(world, false);
                Undo.RegisterCreatedObjectUndo(weather.gameObject, "Falling snow");
            }

            // Where the blowing snow stops (facing the arch) and the floor: both end a flake's life.
            var stop = Marker(weather, "Snow Stop (z 3)", new Vector3(0f, 1.5f, 3f), Quaternion.Euler(90f, 0f, 0f));
            var floor = Marker(weather, "Snow Floor", new Vector3(0f, 0.01f, 4f), Quaternion.identity);
            var archPlane = Marker(weather, "Arch Plane (z 8.6)", new Vector3(0f, 1.5f, 8.6f), Quaternion.Euler(90f, 0f, 0f));

            // The first, near life-size look (the user liked it best), made a little more visible: flakes 1.5x their
            // first size, a bit more of them, and the lit flakes inside glow faintly so the dark room doesn't swallow
            // them. (A try with 3-4x bigger unlit flakes was too much.)

            // ---- outside: falling past the tower, seen through the arch
            var outside = NewSystem(weather, "Snow Outside", new Vector3(4f, 4f, 19.5f));
            Setup(outside, unlit, lit: false,
                  box: new Vector3(24f, 16f, 21f), lifetime: (10f, 14f), size: (0.045f, 0.09f),
                  vx: (-1.6f, -0.8f), vy: (-1.4f, -0.8f), vz: (-0.6f, -0.2f),
                  rate: 90f, max: 1200, noise: 0.5f, noiseFreq: 0.35f,
                  colour: new Color(0.82f, 0.82f, 0.96f, 0.9f), gustSeconds: 11f);
            Kill(outside, archPlane);                                  // never inside the belfry

            // ---- blowing in through the arch
            var blowing = NewSystem(weather, "Snow Blowing In", new Vector3(0f, 1.7f, 8.1f));
            Setup(blowing, lit, lit: true,
                  box: new Vector3(4.6f, 3.0f, 0.6f), lifetime: (3.5f, 5.5f), size: (0.018f, 0.039f),
                  vx: (-0.45f, 0.15f), vy: (-0.55f, -0.15f), vz: (-1.8f, -0.9f),
                  rate: 50f, max: 450, noise: 0.45f, noiseFreq: 0.8f,
                  colour: new Color(0.92f, 0.93f, 1f, 0.95f), gustSeconds: 9f, fadeOutFrom: 0.65f);
            Kill(blowing, stop, floor);

            // ---- powder skimming the floor
            var drift = NewSystem(weather, "Ground Drift", new Vector3(0f, 0.1f, 7.7f));
            Setup(drift, lit, lit: true,
                  box: new Vector3(4.4f, 0.16f, 0.8f), lifetime: (1.6f, 2.6f), size: (0.12f, 0.32f),
                  vx: (-0.35f, 0.25f), vy: (0.0f, 0.12f), vz: (-2.6f, -1.5f),
                  rate: 20f, max: 120, noise: 0.6f, noiseFreq: 1.2f,
                  colour: new Color(0.9f, 0.92f, 1f, 0.16f), gustSeconds: 9f, fadeOutFrom: 0.5f, gustContrast: 1.6f);
            Kill(drift, stop);

            Selection.activeGameObject = weather.gameObject;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[PianoMR] Falling snow placed under World/Weather (outside, blowing in, ground drift). Scene saved. " +
                      "Select a system and press Play in the Scene view's particle panel, or enter Play mode, to see it move.");
        }

        static ParticleSystem NewSystem(Transform parent, string name, Vector3 position)
        {
            var old = parent.Find(name);
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            var ps = go.AddComponent<ParticleSystem>();
            Undo.RegisterCreatedObjectUndo(go, "Falling snow");
            return ps;
        }

        static Transform Marker(Transform parent, string name, Vector3 position, Quaternion rotation)
        {
            var t = parent.Find(name);
            if (t == null)
            {
                t = new GameObject(name).transform;
                t.SetParent(parent, false);
                Undo.RegisterCreatedObjectUndo(t.gameObject, "Falling snow");
            }
            t.localPosition = position;
            t.localRotation = rotation;
            return t;
        }

        static void Setup(ParticleSystem ps, Material material, bool lit, Vector3 box, (float, float) lifetime,
                          (float, float) size, (float, float) vx, (float, float) vy, (float, float) vz, float rate,
                          int max, float noise, float noiseFreq, Color colour, float gustSeconds,
                          float fadeOutFrom = 0.75f, float gustContrast = 1f, float stretch = 0f)
        {
            var main = ps.main;
            main.duration = gustSeconds;
            main.loop = true;
            main.prewarm = true;                                   // already snowing when the scene starts
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime.Item1, lifetime.Item2);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(size.Item1, size.Item2);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, stretch > 0f ? 0f : Mathf.PI * 2f);
            main.startColor = colour;
            main.gravityModifier = 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = max;
            main.playOnAwake = true;

            // gusts: the rate swells and drops over each loop (same value at both ends, so it loops smoothly)
            var gust = new AnimationCurve(
                new Keyframe(0f, 0.6f), new Keyframe(0.15f, 1.0f), new Keyframe(0.3f, 0.5f), new Keyframe(0.55f, 1.6f),
                new Keyframe(0.7f, 0.7f), new Keyframe(0.85f, 1.15f), new Keyframe(1f, 0.6f));
            if (gustContrast != 1f)
            {
                var keys = gust.keys;
                for (int i = 0; i < keys.Length; i++) keys[i].value = Mathf.Max(0.05f, 1f + (keys[i].value - 1f) * gustContrast);
                gust.keys = keys;
            }
            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = new ParticleSystem.MinMaxCurve(rate, gust);

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = box;
            shape.position = Vector3.zero;
            shape.rotation = Vector3.zero;

            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(vx.Item1, vx.Item2);
            velocity.y = new ParticleSystem.MinMaxCurve(vy.Item1, vy.Item2);
            velocity.z = new ParticleSystem.MinMaxCurve(vz.Item1, vz.Item2);

            var n = ps.noise;
            n.enabled = true;
            n.strength = noise;
            n.frequency = noiseFreq;
            n.scrollSpeed = 0.35f;
            n.octaveCount = 1;
            n.quality = ParticleSystemNoiseQuality.Medium;

            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f),
                              new GradientAlphaKey(1f, fadeOutFrom), new GradientAlphaKey(0f, 1f) });
            fade.color = g;

            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = stretch > 0f ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            r.lengthScale = stretch > 0f ? stretch : 2f;
            r.velocityScale = 0f;
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = lit ? LightProbeUsage.BlendProbes : LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.sortMode = ParticleSystemSortMode.None;
            r.minParticleSize = 0f;
            r.maxParticleSize = 0.2f;
            EditorUtility.SetDirty(ps);
        }

        /// <summary>A flake dies where it crosses one of these planes (their up axis faces where the snow comes from).</summary>
        static void Kill(ParticleSystem ps, params Transform[] planes)
        {
            var c = ps.collision;
            c.enabled = true;
            c.type = ParticleSystemCollisionType.Planes;
            for (int i = 0; i < planes.Length; i++) c.SetPlane(i, planes[i]);
            c.lifetimeLoss = 1f;
            c.dampen = 0f;
            c.bounce = 0f;
            c.radiusScale = 0.01f;
            c.enableDynamicColliders = false;
            c.sendCollisionMessages = false;
        }

        static Material ParticleMaterial(string path, string shaderName, Texture2D flake)
        {
            var shader = Shader.Find(shaderName);
            if (shader == null) { Debug.LogError("[PianoMR] Shader not found: " + shaderName); return null; }
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader) { name = Path.GetFileNameWithoutExtension(path) };
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = shader;
            m.SetTexture("_BaseMap", flake);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);                                // alpha blended
            m.SetFloat("_ColorMode", 0f);                            // multiply by the particle colour
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_AlphaClip", 0f);
            m.SetFloat("_SoftParticlesEnabled", 0f);
            m.SetFloat("_CameraFadingEnabled", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.2f);
            if (m.HasProperty("_EmissionColor"))           // lit flakes: a faint glow, so the dark room doesn't swallow them
            {
                m.SetColor("_EmissionColor", new Color(0.16f, 0.16f, 0.2f));
                m.EnableKeyword("_EMISSION");
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>A soft round flake, 64 px: a bright core, a soft edge.</summary>
        static Texture2D FlakeTexture(string path)
        {
            if (!File.Exists(path))
            {
                const int n = 64;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - r);
                    a = a * a * (3f - 2f * a);                       // smooth falloff
                    a = Mathf.Clamp01(a * 1.4f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);
            }
            if (AssetImporter.GetAtPath(path) is TextureImporter ti &&
                (!ti.alphaIsTransparency || ti.wrapMode != TextureWrapMode.Clamp))
            {
                ti.sRGBTexture = true;
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.mipmapEnabled = true;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
