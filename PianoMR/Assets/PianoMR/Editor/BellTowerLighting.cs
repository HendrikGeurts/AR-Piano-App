using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Step 6 of the Bell Tower build: the real lighting, made for the Quest.
    ///
    /// The lanterns and the storm light stay realtime for their direct light (so the warm glints on the wet floor,
    /// the bronze and the snow stay, and normal maps keep reading), while everything their light and the sky's
    /// bounce off is baked into lightmaps ("Baked Indirect"): warm light spilling from the lanterns onto walls and
    /// ceiling, darker corners and contact shading where snow, stone and floor meet. That costs almost nothing on
    /// the Quest. A baked, box-projected reflection probe makes the bronze, ice and wet stone reflect the belfry
    /// itself (with the glowing lanterns and the sky through the arch) instead of the open sky, and a light probe
    /// grid lights everything that isn't lightmapped (bells, lanterns, ropes, icicles, the see-through snow layers).
    ///
    /// Run it again after moving or adding things; tweak the light colours and the settings in the Lighting window
    /// afterwards and press Generate Lighting there.
    /// </summary>
    public static class BellTowerLighting
    {
        // Lightmaps: about 12 texels per meter (24 on the big blockout walls, floor and ceiling, whose cube UVs
        // spread each face over a square), all in one 1024 map on the Quest.
        const float Resolution = 12f;
        const float BlockoutScale = 2f;
        const float IndirectIntensity = 1.5f;   // makes up for the fill the room loses when the sky light is occluded
        // The lantern lights hang 16 cm from the wall: at 1.5 the stone right behind them burned out to white.
        const float LanternIntensity = 1.0f, LanternRange = 6f;

        /// <summary>The see-through snow layers and the baked surfaces they lie on (paths under World).</summary>
        static readonly (string layer, string surface)[] SnowLayers =
        {
            ("SnowOverlay_Floor", "Blockout/Belfry/Floor"),
            ("SnowOverlay_WallLeft", "Blockout/Belfry/Side_Wall_L"),
            ("SnowOverlay_WallRight", "Blockout/Belfry/Side_Wall_R"),
        };

        [MenuItem("PianoMR/Environments/Bell Tower/Set Up Lighting and Bake", false, 10)]
        public static void SetUp()
        {
            if (!BellTowerBlockout.OpenScene(out var scene, out var env)) return;
            if (SceneManager.sceneCount > 1)
            {
                Debug.LogError("[PianoMR] Other scenes are open next to " + scene.name + ". Open only " + scene.name +
                               " and run this again, or the bake would mix the scenes' lighting.");
                return;
            }
            var world = env.transform.Find("World") ?? env.transform;

            int lightmapped = 0, probeLit = 0, nonGI = 0;
            foreach (var r in env.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (r.name == "Sky Backdrop") continue; // the painted view through the arch: unlit, set up by its own menu
                switch (Classify(r))
                {
                    case Kind.Lightmapped:
                        Flags(r, StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic |
                                 StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic |
                                 StaticEditorFlags.OccludeeStatic);
                        r.receiveGI = ReceiveGI.Lightmaps;
                        r.scaleInLightmap = r.transform.parent != null && r.transform.parent.name == "Belfry" ? BlockoutScale : 1f;
                        lightmapped++;
                        break;
                    case Kind.BigProbeLit: // the bells: they block and bounce light in the bake, but probes light them
                        Flags(r, StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic);
                        r.receiveGI = ReceiveGI.LightProbes;
                        probeLit++;
                        break;
                    default:               // small or see-through: lit by probes, out of the bake, still in reflections
                        Flags(r, StaticEditorFlags.ReflectionProbeStatic);
                        r.receiveGI = ReceiveGI.LightProbes;
                        nonGI++;
                        break;
                }
                r.lightProbeUsage = LightProbeUsage.BlendProbes;
                r.reflectionProbeUsage = ReflectionProbeUsage.BlendProbesAndSkybox;
            }

            // Realtime direct light, baked bounce. No shadows: realtime shadows are expensive on the Quest (point
            // lights render 6 shadow maps each), and the lanterns hang close to the walls anyway.
            foreach (var l in env.GetComponentsInChildren<Light>(false))
            {
                Undo.RecordObject(l, "Bell Tower lighting");
                l.lightmapBakeType = LightmapBakeType.Mixed;
                l.shadows = LightShadows.None;
                l.bounceIntensity = 1f;
                if (l.name == "Lantern Light") { l.intensity = LanternIntensity; l.range = LanternRange; }
            }
            int shared = ShareLightmaps(world, System.IO.Path.GetDirectoryName(scene.path).Replace('\\', '/'));

            PlaceLightProbes(world);
            PlaceReflectionProbe(world);
            var lighting = Settings(scene);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[PianoMR] Bell Tower lighting set up: {lightmapped} lightmapped, {probeLit} big probe-lit (bells), " +
                      $"{nonGI} small or see-through probe-lit renderers ({shared} snow layers lit by the stone's lightmap). Baking now (progress bar bottom right; " +
                      "a few minutes). The scene saves itself when the bake is done.");

            Lightmapping.lightingSettings = lighting;
            Lightmapping.bakeCompleted -= SaveAfterBake;
            Lightmapping.bakeCompleted += SaveAfterBake;
            if (!Lightmapping.BakeAsync())
            {
                Lightmapping.bakeCompleted -= SaveAfterBake;
                Debug.LogWarning("[PianoMR] The bake didn't start; use Window > Rendering > Lighting > Generate Lighting.");
            }
        }

        static void SaveAfterBake()
        {
            Lightmapping.bakeCompleted -= SaveAfterBake;
            var scene = SceneManager.GetActiveScene();
            if (scene.name != BellTowerBlockout.SceneName) scene = SceneManager.GetSceneByName(BellTowerBlockout.SceneName);
            if (!scene.IsValid()) return;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[PianoMR] Bell Tower lighting baked and the scene saved.");
        }

        enum Kind { Lightmapped, BigProbeLit, SmallProbeLit }

        static Kind Classify(MeshRenderer r)
        {
            // Anything see-through (lantern glass and flame, the snow layers on floor and walls) stays out of the
            // bake: the floor snow layer lies 6 mm above the floor and would black out the floor's lightmap.
            if (r.sharedMaterials.Any(m => m != null && m.renderQueue >= (int)RenderQueue.Transparent)) return Kind.SmallProbeLit;
            string n = r.name;
            if (n.Contains("Icicle") || n.Contains("Overlay")) return Kind.SmallProbeLit;
            for (var t = r.transform; t != null; t = t.parent)
            {
                if (t.name.StartsWith("Lantern") || t.name.StartsWith("Rope")) return Kind.SmallProbeLit;
                if (t.name.StartsWith("Bell_")) return Kind.BigProbeLit; // Bell_Main / Bell_Left / Bell_Right models
                if (t.name == "Bells" && t.parent != null && t.parent.name == "World") break;
            }
            return Kind.Lightmapped;
        }

        /// <summary>
        /// Gives each see-through snow layer the baked light of the floor or wall it lies on: a copy of its mesh whose
        /// second UV set lands on the surface's lightmap UVs, plus a <see cref="SharedLightmap"/> that hands it the
        /// surface's lightmap. Without it the layer is lit by one probe value for the whole wall and reads as grey
        /// stains next to the lantern-lit stone.
        /// </summary>
        static int ShareLightmaps(Transform world, string dir)
        {
            int n = 0;
            var renderers = world.GetComponentsInChildren<MeshRenderer>(false);
            foreach (var (layerName, surfacePath) in SnowLayers)
            {
                var layer = renderers.FirstOrDefault(r => r.name == layerName);
                var surfaceT = world.Find(surfacePath);
                if (layer == null || surfaceT == null || !surfaceT.gameObject.activeInHierarchy)
                { Debug.LogWarning($"[PianoMR] {layerName} or World/{surfacePath} not found; that snow layer keeps probe light."); continue; }
                var surface = surfaceT.GetComponent<MeshRenderer>();
                var surfaceFilter = surfaceT.GetComponent<MeshFilter>();
                var layerFilter = layer.GetComponent<MeshFilter>();
                if (surface == null || surfaceFilter == null || surfaceFilter.sharedMesh == null ||
                    layerFilter == null || layerFilter.sharedMesh == null) continue;

                var mesh = MapOntoLightmap(layerFilter.sharedMesh, layer.transform, surfaceFilter.sharedMesh, surfaceT);
                if (mesh == null) { Debug.LogWarning($"[PianoMR] No face of {surfaceT.name} lines up with {layerName}."); continue; }
                string folder = dir + "/Meshes";
                if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder(dir, "Meshes");
                string path = $"{folder}/{layerName}_Lightmapped.asset";
                var asset = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (asset == null) { mesh.name = layerName + "_Lightmapped"; AssetDatabase.CreateAsset(mesh, path); asset = mesh; }
                else { mesh.name = asset.name; EditorUtility.CopySerialized(mesh, asset); EditorUtility.SetDirty(asset); }

                Undo.RecordObject(layerFilter, "Bell Tower lighting");
                layerFilter.sharedMesh = asset;
                Undo.RecordObject(layer, "Bell Tower lighting");
                layer.lightProbeUsage = LightProbeUsage.Off;
                // Static batching would bake the surface's lightmap offset into a combined mesh; keep it out (one draw call).
                GameObjectUtility.SetStaticEditorFlags(surface.gameObject,
                    GameObjectUtility.GetStaticEditorFlags(surface.gameObject) & ~StaticEditorFlags.BatchingStatic);
                var share = layer.GetComponent<SharedLightmap>();
                if (share == null) share = Undo.AddComponent<SharedLightmap>(layer.gameObject);
                Undo.RecordObject(share, "Bell Tower lighting");
                share.surface = surface;
                n++;
            }
            AssetDatabase.SaveAssets();
            return n;
        }

        /// <summary>A copy of <paramref name="layerMesh"/> whose UV2 is the surface's lightmap UV under each vertex: the
        /// vertex is projected onto the surface face that faces the same way and lies nearest, and that face's UVs
        /// (a rectangle on the cube's lightmap layout, so one affine map) are extended to it.</summary>
        static Mesh MapOntoLightmap(Mesh layerMesh, Transform layerT, Mesh surfaceMesh, Transform surfaceT)
        {
            var lv = layerMesh.vertices;
            var ln = layerMesh.normals;
            if (lv.Length < 3) return null;
            Vector3 normal = ln.Length > 0 ? layerT.TransformDirection(ln[0]).normalized
                                           : layerT.TransformDirection(Vector3.Cross(lv[1] - lv[0], lv[2] - lv[0])).normalized;
            Vector3 p0 = layerT.TransformPoint(lv[0]);

            var sv = surfaceMesh.vertices;
            var suv = surfaceMesh.uv2;
            if (suv == null || suv.Length != sv.Length) suv = surfaceMesh.uv; // without UV2 Unity lightmaps with UV1
            var tris = surfaceMesh.triangles;
            int best = -1; float bestDist = float.MaxValue;
            for (int t = 0; t < tris.Length; t += 3)
            {
                Vector3 a = surfaceT.TransformPoint(sv[tris[t]]), b = surfaceT.TransformPoint(sv[tris[t + 1]]),
                        c = surfaceT.TransformPoint(sv[tris[t + 2]]);
                var fn = Vector3.Cross(b - a, c - a);
                if (fn.sqrMagnitude < 1e-12f || Vector3.Dot(fn.normalized, normal) < 0.99f) continue;
                float dist = Mathf.Abs(Vector3.Dot(p0 - a, fn.normalized));
                if (dist < bestDist) { bestDist = dist; best = t; }
            }
            if (best < 0 || bestDist > 0.1f) return null;

            Vector3 A = surfaceT.TransformPoint(sv[tris[best]]), B = surfaceT.TransformPoint(sv[tris[best + 1]]),
                    C = surfaceT.TransformPoint(sv[tris[best + 2]]);
            Vector2 uA = suv[tris[best]], uB = suv[tris[best + 1]], uC = suv[tris[best + 2]];
            Vector3 e1 = B - A, e2 = C - A;
            float d11 = Vector3.Dot(e1, e1), d12 = Vector3.Dot(e1, e2), d22 = Vector3.Dot(e2, e2);
            float det = d11 * d22 - d12 * d12;
            var uv2 = new Vector2[lv.Length];
            for (int i = 0; i < lv.Length; i++)
            {
                Vector3 d = layerT.TransformPoint(lv[i]) - A;
                float r1 = Vector3.Dot(d, e1), r2 = Vector3.Dot(d, e2);
                float u = (r1 * d22 - r2 * d12) / det, v = (r2 * d11 - r1 * d12) / det;
                uv2[i] = uA + u * (uB - uA) + v * (uC - uA);
            }
            var mesh = Object.Instantiate(layerMesh);
            mesh.uv2 = uv2;
            return mesh;
        }

        static void Flags(Renderer r, StaticEditorFlags flags)
        {
            Undo.RecordObject(r.gameObject, "Bell Tower lighting");
            Undo.RecordObject(r, "Bell Tower lighting");
            GameObjectUtility.SetStaticEditorFlags(r.gameObject, flags);
        }

        /// <summary>A grid of light probes through the belfry's air: clear of the snow piles, the bells and the arch.</summary>
        static void PlaceLightProbes(Transform world)
        {
            var go = world.Find("Light Probes")?.gameObject;
            if (go == null)
            {
                go = new GameObject("Light Probes");
                go.transform.SetParent(world, false);
                Undo.RegisterCreatedObjectUndo(go, "Bell Tower lighting");
            }
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            var group = go.GetComponent<LightProbeGroup>();
            if (group == null) group = Undo.AddComponent<LightProbeGroup>(go); // (Unity's missing component isn't a real null, so no ??)

            // The bells' volumes (probes inside a bell would see its dark inside and dim it).
            var keepOut = new List<Bounds>();
            var bells = world.Find("Bells");
            if (bells != null)
                foreach (Transform b in bells)
                {
                    if (!b.name.StartsWith("Bell_") || !b.gameObject.activeInHierarchy) continue;
                    var rs = b.GetComponentsInChildren<Renderer>(false);
                    if (rs.Length == 0) continue;
                    var bb = rs[0].bounds;
                    foreach (var r in rs) bb.Encapsulate(r.bounds);
                    bb.Expand(0.25f);
                    keepOut.Add(bb);
                }

            // The arch's opening (stonework.py): springs at 1.9 m from x +-2.45, rises 1.5 m; the pillars and the
            // arch stand from z 7.0 to 8.0, the pillar feet from 6.83.
            const float spring = 1.9f, rise = 1.5f, half = 2.45f;
            float radius = (half * half + rise * rise) / (2f * rise);
            float centreY = spring + rise - radius;

            var points = new List<Vector3>();
            float[] xs = { -2.4f, -1.2f, 0f, 1.2f, 2.4f };
            float[] ys = { 0.35f, 1.2f, 2.4f, 3.7f, 5.2f, 6.6f };
            float[] zs = { -2.6f, -1.0f, 0.6f, 2.2f, 3.4f, 4.4f, 5.6f, 6.5f, 7.5f, 8.6f };
            foreach (float z in zs)
            foreach (float y in ys)
            foreach (float x in xs)
            {
                if (y < 0.5f && Mathf.Abs(x) > 1.3f) continue;                 // inside the snow piles along the walls
                if (z > 6.7f)
                {
                    if (Mathf.Abs(x) > 2.2f) continue;                           // in the pillars and their feet
                    float intrados = centreY + Mathf.Sqrt(Mathf.Max(0f, radius * radius - x * x));
                    if (y > intrados - 0.2f) continue;                           // in the arch or the wall above it
                }
                var p = new Vector3(x, y, z);
                var w = world.TransformPoint(p);
                if (keepOut.Any(b => b.Contains(w))) continue;
                points.Add(p);
            }
            // A ring of probes round each bell (just outside it), so the bronze picks up the light around it.
            foreach (var b in keepOut)
            {
                foreach (float fy in new[] { 0.15f, 0.85f })
                for (int k = 0; k < 8; k++)
                {
                    float a = k * Mathf.PI / 4f;
                    var w = new Vector3(b.center.x + Mathf.Cos(a) * b.extents.x, b.min.y + fy * b.size.y,
                                        b.center.z + Mathf.Sin(a) * b.extents.z);
                    if (keepOut.Any(o => o != b && o.Contains(w))) continue;
                    var p = world.InverseTransformPoint(w);
                    if (Mathf.Abs(p.x) > 2.75f) continue;                         // in the side walls
                    points.Add(p);
                }
            }
            Undo.RecordObject(group, "Bell Tower lighting");
            group.probePositions = points.ToArray();
        }

        /// <summary>One baked reflection probe the size of the belfry's inside, box projected, so reflections in the
        /// floor and the bronze line up with the walls, lanterns and arch.</summary>
        static void PlaceReflectionProbe(Transform world)
        {
            var go = world.Find("Reflection Probe")?.gameObject;
            if (go == null)
            {
                go = new GameObject("Reflection Probe");
                go.transform.SetParent(world, false);
                Undo.RegisterCreatedObjectUndo(go, "Bell Tower lighting");
            }
            // Captured from in front of the main bell, a little above the keys; the box spans the inside of the
            // walls (x +-3.1), floor to ceiling (0 to 7 m) and the rear wall to the floor's edge (-3.0 to 8.0).
            var capture = new Vector3(0f, 1.6f, 2.2f);
            go.transform.localPosition = capture;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            var probe = go.GetComponent<ReflectionProbe>();
            if (probe == null) probe = Undo.AddComponent<ReflectionProbe>(go);
            Undo.RecordObject(probe, "Bell Tower lighting");
            probe.mode = ReflectionProbeMode.Baked;
            probe.boxProjection = true;
            probe.size = new Vector3(6.2f, 7.0f, 11.0f);
            probe.center = new Vector3(0f, 3.5f, 2.5f) - capture;
            probe.blendDistance = 0.5f;
            probe.resolution = 256;
            probe.hdr = true;
            probe.importance = 1;
            probe.clearFlags = ReflectionProbeClearFlags.Skybox;
            probe.nearClipPlane = 0.1f;
            probe.farClipPlane = 100f;                     // reaches the sky backdrop, 60 m out
        }

        static LightingSettings Settings(Scene scene)
        {
            string dir = System.IO.Path.GetDirectoryName(scene.path).Replace('\\', '/');
            var lighting = Lightmapping.lightingSettings;
            if (lighting == null || AssetDatabase.GetAssetPath(lighting) == "" ||
                !AssetDatabase.GetAssetPath(lighting).StartsWith(dir))
                lighting = AssetDatabase.FindAssets("t:LightingSettings", new[] { dir })
                    .Select(g => AssetDatabase.LoadAssetAtPath<LightingSettings>(AssetDatabase.GUIDToAssetPath(g)))
                    .FirstOrDefault(l => l != null);
            if (lighting == null)
            {
                lighting = new LightingSettings { name = "LightingSettings_BellTower" };
                AssetDatabase.CreateAsset(lighting, dir + "/LightingSettings_BellTower.lighting");
            }
            Undo.RecordObject(lighting, "Bell Tower lighting");
            lighting.bakedGI = true;
            lighting.realtimeGI = false;
            lighting.autoGenerate = false;
            lighting.mixedBakeMode = MixedLightingMode.IndirectOnly;     // "Baked Indirect"
            lighting.lightmapper = LightingSettings.Lightmapper.ProgressiveGPU;
            lighting.directionalityMode = LightmapsMode.CombinedDirectional; // keeps the stone's normal maps in the bounce light
            lighting.lightmapResolution = Resolution;
            lighting.lightmapMaxSize = 1024;
            lighting.lightmapPadding = 2;
            lighting.ao = true;                                          // a touch of contact shading in the corners
            lighting.aoMaxDistance = 0.6f;
            lighting.aoExponentIndirect = 1f;
            lighting.aoExponentDirect = 0f;
            lighting.directSampleCount = 32;
            lighting.indirectSampleCount = 512;
            lighting.environmentSampleCount = 512;                       // the sky only reaches in through the arch
            lighting.maxBounces = 3;
            lighting.filteringMode = LightingSettings.FilterMode.Auto;
            lighting.indirectScale = IndirectIntensity;
            EditorUtility.SetDirty(lighting);
            AssetDatabase.SaveAssets();
            return lighting;
        }
    }
}
