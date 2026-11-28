using UnityEngine;

namespace PianoMR
{
    /// <summary>
    /// Put this on the root object of every environment scene. <see cref="pianoMount"/> marks where
    /// the real keyboard sits in that world: its position is the front-left corner of the lowest
    /// key, its forward axis points from you towards the fallboard. Build the piano frame around
    /// the key outlines drawn at the mount.
    ///
    /// The environment never moves at runtime (so static batching and baked lighting work).
    /// Instead the player's tracking space is moved so the real piano ends up at the mount.
    /// </summary>
    public class EnvironmentRoot : MonoBehaviour
    {
        public Transform pianoMount;

        [Header("Reference keyboard drawn in the Scene view")]
        public int lowestNote = KeyboardLayout.A0;
        public int highestNote = KeyboardLayout.C8;

        void OnDrawGizmos()
        {
            if (pianoMount == null) return;
            var m = Matrix4x4.TRS(pianoMount.position, pianoMount.rotation, Vector3.one);
            PianoKeyboard.DrawKeysGizmo(m, lowestNote, highestNote, KeyboardLayout.StandardWhiteKeyWidth,
                KeyboardLayout.StandardWhiteKeyLength, KeyboardLayout.StandardBlackKeyLength,
                KeyboardLayout.StandardBlackKeyHeight);
        }
    }
}
