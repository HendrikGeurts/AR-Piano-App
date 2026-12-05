using UnityEngine;

namespace PianoMR
{
    /// <summary>
    /// The flowers GrassField builds (a placement's width = the flower's size: the head's radius, a lupine's spike
    /// radius; its tint = the petals' colour, sRGB). Each stands on a thin stem with a leaf or two; the head sits at the
    /// stem's top and moves with it in the wind (t = 1), its face turned partly towards <see cref="GrassField.faceTowards"/>.
    /// Petals and leaves are curved sheets (<see cref="Sheet"/>): several vertices across, cupped, arched and crinkled,
    /// so they catch the light like real ones; centres, buds and seed capsules are bodies of revolution
    /// (<see cref="Revolve"/>). Every flower varies a little (petal count, size, colour, buds among the open ones).
    /// </summary>
    public partial class GrassField
    {
        static readonly Color32 FlowerStem = new Color32(225, 225, 170, 255);  // stems and leaves: a tint on the grass green
        static readonly Color32 LeafTint = new Color32(195, 212, 158, 255);
        static readonly Color32 Involucre = new Color32(72, 102, 42, 255);      // the green cup under a head (own colour)
        static readonly Color32 BudGreen = new Color32(96, 128, 56, 255);
        static readonly Color32 White = new Color32(255, 255, 255, 255);

        static Color32 Mix(Color32 a, Color32 b, float k) => Color32.Lerp(a, b, k);
        static Color32 Scale(Color32 c, float k) => new Color32((byte)Mathf.Min(255, c.r * k), (byte)Mathf.Min(255, c.g * k), (byte)Mathf.Min(255, c.b * k), c.a);
        static Color32 Rgb(byte r, byte g, byte b) => new Color32(r, g, b, 255);

        /// <summary>
        /// The shape of a petal or leaf: rows out along it (us, 0 = its foot, 1 = its tip) with the width at each (ws,
        /// a share of width), cols vertices across. Its midrib rises from the face by lift (radians) and keeps turning
        /// by bend over its length (+ curls up like a cup, - arches down); cup lifts its edges (x², a share of the
        /// local width), fold creases it along the midrib (|x|); crinkle wobbles it (a share of len, more to the tip);
        /// notch lengthens the tip row per column (a share of len: teeth).
        /// </summary>
        struct SheetShape
        {
            public float[] us, ws, notch;
            public int cols;
            public float len, width, lift, bend, cup, fold, crinkle;
        }

        static readonly float[] CosmosU = { 0f, 0.15f, 0.35f, 0.6f, 0.82f, 0.95f, 1f };
        static readonly float[] CosmosW = { 0.18f, 0.4f, 0.64f, 0.86f, 1f, 0.97f, 0.9f };
        static readonly float[] CosmosNotch = { -0.05f, 0.015f, -0.012f, 0.015f, -0.05f };
        static readonly float[] DaisyU = { 0f, 0.12f, 0.5f, 0.88f, 1f };
        static readonly float[] DaisyW = { 0.45f, 0.95f, 1f, 0.9f, 0.55f };
        static readonly float[] DaisyNotch = { 0f, -0.04f, 0f };
        static readonly float[] PoppyU = { 0f, 0.08f, 0.2f, 0.35f, 0.5f, 0.65f, 0.78f, 0.89f, 0.96f, 1f };
        static readonly float[] PoppyW = { 0.2f, 0.5f, 0.78f, 0.94f, 1f, 0.98f, 0.9f, 0.72f, 0.48f, 0.2f };
        static readonly float[] LanceU = { 0f, 0.12f, 0.4f, 0.72f, 1f };
        static readonly float[] LanceW = { 0.12f, 0.7f, 1f, 0.6f, 0f };
        static readonly float[] LobedU = { 0f, 0.15f, 0.3f, 0.45f, 0.6f, 0.78f, 1f };
        static readonly float[] LobedW = { 0.1f, 0.75f, 0.4f, 0.95f, 0.45f, 0.65f, 0f };
        static readonly float[] BannerU = { 0f, 0.35f, 0.75f, 1f };
        static readonly float[] BannerW = { 0.4f, 0.95f, 0.9f, 0.35f };
        static readonly float[] KeelU = { 0f, 0.5f, 1f };
        static readonly float[] KeelW = { 0.6f, 1f, 0.15f };

        /// <summary>Flowers further than this from the player (faceTowards, across the ground) are built with fewer
        /// vertices: from there a petal is a few pixels, and most of the meadow is that far.</summary>
        const float FarFrom = 3.5f;
        static bool s_far;   // the flower being built is far: Sheet, Revolve and the domes use fewer rows and segments

        void Flower(MeshData m, Plant pl, int seed)
        {
            s_far = new Vector2(pl.p.x - faceTowards.x, pl.p.z - faceTowards.z).sqrMagnitude > FarFrom * FarFrom;
            bool spike = pl.kind == Kind.Lupine;
            var stem = pl; stem.tint = new Color32(FlowerStem.r, FlowerStem.g, FlowerStem.b, pl.tint.a);
            Blade(m, stem, spike ? 0.005f : 0.0032f, stem.tint, 0f, 1f, pointed: spike);   // a lupine's runs up through its spike
            Axes(pl, out _, out var face);
            var top = Up(pl, face, 1f);

            // the face: up, turned towards the player, a little at random
            var towards = (faceTowards - top); towards.y = 0f;
            towards = towards.sqrMagnitude > 1e-4f ? towards.normalized : Vector3.back;
            var jitter = new Vector3(Hash(seed, 3) - 0.5f, 0f, Hash(seed, 4) - 0.5f) * 0.6f;
            var n = (Vector3.up * (1f - faceBias) + towards * faceBias + jitter).normalized;
            var u = Vector3.Cross(n, Mathf.Abs(n.y) < 0.95f ? Vector3.up : Vector3.right).normalized;
            var v = Vector3.Cross(n, u);
            float spin = Hash(seed, 5) * Mathf.PI * 2f;
            var U = u * Mathf.Cos(spin) + v * Mathf.Sin(spin);
            var V = Vector3.Cross(n, U);
            float R = pl.width, h = pl.height;
            float roll = Hash(seed, 90);

            switch (pl.kind)
            {
                case Kind.Cosmos:
                    StemLeaves(m, pl, face, seed, 2, 0.25f, 0.6f, h * 0.2f, true);
                    if (Hash(seed, 91) < 0.12f) { Bud(m, top, n, R * 0.3f, R * 0.75f, Rgb(205, 90, 150), h, seed); break; }
                    Cosmos(m, pl, top, n, U, V, R, h, roll, seed);
                    break;
                case Kind.Daisy:
                    StemLeaves(m, pl, face, seed, 2, 0.08f, 0.35f, h * 0.14f, false);
                    if (Hash(seed, 91) < 0.08f) { Bud(m, top, n, R * 0.32f, R * 0.5f, Rgb(235, 235, 215), h, seed); break; }
                    Daisy(m, pl, top, n, U, V, R, h, roll, seed);
                    break;
                case Kind.Poppy:
                    StemLeaves(m, pl, face, seed, 2, 0.06f, 0.3f, h * 0.2f, false, lobed: true);
                    if (Hash(seed, 91) < 0.25f) { PoppyBud(m, pl, top, face, R, h, seed); break; }
                    Poppy(m, pl, top, n, U, V, R, h, roll, seed);
                    break;
                case Kind.Lupine: LupineSpike(m, pl, face, seed); break;
                case Kind.Dandelion:
                    StemLeaves(m, pl, face, seed, 1, 0.04f, 0.12f, h * 0.22f, false, lobed: true);
                    Clock(m, top, R, Linear(pl.tint), h, seed);
                    break;
                case Kind.Cluster:
                    StemLeaves(m, pl, face, seed, 4, 0.3f, 0.7f, h * 0.13f, false, opposite: true);
                    Cluster(m, pl, top, n, U, V, R, h, seed);
                    break;
            }
        }

        // ----- the kinds -----------------------------------------------------------------------------------------

        /// <summary>Cosmos: eight broad wedge petals with toothed tips round a gold dome; white, pale, pink or magenta.</summary>
        void Cosmos(MeshData m, Plant pl, Vector3 top, Vector3 n, Vector3 U, Vector3 V, float R, float h, float roll, int seed)
        {
            Color32 body = pl.tint, foot, tip;
            if (roll < 0.15f) { body = Rgb(250, 243, 245); foot = Rgb(232, 150, 185); tip = Rgb(255, 250, 252); }
            else if (roll < 0.35f) { body = Rgb(205, 45, 125); foot = Rgb(150, 20, 85); tip = Rgb(215, 70, 140); }
            else if (roll < 0.55f) { body = Rgb(250, 200, 222); foot = Rgb(228, 110, 165); tip = Rgb(252, 214, 230); }
            else { foot = Mix(Scale(pl.tint, 0.75f), Rgb(170, 30, 105), 0.45f); tip = Mix(pl.tint, White, 0.15f); }

            Revolve(m, top - n * (R * 0.2f), n, R * 0.22f, new[] { 0f, 0.5f, 1f }, new[] { R * 0.05f, R * 0.16f, R * 0.22f }, 6,
                    new[] { Involucre, Involucre, Scale(Involucre, 1.2f) }, 1f, h, 1f);
            int count = 8;
            float flop = Hash(seed, 92) * 0.25f;   // older flowers' petals hang a little
            for (int k = 0; k < count; k++)
            {
                float a = (k + (Hash(seed, 20 + k) - 0.5f) * 0.18f) * (Mathf.PI * 2f / count);
                var dir = U * Mathf.Cos(a) + V * Mathf.Sin(a);
                float l = R * 0.8f * Mathf.Lerp(0.9f, 1.07f, Hash(seed, 80 + k));
                var s = new SheetShape
                {
                    us = CosmosU, ws = CosmosW, notch = CosmosNotch, cols = 5, len = l, width = R * 0.62f,
                    lift = 0.14f + (Hash(seed, 100 + k) - 0.5f) * 0.2f, bend = -0.15f - flop - Hash(seed, 110 + k) * 0.3f,
                    cup = 0.07f, crinkle = 0.006f,
                };
                Sheet(m, top + dir * (R * 0.16f) + n * ((k & 1) * R * 0.012f), n, dir, s, foot, body, tip, 1f, h, 1f, seed * 31 + k);
            }
            CentreDome(m, top + n * (R * 0.01f), n, U, R * 0.21f, R * 0.11f,
                       Rgb(222, 145, 18), Rgb(244, 198, 36), Rgb(196, 186, 64), h, seed);
        }

        /// <summary>Ox-eye daisy: 18-26 narrow white rays, slightly reflexed, in two layers round a domed yellow eye.</summary>
        void Daisy(MeshData m, Plant pl, Vector3 top, Vector3 n, Vector3 U, Vector3 V, float R, float h, float roll, int seed)
        {
            var body = pl.tint;
            var foot = Mix(Scale(pl.tint, 0.93f), Rgb(240, 225, 160), 0.15f);
            var tip = roll < 0.22f ? Rgb(242, 172, 192) : Mix(pl.tint, White, 0.3f);   // some with pink tips
            Revolve(m, top - n * (R * 0.16f), n, R * 0.17f, new[] { 0f, 0.6f, 1f }, new[] { R * 0.06f, R * 0.24f, R * 0.32f }, 7,
                    new[] { Involucre, Involucre, Scale(Involucre, 1.25f) }, 1f, h, 1f);
            int count = (18 + (int)(Hash(seed, 6) * 9f)) / (s_far ? 2 : 1);   // far: half as many, wider rays
            for (int k = 0; k < count; k++)
            {
                int layer = k & 1;
                float a = (k + (Hash(seed, 20 + k) - 0.5f) * 0.4f) * (Mathf.PI * 2f / count);
                var dir = U * Mathf.Cos(a) + V * Mathf.Sin(a);
                var s = new SheetShape
                {
                    us = DaisyU, ws = DaisyW, notch = DaisyNotch, cols = 3,
                    len = R * 0.72f * Mathf.Lerp(0.86f, 1.08f, Hash(seed, 80 + k)), width = R * (s_far ? 0.3f : 0.17f),
                    lift = 0.06f + layer * 0.06f, bend = -0.35f - Hash(seed, 110 + k) * 0.45f,
                    cup = -0.08f, crinkle = 0.01f,
                };
                Sheet(m, top + dir * (R * 0.26f) + n * (layer * R * 0.02f), n, dir, s, foot, body, tip, 1f, h, 1f, seed * 37 + k);
            }
            CentreDome(m, top + n * (R * 0.02f), n, U, R * 0.3f, R * 0.17f,
                       Rgb(228, 160, 22), Rgb(242, 196, 38), Rgb(220, 196, 70), h, seed);
        }

        /// <summary>Corn poppy: four broad crinkled petals in a bowl (two outer, two inner), often a black blotch at
        /// their foot, round a grey-green seed capsule with a dark star on top and a ring of dark stamens.</summary>
        void Poppy(MeshData m, Plant pl, Vector3 top, Vector3 n, Vector3 U, Vector3 V, float R, float h, float roll, int seed)
        {
            bool blotch = roll < 0.4f;
            var foot = blotch ? Rgb(38, 22, 28) : Mix(pl.tint, Rgb(150, 20, 20), 0.4f);
            var tip = Mix(pl.tint, Rgb(255, 120, 60), 0.15f);
            float open = Mathf.Lerp(0.75f, 1.2f, Hash(seed, 93));     // how wide the bowl has opened
            for (int k = 0; k < 4; k++)
            {
                bool inner = (k & 1) == 1;
                float a = k * Mathf.PI * 0.5f + (Hash(seed, 40 + k) - 0.5f) * 0.3f;
                var dir = U * Mathf.Cos(a) + V * Mathf.Sin(a);
                var s = new SheetShape
                {
                    us = PoppyU, ws = PoppyW, cols = 5,
                    len = R * (inner ? 0.86f : 0.98f) * Mathf.Lerp(0.92f, 1.05f, Hash(seed, 80 + k)), width = R * (inner ? 1.08f : 1.24f),
                    lift = (inner ? 0.5f : 0.34f) / open, bend = (inner ? 0.5f : 0.38f) / open,
                    cup = 0.12f, crinkle = 0.03f,
                };
                Sheet(m, top + dir * (R * 0.06f) + n * (inner ? R * 0.04f : 0f), n, dir, s, foot, pl.tint, tip, 1f, h, 1f, seed * 41 + k);
            }

            // the capsule, its star and the stamens
            float cr = R * 0.15f, ch = R * 0.26f;
            var capsule = Rgb(150, 168, 104);
            Revolve(m, top - n * (R * 0.02f), n, ch, new[] { 0f, 0.3f, 0.65f, 0.9f, 1f }, new[] { cr * 0.5f, cr * 0.9f, cr, cr * 0.95f, 0f }, 8,
                    new[] { capsule, capsule, Scale(capsule, 1.05f), Scale(capsule, 0.9f), Scale(capsule, 0.8f) }, 1f, h, 1f);
            var star = Linear(Rgb(58, 36, 62));
            var capTop = top + n * (ch * 0.96f);
            for (int k = 0; k < 7; k++)
            {
                float a = k * Mathf.PI * 2f / 7f;
                var d = U * Mathf.Cos(a) + V * Mathf.Sin(a);
                m.Strip(new[] { capTop, capTop + d * (cr * 0.6f) - n * (R * 0.02f), capTop + d * (cr * 1.02f) - n * (R * 0.06f) },
                        new[] { R * 0.03f, R * 0.035f, 0f }, new[] { 1f, 1f, 1f }, Vector3.Cross(n, d).normalized, n, star, h, 1f);
            }
            var stamen = Linear(Rgb(30, 22, 34));
            int stamens = 20;
            for (int k = 0; k < stamens; k++)
            {
                float a = (k + Hash(seed, 140 + k) * 0.6f) * Mathf.PI * 2f / stamens;
                var d = U * Mathf.Cos(a) + V * Mathf.Sin(a);
                float l = R * Mathf.Lerp(0.16f, 0.24f, Hash(seed, 170 + k));
                var p0 = top + d * (cr * 0.8f) + n * (R * 0.02f);
                var p1 = p0 + (d * 0.75f + n * 0.66f) * (l * 0.8f);
                var p2 = p0 + (d * 0.8f + n * 0.6f) * l;
                m.Strip(new[] { p0, p1, p2 }, new[] { R * 0.012f, R * 0.045f, R * 0.035f }, new[] { 1f, 1f, 1f },
                        Vector3.Cross(n, d).normalized, (d - n * 0.5f).normalized, stamen, h, 1f);
            }
        }

        /// <summary>A poppy bud nodding on its hooked stem: a hairy green egg.</summary>
        void PoppyBud(MeshData m, Plant pl, Vector3 top, Vector3 face, float R, float h, int seed)
        {
            float hook = R * 0.9f;
            Axes(pl, out var across, out _);
            var p1 = top + Vector3.up * (hook * 0.45f) + face * (hook * 0.35f);
            var p2 = top + Vector3.up * (hook * 0.35f) + face * (hook * 0.75f);
            var stemCol = new Color32(FlowerStem.r, FlowerStem.g, FlowerStem.b, 255);
            m.Strip(new[] { top, p1, p2 }, new[] { 0.003f, 0.0028f, 0.0026f }, new[] { 1f, 1f, 1f }, across, -face, stemCol, h, 0f);
            var axis = (face * 0.45f - Vector3.up * 0.9f).normalized;
            var bud = Rgb(118, 146, 74);
            Revolve(m, p2, axis, R * 0.75f, new[] { 0f, 0.15f, 0.5f, 0.85f, 1f }, new[] { R * 0.08f, R * 0.22f, R * 0.3f, R * 0.2f, 0f }, 7,
                    new[] { Scale(bud, 0.8f), bud, Mix(bud, White, 0.12f), bud, Mix(bud, Rgb(200, 60, 40), 0.35f) }, 1f, h, 1f);
        }

        /// <summary>Phlox / yarrow-like cluster: a dome of small five-lobed florets with darker eyes, buds round its edge.</summary>
        void Cluster(MeshData m, Plant pl, Vector3 top, Vector3 n, Vector3 U, Vector3 V, float R, float h, int seed)
        {
            int florets = (16 + (int)(Hash(seed, 6) * 9f)) / (s_far ? 2 : 1);
            float grow = s_far ? 1.3f : 1f;
            var eye = Mix(pl.tint, Rgb(150, 30, 110), 0.55f);
            var light = Mix(pl.tint, Rgb(255, 245, 250), 0.3f);
            float spin = Hash(seed, 7) * 6.28f;
            for (int k = 0; k < florets; k++)
            {
                float f = (k + 0.5f) / florets;
                float a = k * 2.39996f + spin, rr = R * Mathf.Sqrt(f);
                var p = top + (U * Mathf.Cos(a) + V * Mathf.Sin(a)) * rr + n * (R * 0.38f * (1f - f));
                var fn = (n + (p - top) * (0.9f / Mathf.Max(R, 1e-4f)) + new Vector3(Hash(seed, 260 + k) - 0.5f, 0f, Hash(seed, 290 + k) - 0.5f) * 0.5f).normalized;
                if (f > 0.75f && Hash(seed, 60 + k) < 0.45f)
                {
                    Revolve(m, p - fn * (R * 0.04f), fn, R * 0.2f, new[] { 0f, 0.5f, 1f }, new[] { R * 0.05f, R * 0.09f, 0f }, 5,
                            new[] { Scale(eye, 0.8f), eye, Mix(eye, pl.tint, 0.4f) }, 1f, h, 1f);
                    continue;
                }
                float fr = R * grow * Mathf.Lerp(0.25f, 0.31f, Hash(seed, 60 + k));
                var petal = Mix(pl.tint, light, Hash(seed, 200 + k) * 0.7f);
                Floret(m, p, fn, U, fr, eye, petal, h, a + Hash(seed, 230 + k));
            }
        }

        /// <summary>
        /// A lupine: whorls of pea flowers up the top of a stout stem (an upright, paler banner over a boat-shaped
        /// keel), closing into a tapering tip of buds; hand-shaped leaves low on the stem.
        /// </summary>
        void LupineSpike(MeshData m, Plant pl, Vector3 face, int seed)
        {
            float R = pl.width, h = pl.height, t0 = 0.66f;
            float roll = Hash(seed, 90);
            var tint = roll < 0.15f ? Rgb(196, 112, 192) : roll < 0.25f ? Rgb(98, 72, 182) : pl.tint;
            var banner = Mix(tint, Rgb(245, 238, 250), 0.18f);
            var bannerFoot = Mix(tint, White, 0.55f);
            var keel = Scale(tint, 0.82f);
            var budCol = Mix(Scale(tint, 0.7f), Rgb(110, 130, 70), 0.35f);
            int florets = (80 + (int)(Hash(seed, 7) * 30f)) / (s_far ? 2 : 1);
            float grow = s_far ? 1.25f : 1f;
            float openTo = Mathf.Lerp(0.55f, 0.72f, Hash(seed, 8));
            float twist = Hash(seed, 9) * 6.28f;

            // florets spiral up the spike (each the golden angle round from the last), the lower ones open
            for (int k = 0; k < florets; k++)
            {
                float f = (k + 0.5f) / florets;
                float t = Mathf.Lerp(t0, 0.985f, f);
                var axis = Up(pl, face, t);
                var ax = (Up(pl, face, t + 0.01f) - axis).normalized;
                var side = Vector3.Cross(ax, Mathf.Abs(ax.x) < 0.9f ? Vector3.right : Vector3.forward).normalized;
                var side2 = Vector3.Cross(ax, side);
                float s = R * grow * Mathf.Lerp(0.85f, 0.5f, f) * Mathf.Lerp(0.9f, 1.1f, Hash(seed, 300 + k));
                float a = twist + k * 2.39996f + (Hash(seed, 400 + k) - 0.5f) * 0.3f;
                var outDir = side * Mathf.Cos(a) + side2 * Mathf.Sin(a);
                var foot = axis + outDir * (R * 0.4f);
                if (f > openTo + (Hash(seed, 500 + k) - 0.5f) * 0.08f)
                {
                    float bs = s * Mathf.Lerp(1f, 0.6f, (f - openTo) / (1f - openTo));
                    Revolve(m, foot, (outDir * 0.5f + ax * 0.85f).normalized, bs * 0.85f, new[] { 0f, 0.4f, 1f },
                            new[] { bs * 0.1f, bs * 0.26f, 0f }, 4, new[] { budCol, Mix(budCol, keel, 0.5f), keel }, t, h, 1f);
                    continue;
                }
                // the keel (and the wings round it): a small pouch pointing out and down under the banner
                var keelShape = new SheetShape
                {
                    us = KeelU, ws = KeelW, cols = 3, len = s * 0.55f, width = s * 0.42f,
                    lift = -0.6f, bend = 0.6f, cup = 0.45f, crinkle = 0f,
                };
                Sheet(m, foot - ax * (s * 0.1f), ax, outDir, keelShape, Scale(keel, 0.85f), keel, Mix(keel, banner, 0.3f), t, h, 1f, seed + k * 11);
                // the banner: stands up behind the keel, its face out, its top folding back
                var bannerShape = new SheetShape
                {
                    us = BannerU, ws = BannerW, cols = 3, len = s * 0.72f, width = s * 0.8f,
                    lift = 0.3f, bend = -0.5f, cup = 0.12f, crinkle = 0.01f,
                };
                Sheet(m, foot + ax * (s * 0.06f) - outDir * (s * 0.02f), outDir, ax, bannerShape, bannerFoot, banner, Scale(banner, 0.95f),
                      t, h, 1f, seed + k * 13);
            }

            // two or three hand-shaped leaves low on the stem
            int leaves = 2 + (int)(Hash(seed, 10) * 2f);
            for (int i = 0; i < leaves; i++)
            {
                float t = Mathf.Lerp(0.1f, 0.32f, (i + Hash(seed, 11 + i)) / leaves);
                var p = Up(pl, face, t);
                float a = Hash(seed, 20 + i) * 6.28f;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float petiole = h * Mathf.Lerp(0.07f, 0.12f, Hash(seed, 30 + i));
                var hub = p + d * (petiole * 0.8f) + Vector3.up * (petiole * 0.5f);
                var leafCol = new Color32(LeafTint.r, LeafTint.g, LeafTint.b, 255);
                m.Strip(new[] { p, p + d * (petiole * 0.45f) + Vector3.up * (petiole * 0.35f), hub }, new[] { 0.0025f, 0.002f, 0.002f },
                        new[] { t, t, t }, Vector3.Cross(Vector3.up, d).normalized, Vector3.up, leafCol, h, 0f);
                int lobes = s_far ? 5 : 7 + (int)(Hash(seed, 40 + i) * 3f);
                float ll = h * Mathf.Lerp(0.09f, 0.12f, Hash(seed, 50 + i));
                for (int k = 0; k < lobes; k++)
                {
                    float b = a + k * Mathf.PI * 2f / lobes;
                    var ld = new Vector3(Mathf.Cos(b), 0f, Mathf.Sin(b));
                    var shape = new SheetShape
                    {
                        us = LanceU, ws = LanceW, cols = 3, len = ll * Mathf.Lerp(0.85f, 1.05f, Hash(seed, 60 + i * 13 + k)), width = ll * 0.26f,
                        lift = 0.15f, bend = -0.8f, fold = 0.25f, crinkle = 0.02f,
                    };
                    Sheet(m, hub, Vector3.up, ld, shape, Scale(leafCol, 0.9f), leafCol, Scale(leafCol, 1.05f), t, h, 0f, seed + i * 17 + k);
                }
            }
        }

        /// <summary>A dandelion clock: a ball of seeds, each a small dark seed, a fine white beak and a fanned parachute.</summary>
        static void Clock(MeshData m, Vector3 centre, float R, Color32 c, float h, int seed)
        {
            Revolve(m, centre - Vector3.up * (R * 0.12f), Vector3.up, R * 0.2f, new[] { 0f, 0.6f, 1f }, new[] { R * 0.03f, R * 0.09f, 0f }, 6,
                    new[] { Rgb(120, 130, 70), Rgb(170, 160, 120), Rgb(200, 195, 170) }, 1f, h, 1f);
            var achene = Linear(Rgb(92, 70, 48));
            int seeds = s_far ? 30 : 60, spokes = s_far ? 4 : 6;
            float spin = Hash(seed, 7) * 6.28f;
            for (int k = 0; k < seeds; k++)
            {
                // even directions over the ball (Fibonacci sphere), none straight down where the stem is
                float y = 1f - 1.72f * (k + 0.5f) / seeds, r = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y)), a = k * 2.39996f + spin;
                var d = new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
                var side = Vector3.Cross(d, Mathf.Abs(d.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                var normal = Vector3.Cross(side, d);
                float reach = R * Mathf.Lerp(0.92f, 1.04f, Hash(seed, 400 + k));
                var cols = new[] { achene, achene, c, c };
                m.Strip(new[] { centre + d * (R * 0.1f), centre + d * (R * 0.28f), centre + d * (R * 0.3f), centre + d * (reach * 0.8f) },
                        new[] { R * 0.035f, R * 0.025f, R * (s_far ? 0.014f : 0.009f), R * (s_far ? 0.012f : 0.008f) }, new[] { 1f, 1f, 1f, 1f }, side, normal, cols, c, h, 1f);
                // the parachute: five fine spokes fanning out from the beak's end
                var apex = centre + d * (reach * 0.8f);
                int ai = m.V(apex, d, c, 0f, 1f, h, 1f);
                for (int j = 0; j < spokes; j++)
                {
                    float b = j * Mathf.PI * 2f / spokes + k;
                    var sd = (d * 0.6f + (side * Mathf.Cos(b) + normal * Mathf.Sin(b))).normalized;
                    var perp = Vector3.Cross(sd, d).normalized * (R * 0.012f);
                    var tip = apex + sd * (R * 0.2f);
                    int i0 = m.V(tip - perp, d, c, -1f, 1f, h, 1f), i1 = m.V(tip + perp, d, c, 1f, 1f, h, 1f);
                    m.idx.Add(ai); m.idx.Add(i0); m.idx.Add(i1);
                }
            }
        }

        // ----- parts ----------------------------------------------------------------------------------------------

        /// <summary>A closed bud on the stem's top: a green cup round a coloured tip.</summary>
        static void Bud(MeshData m, Vector3 top, Vector3 n, float radius, float length, Color32 tipColour, float h, int seed)
        {
            var axis = (n + Vector3.up).normalized;
            Revolve(m, top - axis * (radius * 0.3f), axis, length, new[] { 0f, 0.25f, 0.6f, 0.85f, 1f },
                    new[] { radius * 0.35f, radius * 0.9f, radius, radius * 0.7f, 0f }, 7,
                    new[] { Scale(BudGreen, 0.8f), BudGreen, Mix(BudGreen, tipColour, 0.35f), tipColour, Mix(tipColour, White, 0.1f) }, 1f, h, 1f);
        }

        /// <summary>The flower's centre: a dome of tiny florets, its rim ring, its middle and its top in three colours,
        /// the surface a little bumpy.</summary>
        static void CentreDome(MeshData m, Vector3 centre, Vector3 n, Vector3 U, float radius, float height, Color32 rim, Color32 mid, Color32 middle,
                               float h, int seed)
        {
            int segs = s_far ? 7 : 12, rings = s_far ? 2 : 4;
            var u = (U - n * Vector3.Dot(U, n)).normalized;
            var v = Vector3.Cross(n, u);
            var cols = s_far ? new[] { Linear(rim), Linear(mid), Linear(middle) }
                            : new[] { Linear(Scale(rim, 0.85f)), Linear(rim), Linear(mid), Linear(Mix(mid, middle, 0.6f)), Linear(middle) };
            int first = m.pos.Count;
            for (int r = 0; r <= rings; r++)
            {
                float f = r / (float)rings;                       // 0 = rim, 1 = top
                float rr = radius * Mathf.Cos(f * Mathf.PI * 0.5f) * (r == 0 ? 1.04f : 1f);
                float hh = height * Mathf.Sin(f * Mathf.PI * 0.5f) - (r == 0 ? height * 0.2f : 0f);
                int count = r == rings ? 1 : segs;
                for (int k = 0; k < count; k++)
                {
                    float a = (k + (r & 1) * 0.5f) * Mathf.PI * 2f / segs;
                    var d = u * Mathf.Cos(a) + v * Mathf.Sin(a);
                    float bump = 1f + (Hash(seed + r * 31, 500 + k) - 0.5f) * 0.18f;
                    var p = centre + d * (rr * bump) + n * (hh * bump);
                    var nrm = (n * Mathf.Sin(f * Mathf.PI * 0.5f + 0.2f) + d * Mathf.Cos(f * Mathf.PI * 0.5f + 0.2f)).normalized;
                    m.V(p, nrm, cols[r], 0f, 1f, h, 1f);
                }
            }
            for (int r = 0; r < rings; r++)
            {
                int a0 = first + r * segs, b0 = first + (r + 1) * segs;
                for (int k = 0; k < segs; k++)
                {
                    int k1 = (k + 1) % segs;
                    if (r + 1 == rings) { m.idx.Add(a0 + k); m.idx.Add(b0); m.idx.Add(a0 + k1); continue; }
                    m.idx.Add(a0 + k); m.idx.Add(b0 + k); m.idx.Add(a0 + k1);
                    m.idx.Add(a0 + k1); m.idx.Add(b0 + k); m.idx.Add(b0 + k1);
                }
            }
        }

        /// <summary>One small five-lobed floret, slightly cupped: a darker eye fading into rounded lobes.</summary>
        static void Floret(MeshData m, Vector3 c, Vector3 n, Vector3 U, float radius, Color32 eye, Color32 petal, float h, float spin)
        {
            const int lobes = 5;
            var u = (U - n * Vector3.Dot(U, n)).normalized;
            var v = Vector3.Cross(n, u);
            Vector3 Dir(float a) => u * Mathf.Cos(a) + v * Mathf.Sin(a);
            float step = Mathf.PI * 2f / lobes;
            var lp = Linear(petal); var lm = Linear(Mix(eye, petal, 0.55f));
            int centre = m.V(c - n * (radius * 0.12f), n, Linear(Scale(eye, 0.6f)), 0f, 1f, h, 1f);
            int inner = m.pos.Count;
            for (int k = 0; k < lobes; k++)
                m.V(c + Dir(spin + k * step) * (radius * 0.3f), n, lm, 0.3f, 1f, h, 1f);
            int outer = m.pos.Count;
            for (int k = 0; k < lobes; k++)
            {
                float a = spin + k * step;
                // sinus, left shoulder, tip, right shoulder
                float[] da = { -0.5f, -0.3f, 0f, 0.3f }, rr = { 0.42f, 0.9f, 1f, 0.9f };
                for (int j = 0; j < 4; j++)
                {
                    var d = Dir(a + da[j] * step);
                    float r = radius * rr[j];
                    m.V(c + d * r + n * (radius * 0.22f * rr[j] * rr[j]), (n * 0.85f - d * 0.3f).normalized, j == 0 ? lm : lp, 1f, 1f, h, 1f);
                }
            }
            for (int k = 0; k < lobes; k++)
            {
                int k1 = (k + 1) % lobes;
                int i = inner + k, i1 = inner + k1, o = outer + k * 4, on = outer + k1 * 4;
                m.idx.Add(centre); m.idx.Add(i); m.idx.Add(i1);
                m.idx.Add(i); m.idx.Add(o); m.idx.Add(o + 1);
                m.idx.Add(i); m.idx.Add(o + 1); m.idx.Add(o + 2);
                m.idx.Add(i); m.idx.Add(o + 2); m.idx.Add(o + 3);
                m.idx.Add(i); m.idx.Add(o + 3); m.idx.Add(on);
                m.idx.Add(i); m.idx.Add(on); m.idx.Add(i1);
            }
        }

        /// <summary>Leaves up the stem: lanceolate (or lobed) and arching, or for cosmos fine thread-like ones.</summary>
        void StemLeaves(MeshData m, Plant pl, Vector3 face, int seed, int count, float t0, float t1, float len, bool threads,
                        bool lobed = false, bool opposite = false)
        {
            var leafCol = new Color32(LeafTint.r, LeafTint.g, LeafTint.b, 255);
            float yaw = Hash(seed, 600) * 6.28f;
            for (int i = 0; i < count; i++)
            {
                int node = opposite ? i / 2 : i;
                int nodes = opposite ? (count + 1) / 2 : count;
                float t = Mathf.Lerp(t0, t1, (node + Hash(seed, 610 + node) * 0.6f) / nodes);
                var p = Up(pl, face, t);
                float a = opposite ? yaw + node * 1.57f + (i & 1) * Mathf.PI : yaw + i * 2.4f;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float l = len * Mathf.Lerp(0.8f, 1.1f, Hash(seed, 620 + i));
                if (threads) { ThreadLeaf(m, p, d, l, leafCol, t, pl.height, seed + i); continue; }
                var shape = new SheetShape
                {
                    us = lobed ? LobedU : LanceU, ws = lobed ? LobedW : LanceW, cols = 3, len = l, width = l * (lobed ? 0.32f : 0.22f),
                    lift = 0.8f + Hash(seed, 630 + i) * 0.3f, bend = -1.3f - Hash(seed, 640 + i) * 0.6f, fold = 0.3f, crinkle = 0.02f,
                };
                Sheet(m, p, Vector3.up, d, shape, Scale(leafCol, 0.92f), leafCol, Scale(leafCol, 1.04f), t, pl.height, 0f, seed * 7 + i);
            }
        }

        /// <summary>A cosmos leaf: an arching midrib with pairs of thread-fine side lobes.</summary>
        static void ThreadLeaf(MeshData m, Vector3 p, Vector3 d, float len, Color32 c, float t, float h, int seed)
        {
            var across = Vector3.Cross(Vector3.up, d).normalized;
            Vector3 Rib(float f) => p + d * (len * f) + Vector3.up * (len * (0.55f * f - 0.6f * f * f));
            m.Strip(new[] { Rib(0f), Rib(0.35f), Rib(0.7f), Rib(1f) }, new[] { 0.0018f, 0.0016f, 0.0014f, 0f }, new[] { t, t, t, t },
                    across, Vector3.up, c, h, 0f);
            for (int k = 1; k <= 3; k++)
                for (int s = -1; s <= 1; s += 2)
                {
                    float f = k * 0.24f;
                    var o = Rib(f);
                    var dir = (d * 0.55f + across * (s * 0.85f) + Vector3.up * 0.1f).normalized;
                    float l = len * (0.45f - k * 0.08f) * Mathf.Lerp(0.85f, 1.1f, Hash(seed, 700 + k * 2 + s));
                    var side = Vector3.Cross(Vector3.up, dir).normalized;
                    m.Strip(new[] { o, o + dir * (l * 0.6f) + Vector3.up * (l * 0.08f), o + dir * l - Vector3.up * (l * 0.12f) },
                            new[] { 0.0014f, 0.0012f, 0f }, new[] { t, t, t }, side, Vector3.up, c, h, 0f);
                }
        }

        /// <summary>
        /// A curved sheet (petal, leaf) from foot, out along dir, its face towards n: the midrib bends in the (dir, n)
        /// plane, the cross-section is cupped / folded, the tip toothed. Colours run foot → body (by a third of the way)
        /// → tip; sRGB, made linear when the sheet has its own colour (own = 1), left as a tint on the grass green when
        /// not. Normals come from the surface, turned to n's side.
        /// </summary>
        static void Sheet(MeshData m, Vector3 foot, Vector3 n, Vector3 dir, in SheetShape shape, Color32 cFoot, Color32 cBody, Color32 cTip,
                          float t, float h, float own, int seed)
        {
            var s = shape;
            if (s_far) Coarser(ref s);
            var across = Vector3.Cross(n, dir).normalized;
            if (across.sqrMagnitude < 1e-6f) return;
            dir = Vector3.Cross(across, n).normalized;
            n = Vector3.Cross(dir, across);
            int rows = s.us.Length, cols = Mathf.Max(1, s.cols);
            var P = new Vector3[rows * cols];
            var N = new Vector3[rows];
            var spine = foot;
            float uPrev = 0f;
            for (int r = 0; r < rows; r++)
            {
                float uu = s.us[r];
                const int sub = 3;
                for (int k = 0; k < sub; k++)
                {
                    float um = Mathf.Lerp(uPrev, uu, (k + 0.5f) / sub), am = s.lift + s.bend * um;
                    spine += (dir * Mathf.Cos(am) + n * Mathf.Sin(am)) * (s.len * (uu - uPrev) / sub);
                }
                uPrev = uu;
                float a = s.lift + s.bend * uu;
                var tan = dir * Mathf.Cos(a) + n * Mathf.Sin(a);
                var nn = n * Mathf.Cos(a) - dir * Mathf.Sin(a);
                N[r] = nn;
                float w = s.width * s.ws[r];
                for (int c = 0; c < cols; c++)
                {
                    float x = cols == 1 ? 0f : -1f + 2f * c / (cols - 1);
                    var p = spine + across * (x * 0.5f * w) + nn * (w * (s.cup * x * x + s.fold * Mathf.Abs(x)));
                    if (s.crinkle > 0f) p += nn * ((Hash(seed, r * 13 + c * 5) - 0.5f) * 2f * s.crinkle * s.len * uu);
                    if (r == rows - 1 && s.notch != null && c < s.notch.Length) p += tan * (s.notch[c] * s.len);
                    P[r * cols + c] = p;
                }
            }

            int first = m.pos.Count;
            bool linear = own > 0.5f;
            for (int r = 0; r < rows; r++)
            {
                float uu = s.us[r];
                var cr = uu < 0.3f ? Mix(cFoot, cBody, uu / 0.3f) : Mix(cBody, cTip, Mathf.Pow((uu - 0.3f) / 0.7f, 1.5f));
                if (linear) cr = Linear(cr);
                for (int c = 0; c < cols; c++)
                {
                    var dU = P[Mathf.Min(r + 1, rows - 1) * cols + c] - P[Mathf.Max(r - 1, 0) * cols + c];
                    var dX = cols == 1 ? across : P[r * cols + Mathf.Min(c + 1, cols - 1)] - P[r * cols + Mathf.Max(c - 1, 0)];
                    var nrm = Vector3.Cross(dX, dU);
                    nrm = nrm.sqrMagnitude > 1e-14f ? nrm.normalized : N[r];
                    if (Vector3.Dot(nrm, N[r]) < 0f) nrm = -nrm;
                    float x = cols == 1 ? 0f : -1f + 2f * c / (cols - 1);
                    m.V(P[r * cols + c], nrm, cr, x, t, h, own);
                }
            }
            if (cols == 1) return;
            for (int r = 0; r + 1 < rows; r++)
                for (int c = 0; c + 1 < cols; c++)
                {
                    int a = first + r * cols + c, b = a + cols;
                    m.idx.Add(a); m.idx.Add(b); m.idx.Add(a + 1);
                    m.idx.Add(a + 1); m.idx.Add(b); m.idx.Add(b + 1);
                }
            m.maxH = Mathf.Max(m.maxH, h);
        }

        /// <summary>A far sheet: every other row (the first and last kept), three columns, the tip's teeth gone.</summary>
        static void Coarser(ref SheetShape s)
        {
            int rows = s.us.Length;
            if (rows > 3)
            {
                var keep = new System.Collections.Generic.List<int>();
                for (int r = 0; r < rows; r++) if (r == 0 || r == rows - 1 || (r & 1) == 0 && r < rows - 2) keep.Add(r);
                var us = new float[keep.Count]; var ws = new float[keep.Count];
                for (int i = 0; i < keep.Count; i++) { us[i] = s.us[keep[i]]; ws[i] = s.ws[keep[i]]; }
                s.us = us; s.ws = ws;
            }
            s.cols = Mathf.Min(s.cols, 3);
            s.notch = null;
        }

        /// <summary>A body of revolution (bud, capsule, the cup under a head): rings up axis from its foot at us (a share of
        /// len) with radius rs, segs round, a colour a ring (sRGB, own colour).</summary>
        static void Revolve(MeshData m, Vector3 foot, Vector3 axis, float len, float[] us, float[] rs, int segs, Color32[] rowColour,
                            float t, float h, float own)
        {
            if (s_far) segs = Mathf.Min(segs, 5);
            axis.Normalize();
            var u = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            var v = Vector3.Cross(axis, u);
            int rows = us.Length, first = m.pos.Count;
            for (int r = 0; r < rows; r++)
            {
                int r0 = Mathf.Max(r - 1, 0), r1 = Mathf.Min(r + 1, rows - 1);
                float dz = (us[r1] - us[r0]) * len, dr = rs[r1] - rs[r0];
                var c = own > 0.5f ? Linear(rowColour[r]) : rowColour[r];
                for (int k = 0; k < segs; k++)
                {
                    float a = k * Mathf.PI * 2f / segs;
                    var d = u * Mathf.Cos(a) + v * Mathf.Sin(a);
                    var nrm = (d * dz - axis * dr).normalized;
                    if (rs[r] <= 0f) nrm = r == 0 ? -axis : axis;
                    m.V(foot + axis * (us[r] * len) + d * rs[r], nrm, c, 0f, t, h, own);
                }
            }
            for (int r = 0; r + 1 < rows; r++)
                for (int k = 0; k < segs; k++)
                {
                    int k1 = (k + 1) % segs;
                    int a = first + r * segs, b = a + segs;
                    m.idx.Add(a + k); m.idx.Add(b + k); m.idx.Add(a + k1);
                    m.idx.Add(a + k1); m.idx.Add(b + k); m.idx.Add(b + k1);
                }
            m.maxH = Mathf.Max(m.maxH, h);
        }
    }
}
