using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Step 6 of Mrs Magic: the wildflowers of the concept (pink cosmos, small pink and lilac clusters, daisies, purple
    /// lupines, red poppies, dandelion clocks), built by GrassField like the grass (same shader, wind and chunks).
    /// Scatters drifts on Meadow Ground following Flowers_Layout.json, writes them to Grass/MM_Flowers.bytes, places a
    /// GrassField "Meadow Flowers" under World (material M_MM_Grass), hides the blockout's flower stand-ins, saves the
    /// scene and renders previews to tools/blender/previews/mrsmagic_flowers_*.png.
    /// Headless: -executeMethod PianoMR.EditorTools.MrsMagicFlowers.Batch
    /// </summary>
    public static class MrsMagicFlowers
    {
        const string LayoutPath = MrsMagicBlockout.Dir + "/Flowers_Layout.json";
        const string DataPath = MrsMagicBlockout.Dir + "/Grass/MM_Flowers.bytes";
        const string MaterialFile = MrsMagicBlockout.Dir + "/Materials/M_MM_Grass.mat";

        [System.Serializable]
        class Layout
        {
            public int clumps, seed;
            public float radius, falloff, maxSlope, clumpRadius, mix, laneHalfWidth, laneFromZ, laneTop, laneThin, behindThin, faceBias;
            public float[] centre, perClump, nearFrom, keepOut, faceTowards;
            public Flower cosmos, cluster, daisy, lupine, poppy, dandelion;
        }

        [System.Serializable]
        class Flower { public float share; public float[] height, nearExtra, size, lean, color, colorB; }

        [MenuItem("PianoMR/Environments/Mrs Magic/Flowers", false, 7)]
        public static void Run()
        {
            if (!Place()) return;
            EnvironmentClock.Override = 0f;   // the same flowers every time
            EnvironmentClock.Push();
            try { MrsMagicVolumetricClouds.RenderPreviews("flowers", far: false); }
            finally { EnvironmentClock.Override = -1f; }
        }

        public static void Batch() => Run();

        /// <summary>Close-ups of the flowers (to judge their shapes): mrsmagic_flowers_close*.png.</summary>
        public static void CloseUps()
        {
            MrsMagicVolumetricClouds.RenderShot("flowers_close", new Vector3(1.4f, 0.75f, 0.9f), Quaternion.Euler(28f, 20f, 0f), 35f);
            MrsMagicVolumetricClouds.RenderShot("flowers_close2", new Vector3(-1.6f, 0.7f, 1.2f), Quaternion.Euler(22f, -30f, 0f), 30f);
        }

        /// <summary>
        /// A close look at one flower of each kind (mrsmagic_flowers_spec_[kind].png): for each, the tallest of the
        /// flowers 1.5-5 m in front of the seat, seen from 35 cm away on the side its face turns to, a little above.
        /// </summary>
        public static void Specimens()
        {
            var bytes = File.ReadAllBytes(DataPath);
            var r = new BinaryReader(new MemoryStream(bytes));
            r.ReadChars(4); r.ReadInt32(); int count = r.ReadInt32();
            var best = new Dictionary<int, (Vector3 top, float h)>();
            for (int i = 0; i < count; i++)
            {
                var p = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                float yaw = r.ReadSingle(), h = r.ReadSingle(); r.ReadSingle(); float lean = r.ReadSingle();
                r.ReadUInt32(); int kind = r.ReadInt32();
                float d = new Vector2(p.x, p.z - 1f).magnitude;
                if (d < 1.5f || d > 5f || p.z < 0.5f) continue;
                float bud = kind == (int)GrassField.Kind.Cosmos ? 0.12f : kind == (int)GrassField.Kind.Daisy ? 0.08f : kind == (int)GrassField.Kind.Poppy ? 0.25f : 0f;
                if (Hash(i, 91) < bud) continue;    // an open flower, not a bud (GrassField's own test)
                var face = new Vector3(-Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
                var top = p + Vector3.up * h + face * (lean * h);
                if (!best.TryGetValue(kind, out var b) || h > b.h) best[kind] = (top, h);
            }
            var eye = new Vector3(0f, 1.2f, -0.4f);
            foreach (var kv in best)
            {
                var top = kv.Value.top;
                if (kv.Key == (int)GrassField.Kind.Lupine) top -= Vector3.up * (kv.Value.h * 0.15f);   // the middle of the spike
                var towards = eye - top; towards.y = 0f; towards.Normalize();
                var cam = top + towards * 0.3f + Vector3.up * 0.16f;
                string name = ((GrassField.Kind)kv.Key).ToString().ToLowerInvariant();
                MrsMagicVolumetricClouds.RenderShot("flowers_spec_" + name, cam, Quaternion.LookRotation(top - cam), 13f);
            }
        }

        /// <summary>Logs how many vertices and triangles the meadow's flowers and grass take.</summary>
        public static void Stats()
        {
            foreach (var field in Object.FindObjectsByType<GrassField>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                long v = 0, t = 0;
                foreach (var mf in field.GetComponentsInChildren<MeshFilter>(true))
                    if (mf.sharedMesh != null) { v += mf.sharedMesh.vertexCount; t += mf.sharedMesh.GetIndexCount(0) / 3; }
                Debug.Log($"[PianoMR] {field.name}: {v:N0} vertices, {t:N0} triangles");
            }
        }

        static float Hash(int i, int k)
        {
            float x = Mathf.Sin(i * 12.9898f + k * 78.233f) * 43758.5453f;
            return x - Mathf.Floor(x);
        }

        static bool Place()
        {
            if (!MrsMagicBlockout.OpenScene(out var scene, out var env)) return false;
            var world = env.transform.Find("World") ?? env.transform;
            var ground = world.Find("Meadow Ground");
            if (ground == null) { Debug.LogError("[PianoMR] No Meadow Ground: run Mrs Magic > Meadow Ground first."); return false; }
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialFile);
            if (mat == null) { Debug.LogError("[PianoMR] No M_MM_Grass: run Mrs Magic > Grass first."); return false; }
            var L = JsonUtility.FromJson<Layout>(File.ReadAllText(LayoutPath));

            // temporary colliders on the ground's meshes, for the raycasts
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

            var kinds = new (Flower f, GrassField.Kind kind)[]
            {
                (L.cosmos, GrassField.Kind.Cosmos), (L.cluster, GrassField.Kind.Cluster), (L.daisy, GrassField.Kind.Daisy),
                (L.lupine, GrassField.Kind.Lupine), (L.poppy, GrassField.Kind.Poppy), (L.dandelion, GrassField.Kind.Dandelion),
            };
            float total = 0f;
            foreach (var k in kinds) total += k.f.share;

            var rng = new System.Random(L.seed);
            float R() => (float)rng.NextDouble();
            float Range(float[] r) => Mathf.Lerp(r[0], r[1], R());
            int Pick()
            {
                float roll = R() * total;
                for (int i = 0; i < kinds.Length; i++) if ((roll -= kinds[i].f.share) <= 0f) return i;
                return kinds.Length - 1;
            }
            float minUp = Mathf.Cos(L.maxSlope * Mathf.Deg2Rad);
            var centre0 = new Vector2(L.centre[0], L.centre[1]);
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write("PMRG".ToCharArray()); w.Write(2); w.Write(0);
            int n = 0, clumps = 0, tries = 0;
            var counts = new int[kinds.Length];

            while (clumps < L.clumps && tries++ < L.clumps * 400)
            {
                // a drift's centre, densest round the piano, thinner in the bar lane and behind you
                float rad = L.radius * Mathf.Sqrt(R()), ang = R() * Mathf.PI * 2f;
                var centre = new Vector2(rad * Mathf.Cos(ang), rad * Mathf.Sin(ang));
                float r = (centre - centre0).magnitude;
                float weight = 1f / (1f + (r / L.falloff) * (r / L.falloff));
                if (Mathf.Abs(centre.x) < L.laneHalfWidth && centre.y > 0f) weight *= L.laneThin;
                if (centre.y < -1f) weight *= L.behindThin;
                if (R() > weight) continue;
                if (!MrsMagicGrass.Hit(colliders, centre, out var centreHit) || centreHit.normal.y < minUp) continue;
                clumps++;
                int drift = Pick();
                float near = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(L.nearFrom[0], L.nearFrom[1], r));
                int count = (int)L.perClump[0] + rng.Next((int)L.perClump[1] - (int)L.perClump[0] + 1);
                for (int b = 0; b < count; b++)
                {
                    float d = L.clumpRadius * Mathf.Sqrt(R()), a = R() * Mathf.PI * 2f;
                    var p = centre + new Vector2(d * Mathf.Cos(a), d * Mathf.Sin(a));
                    if (p.x > L.keepOut[0] && p.x < L.keepOut[2] && p.y > L.keepOut[1] && p.y < L.keepOut[3]) continue;
                    if (!MrsMagicGrass.Hit(colliders, p, out var hit) || hit.normal.y < minUp) continue;
                    int ki = R() < L.mix ? Pick() : drift;
                    var f = kinds[ki].f;
                    float h = Range(f.height) + near * Range(f.nearExtra);
                    float size = Range(f.size);
                    if (Mathf.Abs(p.x) < L.laneHalfWidth && p.y > L.laneFromZ)
                    {
                        float room = L.laneTop - hit.point.y - size;          // the head's top stays under laneTop
                        if (room < 0.12f) continue;
                        h = Mathf.Min(h, room);
                    }
                    var c = Color.Lerp(Tint(f.color), Tint(f.colorB), R());
                    w.Write(hit.point.x); w.Write(hit.point.y - 0.01f); w.Write(hit.point.z);
                    w.Write(R() * Mathf.PI * 2f);
                    w.Write(h);
                    w.Write(size);
                    w.Write(Range(f.lean));
                    byte cr = (byte)Mathf.Clamp(c.r * 255f, 0, 255), cg = (byte)Mathf.Clamp(c.g * 255f, 0, 255),
                         cb = (byte)Mathf.Clamp(c.b * 255f, 0, 255), ca = (byte)(255 * R());
                    w.Write((uint)(cr | cg << 8 | cb << 16 | ca << 24));
                    w.Write((int)kinds[ki].kind);
                    counts[ki]++;
                    n++;
                }
            }
            foreach (var c in colliders) Object.DestroyImmediate(c.gameObject);
            w.Flush();
            var bytes = ms.ToArray();
            System.BitConverter.GetBytes(n).CopyTo(bytes, 8);
            Directory.CreateDirectory(Path.GetDirectoryName(DataPath));
            File.WriteAllBytes(DataPath, bytes);
            AssetDatabase.ImportAsset(DataPath);

            var old = world.Find("Meadow Flowers");
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
            var go2 = new GameObject("Meadow Flowers");
            Undo.RegisterCreatedObjectUndo(go2, "Meadow flowers");
            go2.transform.SetParent(world, false);
            go2.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);   // the flowers are in world space
            var field = go2.AddComponent<GrassField>();
            field.data = AssetDatabase.LoadAssetAtPath<TextAsset>(DataPath);
            field.material = mat;
            field.faceTowards = new Vector3(L.faceTowards[0], L.faceTowards[1], L.faceTowards[2]);
            field.faceBias = L.faceBias;
            field.Build();

            // the blockout's flower stand-ins go (hidden, not deleted: Build Blockout would bring them back anyway)
            var blockout = world.Find("Blockout");
            if (blockout != null)
                foreach (var t in blockout.GetComponentsInChildren<Transform>(true))
                    if (t.name.StartsWith("Flowers_") && t.gameObject.activeSelf)
                    {
                        Undo.RecordObject(t.gameObject, "Meadow flowers");
                        t.gameObject.SetActive(false);
                    }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[PianoMR] Mrs Magic flowers: {n} in {clumps} drifts (cosmos {counts[0]}, clusters {counts[1]}, daisies {counts[2]}, " +
                      $"lupines {counts[3]}, poppies {counts[4]}, dandelion clocks {counts[5]}). Scene saved.");
            return true;
        }

        static Color Tint(float[] t) => new Color(t[0] / 255f, t[1] / 255f, t[2] / 255f);
    }
}
