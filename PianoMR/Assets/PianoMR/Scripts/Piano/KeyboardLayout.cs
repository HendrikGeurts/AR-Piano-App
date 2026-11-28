namespace PianoMR
{
    /// <summary>
    /// Pure math for a standard piano keyboard. All distances are in meters, measured in the
    /// keyboard's local space: X runs left to right along the keys, Y is up, Z runs from the
    /// front edge of the keys towards the fallboard. The origin is the front-left corner of
    /// the lowest key's top surface.
    /// </summary>
    public static class KeyboardLayout
    {
        /// <summary>Width of one white key on a standard acoustic/digital piano (1223 mm / 52).</summary>
        public const float StandardWhiteKeyWidth = 0.02352f;
        public const float StandardWhiteKeyLength = 0.150f;
        public const float StandardBlackKeyLength = 0.095f;
        public const float StandardBlackKeyHeight = 0.012f;
        public const float BlackKeyWidthRatio = 0.58f;

        public const int A0 = 21;
        public const int C8 = 108;

        // Offset of each black key's centre from the boundary between its two white keys,
        // in white-key widths. Real pianos do not centre black keys on the gap.
        static readonly float[] BlackKeyOffset = { 0f, -0.12f, 0f, 0.12f, 0f, 0f, -0.16f, 0f, 0f, 0f, 0.16f, 0f };

        public static bool IsBlack(int note)
        {
            int pc = ((note % 12) + 12) % 12;
            return pc == 1 || pc == 3 || pc == 6 || pc == 8 || pc == 10;
        }

        /// <summary>Number of white keys in [lowestNote, note).</summary>
        public static int WhiteKeysBelow(int lowestNote, int note)
        {
            int count = 0;
            for (int n = lowestNote; n < note; n++)
                if (!IsBlack(n)) count++;
            return count;
        }

        public static int WhiteKeyCount(int lowestNote, int highestNote)
        {
            return WhiteKeysBelow(lowestNote, highestNote + 1);
        }

        /// <summary>X position of the centre of a key, in meters from the keyboard's left edge.</summary>
        public static float KeyCenterX(int lowestNote, int note, float whiteKeyWidth)
        {
            int below = WhiteKeysBelow(lowestNote, note);
            if (!IsBlack(note))
                return (below + 0.5f) * whiteKeyWidth;
            return (below + BlackKeyOffset[note % 12]) * whiteKeyWidth;
        }

        public static float KeyWidth(int note, float whiteKeyWidth)
        {
            return IsBlack(note) ? whiteKeyWidth * BlackKeyWidthRatio : whiteKeyWidth;
        }

        static readonly string[] Names = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };

        /// <summary>Scientific pitch name, e.g. 60 → "C4", 21 → "A0".</summary>
        public static string NoteName(int note)
        {
            return Names[note % 12] + (note / 12 - 1);
        }
    }
}
