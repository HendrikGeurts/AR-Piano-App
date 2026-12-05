#if UNITY_EDITOR
using System;
using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Debug = UnityEngine.Debug;

namespace PianoMR
{
    /// <summary>Everything the Render Take window sets.</summary>
    [Serializable]
    public class ReplaySettings
    {
        public string midiPath = "";
        public string videoPath = "";
        public string themePath = "";
        [Tooltip("Render the take in another environment: a SongTheme asset path; empty = the one it was played in.")]
        public string environmentOverride = "";
        public string ffmpegPath = "";
        public bool render;

        [Tooltip("Milliseconds added to the MIDI (+ = bars start later). Fix it if the bars and the real " +
                 "fingers don't start together.")]
        public float midiOffsetMs = 0f;
        [Tooltip("Lower = better and bigger. 16 is close to lossless for YouTube.")]
        public int crf = 16;
        [Tooltip("Anti-aliasing samples for the virtual render (1, 2, 4 or 8).")]
        public int msaa = 4;
        [Tooltip("Also write base.check.mp4: real and virtual mixed 50 / 50.")]
        public bool makeCheck = true;

        public bool paused;
        [Tooltip("Set to jump (seconds into the clip); -1 = keep playing.")]
        public float seek = -1f;
    }

    /// <summary>
    /// Renders the virtual world of a room-view take (PianoMR > Render Take) in Core.unity in the editor,
    /// one image for every frame of the take in the Quest's video: from the same left eye (its recorded
    /// pose), with the same framing and size as the video, the note bars at the moment that frame shows.
    /// Writes base.virtual.mp4 and base.matte.mp4 (white where the headset shows the real keys), cuts the
    /// same frames out of the Quest video as base.real.mp4, and mixes the two into base.check.mp4. All
    /// three clips have the same size, frame rate and frame count, so they stack in any editor.
    /// Needs base.sync.csv (made by the window's first step) and ffmpeg.
    /// </summary>
    [DefaultExecutionOrder(-150)]
    public class TakeReplay : MonoBehaviour
    {
        public const string SettingsKey = "PianoMR.Replay.Settings.v2";
        public const string RunKey = "PianoMR.Replay.Run";

        public static TakeReplay Current { get; private set; }
        public ReplaySettings settings = new ReplaySettings();
        public TakeData Take => _take;
        public int Frame => _frame;
        public double ClipTime => _take != null && _take.videoFps > 0 ? _frame / _take.videoFps : 0;
        public string Message { get; private set; } = "";

        TakeData _take;
        int _frame, _renderedFrames, _midiIndex;
        double _clock, _midiTime = double.MinValue;
        Camera _cam;
        RenderTexture _rt, _resolved;
        Texture2D _readback;
        byte[] _buffer;
        PianoKeyboard _keyboard;
        MidiInput _midi;
        Process _ffmpeg;
        Stream _ffmpegIn;
        readonly StringBuilder _ffmpegLog = new StringBuilder();
        bool _ready, _finished;

        /// <summary>Started by the Render Take window: picks the take's theme before Core loads it.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void StartIfRequested()
        {
            if (!UnityEditor.SessionState.GetBool(RunKey, false)) return;
            UnityEditor.SessionState.SetBool(RunKey, false);
            var s = JsonUtility.FromJson<ReplaySettings>(UnityEditor.EditorPrefs.GetString(SettingsKey, "{}"));
            if (!string.IsNullOrEmpty(s.themePath))
                ThemeLoader.Requested = UnityEditor.AssetDatabase.LoadAssetAtPath<SongTheme>(s.themePath);
            var go = new GameObject("Take Replay");
            DontDestroyOnLoad(go);
            go.AddComponent<TakeReplay>().settings = s;
        }

        public const string PcPipelinePath = "Assets/Settings/PC_RPAsset.asset";
        /// <summary>Set while a replay has swapped the current quality level's pipeline: "level|asset path" of
        /// what to put back (TakeReplayPipelineGuard does it if Play mode ended without OnDestroy).</summary>
        public const string PipelineBeforeKey = "PianoMR.Replay.PipelineBefore";
        RenderPipelineAsset _pipelineBefore;
        bool _pipelineSwapped;

        void Awake()
        {
            Current = this;
            UsePcPipeline("start");
        }

        /// <summary>
        /// Render with the PC pipeline (PC_RPAsset / PC_Renderer): full resolution, soft shadows, ambient occlusion
        /// and the volumetric clouds, which the Quest's Mobile pipeline doesn't have. While the platform is Android,
        /// Play mode only has the Mobile quality level (the PC level is excluded from Android), so instead of
        /// switching levels this swaps the Mobile level's pipeline asset for the PC one until the replay ends.
        /// Checked every frame, as Unity may pick the level again while Play mode starts.
        /// </summary>
        void UsePcPipeline(string when)
        {
            var pc = UnityEditor.AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(PcPipelinePath);
            if (pc == null || QualitySettings.renderPipeline == pc) return;
            if (!_pipelineSwapped)
            {
                _pipelineBefore = QualitySettings.renderPipeline;
                _pipelineSwapped = true;
                UnityEditor.EditorPrefs.SetString(PipelineBeforeKey,
                    QualitySettings.GetQualityLevel() + "|" + UnityEditor.AssetDatabase.GetAssetPath(_pipelineBefore));
            }
            QualitySettings.renderPipeline = pc;
            Debug.Log($"[TakeReplay] Rendering with {pc.name} at {when} (quality level {QualitySettings.names[QualitySettings.GetQualityLevel()]} " +
                      $"had {(_pipelineBefore != null ? _pipelineBefore.name : "none")}; put back when the replay ends).");
        }

        void RestorePipeline()
        {
            if (!_pipelineSwapped) return;
            QualitySettings.renderPipeline = _pipelineBefore;
            _pipelineSwapped = false;
            UnityEditor.EditorPrefs.DeleteKey(PipelineBeforeKey);
        }

        void OnDestroy()
        {
            if (Current == this) Current = null;
            RestorePipeline();
            VolumetricCloudsURP.TimeOverride = -1f;
            EnvironmentClock.Override = -1f;
            CloseFfmpeg(false);
            UnityEngine.Time.captureDeltaTime = 0f;
            if (_rt != null) _rt.Release();
            if (_resolved != null) _resolved.Release();
        }

        IEnumerator Start()
        {
            try
            {
                _take = TakeData.Load(settings.midiPath);
            }
            catch (Exception e)
            {
                Fail(e.Message);
                yield break;
            }
            if (!_take.HasSync)
            {
                Fail("This take hasn't been found in the Quest video yet: press 'Find the take in the video' first.");
                yield break;
            }

            // Wait for the environment and the keyboard placement.
            float waited = 0f;
            while (FindAnyObjectByType<EnvironmentRoot>() == null && waited < 10f) { waited += UnityEngine.Time.unscaledDeltaTime; yield return null; }
            yield return null;
            yield return null;
            UsePcPipeline("set-up");
            if (!SetUpScene()) yield break;

            if (settings.render)
            {
                UnityEngine.Time.captureDeltaTime = (float)(1.0 / _take.videoFps);
                if (!OpenFfmpeg()) yield break;
            }
            _ready = true;
            Step(); // this frame's Update has already run
            if (settings.render) StartCoroutine(CaptureLoop());
        }

        bool SetUpScene()
        {
            _keyboard = FindAnyObjectByType<PianoKeyboard>();
            _midi = FindAnyObjectByType<MidiInput>();
            if (_keyboard == null || _midi == null) { Fail("Open Core.unity: no PianoKeyboard / MidiInput found."); return false; }

            var info = _take.info;
            var calibration = FindAnyObjectByType<PianoCalibration>();
            if (calibration != null)
            {
                calibration.enabled = false; // no "hold lowest + highest key" scene jump
                calibration.HideInstructions(); // and no "Not calibrated yet" text in the render
            }
            if (info.whiteKeyLength > 0) _keyboard.whiteKeyLength = info.whiteKeyLength;
            if (info.blackKeyLength > 0) _keyboard.blackKeyLength = info.blackKeyLength;
            if (info.blackKeyHeight > 0) _keyboard.blackKeyHeight = info.blackKeyHeight;
            if (info.whiteKeyWidth > 0) _keyboard.SetWhiteKeyWidth(info.whiteKeyWidth);
            var cutout = _keyboard.GetComponentInChildren<KeyboardCutout>(true);
            if (cutout != null) cutout.Current = info.cutout;

            // Our own camera replaces the headset rig's camera, with the same rendering settings.
            Camera rigCam = Camera.main;
            var go = new GameObject("Replay Camera");
            go.transform.SetParent(transform, false);
            _cam = go.AddComponent<Camera>();
            if (rigCam != null) _cam.CopyFrom(rigCam);
            _cam.stereoTargetEye = StereoTargetEyeMask.None;
            _cam.nearClipPlane = 0.02f;
            _cam.farClipPlane = Mathf.Max(2000f, rigCam != null ? rigCam.farClipPlane : 0f);
            _cam.allowHDR = false; // HDR would drop the alpha channel, which makes the key matte
            _cam.tag = "Untagged";
            var data = _cam.GetUniversalAdditionalCameraData();
            if (rigCam != null)
            {
                var rigData = rigCam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = rigData.renderPostProcessing;
                data.antialiasing = rigData.antialiasing;
                data.renderShadows = rigData.renderShadows;
            }
            foreach (var c in FindObjectsByType<Camera>(FindObjectsSortMode.None))
                if (c != _cam) c.enabled = false;
            ThemeLoader.UseEnvironmentSkyOn(_cam);

            int w = _take.videoWidth, h = _take.videoHeight;
            _rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                antiAliasing = Mathf.ClosestPowerOfTwo(Mathf.Clamp(settings.msaa, 1, 8)),
                name = "Take Replay",
            };
            _resolved = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            _cam.targetTexture = _rt;
            _readback = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
            _buffer = new byte[w * h * 4];
            Debug.Log($"[TakeReplay] {Path.GetFileName(_take.basePath)}: {_take.sync.Count} frames at {w}x{h}, {_take.videoFps:0.##} fps.\n{_take.syncReport}");
            return true;
        }

        void Update()
        {
            UsePcPipeline($"frame {UnityEngine.Time.frameCount}");
            if (_ready && !_finished) Step();
        }

        void Step()
        {
            int count = _take.sync.Count;
            if (settings.render)
            {
                _frame = Mathf.Min(_renderedFrames, count - 1);
            }
            else
            {
                if (settings.seek >= 0f)
                {
                    _clock = settings.seek;
                    settings.seek = -1f;
                }
                else if (!settings.paused) _clock += UnityEngine.Time.deltaTime;
                _frame = (int)(_clock * _take.videoFps);
                if (_frame >= count) { _clock = 0; _frame = 0; }
            }

            // The clouds' clock (volumetric clouds' wind) follows the clip, so a frame always looks the same.
            VolumetricCloudsURP.TimeOverride = (float)ClipTime;
            EnvironmentClock.Override = (float)ClipTime;   // and the environment's (grass in the wind)
            EnvironmentClock.Push();

            var row = _take.sync[_frame];
            PlayMidiUpTo(row.time + settings.midiOffsetMs * 0.001);
            UpdateView(row);
        }

        // ------------------------------------------------------------------ timeline

        void PlayMidiUpTo(double time)
        {
            if (time < _midiTime) Rewind(); // looped or jumped back
            _midiTime = time;
            var events = _take.midi;
            while (_midiIndex < events.Count && events[_midiIndex].time <= time)
            {
                var e = events[_midiIndex++];
                int type = e.status & 0xF0;
                if (type == 0x90 && e.data2 > 0) _midi.InjectNoteOn(e.data1, e.data2 / 127f);
                else if (type == 0x80 || type == 0x90) _midi.InjectNoteOff(e.data1);
            }
        }

        void Rewind()
        {
            for (int n = 0; n < 128; n++) _midi.InjectNoteOff(n);
            _midiIndex = 0;
        }

        /// <summary>The left eye of that moment, with the video's framing.</summary>
        void UpdateView(TakeData.SyncRow row)
        {
            Pose eye = _take.LeftEyeAt(row.time);
            Transform kb = _keyboard.transform;
            _cam.transform.SetPositionAndRotation(kb.TransformPoint(eye.position), kb.rotation * eye.rotation);
            _cam.projectionMatrix = Projection(row.focal, row.cx, row.cy, _take.videoWidth, _take.videoHeight,
                _cam.nearClipPlane, _cam.farClipPlane);
        }

        /// <summary>
        /// A camera with focal length f and centre (cx, cy) in pixels of a w x h image, pixel y counted
        /// from the top: x = f * X/Z + cx, y = -f * Y/Z + cy (camera axes: X right, Y up, Z forward).
        /// </summary>
        public static Matrix4x4 Projection(float f, float cx, float cy, int w, int h, float near, float far)
        {
            var m = Matrix4x4.zero;
            m[0, 0] = 2f * f / w;
            m[0, 2] = 1f - 2f * cx / w;
            m[1, 1] = 2f * f / h;
            m[1, 2] = 2f * cy / h - 1f;
            m[2, 2] = -(far + near) / (far - near);
            m[2, 3] = -2f * far * near / (far - near);
            m[3, 2] = -1f;
            return m;
        }

        // ------------------------------------------------------------------ render

        IEnumerator CaptureLoop()
        {
            var wait = new WaitForEndOfFrame();
            int total = _take.sync.Count;
            var clock = Stopwatch.StartNew();
            while (_renderedFrames < total)
            {
                yield return wait;
                Graphics.Blit(_rt, _resolved);
                var previous = RenderTexture.active;
                RenderTexture.active = _resolved;
                _readback.ReadPixels(new Rect(0, 0, _resolved.width, _resolved.height), 0, 0, false);
                RenderTexture.active = previous;
                _readback.GetRawTextureData<byte>().CopyTo(_buffer);
                try
                {
                    _ffmpegIn.Write(_buffer, 0, _buffer.Length);
                }
                catch (Exception e)
                {
                    Fail("ffmpeg stopped taking frames: " + e.Message + "\n" + _ffmpegLog);
                    yield break;
                }
                _renderedFrames++;
                double rate = _renderedFrames / Math.Max(0.001, clock.Elapsed.TotalSeconds);
                Message = $"Rendering {_renderedFrames} / {total} frames ({rate:0.0} per second, about {(total - _renderedFrames) / Math.Max(rate, 0.1) / 60:0.0} min left)";
            }
            _finished = true;
            Message = "Finishing the virtual video...";
            CloseFfmpeg(true);
            while (_ffmpeg != null && !_ffmpeg.HasExited) yield return null;
            if (_ffmpeg == null || _ffmpeg.ExitCode != 0 || !File.Exists(_take.basePath + TakeFiles.Virtual))
            {
                Fail("ffmpeg failed on the virtual video:\n" + _ffmpegLog);
                UnityEditor.EditorApplication.isPlaying = false;
                yield break;
            }

            Message = "Cutting the take out of the Quest video...";
            yield return RunFfmpeg(RealArgs());
            if (!File.Exists(_take.basePath + TakeFiles.Real)) { Fail("ffmpeg could not cut the Quest video:\n" + _ffmpegLog); yield break; }

            if (settings.makeCheck)
            {
                Message = "Mixing the check video...";
                string args = $"-y -v error -i \"{_take.basePath + TakeFiles.Real}\" -i \"{_take.basePath + TakeFiles.Virtual}\" " +
                              "-filter_complex \"[0:v][1:v]blend=all_mode=average,format=yuv420p[v]\" -map \"[v]\" -an " +
                              $"-c:v libx264 -preset fast -crf 20 -movflags +faststart \"{_take.basePath + TakeFiles.Check}\"";
                yield return RunFfmpeg(args);
            }

            Message = "Done: " + _take.basePath + TakeFiles.Virtual;
            Debug.Log($"[TakeReplay] Written next to the take: {Path.GetFileName(_take.basePath)}" +
                      $"{TakeFiles.Real}, {TakeFiles.Virtual}, {TakeFiles.Matte}" + (settings.makeCheck ? ", " + TakeFiles.Check : "") +
                      $" ({total} frames each).");
            UnityEditor.EditorApplication.isPlaying = false;
            UnityEditor.EditorUtility.RevealInFinder(_take.basePath + TakeFiles.Virtual);
        }

        string Fps => _take.videoFps.ToString("0.######", CultureInfo.InvariantCulture);

        bool OpenFfmpeg()
        {
            int w = _take.videoWidth, h = _take.videoHeight;
            string x264 = $"-c:v libx264 -preset medium -crf {settings.crf} -pix_fmt yuv420p -r {Fps} -movflags +faststart";
            // The render comes upside down (bottom row first). The matte is white where the alpha is 0,
            // i.e. where the headset shows the real world (the hole over the keys).
            string args = $"-y -v error -f rawvideo -pix_fmt rgba -s {w}x{h} -r {Fps} -i - " +
                          "-filter_complex \"[0:v]vflip,split=2[c][a];[a]alphaextract,negate[m]\" " +
                          $"-map \"[c]\" {x264} \"{_take.basePath + TakeFiles.Virtual}\" " +
                          $"-map \"[m]\" {x264} \"{_take.basePath + TakeFiles.Matte}\"";
            _ffmpeg = StartProcess(args, true);
            if (_ffmpeg == null) return false;
            _ffmpegIn = _ffmpeg.StandardInput.BaseStream;
            return true;
        }

        /// <summary>Exactly the take's frames of the Quest video, re-timed to a steady frame rate, with its sound.</summary>
        string RealArgs()
        {
            var c = CultureInfo.InvariantCulture;
            int first = _take.sync[0].videoFrame, last = _take.sync[_take.sync.Count - 1].videoFrame;
            double start = _take.sync[0].videoTime, duration = _take.sync.Count / _take.videoFps;
            return $"-y -v error -i \"{_take.syncVideo}\" " +
                   $"-vf \"trim=start_frame={first}:end_frame={last + 1},setpts=N/({Fps}*TB)\" " +
                   $"-af \"atrim=start={start.ToString("0.000000", c)}:duration={duration.ToString("0.000000", c)},asetpts=PTS-STARTPTS\" " +
                   $"-r {Fps} -c:v libx264 -preset medium -crf {settings.crf} -pix_fmt yuv420p " +
                   $"-c:a aac -b:a 192k -movflags +faststart \"{_take.basePath + TakeFiles.Real}\"";
        }

        IEnumerator RunFfmpeg(string args)
        {
            var p = StartProcess(args, false);
            if (p == null) yield break;
            while (!p.HasExited) yield return null;
            if (p.ExitCode != 0) Debug.LogError("[TakeReplay] ffmpeg " + args + "\n" + _ffmpegLog);
        }

        void CloseFfmpeg(bool wait)
        {
            try { _ffmpegIn?.Flush(); _ffmpegIn?.Close(); } catch (Exception) { }
            _ffmpegIn = null;
            if (!wait && _ffmpeg != null && !_ffmpeg.HasExited)
            {
                try { _ffmpeg.Kill(); } catch (Exception) { }
            }
        }

        Process StartProcess(string args, bool stdin)
        {
            _ffmpegLog.Clear();
            string exe = FfmpegPath(settings.ffmpegPath);
            try
            {
                var p = new Process
                {
                    StartInfo = new ProcessStartInfo(exe, args)
                    {
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardInput = stdin,
                        RedirectStandardError = true,
                        RedirectStandardOutput = true,
                    },
                };
                p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (_ffmpegLog) _ffmpegLog.AppendLine(e.Data); };
                p.OutputDataReceived += (_, e) => { };
                p.Start();
                p.BeginErrorReadLine();
                p.BeginOutputReadLine();
                return p;
            }
            catch (Exception e)
            {
                Fail($"Could not run ffmpeg ({exe}): {e.Message}. Install it (winget install ffmpeg) or set its path in the Render Take window.");
                return null;
            }
        }

        public static string FfmpegPath(string configured = null)
        {
            if (!string.IsNullOrEmpty(configured) && File.Exists(configured)) return configured;
            string winget = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WinGet\Links\ffmpeg.exe");
            return File.Exists(winget) ? winget : "ffmpeg";
        }

        void Fail(string message)
        {
            Message = message;
            _finished = true;
            Debug.LogError("[TakeReplay] " + message);
            if (!settings.render) return;
            // A failed render leaves Play mode, so the editor isn't left playing (a script change would then
            // reload everything mid-play), and says what went wrong.
            UnityEditor.EditorApplication.isPlaying = false;
            string shown = message.Length > 1500 ? message.Substring(0, 1500) + "..." : message;
            UnityEditor.EditorApplication.delayCall += () =>
                UnityEditor.EditorUtility.DisplayDialog("Render Take", "The render stopped:\n\n" + shown, "OK");
        }

        void OnGUI()
        {
            // The render goes to a texture, so show it (and the progress) in the Game view.
            if (_rt != null)
            {
                float scale = Mathf.Min(Screen.width / (float)_rt.width, Screen.height / (float)_rt.height);
                var size = new Vector2(_rt.width * scale, _rt.height * scale);
                GUI.DrawTexture(new Rect((Screen.width - size.x) / 2, (Screen.height - size.y) / 2, size.x, size.y), _rt, ScaleMode.StretchToFill, false);
            }
            string line = string.IsNullOrEmpty(Message) ? $"{ClipTime:0.00} s (frame {_frame})" : Message;
            GUI.Label(new Rect(10, 10, Screen.width - 20, 60), line);
        }
    }
}
#endif
