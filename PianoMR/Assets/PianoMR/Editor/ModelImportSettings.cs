using UnityEditor;
using UnityEngine;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Import settings for our own models (the Blender scripts in tools/blender export into
    /// Assets/PianoMR): lightmap UVs for baked lighting, and no cameras, lights, animation or
    /// embedded materials (the environment builders assign the project's materials by index).
    /// Only applied on a model's first import, so changes made in the inspector stick.
    /// Every import logs the model's bounds, to check that sizes and axes came through as
    /// keyboard space (meters, X along the keys, Y up, Z away from the player).
    /// </summary>
    class ModelImportSettings : AssetPostprocessor
    {
        static bool Ours(string path) => path.StartsWith("Assets/PianoMR/");

        void OnPreprocessModel()
        {
            if (!Ours(assetPath)) return;
            var importer = (ModelImporter)assetImporter;
            if (!importer.importSettingsMissing) return;
            importer.generateSecondaryUV = true;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
        }

        void OnPostprocessModel(GameObject root)
        {
            if (!Ours(assetPath)) return;
            bool any = false;
            var bounds = new Bounds();
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                Matrix4x4 m = root.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                Bounds b = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents,
                        new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = m.MultiplyPoint3x4(corner);
                    if (!any) bounds = new Bounds(p, Vector3.zero);
                    else bounds.Encapsulate(p);
                    any = true;
                }
            }
            if (any)
                Debug.Log($"[PianoMR] Imported {assetPath}: bounds min {bounds.min.ToString("F3")} max {bounds.max.ToString("F3")}");
        }
    }
}
