using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Render Take swaps the Mobile quality level's pipeline for PC_RPAsset while it plays (TakeReplay.UsePcPipeline)
    /// and puts it back when it ends. Unity may keep that change in ProjectSettings, so if Play mode ended without
    /// the put-back (a crash, a script reload mid-play), this does it in edit mode: a Quest build must never get the
    /// PC pipeline.
    /// </summary>
    [InitializeOnLoad]
    static class TakeReplayPipelineGuard
    {
        static TakeReplayPipelineGuard()
        {
            EditorApplication.delayCall += Restore;
            EditorApplication.playModeStateChanged += s => { if (s == PlayModeStateChange.EnteredEditMode) Restore(); };
        }

        static void Restore()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            string saved = EditorPrefs.GetString(TakeReplay.PipelineBeforeKey, "");
            if (string.IsNullOrEmpty(saved)) return;
            EditorPrefs.DeleteKey(TakeReplay.PipelineBeforeKey);
            int bar = saved.IndexOf('|');
            if (bar < 0 || !int.TryParse(saved.Substring(0, bar), out int level)) return;
            var asset = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(saved.Substring(bar + 1));

            var settings = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset");
            if (settings.Length == 0) return;
            var so = new SerializedObject(settings[0]);
            var levels = so.FindProperty("m_QualitySettings");
            if (levels == null || level >= levels.arraySize) return;
            var pipeline = levels.GetArrayElementAtIndex(level).FindPropertyRelative("customRenderPipeline");
            if (pipeline == null || pipeline.objectReferenceValue == asset) return;
            pipeline.objectReferenceValue = asset;
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            Debug.Log($"[Render Take] Put {(asset != null ? asset.name : "no pipeline")} back on quality level {level}.");
        }
    }
}
