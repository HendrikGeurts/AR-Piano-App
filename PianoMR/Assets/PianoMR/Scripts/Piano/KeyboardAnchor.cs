using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.XR;

namespace PianoMR
{
    /// <summary>
    /// Keeps the piano's calibration tied to the room with a Meta spatial anchor: a point the
    /// headset recognises again after app restarts, recenters and reboots. This is the one runtime
    /// script that uses Meta SDK types (OVRSpatialAnchor), so the SDK can be swapped by
    /// rewriting only this file.
    /// Needs "Anchor Support" enabled in the Meta project config (the setup script does that).
    /// </summary>
    public class KeyboardAnchor : MonoBehaviour
    {
        [Tooltip("Give up creating or finding the anchor after this many seconds.")]
        [SerializeField] float timeoutSeconds = 10f;

        OVRSpatialAnchor _current;

        /// <summary>Spatial anchors only exist on a running headset (device or Quest Link).</summary>
        public static bool Available => XRSettings.isDeviceActive;

        /// <summary>The anchor's transform in the world, updated every frame by the SDK. Null if none.</summary>
        public Transform Current => _current != null ? _current.transform : null;

        /// <summary>True while the headset currently sees the anchor's surroundings.</summary>
        public bool IsTracked => _current != null && _current.IsTracked;

        /// <summary>Creates an anchor at a world pose and saves it on the headset. Returns its id, or null.</summary>
        public async Task<string> CreateAsync(Pose worldPose)
        {
            if (!Available) return null;
            var go = new GameObject("Keyboard Anchor");
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(worldPose.position, worldPose.rotation);
            var anchor = go.AddComponent<OVRSpatialAnchor>();
            try
            {
                if (!await WithTimeout(anchor.WhenLocalizedAsync(), false))
                    throw new Exception("could not create the anchor");
                var saved = await WithTimeout(anchor.SaveAnchorAsync(), default);
                if (!saved.Success) throw new Exception("could not save the anchor (" + saved.Status + ")");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[KeyboardAnchor] " + e.Message);
                if (go != null) Destroy(go);
                return null;
            }
            Replace(anchor);
            return anchor.Uuid.ToString();
        }

        /// <summary>Finds a saved anchor again. Returns its world transform, or null if the room isn't recognised.</summary>
        public async Task<Transform> LoadAsync(string id)
        {
            if (!Available || !Guid.TryParse(id, out Guid uuid)) return null;
            try
            {
                var unbound = new List<OVRSpatialAnchor.UnboundAnchor>();
                var loaded = await WithTimeout(OVRSpatialAnchor.LoadUnboundAnchorsAsync(new[] { uuid }, unbound), default);
                if (!loaded.Success || unbound.Count == 0)
                    throw new Exception("anchor " + id + " not found");

                var u = unbound[0];
                if (!u.Localized && !await WithTimeout(u.LocalizeAsync(), false))
                    throw new Exception("anchor found but not localized; is this the same room?");

                var go = new GameObject("Keyboard Anchor");
                go.transform.SetParent(transform, false);
                if (u.TryGetPose(out Pose pose)) go.transform.SetPositionAndRotation(pose.position, pose.rotation);
                var anchor = go.AddComponent<OVRSpatialAnchor>();
                u.BindTo(anchor); // must happen in the same frame as AddComponent
                Replace(anchor);
                return go.transform;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[KeyboardAnchor] " + e.Message);
                return null;
            }
        }

        /// <summary>Removes a saved anchor from the headset. Safe to call with an unknown id.</summary>
        public async void Erase(string id)
        {
            if (!Available || !Guid.TryParse(id, out Guid uuid)) return;
            try
            {
                await WithTimeout(OVRAnchor.EraseAsync(Array.Empty<OVRAnchor>(), new[] { uuid }), default);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[KeyboardAnchor] Erase failed: " + e.Message);
            }
        }

        void Replace(OVRSpatialAnchor anchor)
        {
            if (_current != null && _current != anchor) Destroy(_current.gameObject);
            _current = anchor;
        }

        async Task<T> WithTimeout<T>(OVRTask<T> task, T fallback)
        {
            float end = Time.realtimeSinceStartup + timeoutSeconds;
            while (!task.IsCompleted)
            {
                if (Time.realtimeSinceStartup > end) return fallback;
                await Task.Yield();
            }
            return task.GetResult();
        }
    }
}
