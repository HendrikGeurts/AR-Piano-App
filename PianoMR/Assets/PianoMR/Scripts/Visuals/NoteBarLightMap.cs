using UnityEngine;
using UnityEngine.Rendering;

namespace PianoMR
{
    /// <summary>
    /// A small top-down map of the light the note bars throw on what's below them (SongTheme.barLightMapMaterial,
    /// PianoMR/NoteBarLightMap), redrawn every frame. It covers the bar stream from a little beside the keyboard to
    /// <c>length</c> meters ahead; shaders of things under the bars (PianoMR/Grass) read it through the globals
    /// _NoteBarLightMap, _NoteBarLightMapRect (x min, z min, 1 / width, 1 / length, in stream space) and
    /// _NoteBarStreamWorldToLocal, and only while _NoteBarLightOn is 1. No real lights: one tiny draw per bar into
    /// a 128 x 512 texture, cheap on the Quest.
    /// Use: Begin, Draw for every bar, End (NoteBarVisualizer does; editor previews do the same).
    /// </summary>
    public static class NoteBarLightMap
    {
        public const float SideMargin = 0.5f;   // meters beside the outer keys
        public const float NearZ = -0.2f;       // meters before the keys' back edge
        const int Width = 128, Length = 512;
        const float CameraHeight = 1f;          // the map is drawn from this high above the stream

        static RenderTexture _map;
        static CommandBuffer _cmd;
        static Vector4 _rect;
        static readonly int MapId = Shader.PropertyToID("_NoteBarLightMap");
        static readonly int RectId = Shader.PropertyToID("_NoteBarLightMapRect");
        static readonly int OnId = Shader.PropertyToID("_NoteBarLightOn");
        static readonly int StreamWorldToLocalId = Shader.PropertyToID("_NoteBarStreamWorldToLocal");

        /// <summary>The map texture (for checking it).</summary>
        public static RenderTexture Map => _map;

        /// <summary>Starts a new map of the stream: keysWidth = the keyboard's width, length = how far ahead (m).</summary>
        public static void Begin(Transform stream, float keysWidth, float length)
        {
            if (_map == null || !_map.IsCreated())
            {
                var format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf)
                    ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32;
                _map = new RenderTexture(Width, Length, 0, format, RenderTextureReadWrite.Linear)
                {
                    name = "NoteBarLightMap", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
                    useMipMap = false, hideFlags = HideFlags.HideAndDontSave,
                };
                _map.Create();
            }
            _cmd ??= new CommandBuffer { name = "Note bar light map" };
            _cmd.Clear();

            float x0 = -SideMargin, x1 = keysWidth + SideMargin, z0 = NearZ, z1 = Mathf.Max(length, 1f);
            _rect = new Vector4(x0, z0, 1f / (x1 - x0), 1f / (z1 - z0));

            // looking straight down on the stream: view x = stream x, view y = stream z, and depth = height below
            // the camera (Unity's views look down -z)
            var look = new Matrix4x4(
                new Vector4(1f, 0f, 0f, 0f),
                new Vector4(0f, 0f, 1f, 0f),
                new Vector4(0f, 1f, 0f, 0f),
                new Vector4(0f, 0f, -CameraHeight, 1f));
            Matrix4x4 view = look * stream.worldToLocalMatrix;
            Matrix4x4 proj = Matrix4x4.Ortho(x0, x1, z0, z1, 0.01f, CameraHeight * 3f);
            _cmd.SetRenderTarget(_map);
            _cmd.ClearRenderTarget(false, true, Color.clear);
            _cmd.SetViewProjectionMatrices(view, proj);
            Shader.SetGlobalMatrix(StreamWorldToLocalId, stream.worldToLocalMatrix);
        }

        /// <summary>One bar: its light pool mesh, the bar's own matrix (its scale is its size) and its colour.</summary>
        public static void Draw(Mesh poolMesh, Matrix4x4 matrix, Material material, MaterialPropertyBlock props)
        {
            _cmd.DrawMesh(poolMesh, matrix, material, 0, 0, props);
        }

        /// <summary>Draws the map and hands it to the shaders.</summary>
        public static void End()
        {
            Graphics.ExecuteCommandBuffer(_cmd);
            Shader.SetGlobalTexture(MapId, _map);
            Shader.SetGlobalVector(RectId, _rect);
            Shader.SetGlobalFloat(OnId, 1f);
        }

        /// <summary>No bar light (a theme without one, the bars hidden, a preview done).</summary>
        public static void Off() => Shader.SetGlobalFloat(OnId, 0f);
    }
}
