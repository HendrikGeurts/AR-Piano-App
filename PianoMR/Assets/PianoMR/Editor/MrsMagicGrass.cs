using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Step 5 of Mrs Magic, part 2: grass and weeds swaying in a breeze. Scatters clumps on Meadow Ground (raycast from
    /// above against a temporary collider) following Grass_Layout.json: plain grass, and in weedy patches seed grasses,
    /// spike grasses, broadleaf rosettes (some with plantain spikes), sedge and now and then a dock. Writes them to
    /// Grass/MM_Grass.bytes, makes M_MM_Grass (PianoMR/Grass) and places a GrassField "Meadow Grass" under World,
    /// saves the scene and renders previews to tools/blender/previews/mrsmagic_grass_*.png.
    /// Headless: -executeMethod PianoMR.EditorTools.MrsMagicGrass.Batch
    /// </summary>
    public static class MrsMagicGrass
    {
        const string LayoutPath = MrsMagicBlockout.Dir + "/Grass_Layout.json";
        const string DataPath = MrsMagicBlockout.Dir + "/Grass/MM_Grass.bytes";
        const string MaterialFile = MrsMagicBlockout.Dir + "/Materials/M_MM_Grass.mat";

        [System.Serializable]
        class Layout
        {
            public int blades, clumpMin, clumpMax, seed;
            public float radius, falloff, clumpRadius, maxSlope, heightMin, heightMax, widthMin, widthMax, widthGrowth,
                leanMin, leanMax, laneHalfWidth, laneFromZ, laneTop, patchScale, sparse, seedInGrass, broadleafClear, broadleafSpacing;
            public float[] keepOut, tallPatch, weedPatch;
            public Weed seedGrass, spike, rosette, plantain, sedge, dock, dockLeaves;
            public Wind wind;
        }

        [System.Serializable]
        class Wind { public float bend, waveLength, waveSpeed, flutter, flutterSpeed; }

        /// <summary>The breeze from Grass_Layout.json's 'wind' on M_MM_Grass (grass, weeds and flowers), without
        /// scattering anything again.</summary>
        [MenuItem("PianoMR/Environments/Mrs Magic/Apply Wind", false, 8)]
        public static void ApplyWind()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialFile);
            if (mat == null) { Debug.LogError("[PianoMR] No M_MM_Grass: run Mrs Magic > Grass first."); return; }
            ApplyWind(mat, JsonUtility.FromJson<Layout>(File.ReadAllText(LayoutPath)).wind);
            AssetDatabase.SaveAssets();
        }

        static void ApplyWind(Material mat, Wind w)
        {
            mat.SetFloat("_Bend", w.bend);
            mat.SetFloat("_WaveLength", w.waveLength);
            mat.SetFloat("_WaveSpeed", w.waveSpeed);
            mat.SetFloat("_Flutter", w.flutter);
            mat.SetFloat("_FlutterSpeed", w.flutterSpeed);
            EditorUtility.SetDirty(mat);
            Debug.Log($"[PianoMR] Mrs Magic wind: bend {w.bend}, waves {w.waveLength} m at {w.waveSpeed} m/s, flutter {w.flutter} at {w.flutterSpeed}");
        }

        [System.Serializable]
        class Weed { public float chance; public float[] count, height, width, lean, color, colorB; }

        [MenuItem("PianoMR/Environments/Mrs Magic/Grass", false, 6)]
        public static void Run()
        {
            if (!Place()) return;
            EnvironmentClock.Override = 0f;   // the same blades every time
            EnvironmentClock.Push();
            try { MrsMagicVolumetricClouds.RenderPreviews("grass", far: true); }
            finally { EnvironmentClock.Override = -1f; }
        }

        public static void Batch() => Run();

        /// <summary>A 10 s clip of the meadow in the wind from the recording angle: mrsmagic_[name].mp4.</summary>
        public static void RenderWindClip(string name) => MrsMagicVolumetricClouds.RenderMotion(name, Quaternion.Euler(30f, 0f, 0f), 10f);
        public static void RenderWindClipBefore() => RenderWindClip("wind_before");
        public static void RenderWindClipAfter() => RenderWindClip("wind_after");

        /// <summary>The meadow beside the piano, both sides (where the user saw bare rosette patches):
        /// mrsmagic_grass_side_right.png / _left.png.</summary>
        public static void RenderSides()
        {
            var eye = new Vector3(0f, 1.2f, -0.1f);
            MrsMagicVolumetricClouds.RenderShot("grass_side_right", eye, Quaternion.Euler(35f, 45f, 0f), 70f);
            MrsMagicVolumetricClouds.RenderShot("grass_side_left", eye, Quaternion.Euler(35f, -45f, 0f), 70f);
        }

        static bool Place()
        {
            if (!MrsMagicBlockout.OpenScene(out var scene, out var env)) return false;
            var world = env.transform.Find("World") ?? env.transform;
            var ground = world.Find("Meadow Ground");
            if (ground == null) { Debug.LogError("[PianoMR] No Meadow Ground: run Mrs Magic > Meadow Ground first."); return false; }
            var L = JsonUtility.FromJson<Layout>(File.ReadAllText(LayoutPath));

            // temporary colliders on the ground's meshes, for the raycasts
            var probe = new GameObject("Grass probe") { hideFlags = HideFlags.HideAndDontSave };
            var colliders = new System.Collections.Generic.List<MeshCollider>();
            foreach (var mf in ground.GetComponentsInChildren<MeshFilter>())
            {
                var c = probe.AddComponent<MeshCollider>();
                var go = new GameObject("c") { hideFlags = HideFlags.HideAndDontSave };
                go.transform.SetPositionAndRotation(mf.transform.position, mf.transform.rotation);
                go.transform.localScale = mf.transform.lossyScale;
                Object.DestroyImmediate(c);
                c = go.AddComponent<MeshCollider>();
                c.sharedMesh = mf.sharedMesh;
                colliders.Add(c);
            }

            var rng = new System.Random(L.seed);
            float R() => (float)rng.NextDouble();
            float Range(float[] r) => Mathf.Lerp(r[0], r[1], R());
            int Count(float[] r) => (int)r[0] + rng.Next((int)r[1] - (int)r[0] + 1);
            float minUp = Mathf.Cos(L.maxSlope * Mathf.Deg2Rad);
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write("PMRG".ToCharArray()); w.Write(2); w.Write(0);
            int n = 0, tries = 0;
            var kinds = new int[5];

            // a spot for a plant within radius of p: on the ground, not too steep, not under the piano
            // broadleaf weeds shade the grass out round them: circles (x, z, radius) no grass grows in, on a 0.5 m grid
            var holes = new System.Collections.Generic.Dictionary<Vector2Int, System.Collections.Generic.List<Vector3>>();
            Vector2Int Cell(Vector2 q) => new Vector2Int(Mathf.FloorToInt(q.x * 2f), Mathf.FloorToInt(q.y * 2f));
            void Hole(Vector2 q, float radius)
            {
                var c0 = Cell(q);
                if (!holes.TryGetValue(c0, out var list)) holes[c0] = list = new System.Collections.Generic.List<Vector3>();
                list.Add(new Vector3(q.x, q.y, radius));
            }
            bool InHole(Vector2 q, float margin = 0f)
            {
                var c0 = Cell(q);
                for (int dx = -1; dx <= 1; dx++)
                    for (int dz = -1; dz <= 1; dz++)
                        if (holes.TryGetValue(new Vector2Int(c0.x + dx, c0.y + dz), out var list))
                            foreach (var h in list)
                                if ((q - new Vector2(h.x, h.y)).sqrMagnitude < (h.z + margin) * (h.z + margin)) return true;
                return false;
            }
            bool Spot(Vector2 around, float radius, out Vector2 p, out RaycastHit hit, out float angle, out float dist, bool grass = true)
            {
                dist = radius * Mathf.Sqrt(R()); angle = R() * Mathf.PI * 2f;
                p = around + new Vector2(dist * Mathf.Cos(angle), dist * Mathf.Sin(angle));
                hit = default;
                if (p.x > L.keepOut[0] && p.x < L.keepOut[2] && p.y > L.keepOut[1] && p.y < L.keepOut[3]) return false;
                if (grass && InHole(p)) return false;
                return Hit(colliders, p, out hit) && hit.normal.y >= minUp;
            }
            // in the bar lane, nothing above laneTop: shortens h, or says no when there isn't room for minH
            bool Fit(Vector2 p, RaycastHit hit, ref float h, float minH)
            {
                if (Mathf.Abs(p.x) >= L.laneHalfWidth || p.y <= L.laneFromZ) return true;
                float room = L.laneTop - hit.point.y;
                if (room < minH) return false;
                h = Mathf.Min(h, room);
                return true;
            }
            void Emit(RaycastHit hit, GrassField.Kind kind, float yaw, float h, float width, float lean, Color c)
            {
                w.Write(hit.point.x); w.Write(hit.point.y - 0.01f); w.Write(hit.point.z);   // root sunk a little
                w.Write(yaw); w.Write(h); w.Write(width); w.Write(lean);
                byte cr = (byte)Mathf.Clamp(c.r * 255f, 0, 255), cg = (byte)Mathf.Clamp(c.g * 255f, 0, 255),
                     cb = (byte)Mathf.Clamp(c.b * 255f, 0, 255), ca = (byte)(255 * R());
                w.Write((uint)(cr | cg << 8 | cb << 16 | ca << 24));
                w.Write((int)kind);
                kinds[(int)kind]++;
                n++;
            }
            Color WeedColor(Weed k) => Color.Lerp(Tint(k.color, 0), Tint(k.colorB, 0), R());
            // a grass blade, coloured as the first grass was (a slight random tint on the shader's green)
            void GrassBlade(RaycastHit hit, Vector2 p, float h, float yaw, float lean)
            {
                if (!Fit(p, hit, ref h, 0.05f)) return;
                float width = Mathf.Lerp(L.widthMin, L.widthMax, R()) * (1f + L.widthGrowth * p.magnitude);
                Emit(hit, GrassField.Kind.Blade, yaw, h, width, lean, new Color(Mathf.Lerp(0.88f, 1f, R()), Mathf.Lerp(0.84f, 1f, R()), Mathf.Lerp(0.78f, 1f, R())));
            }
            float Plant(RaycastHit hit, Vector2 p, GrassField.Kind kind, Weed k, float minH, float widthScale = 1f)
            {
                float h = Range(k.height);
                if (kind != GrassField.Kind.Rosette && !Fit(p, hit, ref h, minH)) return 0f;
                Emit(hit, kind, R() * Mathf.PI * 2f, h, Range(k.width) * widthScale, Range(k.lean), WeedColor(k));
                return h;
            }
            bool Clump(out Vector2 centre, out float r)
            {
                // a clump centre, uniform over the disc, kept by the density weight and the patch's density
                r = L.radius * Mathf.Sqrt(R()); float a = R() * Mathf.PI * 2f;
                centre = new Vector2(r * Mathf.Cos(a), r * Mathf.Sin(a));
                float dense = Patch(centre, L.patchScale * 1.3f, 11.3f);
                return R() <= Mathf.Lerp(1f - L.sparse, 1f, dense) / (1f + (r / L.falloff) * (r / L.falloff));
            }
            float Weedy(Vector2 centre) => Mathf.Lerp(L.weedPatch[0], L.weedPatch[1], Patch(centre, L.patchScale * 1.2f, 51.9f));

            // first the broadleaf weeds (rosettes, some with plantain spikes, and docks), so the grass leaves room round them
            // as many clump spots as the grass below takes (about one for two plants: most fall on the steep flanks)
            int clumps = L.blades / 2, mainClumps = 0, broadClumps = 0;
            for (int accepted = 0, guard = 0; accepted < clumps && guard < clumps * 50; guard++)
            {
                if (!Clump(out var centre, out _)) continue;
                accepted++;
                float weedy = Weedy(centre), roll = R();
                if (roll < L.rosette.chance * weedy)
                {
                    broadClumps++;
                    for (int b = Count(L.rosette.count); b > 0; b--)
                    {
                        // never close to another broadleaf weed (they made bare carpets of leaves where they piled up)
                        if (!Spot(centre, 0.25f, out var p, out var hit, out _, out _, grass: false) || InHole(p, L.broadleafSpacing)) continue;
                        float len = Plant(hit, p, GrassField.Kind.Rosette, L.rosette, 0f);
                        Hole(p, len * L.broadleafClear);
                        if (R() < L.plantain.chance)
                            for (int s = Count(L.plantain.count); s > 0; s--)
                                if (Spot(p, 0.03f, out var sp, out var shit, out _, out _, grass: false)) Plant(shit, sp, GrassField.Kind.Spike, L.plantain, 0.15f);
                    }
                }
                else if (roll < (L.rosette.chance + L.dock.chance) * weedy)
                {
                    if (!Spot(centre, 0.02f, out var p, out var hit, out _, out _, grass: false) || InHole(p, L.broadleafSpacing)) continue;
                    float len = Plant(hit, p, GrassField.Kind.Rosette, L.dockLeaves, 0f);
                    Plant(hit, p, GrassField.Kind.Dock, L.dock, 0.3f);
                    Hole(p, len * L.broadleafClear);
                }
            }

            while (n < L.blades && tries++ < L.blades * 20)
            {
                if (!Clump(out var centre, out _)) continue;
                mainClumps++;
                float weedy = Weedy(centre);
                float clumpH = Mathf.Lerp(L.heightMin, L.heightMax, R()) * Mathf.Lerp(L.tallPatch[0], L.tallPatch[1], Patch(centre, L.patchScale, 23.7f));

                // what this clump is: plain grass, or one kind of weed (more of them in weedy patches)
                float roll = R(), acc = 0f;
                Weed pick = null;
                foreach (var k in new[] { L.seedGrass, L.spike, L.rosette, L.sedge, L.dock })
                    if (roll < (acc += k.chance * weedy)) { pick = k; break; }
                if (pick == L.rosette || pick == L.dock) continue;                 // placed first, above

                if (pick == null)
                {
                    int count = L.clumpMin + rng.Next(L.clumpMax - L.clumpMin + 1);
                    float clumpLean = Mathf.Lerp(L.leanMin, L.leanMax, R());
                    for (int b = 0; b < count && n < L.blades; b++)
                    {
                        if (!Spot(centre, L.clumpRadius, out var p, out var hit, out var ba, out var br)) continue;
                        if (R() < L.seedInGrass * weedy) { Plant(hit, p, GrassField.Kind.SeedGrass, L.seedGrass, 0.2f); continue; }
                        // blades fan out from the clump's middle (GrassField: the blade faces yaw + 90 degrees)
                        float yaw = (br > 0.01f ? ba : R() * Mathf.PI * 2f) - Mathf.PI * 0.5f + (R() - 0.5f) * 1.6f;
                        float h = Mathf.Clamp(clumpH * Mathf.Lerp(0.7f, 1.15f, R()), L.heightMin * 0.6f, L.heightMax * 1.1f);
                        GrassBlade(hit, p, h, yaw, clumpLean * Mathf.Lerp(0.6f, 1.3f, R()));
                    }
                }
                else if (pick == L.sedge)
                {
                    // sedge: a fountain of wide, arching leaves
                    int count = Count(pick.count);
                    for (int b = 0; b < count; b++)
                    {
                        if (!Spot(centre, 0.06f, out var p, out var hit, out var ba, out _)) continue;
                        float h = Range(pick.height);
                        if (!Fit(p, hit, ref h, 0.08f)) continue;
                        Emit(hit, GrassField.Kind.Blade, ba - Mathf.PI * 0.5f + (R() - 0.5f) * 0.8f, h, Range(pick.width), Range(pick.lean), WeedColor(pick));
                    }
                }
                else
                {
                    // seed grass or spike grass: their stems, with a few leaves at the foot
                    var kind = pick == L.spike ? GrassField.Kind.Spike : GrassField.Kind.SeedGrass;
                    int count = Count(pick.count);
                    for (int b = 0; b < count; b++)
                        if (Spot(centre, L.clumpRadius, out var p, out var hit, out _, out _)) Plant(hit, p, kind, pick, 0.2f);
                    for (int b = 3 + rng.Next(5); b > 0; b--)
                        if (Spot(centre, L.clumpRadius, out var p, out var hit, out _, out _))
                            GrassBlade(hit, p, Mathf.Lerp(0.12f, 0.3f, R()), R() * Mathf.PI * 2f, Mathf.Lerp(0.3f, 0.6f, R()));
                }
            }
            foreach (var c in colliders) Object.DestroyImmediate(c.gameObject);
            Object.DestroyImmediate(probe);
            w.Flush();
            var bytes = ms.ToArray();
            System.BitConverter.GetBytes(n).CopyTo(bytes, 8);
            Directory.CreateDirectory(Path.GetDirectoryName(DataPath));
            File.WriteAllBytes(DataPath, bytes);
            AssetDatabase.ImportAsset(DataPath);

            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialFile);
            if (mat == null)
            {
                mat = new Material(Shader.Find("PianoMR/Grass")) { name = "M_MM_Grass" };
                AssetDatabase.CreateAsset(mat, MaterialFile);
            }
            // the first grass's colours (the user liked them): the shader's defaults
            foreach (var prop in new[] { "_RootColor", "_TipColor", "_TransTint" })
                mat.SetColor(prop, mat.shader.GetPropertyDefaultVectorValue(mat.shader.FindPropertyIndex(prop)));
            foreach (var prop in new[] { "_RootDark", "_Translucency" })
                mat.SetFloat(prop, mat.shader.GetPropertyDefaultFloatValue(mat.shader.FindPropertyIndex(prop)));
            ApplyWind(mat, L.wind);
            MrsMagicLight.ApplyGrass(mat);   // step 7's light on top (rim, haze glow, translucency)
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();

            var old = world.Find("Meadow Grass");
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
            var grassGo = new GameObject("Meadow Grass");
            Undo.RegisterCreatedObjectUndo(grassGo, "Meadow grass");
            grassGo.transform.SetParent(world, false);
            grassGo.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);   // blades are in world space
            var field = grassGo.AddComponent<GrassField>();
            field.data = AssetDatabase.LoadAssetAtPath<TextAsset>(DataPath);
            field.material = mat;
            field.Build();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[PianoMR] Mrs Magic grass: {n} plants placed (blades {kinds[0]}, seed grass {kinds[1]}, spikes {kinds[2]}, " +
                      $"rosettes {kinds[3]}, docks {kinds[4]}; {broadClumps} rosette clumps, {mainClumps} other clumps). Scene saved.");
            return true;
        }

        /// <summary>Smooth noise 0..1 over the meadow, patches about <paramref name="scale"/> meters across.</summary>
        internal static float Patch(Vector2 p, float scale, float offset)
        {
            float v = Mathf.PerlinNoise(p.x / scale + offset, p.y / scale - offset * 0.7f) * 0.7f
                    + Mathf.PerlinNoise(p.x / (scale * 0.35f) - offset, p.y / (scale * 0.35f) + offset) * 0.3f;
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.7f, v));
        }

        static Color Tint(float[] t, int i) => new Color(t[i * 3] / 255f, t[i * 3 + 1] / 255f, t[i * 3 + 2] / 255f);

        internal static bool Hit(System.Collections.Generic.List<MeshCollider> colliders, Vector2 p, out RaycastHit best)
        {
            best = default;
            bool any = false;
            var ray = new Ray(new Vector3(p.x, 500f, p.y), Vector3.down);
            foreach (var c in colliders)
                if (c.Raycast(ray, out var h, 2000f) && (!any || h.distance < best.distance)) { best = h; any = true; }
            return any;
        }
    }
}
