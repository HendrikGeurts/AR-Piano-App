using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Builds the Clair de Lune environment (Environments/ClairDeLune/Env_ClairDeLune.unity) and its
    /// theme (Themes/Theme_ClairDeLune.asset). This is the BLOCKOUT: simple grey shapes to settle the
    /// layout and the view from the seat before the real models are made. See DESIGN.md in that folder.
    ///
    /// Layout (world meters, you sit at about (0, 1.2, 0) looking along +Z, the keys' front edge at z 0.35):
    /// a marble terrace on a cliff high above the lake. Straight ahead the terrace edge is open (the note
    /// bars glide out over it) with steps down to a small lower landing; balustrades to the sides with
    /// lanterns on the posts at the opening. Left: an arcade with wisteria. Right: a small round temple with
    /// a statue. The sky (turned 198°) puts the lake ahead and the château ahead-right; our own moon hangs
    /// low ahead-left.
    ///
    /// Run from PianoMR > Environments > Clair de Lune > Build Clair de Lune. It asks before overwriting the scene.
    /// </summary>
    public static class ClairDeLuneSetup
    {
        const string Dir = "Assets/PianoMR/Environments/ClairDeLune";
        const string ScenePath = Dir + "/Env_ClairDeLune.unity";
        const string SceneName = "Env_ClairDeLune";
        const string ThemePath = "Assets/PianoMR/Themes/Theme_ClairDeLune.asset";
        const string SkyPath = Dir + "/Sky/Sky_ClairDeLune.png";
        const string FramePath = "Assets/PianoMR/Models/PianoFrame.fbx";

        /// <summary>
        /// Skybox/Panoramic rotation: lake ahead, château ahead-right (DESIGN.md). Unity turns the sky the
        /// other way round from Blender's world rotation: Unity = 360 - Blender (tools/blender/sky_preview.py).
        /// </summary>
        public const float SkyRotation = 198f;
        /// <summary>Moon direction from the seat: degrees right (negative = left) and up.</summary>
        public static readonly Vector2 MoonAzimuthElevation = new Vector2(-15f, 12f);
        const float MoonDistance = 400f;
        const float MoonAngularRadius = 2f; // degrees; the real moon is 0.25, this one is for the video

        /// <summary>The seated eye in keyboard space (same numbers as the Blender previews).</summary>
        public static readonly Vector3 EyeInKeyboard = new Vector3(52 * KeyboardLayout.StandardWhiteKeyWidth / 2f, 0.46f, -0.33f);

        const float TerraceEdgeZ = 3.0f;   // front edge of the main terrace
        const float OpeningHalf = 2.0f;    // half width of the open middle of the front edge
        const float LowerY = -0.51f;       // lower landing, three steps down
        const float LowerFrontZ = 5.4f;

        static Material _marble, _marbleDark, _rock, _wisteria, _hydrangea, _leaves, _lanternGlow, _statue;

        [MenuItem("PianoMR/Environments/Clair de Lune/Build Clair de Lune", false, 1)]
        public static void Build()
        {
            if (File.Exists(ScenePath) && !Application.isBatchMode &&
                !EditorUtility.DisplayDialog("Rebuild Clair de Lune?",
                    ScenePath + " already exists. Rebuilding replaces it, including your changes to it.", "Rebuild", "Cancel"))
                return;
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            Directory.CreateDirectory(Dir + "/Materials");
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Materials are loaded after NewScene (it unloads assets loaded before it).
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            _marble = SaveMaterial("M_CdL_Marble", lit, new Color(0.78f, 0.77f, 0.76f), 0.55f);
            _marbleDark = SaveMaterial("M_CdL_MarbleDark", lit, new Color(0.52f, 0.51f, 0.52f), 0.4f);
            _rock = SaveMaterial("M_CdL_Rock", lit, new Color(0.16f, 0.16f, 0.19f), 0.15f);
            _wisteria = SaveMaterial("M_CdL_Wisteria", lit, new Color(0.50f, 0.36f, 0.85f), 0.2f);
            _hydrangea = SaveMaterial("M_CdL_Hydrangea", lit, new Color(0.30f, 0.40f, 0.90f), 0.2f);
            _leaves = SaveMaterial("M_CdL_Leaves", lit, new Color(0.10f, 0.20f, 0.13f), 0.25f);
            _statue = SaveMaterial("M_CdL_Statue", lit, new Color(0.85f, 0.84f, 0.82f), 0.35f);
            _lanternGlow = SaveMaterial("M_CdL_LanternGlow", lit, new Color(1f, 0.75f, 0.45f), 0.6f);
            _lanternGlow.EnableKeyword("_EMISSION");
            _lanternGlow.SetColor("_EmissionColor", new Color(1f, 0.62f, 0.28f) * 3f);
            _lanternGlow.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            var lacquer = SaveMaterial("M_CdL_PianoLacquer", lit, new Color(0.008f, 0.008f, 0.01f), 0.95f);
            lacquer.SetFloat("_SpecularHighlights", 0f);
            lacquer.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            var felt = SaveMaterial("M_CdL_PianoFelt", lit, new Color(0.22f, 0.015f, 0.025f), 0.05f);

            var skyMat = SaveMaterial("M_CdL_Sky", Shader.Find("Skybox/Panoramic"), null, 0f);
            skyMat.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(SkyPath));
            skyMat.SetFloat("_Mapping", 1f);      // latitude-longitude
            skyMat.SetFloat("_ImageType", 0f);    // 360°
            skyMat.SetFloat("_Rotation", SkyRotation);
            skyMat.SetFloat("_Exposure", 0.62f);  // the image is blue hour; darker reads as night
            skyMat.SetColor("_Tint", new Color(0.47f, 0.47f, 0.52f));

            var moonMat = SaveMaterial("M_CdL_Moon", Shader.Find("PianoMR/Moon"), null, 0f);
            AssetDatabase.SaveAssets();

            // ---- Lighting: realtime for the blockout; the bake below only captures reflections.
            string lightingPath = Dir + "/LightingSettings_ClairDeLune.lighting";
            var lighting = AssetDatabase.LoadAssetAtPath<LightingSettings>(lightingPath);
            if (lighting == null)
            {
                lighting = new LightingSettings { name = "LightingSettings_ClairDeLune" };
                AssetDatabase.CreateAsset(lighting, lightingPath);
            }
            lighting.bakedGI = false;
            lighting.realtimeGI = false;
            lighting.autoGenerate = false;
            EditorUtility.SetDirty(lighting);
            Lightmapping.lightingSettings = lighting;

            RenderSettings.skybox = skyMat;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.26f, 0.28f, 0.48f);
            RenderSettings.ambientEquatorColor = new Color(0.17f, 0.16f, 0.30f);
            RenderSettings.ambientGroundColor = new Color(0.06f, 0.05f, 0.08f);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = new Color(0.11f, 0.11f, 0.24f);
            RenderSettings.fogDensity = 0.012f;

            var root = new GameObject("Environment");
            var env = root.AddComponent<EnvironmentRoot>();
            var mount = new GameObject("PianoMount").transform;
            mount.SetParent(root.transform, false);
            mount.localPosition = PianoMRSetup.MountPosition;
            env.pianoMount = mount;
            Vector3 eye = mount.TransformPoint(EyeInKeyboard);

            // Moonlight: from the moon's side, but higher than the moon so the terrace gets shape.
            var moonLight = new GameObject("Moonlight").AddComponent<Light>();
            moonLight.transform.SetParent(root.transform, false);
            moonLight.type = LightType.Directional;
            moonLight.color = new Color(0.64f, 0.72f, 1f);
            moonLight.intensity = 0.75f;
            moonLight.shadows = LightShadows.Soft;
            moonLight.shadowStrength = 0.7f;
            moonLight.transform.rotation = Quaternion.LookRotation(-Direction(MoonAzimuthElevation.x, 35f));
            RenderSettings.sun = moonLight;

            var world = new GameObject("World").transform;
            world.SetParent(root.transform, false);
            BuildTerrace(world);
            BuildArcade(world);
            BuildTemple(world);
            BuildMoon(root.transform, eye, moonMat);

            // ---- Piano frame from Blender (tools/blender/piano_frame.py), in keyboard space under the mount.
            var frameAsset = AssetDatabase.LoadAssetAtPath<GameObject>(FramePath);
            if (frameAsset != null)
            {
                var frame = (GameObject)PrefabUtility.InstantiatePrefab(frameAsset, scene);
                frame.name = "Piano Frame";
                frame.transform.SetParent(mount, false);
                foreach (var r in frame.GetComponentsInChildren<MeshRenderer>())
                {
                    r.sharedMaterials = new[] { lacquer, felt };
                    r.gameObject.isStatic = true;
                }
            }
            else Debug.LogWarning("[PianoMR] " + FramePath + " not found. Run tools/blender/piano_frame.py.");

            // Reflections of the sky and terrace for the lacquer and the wet marble.
            var probe = new GameObject("Reflection Probe").AddComponent<ReflectionProbe>();
            probe.transform.SetParent(root.transform, false);
            probe.transform.position = new Vector3(0f, 1.2f, 0.8f);
            probe.mode = ReflectionProbeMode.Baked;
            probe.size = new Vector3(14f, 8f, 12f);
            probe.resolution = 256;
            probe.hdr = true;

            EditorSceneManager.SaveScene(scene, ScenePath);
            if (Lightmapping.Bake()) EditorSceneManager.SaveScene(scene, ScenePath);
            else Debug.LogWarning("[PianoMR] Reflection bake failed. Open Env_ClairDeLune and press Generate Lighting.");
            MainMenuSetup.AddToBuild(ScenePath);
            MainMenuSetup.PutMenuFirstInBuild();
            EnsureTheme();
            // Scene Selection lists every SongTheme, so rebuild it to include this one.
            SceneSelectionSetup.BuildSceneSelection();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Debug.Log("[PianoMR] Clair de Lune blockout built: " + ScenePath + " (and listed in Scene Selection)");
        }

        /// <summary>Creates Theme_ClairDeLune the first time; later runs only keep it pointed at the scene.</summary>
        static void EnsureTheme()
        {
            var theme = AssetDatabase.LoadAssetAtPath<SongTheme>(ThemePath);
            if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<SongTheme>();
                theme.displayName = "Clair de Lune";
                theme.barColor = new Color(0.72f, 0.84f, 1f);  // moonlight
                theme.velocityHighlight = Color.white;
                theme.velocityInfluence = 0.35f;
                theme.speed = 0.3f;
                theme.maxDistance = 9f;                              // out over the cliff edge
                AssetDatabase.CreateAsset(theme, ThemePath);
            }
            theme.environmentScene = SceneName;
            theme.streamHeight = 0.017f; // just over the lacquer deck, which is 15 mm above the keys
            EditorUtility.SetDirty(theme);
            AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------------ layout

        static void BuildTerrace(Transform world)
        {
            var t = Group("Terrace", world);
            Block(t, "Floor", _marble, new Vector3(-4.4f, -0.4f, -4f), new Vector3(6.6f, 0f, TerraceEdgeZ));
            Block(t, "Edge Lip", _marbleDark, new Vector3(-4.5f, -0.16f, TerraceEdgeZ - 0.02f), new Vector3(6.7f, -0.004f, TerraceEdgeZ + 0.1f));
            Block(t, "Cliff", _rock, new Vector3(-6f, -40f, -6f), new Vector3(8f, -0.4f, TerraceEdgeZ - 0.15f));

            // Steps down through the opening to a small lower landing.
            for (int i = 0; i < 3; i++)
            {
                float top = -0.17f * (i + 1);
                float z0 = TerraceEdgeZ + 0.1f + 0.32f * i;
                Block(t, "Step " + (i + 1), _marble, new Vector3(-OpeningHalf, top - 0.4f, z0), new Vector3(OpeningHalf, top, z0 + 0.32f));
            }
            float landingZ0 = TerraceEdgeZ + 0.1f + 0.96f;
            Block(t, "Lower Landing", _marble, new Vector3(-OpeningHalf - 0.2f, LowerY - 0.4f, landingZ0), new Vector3(OpeningHalf + 0.2f, LowerY, LowerFrontZ));
            Block(t, "Lower Cliff", _rock, new Vector3(-OpeningHalf - 0.6f, -40f, TerraceEdgeZ), new Vector3(OpeningHalf + 0.6f, LowerY - 0.4f, LowerFrontZ - 0.2f));

            // Balustrades: the front edge either side of the opening, the right side, the lower landing.
            Balustrade(t, new Vector3(-4.2f, 0f, TerraceEdgeZ - 0.15f), new Vector3(-OpeningHalf, 0f, TerraceEdgeZ - 0.15f));
            Balustrade(t, new Vector3(OpeningHalf, 0f, TerraceEdgeZ - 0.15f), new Vector3(6.4f, 0f, TerraceEdgeZ - 0.15f));
            Balustrade(t, new Vector3(6.4f, 0f, TerraceEdgeZ - 0.15f), new Vector3(6.4f, 0f, -3.8f));
            Balustrade(t, new Vector3(-OpeningHalf - 0.05f, LowerY, landingZ0), new Vector3(-OpeningHalf - 0.05f, LowerY, LowerFrontZ - 0.15f));
            Balustrade(t, new Vector3(-OpeningHalf - 0.05f, LowerY, LowerFrontZ - 0.15f), new Vector3(OpeningHalf + 0.05f, LowerY, LowerFrontZ - 0.15f));
            Balustrade(t, new Vector3(OpeningHalf + 0.05f, LowerY, LowerFrontZ - 0.15f), new Vector3(OpeningHalf + 0.05f, LowerY, landingZ0));

            // Lanterns on the posts either side of the opening and at the landing's front corners.
            Lantern(t, new Vector3(-OpeningHalf - 0.05f, LowerY + 1.0f, LowerFrontZ - 0.15f));
            Lantern(t, new Vector3(OpeningHalf + 0.05f, LowerY + 1.0f, LowerFrontZ - 0.15f));

            // Urns with hydrangeas on the front corner posts, hydrangea bushes along the front.
            Urn(t, new Vector3(-4.2f, 1.0f, TerraceEdgeZ - 0.15f));
            Urn(t, new Vector3(6.4f, 1.0f, TerraceEdgeZ - 0.15f));
            Bush(t, new Vector3(-2.5f, 0f, 2.35f), 0.75f);
            Bush(t, new Vector3(-3.3f, 0f, 1.6f), 0.65f);
            Bush(t, new Vector3(2.4f, 0f, 2.35f), 0.7f);
            Bush(t, new Vector3(3.2f, 0f, 2.5f), 0.6f);
        }

        /// <summary>The arcade on the left (mood image 1), wisteria pouring over it.</summary>
        static void BuildArcade(Transform world)
        {
            var a = Group("Arcade", world);
            const float x = -3.9f, top = 3.2f;
            float[] pillarsZ = { -2.6f, -0.6f, 1.4f, 2.85f };
            foreach (float z in pillarsZ)
            {
                Block(a, "Pillar Base", _marbleDark, new Vector3(x - 0.32f, 0f, z - 0.32f), new Vector3(x + 0.32f, 0.25f, z + 0.32f));
                Block(a, "Pillar", _marble, new Vector3(x - 0.24f, 0.25f, z - 0.24f), new Vector3(x + 0.24f, top - 0.2f, z + 0.24f));
                Block(a, "Capital", _marbleDark, new Vector3(x - 0.32f, top - 0.2f, z - 0.32f), new Vector3(x + 0.32f, top, z + 0.32f));
            }
            Block(a, "Entablature", _marble, new Vector3(x - 0.34f, top, -2.95f), new Vector3(x + 0.34f, top + 0.5f, 3.2f));
            // Arch shoulders between the pillars (stand-ins for the curved arches).
            for (int i = 0; i < pillarsZ.Length - 1; i++)
                Block(a, "Arch Shoulder", _marble, new Vector3(x - 0.22f, top - 0.6f, pillarsZ[i]), new Vector3(x + 0.22f, top, pillarsZ[i + 1]));
            // Low wall between the pillars, towards the drop.
            Block(a, "Parapet", _marbleDark, new Vector3(x - 0.18f, 0f, -2.6f), new Vector3(x + 0.18f, 0.55f, 2.85f));
            // Pergola beams reaching over the front-left of the terrace.
            foreach (float z in new[] { 1.4f, 2.15f, 2.85f })
                Block(a, "Pergola Beam", _marbleDark, new Vector3(x, top + 0.1f, z - 0.09f), new Vector3(-1.9f, top + 0.3f, z + 0.09f));

            // Wisteria: hanging clusters along the arcade and from the pergola; longest at the front corner,
            // where they come down into the top-left of the seated view.
            var rnd = new System.Random(7);
            for (int i = 0; i < 46; i++)
            {
                bool pergola = i >= 26;
                float cz = pergola ? Mathf.Lerp(1.3f, 2.95f, (float)rnd.NextDouble()) : Mathf.Lerp(-2.9f, 3.1f, (float)rnd.NextDouble());
                float cx = pergola ? Mathf.Lerp(-3.7f, -2.0f, (float)rnd.NextDouble()) : x + Mathf.Lerp(-0.35f, 0.45f, (float)rnd.NextDouble());
                float front = Mathf.InverseLerp(-2.9f, 3.1f, cz);
                float length = Mathf.Lerp(0.45f, 1.0f, (float)rnd.NextDouble()) * (0.7f + 0.9f * front);
                float y0 = top + (pergola ? 0.1f : 0f);
                Block(a, "Wisteria", _wisteria, new Vector3(cx - 0.09f, y0 - length, cz - 0.09f), new Vector3(cx + 0.09f, y0, cz + 0.09f));
            }
            Block(a, "Wisteria Canopy", _leaves, new Vector3(x - 0.55f, top + 0.45f, -3f), new Vector3(x + 0.6f, top + 0.8f, 3.2f));
        }

        /// <summary>A small round temple on the right with the thinking statue (mood image 2).</summary>
        static void BuildTemple(Transform world)
        {
            var t = Group("Temple", world);
            var c = new Vector3(4.5f, 0f, 0.6f);
            Cylinder(t, "Temple Base", _marbleDark, c + new Vector3(0, 0.15f, 0), 3.2f, 0.3f);
            Cylinder(t, "Temple Step", _marble, c + new Vector3(0, 0.4f, 0), 2.9f, 0.2f);
            for (int i = 0; i < 8; i++)
            {
                float ang = i * 45f * Mathf.Deg2Rad;
                var p = c + new Vector3(Mathf.Cos(ang) * 1.22f, 0f, Mathf.Sin(ang) * 1.22f);
                Cylinder(t, "Column", _marble, p + new Vector3(0, 0.5f + 1.4f, 0), 0.26f, 2.8f);
            }
            Cylinder(t, "Entablature", _marble, c + new Vector3(0, 3.48f, 0), 2.95f, 0.36f);
            var dome = Primitive(PrimitiveType.Sphere, "Dome", t, _marble);
            dome.transform.position = c + new Vector3(0, 3.66f, 0);
            dome.transform.localScale = new Vector3(2.7f, 1.9f, 2.7f);
            // Statue on a pedestal, facing the piano.
            Block(t, "Pedestal", _marbleDark, c + new Vector3(-0.35f, 0.5f, -0.35f), c + new Vector3(0.35f, 1.3f, 0.35f));
            var statue = Primitive(PrimitiveType.Capsule, "Statue (stand-in)", t, _statue);
            statue.transform.position = c + new Vector3(0, 1.85f, 0);
            statue.transform.localScale = new Vector3(0.5f, 0.55f, 0.5f);
            Bush(t, c + new Vector3(-1.7f, 0f, 0.9f), 0.7f);
            Bush(t, c + new Vector3(-1.5f, 0f, -0.9f), 0.6f);
        }

        static void BuildMoon(Transform parent, Vector3 eye, Material mat)
        {
            Vector3 dir = Direction(MoonAzimuthElevation.x, MoonAzimuthElevation.y);
            var moon = Primitive(PrimitiveType.Quad, "Moon", parent, mat);
            moon.isStatic = false;
            moon.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            moon.transform.position = eye + dir * MoonDistance;
            moon.transform.rotation = Quaternion.LookRotation(dir);
            // The disc is half the quad's radius (_DiscRadius 0.25); the rest is the halo.
            float discRadius = MoonDistance * Mathf.Tan(MoonAngularRadius * Mathf.Deg2Rad);
            moon.transform.localScale = Vector3.one * discRadius / 0.25f;
        }

        /// <summary>World direction from degrees right of straight ahead (+Z) and degrees up.</summary>
        public static Vector3 Direction(float azimuth, float elevation)
        {
            float az = azimuth * Mathf.Deg2Rad, el = elevation * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Cos(az) * Mathf.Cos(el));
        }

        // ------------------------------------------------------------------ pieces

        static void Balustrade(Transform parent, Vector3 from, Vector3 to)
        {
            var g = Group("Balustrade", parent);
            Vector3 d = to - from;
            float len = d.magnitude;
            var rot = Quaternion.LookRotation(d.normalized);
            g.SetPositionAndRotation(from, rot);
            LocalBlock(g, "Plinth", _marbleDark, new Vector3(-0.16f, 0f, 0f), new Vector3(0.16f, 0.14f, len));
            LocalBlock(g, "Rail", _marble, new Vector3(-0.17f, 0.82f, 0f), new Vector3(0.17f, 0.95f, len));
            int n = Mathf.Max(1, Mathf.RoundToInt((len - 0.5f) / 0.22f));
            for (int i = 0; i < n; i++)
            {
                float z = Mathf.Lerp(0.3f, len - 0.3f, n == 1 ? 0.5f : (float)i / (n - 1));
                var b = Primitive(PrimitiveType.Cylinder, "Baluster", g, _marble);
                b.transform.localPosition = new Vector3(0f, 0.48f, z);
                b.transform.localRotation = Quaternion.identity;
                b.transform.localScale = new Vector3(0.11f, 0.34f, 0.11f);
            }
            foreach (float z in new[] { 0f, len })
                LocalBlock(g, "Post", _marble, new Vector3(-0.19f, 0f, z - 0.19f), new Vector3(0.19f, 1.0f, z + 0.19f));
        }

        static void Lantern(Transform parent, Vector3 basePos)
        {
            var g = Group("Lantern", parent);
            Block(g, "Lantern Cap", _marbleDark, basePos + new Vector3(-0.13f, 0.38f, -0.13f), basePos + new Vector3(0.13f, 0.44f, 0.13f));
            Block(g, "Lantern Glass", _lanternGlow, basePos + new Vector3(-0.1f, 0.04f, -0.1f), basePos + new Vector3(0.1f, 0.38f, 0.1f));
            var light = new GameObject("Lantern Light").AddComponent<Light>();
            light.transform.SetParent(g, false);
            light.transform.position = basePos + new Vector3(0, 0.22f, 0);
            light.type = LightType.Point;
            light.color = new Color(1f, 0.62f, 0.3f);
            light.intensity = 1.6f;
            light.range = 4.5f;
            light.shadows = LightShadows.None;
        }

        static void Urn(Transform parent, Vector3 basePos)
        {
            var g = Group("Urn", parent);
            Cylinder(g, "Urn Foot", _marbleDark, basePos + new Vector3(0, 0.08f, 0), 0.22f, 0.16f);
            var bowl = Primitive(PrimitiveType.Sphere, "Urn Bowl", g, _marble);
            bowl.transform.position = basePos + new Vector3(0, 0.33f, 0);
            bowl.transform.localScale = new Vector3(0.5f, 0.4f, 0.5f);
            var flowers = Primitive(PrimitiveType.Sphere, "Hydrangea", g, _hydrangea);
            flowers.transform.position = basePos + new Vector3(0, 0.6f, 0);
            flowers.transform.localScale = new Vector3(0.62f, 0.45f, 0.62f);
        }

        static void Bush(Transform parent, Vector3 groundPos, float size)
        {
            var g = Group("Hydrangea Bush", parent);
            var leaves = Primitive(PrimitiveType.Sphere, "Leaves", g, _leaves);
            leaves.transform.position = groundPos + new Vector3(0, size * 0.45f, 0);
            leaves.transform.localScale = new Vector3(size * 1.5f, size, size * 1.4f);
            var rnd = new System.Random(groundPos.GetHashCode());
            for (int i = 0; i < 5; i++)
            {
                var f = Primitive(PrimitiveType.Sphere, "Flower Head", g, _hydrangea);
                float a = (float)rnd.NextDouble() * Mathf.PI * 2f;
                f.transform.position = groundPos + new Vector3(Mathf.Cos(a) * size * 0.45f, size * (0.65f + 0.25f * (float)rnd.NextDouble()), Mathf.Sin(a) * size * 0.4f);
                f.transform.localScale = Vector3.one * size * 0.42f;
            }
        }

        // ------------------------------------------------------------------ helpers

        static Transform Group(string name, Transform parent)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.gameObject.isStatic = true;
            return t;
        }

        static GameObject Primitive(PrimitiveType type, string name, Transform parent, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            go.isStatic = true;
            return go;
        }

        /// <summary>An axis-aligned box between two world corners.</summary>
        static void Block(Transform parent, string name, Material mat, Vector3 min, Vector3 max)
        {
            var go = Primitive(PrimitiveType.Cube, name, parent, mat);
            go.transform.position = (min + max) * 0.5f;
            go.transform.rotation = Quaternion.identity;
            go.transform.localScale = new Vector3(Mathf.Abs(max.x - min.x), Mathf.Abs(max.y - min.y), Mathf.Abs(max.z - min.z));
        }

        /// <summary>A box between two corners in the parent's local space.</summary>
        static void LocalBlock(Transform parent, string name, Material mat, Vector3 min, Vector3 max)
        {
            var go = Primitive(PrimitiveType.Cube, name, parent, mat);
            go.transform.localPosition = (min + max) * 0.5f;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = max - min;
        }

        static void Cylinder(Transform parent, string name, Material mat, Vector3 center, float diameter, float height)
        {
            var go = Primitive(PrimitiveType.Cylinder, name, parent, mat);
            go.transform.position = center;
            go.transform.localScale = new Vector3(diameter, height * 0.5f, diameter);
        }

        static Material SaveMaterial(string name, Shader shader, Color? color, float smoothness)
        {
            string path = $"{Dir}/Materials/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            else mat.shader = shader;
            if (color.HasValue && mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color.Value);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
