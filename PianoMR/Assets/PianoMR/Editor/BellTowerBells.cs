using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Places the Russian bell model (tools/blender/bell.py -> Models/Bell_Russian.fbx) three times in Env_BellTower,
    /// under Environment/World/Bells (outside the Blockout, so rebuilding the blockout keeps them), and switches off
    /// the blockout's stand-in bell cylinders. The model's origin is the centre of the mouth, so Y = rim height.
    /// Not static: the bells (or their clappers) may swing later. Run again to put them back to these values.
    /// </summary>
    public static class BellTowerBells
    {
        const string ModelPath = "Assets/PianoMR/Models/Bell_Russian.fbx";

        // name, position (rim centre), scale: the main bell 2.4 m wide, the side bells half that.
        static readonly (string name, Vector3 pos, float scale)[] Bells =
        {
            ("Bell_Main", new Vector3(0f, 1.6f, 4.8f), 1f),
            ("Bell_Left", new Vector3(-1.75f, 1.45f, 4.0f), 0.5f),
            ("Bell_Right", new Vector3(1.75f, 1.45f, 4.0f), 0.5f),
        };

        [MenuItem("PianoMR/Environments/Bell Tower/Place Bells", false, 4)]
        public static void Place()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null) { Debug.LogError("[PianoMR] " + ModelPath + " not found. Run tools/blender/bell.py first."); return; }
            if (!BellTowerBlockout.OpenScene(out var scene, out var env)) return;

            string dir = Path.GetDirectoryName(scene.path).Replace('\\', '/') + "/Materials";
            var bronze = AssetDatabase.LoadAssetAtPath<Material>(dir + "/M_Block_Bronze.mat");
            var iron = AssetDatabase.LoadAssetAtPath<Material>(dir + "/M_Block_Iron.mat");
            if (iron == null)
            {
                iron = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "M_Block_Iron" };
                iron.SetColor("_BaseColor", new Color(0.06f, 0.06f, 0.07f));
                iron.SetFloat("_Metallic", 0.7f);
                iron.SetFloat("_Smoothness", 0.35f);
                AssetDatabase.CreateAsset(iron, dir + "/M_Block_Iron.mat");
            }

            var world = env.transform.Find("World") ?? env.transform;
            var group = world.Find("Bells");
            if (group == null)
            {
                group = new GameObject("Bells").transform;
                group.SetParent(world, false);
                Undo.RegisterCreatedObjectUndo(group.gameObject, "Place bells");
            }

            foreach (var (name, pos, scale) in Bells)
            {
                var old = group.Find(name);
                if (old != null) Undo.DestroyObjectImmediate(old.gameObject);

                var bell = (GameObject)PrefabUtility.InstantiatePrefab(model, scene);
                bell.name = name;
                bell.transform.SetParent(group, false);
                bell.transform.localPosition = pos;
                bell.transform.localRotation = Quaternion.identity;
                bell.transform.localScale = Vector3.one * scale;
                foreach (var r in bell.GetComponentsInChildren<MeshRenderer>(true))
                    r.sharedMaterial = r.name.StartsWith("Clapper") ? iron : (bronze != null ? bronze : r.sharedMaterial);
                Undo.RegisterCreatedObjectUndo(bell, "Place bells");
            }

            // Switch off the blockout's stand-in cylinders (kept, so you can compare).
            var standIns = env.transform.Find("World/Blockout/Bells");
            if (standIns != null)
                foreach (var n in new[] { "Bell_Main", "Bell_L", "Bell_R" })
                {
                    var t = standIns.Find(n);
                    if (t == null || !t.gameObject.activeSelf) continue;
                    Undo.RecordObject(t.gameObject, "Place bells");
                    t.gameObject.SetActive(false);
                }

            Selection.activeGameObject = group.gameObject;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[PianoMR] Placed 3 bells under Environment/World/Bells (main 1.0 at rim 1.6 m, sides 0.5 at 1.45 m); " +
                      "blockout bell cylinders switched off. Scene saved.");
        }

        // ---------------------------------------------------------------- lanterns and ropes
        const string LanternPath = "Assets/PianoMR/Models/Lantern.fbx";
        const string RopePath = "Assets/PianoMR/Models/BellRope.fbx";
        static readonly Color LanternLight = new Color(0.89f, 0.64f, 0.31f); // #E3A34E, the concept's lantern colour

        /// <summary>
        /// Places the two wall lanterns (the Sketchfab candle lantern, converted by tools/blender/lantern_import.py) and
        /// two bell ropes (tools/blender/lantern_rope.py), builds their materials from the converted textures in
        /// BellsOfMoscow/Textures/Lantern, puts a warm point light at each candle flame and switches off the blockout's
        /// stand-ins. The lights are realtime for now; step 6 (lighting) decides what gets baked.
        /// </summary>
        [MenuItem("PianoMR/Environments/Bell Tower/Place Lanterns and Ropes", false, 6)]
        public static void PlaceLanternsAndRopes()
        {
            var lanternModel = AssetDatabase.LoadAssetAtPath<GameObject>(LanternPath);
            var ropeModel = AssetDatabase.LoadAssetAtPath<GameObject>(RopePath);
            if (lanternModel == null || ropeModel == null)
            { Debug.LogError("[PianoMR] Lantern.fbx / BellRope.fbx not found. Run tools/blender/lantern_import.py and lantern_rope.py first."); return; }
            if (!BellTowerBlockout.OpenScene(out var scene, out var env)) return;

            string dir = Path.GetDirectoryName(scene.path).Replace('\\', '/') + "/Materials";
            var rope = LitMaterial(dir, "M_BoM_Rope", new Color(0.42f, 0.31f, 0.17f), 0f, 0.1f);
            string tex = Path.GetDirectoryName(scene.path).Replace('\\', '/') + "/Textures/Lantern";
            var (metal, candle, glass, flame) = LanternMaterials(dir, tex);
            if (metal == null) return;

            var world = env.transform.Find("World") ?? env.transform;
            var lanterns = Group(world, "Lanterns");
            var bells = Group(world, "Bells");

            // Origin = where the bracket's top meets the wall face (x = +-3.1); the lantern hangs 0.08-0.23 m out from
            // the wall and 0.27-0.56 m below the origin; the candle flame is 0.16 m out, 0.43 m down.
            foreach (var (name, x, yRot) in new[] { ("Lantern_Left", -3.1f, 0f), ("Lantern_Right", 3.1f, 180f) })
            {
                var l = Spawn(lanternModel, scene, lanterns, name, new Vector3(x, 1.75f, 5.5f), yRot);
                foreach (var r in l.GetComponentsInChildren<MeshRenderer>(true))
                    r.sharedMaterial = r.name.EndsWith("Glass") ? glass : r.name.EndsWith("Flame") ? flame
                                     : r.name.EndsWith("Candle") ? candle : metal;
                var lightGo = new GameObject("Lantern Light");
                lightGo.transform.SetParent(l.transform, false);
                lightGo.transform.localPosition = new Vector3(0.158f, -0.43f, 0f);
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = LanternLight;
                light.intensity = 1.0f; // 16 cm from the wall: brighter burns the stone behind it white
                light.range = 6f;
                light.shadows = LightShadows.None;
            }

            // Origin = the rope's bottom tip at 0.4 m; it reaches up to the bottom of the bell beam (4.125 m).
            foreach (var (name, x, yRot) in new[] { ("Rope_Left", -2.45f, 0f), ("Rope_Right", 2.45f, 90f) })
            {
                var r = Spawn(ropeModel, scene, bells, name, new Vector3(x, 0.4f, 4.8f), yRot);
                foreach (var mr in r.GetComponentsInChildren<MeshRenderer>(true)) mr.sharedMaterial = rope;
            }

            SwitchOff(env.transform.Find("World/Blockout/Lanterns"), "Lantern_L", "Lantern_R");
            SwitchOff(env.transform.Find("World/Blockout/Bells"), "Rope_L", "Rope_R");

            Selection.activeGameObject = lanterns.gameObject;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[PianoMR] Placed 2 lanterns (with warm point lights) and 2 bell ropes; blockout stand-ins switched off. Scene saved.");
        }

        static Transform Group(Transform parent, string name)
        {
            var g = parent.Find(name);
            if (g != null) return g;
            g = new GameObject(name).transform;
            g.SetParent(parent, false);
            Undo.RegisterCreatedObjectUndo(g.gameObject, "Place props");
            return g;
        }

        static GameObject Spawn(GameObject model, UnityEngine.SceneManagement.Scene scene, Transform parent, string name,
                                Vector3 pos, float yRot)
        {
            var old = parent.Find(name);
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(model, scene);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0f, yRot, 0f);
            go.transform.localScale = Vector3.one;
            Undo.RegisterCreatedObjectUndo(go, "Place props");
            return go;
        }

        static void SwitchOff(Transform parent, params string[] names)
        {
            if (parent == null) return;
            foreach (var n in names)
            {
                var t = parent.Find(n);
                if (t == null || !t.gameObject.activeSelf) continue;
                Undo.RecordObject(t.gameObject, "Place props");
                t.gameObject.SetActive(false);
            }
        }

        static Material LitMaterial(string dir, string name, Color color, float metallic, float smoothness)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>($"{dir}/{name}.mat");
            if (m != null) return m; // keep your own changes
            m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(m, $"{dir}/{name}.mat");
            return m;
        }

        /// <summary>Unlit = always full brightness, so the glass and flame read as glowing without bloom.</summary>
        static Material UnlitMaterial(string dir, string name, Color color)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>($"{dir}/{name}.mat");
            if (m != null) return m;
            m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = name };
            m.SetColor("_BaseColor", color);
            AssetDatabase.CreateAsset(m, $"{dir}/{name}.mat");
            return m;
        }

        // ---------------------------------------------------------------- bronze bells
        /// <summary>
        /// Gives the three bells the baked bronze (tools/blender/bell_bronze.py -> Textures/Bronze): dark cast bronze,
        /// verdigris in the recesses, a worn bright lip, dark inside. Builds M_BoM_Bronze (rebuilt each run) and puts it
        /// on the "Bell" part of every bell under World/Bells, and the same baked bronze (M_BoM_ClapperBronze) on the clappers.
        /// </summary>
        [MenuItem("PianoMR/Environments/Bell Tower/Apply Bronze to Bells", false, 5)]
        public static void ApplyBronze()
        {
            if (!BellTowerBlockout.OpenScene(out var scene, out var env)) return;
            string root = Path.GetDirectoryName(scene.path).Replace('\\', '/');
            const string bronze = "tools/blender/bell_bronze.py";
            var m = TexturedLit(root, "Bronze", "Bronze", "M_BoM_Bronze", bronze);                // the bell
            var c = TexturedLit(root, "Bronze", "ClapperBronze", "M_BoM_ClapperBronze", bronze);  // the clapper: its own UVs
            if (m == null || c == null) return;
            AssetDatabase.SaveAssets();

            var bells = env.transform.Find("World/Bells");
            int n = 0;
            if (bells != null)
                foreach (var r in bells.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (r.name != "Bell" && r.name != "Clapper") continue;   // ropes keep their material
                    Undo.RecordObject(r, "Bronze bells");
                    r.sharedMaterial = r.name == "Bell" ? m : c;
                    if (r.name == "Bell") n++;
                }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[PianoMR] M_BoM_Bronze built and put on {n} bell(s), M_BoM_ClapperBronze on their clappers. Scene saved.");
        }

        // ---------------------------------------------------------------- rope
        /// <summary>
        /// Gives the bell ropes the hemp texture set (tools/blender/lantern_rope.py -> Textures/Rope): twisted yarns,
        /// fibre streaks, grime and a few frost crystals, following the strands (the rope's UVs run along them).
        /// Rebuilds M_BoM_Rope and puts it on every rope under World/Bells.
        /// </summary>
        [MenuItem("PianoMR/Environments/Bell Tower/Apply Rope Texture", false, 7)]
        public static void ApplyRopeTexture()
        {
            if (!BellTowerBlockout.OpenScene(out var scene, out var env)) return;
            string root = Path.GetDirectoryName(scene.path).Replace('\\', '/');
            var m = TexturedLit(root, "Rope", "Rope", "M_BoM_Rope", "tools/blender/lantern_rope.py");
            if (m == null) return;
            m.SetFloat("_BumpScale", 1.2f);
            EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssets();

            var bells = env.transform.Find("World/Bells");
            int n = 0;
            if (bells != null)
                foreach (Transform t in bells)
                {
                    if (!t.name.StartsWith("Rope")) continue;
                    foreach (var r in t.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        Undo.RecordObject(r, "Rope texture");
                        r.sharedMaterial = m;
                    }
                    n++;
                }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[PianoMR] M_BoM_Rope rebuilt with the hemp textures and put on {n} rope(s). Scene saved.");
        }

        // ---------------------------------------------------------------- snow
        const string DriftsPath = "Assets/PianoMR/Models/Snowdrifts.fbx";
        const string StoneworkPath = "Assets/PianoMR/Models/Stonework.fbx";

        /// <summary>
        /// Places the stonework (tools/blender/stonework.py, built in world space, so at 0,0,0): the pillars at both sides
        /// of the opening, the arch with the wall above it, and the stone base along the side walls, with snow on the
        /// ledges. The stone material M_BoM_StoneBlocks is a copy of your M_BoM_Wall (same textures and settings) with
        /// tiling 1, since the blocks' UVs are already in real size (2 m per texture tile). The snow uses M_BoM_Snowpack
        /// (Place Snow makes it), the arch's icicles M_BoM_Ice. Switches off the blockout's flat block above the opening (Front_Lintel).
        /// </summary>
        [MenuItem("PianoMR/Environments/Bell Tower/Place Stonework", false, 8)]
        public static void PlaceStonework()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(StoneworkPath);
            if (model == null) { Debug.LogError("[PianoMR] " + StoneworkPath + " not found. Run tools/blender/stonework.py first."); return; }
            if (!BellTowerBlockout.OpenScene(out var scene, out var env)) return;
            string mats = Path.GetDirectoryName(scene.path).Replace('\\', '/') + "/Materials";

            var snow = AssetDatabase.LoadAssetAtPath<Material>(mats + "/M_BoM_Snowpack.mat");
            var ice = AssetDatabase.LoadAssetAtPath<Material>(mats + "/M_BoM_Ice.mat");
            if (snow == null || ice == null)
            { Debug.LogError("[PianoMR] M_BoM_Snowpack / M_BoM_Ice not found. Run PianoMR > Environments > Bell Tower > Place Snow first."); return; }
            var wall = AssetDatabase.LoadAssetAtPath<Material>(mats + "/M_BoM_Wall.mat")
                       ?? AssetDatabase.LoadAssetAtPath<Material>(mats + "/M_BoM_Floor.mat");
            if (wall == null) { Debug.LogError("[PianoMR] M_BoM_Wall (or M_BoM_Floor) not found in " + mats); return; }

            string stonePath = mats + "/M_BoM_StoneBlocks.mat";
            var stone = AssetDatabase.LoadAssetAtPath<Material>(stonePath);
            if (stone == null)
            {
                stone = new Material(wall) { name = "M_BoM_StoneBlocks" };
                AssetDatabase.CreateAsset(stone, stonePath);
            }
            else stone.CopyPropertiesFromMaterial(wall);
            stone.SetTextureScale("_BaseMap", Vector2.one);
            stone.SetTextureOffset("_BaseMap", Vector2.zero);
            EditorUtility.SetDirty(stone);
            AssetDatabase.SaveAssets();

            var world = env.transform.Find("World") ?? env.transform;
            var group = Group(world, "Architecture");
            var go = Spawn(model, scene, group, "Stonework", Vector3.zero, 0f);
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true))
                r.sharedMaterial = r.name.EndsWith("Snow") ? snow : r.name.EndsWith("Icicles") ? ice : stone;

            SwitchOff(env.transform.Find("World/Blockout/Belfry"), "Front_Lintel");

            Selection.activeGameObject = go;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[PianoMR] Stonework placed (pillars, arch, wall base, snow on the ledges); Front_Lintel switched off. Scene saved.");
        }

        /// <summary>
        /// Places the snowdrifts (tools/blender/snow.py, built in world space, so at 0,0,0) under World/Snow, switches
        /// off the blockout's drift blocks, builds M_BoM_Snowpack (tileable snow textures with sparse glints, 1 tile = 1 m)
        /// and M_BoM_Ice, and puts them on the drifts and on every bell's snow cap and icicles (tools/blender/bell.py).
        /// The snow overlays (thin see-through layers on the floor and the side walls) get M_BoM_SnowFloorOverlay and
        /// M_BoM_SnowWallOverlay: their alpha paints soft-edged patches; they sit behind the passthrough cutout, whose
        /// depth keeps them off the real keys and hands.
        /// </summary>
        [MenuItem("PianoMR/Environments/Bell Tower/Place Snow", false, 9)]
        public static void PlaceSnow()
        {
            var drifts = AssetDatabase.LoadAssetAtPath<GameObject>(DriftsPath);
            if (drifts == null) { Debug.LogError("[PianoMR] " + DriftsPath + " not found. Run tools/blender/snow.py first."); return; }
            if (!BellTowerBlockout.OpenScene(out var scene, out var env)) return;
            string root = Path.GetDirectoryName(scene.path).Replace('\\', '/');
            string tex = root + "/Textures/Snow";
            const string script = "tools/blender/snow.py";
            var baseMap = ImportTexture($"{tex}/Snow_BaseColor.png", true, false, false, script);
            var normal = ImportTexture($"{tex}/Snow_Normal.png", false, true, false, script);
            var metSmooth = ImportTexture($"{tex}/Snow_MetSmooth.png", false, false, false, script);
            if (baseMap == null || normal == null || metSmooth == null) return;

            var lit = Shader.Find("Universal Render Pipeline/Lit");
            Material Mat(string name)
            {
                string path = $"{root}/Materials/{name}.mat";
                var mm = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mm == null) { mm = new Material(lit) { name = name }; AssetDatabase.CreateAsset(mm, path); }
                mm.shader = lit;
                mm.shaderKeywords = new string[0];
                return mm;
            }
            var snow = Mat("M_BoM_Snowpack");
            snow.SetTexture("_BaseMap", baseMap); snow.SetColor("_BaseColor", Color.white);
            snow.SetTexture("_BumpMap", normal); snow.SetFloat("_BumpScale", 1f); snow.EnableKeyword("_NORMALMAP");
            snow.SetTexture("_MetallicGlossMap", metSmooth); snow.EnableKeyword("_METALLICSPECGLOSSMAP");
            snow.SetFloat("_Smoothness", 1f); snow.SetFloat("_SmoothnessTextureChannel", 0f);
            // Frosty white ice, as in the concept (clear glossy ice only mirrors the dark night and reads black);
            // a faint glow keeps it white in the dark.
            var ice = Mat("M_BoM_Ice");
            ice.SetColor("_BaseColor", new Color(0.88f, 0.93f, 1f));
            ice.SetFloat("_Metallic", 0f); ice.SetFloat("_Smoothness", 0.55f);
            ice.SetColor("_EmissionColor", new Color(0.10f, 0.12f, 0.17f)); ice.EnableKeyword("_EMISSION");
            ice.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(snow); EditorUtility.SetDirty(ice);
            AssetDatabase.SaveAssets();

            var world = env.transform.Find("World") ?? env.transform;
            var group = Group(world, "Snow");
            // The see-through snow layers on the floor and walls: colour with the snow mask in alpha, normal, smoothness.
            Material Overlay(string prefix)
            {
                var bc = ImportTexture($"{tex}/{prefix}_BaseColor.png", true, false, true, script);
                var nm = ImportTexture($"{tex}/{prefix}_Normal.png", false, true, false, script);
                var sm = ImportTexture($"{tex}/{prefix}_MetSmooth.png", false, false, false, script);
                if (bc == null || nm == null || sm == null) return null;
                var o = Mat("M_BoM_" + prefix + "Overlay");
                o.SetTexture("_BaseMap", bc); o.SetColor("_BaseColor", Color.white);
                o.SetTexture("_BumpMap", nm); o.SetFloat("_BumpScale", 1f); o.EnableKeyword("_NORMALMAP");
                o.SetTexture("_MetallicGlossMap", sm); o.EnableKeyword("_METALLICSPECGLOSSMAP");
                o.SetFloat("_Smoothness", 1f); o.SetFloat("_SmoothnessTextureChannel", 0f);
                Transparent(o, additive: false);
                EditorUtility.SetDirty(o);
                return o;
            }
            var floorOverlay = Overlay("SnowFloor");
            var wallOverlay = Overlay("SnowWall");
            if (floorOverlay == null || wallOverlay == null) return;
            AssetDatabase.SaveAssets();

            var d = Spawn(drifts, scene, group, "Snowdrifts", Vector3.zero, 0f);
            foreach (var r in d.GetComponentsInChildren<MeshRenderer>(true))
            {
                r.sharedMaterial = r.name == "SnowOverlay_Floor" ? floorOverlay
                                 : r.name.StartsWith("SnowOverlay_Wall") ? wallOverlay : snow;
                if (r.name.StartsWith("SnowOverlay")) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            int caps = 0;
            var bells = world.Find("Bells");
            if (bells != null)
                foreach (var r in bells.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (r.name == "Bell_Snow") { Undo.RecordObject(r, "Place snow"); r.sharedMaterial = snow; caps++; }
                    else if (r.name == "Bell_Icicles") { Undo.RecordObject(r, "Place snow"); r.sharedMaterial = ice; }
                }

            SwitchOff(env.transform.Find("World/Blockout/Belfry"), "Drift_L", "Drift_R");

            Selection.activeGameObject = d;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[PianoMR] Snowdrifts placed, snow and ice put on {caps} bell(s); blockout drifts switched off. Scene saved.");
        }

        /// <summary>A URP Lit material from one baked bronze set (Textures/Bronze/&lt;prefix&gt;_*.png), rebuilt each run.</summary>
        /// <summary>A URP Lit material from a generated texture set Textures/folder/prefix_BaseColor, _Normal,
        /// _MetSmooth (R metallic, A smoothness) and _AO; rebuilt each run.</summary>
        static Material TexturedLit(string root, string folder, string prefix, string materialName, string script)
        {
            string tex = root + "/Textures/" + folder + "/" + prefix;
            var baseMap = ImportTexture(tex + "_BaseColor.png", true, false, false, script);
            var normal = ImportTexture(tex + "_Normal.png", false, true, false, script);
            var metSmooth = ImportTexture(tex + "_MetSmooth.png", false, false, false, script);
            var ao = ImportTexture(tex + "_AO.png", false, false, false, script);
            if (baseMap == null || normal == null || metSmooth == null || ao == null) return null;

            string path = $"{root}/Materials/{materialName}.mat";
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(lit) { name = materialName }; AssetDatabase.CreateAsset(m, path); }
            m.shader = lit;
            m.shaderKeywords = new string[0];
            m.SetTexture("_BaseMap", baseMap); m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP");
            m.SetTexture("_MetallicGlossMap", metSmooth); m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_Metallic", 1f); m.SetFloat("_Smoothness", 1f); m.SetFloat("_SmoothnessTextureChannel", 0f);
            m.SetTexture("_OcclusionMap", ao); m.SetFloat("_OcclusionStrength", 1f); m.EnableKeyword("_OCCLUSIONMAP");
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Sets a generated texture's import options (sRGB, normal map, alpha, 1024 on Android) and loads it.</summary>
        static Texture2D ImportTexture(string path, bool srgb, bool normal, bool alpha, string madeBy)
        {
            if (AssetImporter.GetAtPath(path) is TextureImporter ti)
            {
                var android = ti.GetPlatformTextureSettings("Android");
                bool changed = ti.sRGBTexture != srgb || (ti.textureType == TextureImporterType.NormalMap) != normal ||
                               ti.alphaIsTransparency != alpha || !android.overridden || android.maxTextureSize != 1024;
                ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                ti.sRGBTexture = srgb;
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.alphaIsTransparency = alpha;
                android.overridden = true; android.maxTextureSize = 1024;
                ti.SetPlatformTextureSettings(android);
                if (changed) ti.SaveAndReimport();
            }
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (t == null) Debug.LogError($"[PianoMR] Missing texture {path}. Run {madeBy} (and Ctrl+R in Unity).");
            return t;
        }

        // ---------------------------------------------------------------- lantern materials
        /// <summary>
        /// URP materials for the converted lantern, rebuilt each run (they belong to this tool): metal (base, normal,
        /// metallic/smoothness, AO), candle (+ emission), glass (transparent) and flame (additive). Also sets the
        /// textures' import options (normal map, linear data maps, 1024 on Android).
        /// </summary>
        static (Material metal, Material candle, Material glass, Material flame) LanternMaterials(string dir, string tex)
        {
            Texture2D T(string name, bool srgb = true, bool normal = false, bool alpha = false) =>
                ImportTexture($"{tex}/{name}.png", srgb, normal, alpha, "tools/blender/lantern_import.py");

            var baseMap = T("Lantern_BaseColor");
            var normalMap = T("Lantern_Normal", srgb: false, normal: true);
            var metSmooth = T("Lantern_MetSmooth", srgb: false);
            var ao = T("Lantern_AO", srgb: false);
            var candleMs = T("Candle_MetSmooth", srgb: false);
            var emission = T("Lantern_Emission");
            var glassMap = T("Lantern_Glass", alpha: true);
            var flameMap = T("Lantern_Flame", alpha: true);
            if (baseMap == null || flameMap == null) return (null, null, null, null);

            var lit = Shader.Find("Universal Render Pipeline/Lit");
            Material Mat(string name, Shader shader)
            {
                string path = $"{dir}/{name}.mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null) { m = new Material(shader) { name = name }; AssetDatabase.CreateAsset(m, path); }
                m.shader = shader;
                m.shaderKeywords = new string[0];
                return m;
            }
            void Pbr(Material m, Texture2D ms)
            {
                m.SetTexture("_BaseMap", baseMap); m.SetColor("_BaseColor", Color.white);
                m.SetTexture("_BumpMap", normalMap); m.EnableKeyword("_NORMALMAP");
                m.SetTexture("_MetallicGlossMap", ms); m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.SetFloat("_Smoothness", 1f); m.SetFloat("_SmoothnessTextureChannel", 0f);
                m.SetTexture("_OcclusionMap", ao); m.EnableKeyword("_OCCLUSIONMAP");
            }

            var metal = Mat("M_BoM_Lantern_Metal", lit);
            Pbr(metal, metSmooth);

            var candle = Mat("M_BoM_Lantern_Candle", lit);
            Pbr(candle, candleMs);
            candle.SetTexture("_EmissionMap", emission); candle.SetColor("_EmissionColor", Color.white);
            candle.EnableKeyword("_EMISSION");
            candle.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;

            // clear glass: the source multiplies its alpha by 0.26
            var glass = Mat("M_BoM_Lantern_Glass", lit);
            glass.SetTexture("_BaseMap", glassMap); glass.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0.26f));
            glass.SetFloat("_Metallic", 0f); glass.SetFloat("_Smoothness", 0.92f);
            Transparent(glass, additive: false);

            var flame = Mat("M_BoM_Lantern_Flame", Shader.Find("Universal Render Pipeline/Unlit"));
            flame.SetTexture("_BaseMap", flameMap); flame.SetColor("_BaseColor", Color.white);
            Transparent(flame, additive: true);

            foreach (var m in new[] { metal, candle, glass, flame }) EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssets();
            return (metal, candle, glass, flame);
        }

        static void Transparent(Material m, bool additive)
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", additive ? 2f : 0f);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_AlphaClip", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            m.SetShaderPassEnabled("ShadowCaster", false);
        }
    }
}
