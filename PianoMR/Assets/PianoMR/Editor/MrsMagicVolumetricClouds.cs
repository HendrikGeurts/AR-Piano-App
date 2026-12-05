using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Step 4 of Mrs Magic, part 2: the cloud sea under the summit as real volumetric clouds
    /// (ThirdParty/VolumetricClouds, jiaozi158's URP port of HDRP's clouds; chosen over baked cloud meshes). They are
    /// far too heavy for the Quest, but the videos' virtual world is rendered on the PC by Render Take, so they only go
    /// on the PC renderer (Assets/Settings/PC_Renderer.asset); the Quest's Mobile renderer ignores the Volume.
    /// The menu adds the renderer feature to the PC renderer (once), puts a global Volume "Volumetric Clouds" with
    /// Clouds/VolumetricClouds_Profile.asset under World (the numbers: see Apply below, used when the profile is made;
    /// after that edit the profile), saves the scene and renders previews to tools/blender/previews/mrsmagic_vclouds_*.png.
    /// Render Cloud Motion Test renders 20 s of their motion to mrsmagic_vclouds_motion.mp4.
    /// Headless: Unity.exe -batchmode -quit -projectPath ... -executeMethod PianoMR.EditorTools.MrsMagicVolumetricClouds.Batch
    /// (or .BatchMotion).
    /// </summary>
    public static class MrsMagicVolumetricClouds
    {
        const string RendererFile = "Assets/Settings/PC_Renderer.asset";
        const string CloudsMaterial = "Assets/ThirdParty/VolumetricClouds/VolumetricClouds.mat";
        const string ProfileFile = MrsMagicBlockout.Dir + "/Clouds/VolumetricClouds_Profile.asset";
        const int Size = 1000;
        const float Wind = 40f, Billow = 8f;   // km/h
        const int MotionSize = 720, MotionFps = 30;
        const float MotionSeconds = 20f;

        [MenuItem("PianoMR/Environments/Mrs Magic/Volumetric Clouds", false, 3)]
        public static void Run()
        {
            if (!SetUp()) return;
            RenderPreviews();
        }

        public static void Batch()
        {
            if (SetUp()) RenderPreviews();
        }

        static bool SetUp()
        {
            if (!AddRendererFeature()) return false;
            if (!MrsMagicBlockout.OpenScene(out var scene, out var env)) return false;
            var world = env.transform.Find("World") ?? env.transform;

            // the profile with its Volumetric Clouds override, made once; after that the numbers are the profile's
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfileFile);
            if (profile == null)
            {
                if (!AssetDatabase.IsValidFolder(MrsMagicBlockout.Dir + "/Clouds")) AssetDatabase.CreateFolder(MrsMagicBlockout.Dir, "Clouds");
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, ProfileFile);
                var vc = profile.Add<VolumetricClouds>(true);
                Apply(vc);
                AssetDatabase.AddObjectToAsset(vc, profile);
                EditorUtility.SetDirty(profile);
                AssetDatabase.SaveAssets();
            }

            var go = world.Find("Volumetric Clouds")?.gameObject;
            if (go == null)
            {
                go = new GameObject("Volumetric Clouds");
                go.transform.SetParent(world, false);
                Undo.RegisterCreatedObjectUndo(go, "Volumetric clouds");
            }
            var volume = go.GetComponent<Volume>();
            if (volume == null) volume = Undo.AddComponent<Volume>(go);
            volume.isGlobal = true;
            volume.priority = 10;
            volume.sharedProfile = profile;

            var near = world.Find("Near Clouds");   // the baked cloud meshes of the first try, replaced by these
            if (near != null) Undo.DestroyObjectImmediate(near.gameObject);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return true;
        }

        /// <summary>A cloud sea at our scale: the package is made for kilometre-high skies, ours lies 8-120 m under
        /// the summit with puffs tens of meters across.</summary>
        static void Apply(VolumetricClouds vc)
        {
            void On(VolumeParameter p) => p.overrideState = true;
            vc.state.value = true; On(vc.state);
            vc.localClouds.value = true; On(vc.localClouds);                 // in the scene, seen from above
            vc.bottomAltitude.value = -120f; On(vc.bottomAltitude);           // (the PianoMR patch allows < 0)
            vc.altitudeRange.value = 112f; On(vc.altitudeRange);              // tops at -8, just under the meadow's edge
            vc.densityMultiplier.value = 1.0f; On(vc.densityMultiplier);     // small clouds need more density to look solid
            vc.shapeFactor.value = 0.75f; On(vc.shapeFactor);
            vc.shapeScale.value = 150f; On(vc.shapeScale);                    // noise tile 100000/scale = ~670 m
            vc.erosionFactor.value = 0.8f; On(vc.erosionFactor);
            vc.erosionScale.value = 2500f; On(vc.erosionScale);               // ~40 m detail tile
            vc.microErosion.value = true; On(vc.microErosion);
            vc.microErosionFactor.value = 0.5f; On(vc.microErosionFactor);
            vc.microErosionScale.value = 7000f; On(vc.microErosionScale);
            vc.earthCurvature.value = 0f; On(vc.earthCurvature);
            vc.numPrimarySteps.value = 256; On(vc.numPrimarySteps);           // offline on the PC: quality over speed
            vc.numLightSteps.value = 8; On(vc.numLightSteps);
            vc.temporalAccumulationFactor.value = 0f; On(vc.temporalAccumulationFactor);  // no smearing with head motion
            vc.fadeInMode.value = VolumetricClouds.CloudFadeInMode.Manual; On(vc.fadeInMode);
            vc.fadeInStart.value = 0f; On(vc.fadeInStart);
            vc.fadeInDistance.value = 1f; On(vc.fadeInDistance);
            vc.ambientLightProbeDimmer.value = 1.2f; On(vc.ambientLightProbeDimmer);
            vc.sunLightDimmer.value = 0.38f; On(vc.sunLightDimmer);
            vc.multiScattering.value = 0.5f; On(vc.multiScattering);
            vc.scatteringTint.value = new Color(0.4f, 0.1f, 0.45f); On(vc.scatteringTint);
            vc.powderEffectIntensity.value = 0.15f; On(vc.powderEffectIntensity);
            // Motion (Render Take runs the clouds' clock on the clip time, VolumetricCloudsURP.TimeOverride): a gentle
            // breeze carrying the cloud sea from left to right as seen from the piano, the big shapes faster than
            // their fine detail so they slowly change shape as they go, and both rising a little, so they billow.
            vc.globalSpeed.value = Wind; On(vc.globalSpeed);                  // km/h
            vc.globalOrientation.value = 0f; On(vc.globalOrientation);         // towards +X: left to right, facing the sun
            vc.shapeSpeedMultiplier.value = 1f; On(vc.shapeSpeedMultiplier);
            vc.erosionSpeedMultiplier.value = 1f; On(vc.erosionSpeedMultiplier);       // detail carried along (0.25 made near clouds swim)
            vc.altitudeDistortion.value = 0.25f; On(vc.altitudeDistortion);
            vc.verticalShapeWindSpeed.value = Billow; On(vc.verticalShapeWindSpeed);          // km/h, rising shapes
            vc.verticalErosionWindSpeed.value = Billow * 2f; On(vc.verticalErosionWindSpeed); // detail churns faster
            // Custom preset, overridden: otherwise the renderer re-applies the default preset's numbers every frame
            var so = new SerializedObject(vc);
            var preset = so.FindProperty("m_CloudPreset");
            preset.FindPropertyRelative("m_OverrideState").boolValue = true;
            preset.FindPropertyRelative("m_Value").enumValueIndex = (int)VolumetricClouds.CloudPresets.Custom;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static bool AddRendererFeature()
        {
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererFile);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(CloudsMaterial);
            if (data == null || mat == null)
            {
                Debug.LogError($"[PianoMR] {RendererFile} or {CloudsMaterial} not found.");
                return false;
            }
            var feature = data.rendererFeatures.OfType<VolumetricCloudsURP>().FirstOrDefault();
            if (feature == null)
            {
                feature = ScriptableObject.CreateInstance<VolumetricCloudsURP>();
                feature.name = "VolumetricCloudsURP";
                AssetDatabase.AddObjectToAsset(feature, data);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long localId);
                var so = new SerializedObject(data);
                var list = so.FindProperty("m_RendererFeatures");
                var map = so.FindProperty("m_RendererFeatureMap");
                list.arraySize++; list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = feature;
                map.arraySize++; map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
                so.ApplyModifiedPropertiesWithoutUndo();
                Debug.Log("[PianoMR] Volumetric Clouds renderer feature added to " + RendererFile);
            }
            var fso = new SerializedObject(feature);
            fso.FindProperty("material").objectReferenceValue = mat;
            fso.FindProperty("resolutionScale").floatValue = 1f;   // full resolution: rendered offline
            fso.FindProperty("reflectionProbe").boolValue = false;
            fso.ApplyModifiedPropertiesWithoutUndo();
            feature.SetActive(true);
            data.SetDirty();
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();
            return true;
        }

        static void RenderPreviews() => RenderPreviews("vclouds");

        /// <summary>The usual Mrs Magic preview set (recording, ahead, overview, left, right, behind; plus far: the
        /// whole mountain in the clouds) to tools/blender/previews/mrsmagic_[name]_*.png, with the PC renderer.</summary>
        internal static void RenderPreviews(string name, bool far = false)
        {
            if (!MrsMagicBlockout.OpenScene(out _, out var env)) return;
            var eyeT = env.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "PlayerView");
            Vector3 eye = eyeT != null ? eyeT.position : new Vector3(0f, 1.2f, 0f);
            // the PC renderer, whatever the editor's platform
            int previousQuality = QualitySettings.GetQualityLevel();
            int pc = System.Array.IndexOf(QualitySettings.names, "PC");
            if (pc >= 0) QualitySettings.SetQualityLevel(pc, true);
            string outDir = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(Application.dataPath)), "tools", "blender", "previews");
            Directory.CreateDirectory(outDir);
            VolumetricCloudsURP.TimeOverride = 0f;   // the same clouds (and grass) every time
            EnvironmentClock.Override = 0f; EnvironmentClock.Push();
            try
            {
                Shoot(Path.Combine(outDir, $"mrsmagic_{name}_recording.png"), eye, Quaternion.Euler(30f, 0f, 0f), 80f);
                Shoot(Path.Combine(outDir, $"mrsmagic_{name}_ahead.png"), eye, Quaternion.Euler(0f, 0f, 0f), 80f);
                Shoot(Path.Combine(outDir, $"mrsmagic_{name}_overview.png"), new Vector3(0f, 9f, -20f), Quaternion.Euler(22f, 0f, 0f), 80f);
                Shoot(Path.Combine(outDir, $"mrsmagic_{name}_left.png"), eye, Quaternion.Euler(10f, -90f, 0f), 80f);
                Shoot(Path.Combine(outDir, $"mrsmagic_{name}_right.png"), eye, Quaternion.Euler(10f, 90f, 0f), 80f);
                Shoot(Path.Combine(outDir, $"mrsmagic_{name}_behind.png"), eye, Quaternion.Euler(10f, 180f, 0f), 80f);
                if (far) Shoot(Path.Combine(outDir, $"mrsmagic_{name}_far.png"), new Vector3(-70f, 25f, -110f), Quaternion.Euler(14f, 32f, 0f), 60f);
            }
            finally
            {
                if (pc >= 0) QualitySettings.SetQualityLevel(previousQuality, true);
                VolumetricCloudsURP.TimeOverride = -1f;
                EnvironmentClock.Override = -1f;
            }
            Debug.Log($"[PianoMR] Mrs Magic previews ({name}) written to " + outDir);
        }

        [MenuItem("PianoMR/Environments/Mrs Magic/Render Cloud Motion Test", false, 4)]
        public static void RenderMotion() => RenderMotion("vclouds_motion", Quaternion.Euler(14f, 0f, 0f), MotionSeconds);

        /// <summary>A clip from the player's eye, looking rot, to tools/blender/previews/mrsmagic_[name].mp4 (the
        /// clouds' and the environment's clocks on the clip's time, PC renderer).</summary>
        internal static void RenderMotion(string name, Quaternion rot, float seconds)
        {
            if (!MrsMagicBlockout.OpenScene(out _, out var env)) return;
            var eyeT = env.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "PlayerView");
            Vector3 eye = eyeT != null ? eyeT.position : new Vector3(0f, 1.2f, 0f);
            string previews = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(Application.dataPath)), "tools", "blender", "previews");
            string frames = Path.Combine(previews, "cloud_motion_frames");
            if (Directory.Exists(frames)) Directory.Delete(frames, true);
            Directory.CreateDirectory(frames);

            int previousQuality = QualitySettings.GetQualityLevel();
            int pc = System.Array.IndexOf(QualitySettings.names, "PC");
            if (pc >= 0) QualitySettings.SetQualityLevel(pc, true);
            var go = new GameObject("Motion Camera") { hideFlags = HideFlags.HideAndDontSave };
            var cam = go.AddComponent<Camera>();
            go.AddComponent<UniversalAdditionalCameraData>();
            cam.transform.SetPositionAndRotation(eye, rot);
            cam.fieldOfView = 80f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 1000f;
            cam.clearFlags = CameraClearFlags.Skybox;
            var rt = new RenderTexture(MotionSize, MotionSize, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var tex = new Texture2D(MotionSize, MotionSize, TextureFormat.RGB24, false);
            var request = new RenderPipeline.StandardRequest { destination = rt };
            int count = Mathf.RoundToInt(seconds * MotionFps);
            try
            {
                for (int f = 0; f < count; f++)
                {
                    VolumetricCloudsURP.TimeOverride = f / (float)MotionFps;
                    EnvironmentClock.Override = f / (float)MotionFps; EnvironmentClock.Push();
                    for (int i = 0; i < (f == 0 ? 3 : 1); i++)   // the first frame twice more, for the ambient probe
                        RenderPipeline.SubmitRenderRequest(cam, request);
                    var was = RenderTexture.active; RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, MotionSize, MotionSize), 0, 0);
                    RenderTexture.active = was;
                    File.WriteAllBytes(Path.Combine(frames, $"f{f:0000}.png"), tex.EncodeToPNG());
                }
            }
            finally
            {
                VolumetricCloudsURP.TimeOverride = -1f;
                EnvironmentClock.Override = -1f;
                if (pc >= 0) QualitySettings.SetQualityLevel(previousQuality, true);
                rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(go);
            }

            string mp4 = Path.Combine(previews, $"mrsmagic_{name}.mp4");
            var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = TakeReplay.FfmpegPath(),
                Arguments = $"-y -loglevel error -framerate {MotionFps} -i \"{Path.Combine(frames, "f%04d.png")}\" " +
                            $"-c:v libx264 -pix_fmt yuv420p -crf 18 \"{mp4}\"",
                UseShellExecute = false, CreateNoWindow = true,
            });
            p.WaitForExit();
            if (p.ExitCode == 0) Directory.Delete(frames, true);
            Debug.Log(p.ExitCode == 0
                ? $"[PianoMR] Motion clip: {mp4} ({seconds:0} s)"
                : $"[PianoMR] ffmpeg failed ({p.ExitCode}); the frames are in {frames}");
        }

        /// <summary>Headless: -executeMethod PianoMR.EditorTools.MrsMagicVolumetricClouds.BatchMotion</summary>
        public static void BatchMotion() => RenderMotion();

        /// <summary>One extra preview (a close-up, say) to tools/blender/previews/mrsmagic_[name].png, set up like
        /// RenderPreviews (PC renderer, clocks at 0).</summary>
        internal static void RenderShot(string name, Vector3 pos, Quaternion rot, float fov)
        {
            if (!MrsMagicBlockout.OpenScene(out _, out _)) return;
            int previousQuality = QualitySettings.GetQualityLevel();
            int pc = System.Array.IndexOf(QualitySettings.names, "PC");
            if (pc >= 0) QualitySettings.SetQualityLevel(pc, true);
            string outDir = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(Application.dataPath)), "tools", "blender", "previews");
            Directory.CreateDirectory(outDir);
            VolumetricCloudsURP.TimeOverride = 0f;
            EnvironmentClock.Override = 0f; EnvironmentClock.Push();
            try { Shoot(Path.Combine(outDir, $"mrsmagic_{name}.png"), pos, rot, fov); }
            finally
            {
                if (pc >= 0) QualitySettings.SetQualityLevel(previousQuality, true);
                VolumetricCloudsURP.TimeOverride = -1f;
                EnvironmentClock.Override = -1f;
            }
        }

        static void Shoot(string path, Vector3 pos, Quaternion rot, float fov)
        {
            var go = new GameObject("Preview Camera") { hideFlags = HideFlags.HideAndDontSave };
            var cam = go.AddComponent<Camera>();
            go.AddComponent<UniversalAdditionalCameraData>();
            cam.transform.SetPositionAndRotation(pos, rot);
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 1000f;
            cam.clearFlags = CameraClearFlags.Skybox;
            var rt = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var request = new RenderPipeline.StandardRequest { destination = rt };
            var timer = new System.Diagnostics.Stopwatch();
            for (int i = 0; i < 4; i++)   // a few frames, so the clouds' ambient probe and history settle
            {
                if (i == 3) timer.Start();
                if (RenderPipeline.SupportsRenderRequest(cam, request)) RenderPipeline.SubmitRenderRequest(cam, request);
                else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
            }
            var sync = new Texture2D(1, 1, TextureFormat.RGBA32, false);   // wait for the GPU to finish the frame
            var was = RenderTexture.active; RenderTexture.active = rt;
            sync.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); RenderTexture.active = was;
            timer.Stop(); Object.DestroyImmediate(sync);
            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
            tex.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            rt.Release(); Object.DestroyImmediate(rt);
            Object.DestroyImmediate(go);
            Debug.Log($"[PianoMR] Preview: {path} (last frame {timer.Elapsed.TotalMilliseconds:0} ms at {Size}x{Size})");
        }
    }
}
