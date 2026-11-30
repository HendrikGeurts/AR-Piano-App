using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Warns at the start of an Android build when a setting would hide passthrough, so a grey
    /// world in the headset doesn't come as a surprise after a 15-minute build.
    /// </summary>
    class PassthroughBuildCheck : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.Android) return;
            var assets = new List<UnityEngine.Rendering.RenderPipelineAsset>();
            QualitySettings.GetAllRenderPipelineAssetsForPlatform("Android", ref assets);
            foreach (var urp in assets.OfType<UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset>())
            {
                if (urp.supportsHDR)
                    Debug.LogWarning($"[PianoMR] HDR is on in {urp.name}: passthrough will look grey in the headset. " +
                                     "Run PianoMR > Fix Passthrough Rendering.");
            }
        }
    }
}
