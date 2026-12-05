using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Mrs Magic, the air over the meadow (step 10, atmosphere), following Atmosphere_Layout.json. Builds under
    /// World/Atmosphere (with <see cref="MeadowAtmosphere"/>):
    /// <list type="bullet">
    /// <item>Golden Glows: shining circles rising out of the meadow here and there (Shaders/MeadowGlow).</item>
    /// <item>Drifting Petals: pink, white and red petals tumbling along the wind (Shaders/MeadowPetal).</item>
    /// <item>Wind Streaks: thin strokes that draw themselves along curling paths, the way wind is drawn in animation
    /// (Shaders/WindStreak).</item>
    /// <item>Sun Flare: a lens flare from the sun, drawn by its shader on top of the picture (Shaders/SunFlare); PC
    /// renders only, MeadowAtmosphere switches it off on the Quest.</item>
    /// </list>
    /// Each is one static mesh (saved under Atmosphere/), moved by its shader on the environment's clock, so a frame of
    /// a take always looks the same and nothing is simulated. Renders previews (mrsmagic_atmosphere_*.png) and a 12 s
    /// clip from the recording angle (mrsmagic_atmosphere_motion.mp4).
    /// Headless: -executeMethod PianoMR.EditorTools.MrsMagicAtmosphere.Batch
    /// </summary>
    public static class MrsMagicAtmosphere
    {
        const string LayoutPath = MrsMagicBlockout.Dir + "/Atmosphere_Layout.json";
        const string MeshDir = MrsMagicBlockout.Dir + "/Atmosphere";
        const string MatDir = MrsMagicBlockout.Dir + "/Materials";

        [System.Serializable] class Layout { public int seed; public Glows glows; public Petals petals; public Streaks streaks; public Flare flare; }
        [System.Serializable] class Glows
        {
            public int count; public float radius, falloff, intensity, disc, halo;
            public float[] centre, keepOut, size, rise, period, sway, colors;
        }
        [System.Serializable] class Petals
        {
            public int count; public float clearTop;
            public float[] box, centre, height, length, speed, bob, spin, curl, colors, colorShares, clear;
        }
        [System.Serializable] class Streaks
        {
            public int count; public float loopShare, opacity, tail, drawShare;
            public float[] area, height, length, loop, period, width, drift;
        }
        [System.Serializable] class Flare { public float intensity, edgeFade; public float[] k, size, shape, stretch, colors; }

        [MenuItem("PianoMR/Environments/Mrs Magic/Atmosphere", false, 10)]
        public static void Run()
        {
            if (!Build()) return;
            MrsMagicVolumetricClouds.RenderPreviews("atmosphere", far: false);
        }

        /// <summary>Run, plus 12 s from the recording angle: mrsmagic_atmosphere_motion.mp4.</summary>
        public static void RunWithClip()
        {
            Run();
            MrsMagicVolumetricClouds.RenderMotion("atmosphere_motion", Quaternion.Euler(30f, 0f, 0f), 12f);
        }

        public static void Batch() => RunWithClip();

        static bool Build()
        {
            if (!MrsMagicBlockout.OpenScene(out var scene, out var env)) return false;
            var world = env.transform.Find("World") ?? env.transform;
            var ground = world.Find("Meadow Ground");
            if (ground == null) { Debug.LogError("[PianoMR] No Meadow Ground: run Mrs Magic > Meadow Ground first."); return false; }
            var grassMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/M_MM_Grass.mat");
            var windDir = grassMat != null ? grassMat.GetVector("_WindDir") : new Vector4(1f, 0.25f, 0f, 0f);
            var L = JsonUtility.FromJson<Layout>(File.ReadAllText(LayoutPath));
            Directory.CreateDirectory(MeshDir);

            var colliders = new List<MeshCollider>();
            foreach (var mf in ground.GetComponentsInChildren<MeshFilter>())
            {
                var go = new GameObject("c") { hideFlags = HideFlags.HideAndDontSave };
                go.transform.SetPositionAndRotation(mf.transform.position, mf.transform.rotation);
                go.transform.localScale = mf.transform.lossyScale;
                var c = go.AddComponent<MeshCollider>();
                c.sharedMesh = mf.sharedMesh;
                colliders.Add(c);
            }
            float GroundY(Vector2 p) => MrsMagicGrass.Hit(colliders, p, out var h) ? h.point.y : 0f;

            var rng = new System.Random(L.seed);
            float R() => (float)rng.NextDouble();
            float Range(float[] r) => Mathf.Lerp(r[0], r[1], R());
            var wind = new Vector3(windDir.x, 0f, windDir.y).normalized;
            var side = new Vector3(-wind.z, 0f, wind.x);

            Mesh glows, petals, streaks, flare;
            try
            {
                glows = BuildGlows(L.glows, colliders, R, Range);
                petals = BuildPetals(L.petals, wind, side, GroundY, R, Range);
                streaks = BuildStreaks(L.streaks, wind, side, GroundY, R, Range);
                flare = BuildFlare(L.flare);
            }
            finally { foreach (var c in colliders) Object.DestroyImmediate(c.gameObject); }

            var glowMat = Mat("M_MM_Glow", "PianoMR/Meadow Glow");
            glowMat.SetFloat("_Intensity", L.glows.intensity); glowMat.SetFloat("_Disc", L.glows.disc); glowMat.SetFloat("_Halo", L.glows.halo);
            var petalMat = Mat("M_MM_Petal", "PianoMR/Meadow Petal");
            petalMat.SetVector("_WindDir", windDir);
            petalMat.SetFloat("_Box", L.petals.box[0]);
            petalMat.SetVector("_Clear", new Vector4(L.petals.clear[0], L.petals.clear[1], L.petals.clear[2], L.petals.clear[3]));
            petalMat.SetFloat("_ClearTop", L.petals.clearTop);
            var streakMat = Mat("M_MM_WindStreak", "PianoMR/Wind Streak");
            streakMat.SetVector("_WindDir", windDir);
            streakMat.SetFloat("_Opacity", L.streaks.opacity); streakMat.SetFloat("_Tail", L.streaks.tail); streakMat.SetFloat("_DrawShare", L.streaks.drawShare);
            var flareMat = Mat("M_MM_SunFlare", "PianoMR/Sun Flare");
            flareMat.SetFloat("_Intensity", L.flare.intensity); flareMat.SetFloat("_EdgeFade", L.flare.edgeFade);
            AssetDatabase.SaveAssets();

            var old = world.Find("Atmosphere");
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
            var root = new GameObject("Atmosphere");
            Undo.RegisterCreatedObjectUndo(root, "Mrs Magic atmosphere");
            root.transform.SetParent(world, false);
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);   // the meshes are in world space
            var atmosphere = root.AddComponent<MeadowAtmosphere>();
            Part(root, "Golden Glows", glows, glowMat);
            Part(root, "Drifting Petals", petals, petalMat);
            Part(root, "Wind Streaks", streaks, streakMat);
            atmosphere.sunFlare = Part(root, "Sun Flare", flare, flareMat);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[PianoMR] Mrs Magic atmosphere: {L.glows.count} glows, {L.petals.count} petals, {L.streaks.count} wind strokes, " +
                      $"a sun flare of {L.flare.k.Length} elements. Scene saved.");
            return true;
        }

        static Renderer Part(GameObject root, string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = name == "Drifting Petals";
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return r;
        }

        // ----- the meshes -----

        static Mesh BuildGlows(Glows g, List<MeshCollider> colliders, System.Func<float> R, System.Func<float[], float> Range)
        {
            var pos = new List<Vector3>(); var nrm = new List<Vector3>(); var col = new List<Color>();
            var uv0 = new List<Vector2>(); var uv1 = new List<Vector2>(); var idx = new List<int>();
            var centre = new Vector2(g.centre[0], g.centre[1]);
            int placed = 0, tries = 0;
            while (placed < g.count && tries++ < g.count * 200)
            {
                float rad = g.radius * Mathf.Sqrt(R()), ang = R() * Mathf.PI * 2f;
                var p = centre + new Vector2(rad * Mathf.Cos(ang), rad * Mathf.Sin(ang));
                if (R() > 1f / (1f + (rad / g.falloff) * (rad / g.falloff))) continue;
                if (p.x > g.keepOut[0] && p.x < g.keepOut[2] && p.y > g.keepOut[1] && p.y < g.keepOut[3]) continue;
                if (!MrsMagicGrass.Hit(colliders, p, out var hit)) continue;
                var c = Pick(g.colors, null, R);
                c.a = R();
                var n = new Vector3(Range(g.period), Range(g.sway), 0f);
                var u1 = new Vector2(Range(g.size), Range(g.rise));
                int first = pos.Count;
                foreach (var corner in new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1) })
                { pos.Add(hit.point + Vector3.up * 0.03f); nrm.Add(n); col.Add(c); uv0.Add(corner); uv1.Add(u1); }
                idx.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
                placed++;
            }
            return Save("MM_Glows", pos, nrm, col, uv0, uv1, idx, new Bounds(new Vector3(0f, 2f, 3f), new Vector3(40f, 10f, 40f)));
        }

        static Mesh BuildPetals(Petals P, Vector3 wind, Vector3 side, System.Func<Vector2, float> groundY, System.Func<float> R, System.Func<float[], float> Range)
        {
            var pos = new List<Vector3>(); var nrm = new List<Vector3>(); var col = new List<Color>();
            var uv0 = new List<Vector2>(); var uv1 = new List<Vector2>(); var idx = new List<int>();
            var centre = new Vector3(P.centre[0], 0f, P.centre[1]);
            for (int i = 0; i < P.count; i++)
            {
                var p = centre + side * ((R() - 0.5f) * P.box[1]);
                p.y = groundY(new Vector2(p.x, p.z)) + Range(P.height);
                var c = Pick(P.colors, P.colorShares, R);
                c.a = R();
                var n = new Vector3(Range(P.bob), Range(P.spin) * (R() < 0.5f ? -1f : 1f), Range(P.curl));
                var u1 = new Vector2(Range(P.length), Range(P.speed));
                int first = pos.Count;
                for (int y = 0; y < 3; y++)
                    for (int x = 0; x < 3; x++)
                    { pos.Add(p); nrm.Add(n); col.Add(c); uv0.Add(new Vector2(x - 1f, y * 0.5f)); uv1.Add(u1); }
                for (int y = 0; y < 2; y++)
                    for (int x = 0; x < 2; x++)
                    {
                        int a = first + y * 3 + x;
                        idx.AddRange(new[] { a, a + 3, a + 1, a + 1, a + 3, a + 4 });
                    }
            }
            float reach = P.box[0] * 0.5f + P.box[1] * 0.5f + 2f;
            return Save("MM_Petals", pos, nrm, col, uv0, uv1, idx, new Bounds(centre + Vector3.up * 2f, new Vector3(reach * 2f, 8f, reach * 2f)));
        }

        static Mesh BuildStreaks(Streaks S, Vector3 wind, Vector3 side, System.Func<Vector2, float> groundY, System.Func<float> R, System.Func<float[], float> Range)
        {
            var pos = new List<Vector3>(); var nrm = new List<Vector3>(); var col = new List<Color>();
            var uv0 = new List<Vector2>(); var uv1 = new List<Vector2>(); var idx = new List<int>();
            const int points = 160, dense = 2000;
            for (int i = 0; i < S.count; i++)
            {
                var start = new Vector3(Mathf.Lerp(S.area[0], S.area[2], R()), 0f, Mathf.Lerp(S.area[1], S.area[3], R()));
                start.y = groundY(new Vector2(start.x, start.z)) + Range(S.height);
                float len = Range(S.length), wave = Mathf.Lerp(0.04f, 0.1f, R()), waves = Mathf.Lerp(0.8f, 1.6f, R()), wavePhase = R() * 6.28f;
                float bendSide = (R() - 0.5f) * 0.6f;
                bool loops = R() < S.loopShare;
                float loopR = Range(S.loop), loopAt = Mathf.Lerp(0.35f, 0.55f, R()), loopLen = 0.16f;
                float tilt = (R() - 0.5f) * 0.8f;   // the loop's plane leans sideways a little
                var loopUp = (Vector3.up + side * tilt).normalized;
                // the path sampled finely, then points spaced evenly along its length (a loop gets as many as it needs
                // to stay round; with points evenly in s it got a handful and looked like a hexagon)
                var fine = new Vector3[dense];
                for (int k = 0; k < dense; k++)
                {
                    float s = k / (dense - 1f);
                    var p = start + wind * (len * s) + Vector3.up * (wave * Mathf.Sin(s * waves * 6.28f + wavePhase))
                            + side * (bendSide * Mathf.Sin(s * Mathf.PI));
                    if (loops && s > loopAt && s < loopAt + loopLen)
                    {
                        float u = Mathf.SmoothStep(0f, 1f, (s - loopAt) / loopLen) * Mathf.PI * 2f;
                        p += wind * (-loopR * Mathf.Sin(u)) + loopUp * (loopR * (1f - Mathf.Cos(u)));
                    }
                    fine[k] = p;
                }
                var path = EvenlyAlong(fine, points);
                var c = new Color(Range(S.drift), 0f, 0f, R());
                var u1 = new Vector2(Range(S.period), Range(S.width));
                int first = pos.Count;
                for (int k = 0; k < points; k++)
                {
                    var tangent = (path[Mathf.Min(k + 1, points - 1)] - path[Mathf.Max(k - 1, 0)]).normalized;
                    float s = k / (points - 1f);
                    for (int sd = -1; sd <= 1; sd += 2)
                    { pos.Add(path[k]); nrm.Add(tangent); col.Add(c); uv0.Add(new Vector2(s, sd)); uv1.Add(u1); }
                    if (k > 0)
                    {
                        int a = first + (k - 1) * 2;
                        idx.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 });
                    }
                }
            }
            var mid = new Vector3((S.area[0] + S.area[2]) * 0.5f, 1f, (S.area[1] + S.area[3]) * 0.5f);
            return Save("MM_WindStreaks", pos, nrm, col, uv0, uv1, idx, new Bounds(mid, new Vector3(S.area[2] - S.area[0] + 14f, 6f, S.area[3] - S.area[1] + 14f)));
        }

        static Mesh BuildFlare(Flare F)
        {
            var pos = new List<Vector3>(); var nrm = new List<Vector3>(); var col = new List<Color>();
            var uv0 = new List<Vector2>(); var uv1 = new List<Vector2>(); var idx = new List<int>();
            for (int i = 0; i < F.k.Length; i++)
            {
                var c = new Color(F.colors[i * 3], F.colors[i * 3 + 1], F.colors[i * 3 + 2], 1f);
                var n = new Vector3(F.shape[i], F.stretch[i], 0f);
                var u1 = new Vector2(F.k[i], F.size[i]);
                int first = pos.Count;
                foreach (var corner in new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1) })
                { pos.Add(Vector3.zero); nrm.Add(n); col.Add(c); uv0.Add(corner); uv1.Add(u1); }
                idx.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
            }
            // drawn on the screen wherever the camera is: never culled
            return Save("MM_SunFlare", pos, nrm, col, uv0, uv1, idx, new Bounds(Vector3.zero, Vector3.one * 100000f));
        }

        // ----- helpers -----

        /// <summary>count points spaced evenly along a polyline's length.</summary>
        static Vector3[] EvenlyAlong(Vector3[] line, int count)
        {
            var at = new float[line.Length];
            for (int i = 1; i < line.Length; i++) at[i] = at[i - 1] + Vector3.Distance(line[i - 1], line[i]);
            var result = new Vector3[count];
            int j = 1;
            for (int k = 0; k < count; k++)
            {
                float want = at[line.Length - 1] * k / (count - 1f);
                while (j < line.Length - 1 && at[j] < want) j++;
                float span = at[j] - at[j - 1];
                result[k] = Vector3.Lerp(line[j - 1], line[j], span > 1e-6f ? (want - at[j - 1]) / span : 0f);
            }
            return result;
        }

        /// <summary>A colour from a flat list of r, g, b triples, by shares (null = equal).</summary>
        static Color Pick(float[] rgb, float[] shares, System.Func<float> R)
        {
            int n = rgb.Length / 3, i = n - 1;
            if (shares == null) i = Mathf.Min(n - 1, (int)(R() * n));
            else
            {
                float total = 0f; foreach (var s in shares) total += s;
                float roll = R() * total;
                for (int j = 0; j < n; j++) if ((roll -= shares[j]) <= 0f) { i = j; break; }
            }
            return new Color(rgb[i * 3], rgb[i * 3 + 1], rgb[i * 3 + 2], 1f);
        }

        static Mesh Save(string name, List<Vector3> pos, List<Vector3> nrm, List<Color> col, List<Vector2> uv0, List<Vector2> uv1, List<int> idx, Bounds bounds)
        {
            string path = $"{MeshDir}/{name}.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool fresh = mesh == null;
            if (fresh) mesh = new Mesh { name = name };
            mesh.Clear();
            mesh.indexFormat = pos.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(pos);
            mesh.SetNormals(nrm);
            mesh.SetColors(col);
            mesh.SetUVs(0, uv0);
            mesh.SetUVs(1, uv1);
            mesh.SetTriangles(idx, 0, false);
            mesh.bounds = bounds;   // the shaders move the vertices: bounds round where they go
            if (fresh) AssetDatabase.CreateAsset(mesh, path);
            else EditorUtility.SetDirty(mesh);
            return mesh;
        }

        static Material Mat(string name, string shader)
        {
            string path = $"{MatDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find(shader)) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader == null || mat.shader.name != shader) mat.shader = Shader.Find(shader);
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
