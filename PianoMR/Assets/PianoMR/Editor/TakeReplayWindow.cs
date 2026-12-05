using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// PianoMR > Render Take: turns a take played in room view into three clips that stack exactly:
    /// the real take cut out of the Quest video (base.real.mp4), the virtual world rendered from the same
    /// eye with the same framing (base.virtual.mp4) and a matte of the keyboard hole (base.matte.mp4).
    /// 1. Pick the take (.mid with its .frames.csv / .take.json) and the Quest video it was filmed in.
    /// 2. Find the take in the video (<see cref="VideoSync"/>, reads the sync strip of every frame).
    /// 3. Preview and / or Render (<see cref="TakeReplay"/> in Core.unity, ffmpeg).
    /// </summary>
    public class TakeReplayWindow : EditorWindow
    {
        const string CoreScene = "Assets/PianoMR/Scenes/Core.unity";
        const string TakesFolder = @"D:\PianoMR Takes";

        ReplaySettings _settings;
        Vector2 _scroll;
        string _takeInfo = "", _syncInfo = "", _recordedTheme = "";
        string[] _themePaths = new string[0], _themeNames = new string[0];
        MessageType _syncType = MessageType.None;

        [MenuItem("PianoMR/Render Take")]
        static void Open() => GetWindow<TakeReplayWindow>("Render Take");

        void OnEnable()
        {
            _settings = JsonUtility.FromJson<ReplaySettings>(EditorPrefs.GetString(TakeReplay.SettingsKey, "{}")) ?? new ReplaySettings();
            ReadTake();
            FindThemes();
        }

        void OnFocus() => FindThemes();

        void OnInspectorUpdate() => Repaint();

        /// <summary>Every SongTheme in the project, i.e. every environment a take can be rendered in.</summary>
        void FindThemes()
        {
            var paths = new System.Collections.Generic.List<string>();
            var names = new System.Collections.Generic.List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:SongTheme"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var theme = AssetDatabase.LoadAssetAtPath<SongTheme>(path);
                if (theme == null) continue;
                paths.Add(path);
                names.Add($"{theme.DisplayName} ({theme.environmentScene})");
            }
            _themePaths = paths.ToArray();
            _themeNames = names.ToArray();
        }

        /// <summary>The environment picker: the one the take was played in, or any other SongTheme.</summary>
        void EnvironmentField(ReplaySettings s)
        {
            var options = new string[_themeNames.Length + 1];
            options[0] = string.IsNullOrEmpty(_recordedTheme) ? "As played" : $"As played ({_recordedTheme})";
            System.Array.Copy(_themeNames, 0, options, 1, _themeNames.Length);
            int index = string.IsNullOrEmpty(s.environmentOverride) ? 0 : System.Array.IndexOf(_themePaths, s.environmentOverride) + 1;
            if (index < 0) index = 0;   // the chosen theme is gone: back to the one it was played in
            int picked = EditorGUILayout.Popup(new GUIContent("Environment", "Render the take in another environment, e.g. " +
                                               "to try a new one with an old take. The camera follows the keys, so it lines up anywhere."),
                                               index, options);
            s.environmentOverride = picked == 0 ? "" : _themePaths[picked - 1];
            if (picked != 0)
                EditorGUILayout.HelpBox("Rendering replaces this take's .virtual / .matte / .check clips: rename those first " +
                                        "if you want to keep them.", MessageType.Warning);
        }

        void OnGUI()
        {
            bool playing = EditorApplication.isPlaying;
            var live = playing ? TakeReplay.Current : null;
            ReplaySettings s = live != null ? live.settings : _settings;

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            using (new EditorGUI.DisabledScope(playing))
            {
                EditorGUILayout.LabelField("1. Take and Quest video", EditorStyles.boldLabel);
                if (PathField("Take (.mid)", ref s.midiPath, "Choose a take recorded in room view", "mid", TakesFolder)) ReadTake();
                if (!string.IsNullOrEmpty(_takeInfo)) EditorGUILayout.HelpBox(_takeInfo, MessageType.None);
                PathField("Quest video", ref s.videoPath, "Choose the Quest video recorded during this take", "mp4",
                    string.IsNullOrEmpty(s.midiPath) ? TakesFolder : Path.GetDirectoryName(s.midiPath));
                PathField("ffmpeg (optional)", ref s.ffmpegPath, "ffmpeg.exe", "exe", "");

                EditorGUILayout.Space();
                EditorGUILayout.LabelField("2. Find the take in the video", EditorStyles.boldLabel);
                using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(s.midiPath) || string.IsNullOrEmpty(s.videoPath)))
                {
                    if (GUILayout.Button("Find the take in the video", GUILayout.Height(28))) FindTake(s);
                }
                if (!string.IsNullOrEmpty(_syncInfo)) EditorGUILayout.HelpBox(_syncInfo, _syncType);

                EditorGUILayout.Space();
                EditorGUILayout.LabelField("3. Render", EditorStyles.boldLabel);
                EnvironmentField(s);
                s.crf = EditorGUILayout.IntSlider(new GUIContent("Quality (CRF)", "Lower = better and bigger. 16 is close to lossless for YouTube."), s.crf, 10, 28);
                s.msaa = EditorGUILayout.IntPopup("Anti-aliasing", s.msaa, new[] { "Off", "2x", "4x", "8x" }, new[] { 1, 2, 4, 8 });
                s.makeCheck = EditorGUILayout.Toggle(new GUIContent("Make a check video", "base.check.mp4: real and virtual mixed 50 / 50, to see that they line up."), s.makeCheck);
            }
            s.midiOffsetMs = EditorGUILayout.Slider(new GUIContent("MIDI offset (ms)", "+ = bars start later. Fix it if the bars and your real fingers don't start together."),
                s.midiOffsetMs, -200f, 200f);

            EditorGUILayout.Space();
            if (live != null)
            {
                EditorGUILayout.HelpBox(live.Message.Length > 0 ? live.Message : $"Playing: {live.ClipTime:0.00} s (frame {live.Frame})", MessageType.Info);
                if (!s.render && live.Take != null && live.Take.HasSync)
                {
                    s.paused = EditorGUILayout.Toggle("Paused", s.paused);
                    float length = (float)(live.Take.sync.Count / live.Take.videoFps);
                    float t = EditorGUILayout.Slider("Time in the clip (s)", (float)live.ClipTime, 0f, Mathf.Max(1f, length));
                    if (Mathf.Abs(t - (float)live.ClipTime) > 0.05f) s.seek = t;
                    if (GUILayout.Button("Keep this MIDI offset")) Save(s);
                }
                if (GUILayout.Button("Stop")) EditorApplication.isPlaying = false;
            }
            else
            {
                bool ready = !playing && !string.IsNullOrEmpty(s.midiPath) && File.Exists(Base(s) + TakeFiles.Sync);
                using (new EditorGUI.DisabledScope(!ready))
                {
                    EditorGUILayout.BeginHorizontal();
                    if (GUILayout.Button("Preview", GUILayout.Height(32))) Run(s, false);
                    if (GUILayout.Button("Render the clips", GUILayout.Height(32))) Run(s, true);
                    EditorGUILayout.EndHorizontal();
                }
                string output = string.IsNullOrEmpty(s.midiPath) ? "" : Base(s) + TakeFiles.Virtual;
                if (File.Exists(output) && GUILayout.Button("Show the clips")) EditorUtility.RevealInFinder(output);
                EditorGUILayout.HelpBox("Preview plays the virtual side in the Game view. Render writes, next to the take:\n" +
                                        "  .real.mp4: the take cut from the Quest video (with its sound)\n" +
                                        "  .virtual.mp4: the virtual world from the same eye, same size, same frames\n" +
                                        "  .matte.mp4: white where the headset shows the real keys\n" +
                                        "  .check.mp4: both mixed, to check the alignment\n" +
                                        "Put .virtual at the bottom, .real on top, and cut out your hands and the keys " +
                                        "(the matte gives the keys).", MessageType.None);
            }
            EditorGUILayout.EndScrollView();
            if (GUI.changed && live == null) Save(s);
        }

        static string Base(ReplaySettings s) => Path.ChangeExtension(s.midiPath, null);

        static bool PathField(string label, ref string path, string title, string extension, string folder)
        {
            bool changed = false;
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.PrefixLabel(label);
            EditorGUILayout.SelectableLabel(string.IsNullOrEmpty(path) ? "(none)" : Path.GetFileName(path),
                EditorStyles.textField, GUILayout.Height(EditorGUIUtility.singleLineHeight));
            if (GUILayout.Button("Choose...", GUILayout.Width(80)))
            {
                string dir = !string.IsNullOrEmpty(path) ? Path.GetDirectoryName(path) : folder;
                string picked = EditorUtility.OpenFilePanel(title, dir, extension);
                if (!string.IsNullOrEmpty(picked))
                {
                    path = picked;
                    changed = true;
                    GUI.changed = true;
                }
            }
            EditorGUILayout.EndHorizontal();
            return changed;
        }

        void Save(ReplaySettings s)
        {
            _settings = s;
            var copy = JsonUtility.FromJson<ReplaySettings>(JsonUtility.ToJson(s));
            copy.paused = false;
            copy.seek = -1f;
            EditorPrefs.SetString(TakeReplay.SettingsKey, JsonUtility.ToJson(copy));
        }

        void ReadTake()
        {
            _takeInfo = _syncInfo = _recordedTheme = "";
            _syncType = MessageType.None;
            if (_settings == null || string.IsNullOrEmpty(_settings.midiPath)) return;
            try
            {
                var take = TakeData.Load(_settings.midiPath);
                _recordedTheme = take.info.theme;
                _takeInfo = $"Take {take.info.take}, scene '{take.info.theme}', {take.Length:0.0} s, {take.midi.Count} MIDI events, " +
                            $"{take.rows.Count} app frames (left eye from {take.info.leftEyeSource}).";
                if (take.HasSync)
                {
                    _syncInfo = $"Found in {Path.GetFileName(take.syncVideo)}:\n{take.syncReport.TrimEnd()}";
                    if (string.IsNullOrEmpty(_settings.videoPath) && File.Exists(take.syncVideo)) _settings.videoPath = take.syncVideo;
                }
            }
            catch (System.Exception e)
            {
                _takeInfo = e.Message;
            }
        }

        void FindTake(ReplaySettings s)
        {
            Save(s);
            try
            {
                var take = TakeData.Load(s.midiPath);
                bool ok = VideoSync.Run(take, s.videoPath, TakeReplay.FfmpegPath(s.ffmpegPath), out string message);
                _syncInfo = message;
                _syncType = ok ? MessageType.Info : MessageType.Error;
            }
            catch (System.Exception e)
            {
                _syncInfo = e.Message;
                _syncType = MessageType.Error;
                Debug.LogException(e);
            }
        }

        void Run(ReplaySettings s, bool render)
        {
            TakeData take;
            try
            {
                take = TakeData.Load(s.midiPath);
            }
            catch (System.Exception e)
            {
                EditorUtility.DisplayDialog("Render Take", e.Message, "OK");
                return;
            }
            s.themePath = "";
            if (!string.IsNullOrEmpty(s.environmentOverride) && AssetDatabase.LoadAssetAtPath<SongTheme>(s.environmentOverride) != null)
            {
                s.themePath = s.environmentOverride;
                Debug.Log($"[Render Take] Rendering in {Path.GetFileNameWithoutExtension(s.themePath)} instead of '{take.info.theme}'.");
            }
            else
            {
                foreach (string guid in AssetDatabase.FindAssets("t:SongTheme"))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (Path.GetFileNameWithoutExtension(path) == take.info.theme) s.themePath = path;
                }
                if (s.themePath == "")
                    Debug.LogWarning($"[Render Take] No SongTheme named '{take.info.theme}'; Core's own theme is used.");
            }

            s.render = render;
            Save(s);
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (EditorSceneManager.GetActiveScene().path != CoreScene) EditorSceneManager.OpenScene(CoreScene);
            SessionState.SetBool(TakeReplay.RunKey, true);
            EditorApplication.isPlaying = true;
        }
    }
}
