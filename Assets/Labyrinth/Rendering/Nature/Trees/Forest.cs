using System;
using System.Collections.Generic;
using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    // One corner of a tree seen from afar: a flat plate that turns to the eye.
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 4)]
    internal struct PlateCorner
    {
        public float X, Y, Z, Size;           // root and scale
        public byte Side, Rise, Form, Draw;   // corner and leaf tone, build, bearing
        public ushort Wide, Tall;             // half width and top of the build, shares of 32 m
        public const int Bytes = 24;
    }

    // The trees of one island, each with the build it grew into.
    internal sealed class Forest
    {
        // Metres at which one level hands over to the next, and how long that
        // takes. LabyrinthTrees.hlsl says the same.
        public const float Close = 18, Mid = 40, Far = 84, Blend = .14f;

        public readonly Woods Woods;
        public readonly TreeStock Stock;
        public readonly float[] Heights;            // ground under each trunk

        // TreeCarver appends generic roots to the close level for a
        // free-standing sample. On a mounted island the same space belongs
        // to the surveyed fan. Read the original stem rings and branches
        // up to that seam, including the fluted foot. The ingredient and
        // its stored crown, shadow and far plates never change.
        public static TreeStock MountedStock(Func<int,int[]> read)
        {
            const int header = 2, firstRing = 10, limb = 15, length = 17;
            int previous = -1, keep = -1, rings = 0;
            int[] Mounted(int run)
            {
                int column = (run-header)%TreeParts.Columns;
                if (column < firstRing || (run-header)/TreeParts.Columns%3 != TreeParts.Near)
                    return read(run);
                int level = run-column;
                if (previous != level)
                {
                    previous = level;
                    int[] kinds = read(level+limb);
                    keep = Array.IndexOf(kinds,(int)TreeParts.Limb.Root);
                    if (keep >= 0)
                    {
                        int[] counts = read(level+length);
                        rings = 0;
                        for (int i = 0; i < keep; i++) rings += counts[i];
                        for (int i = keep; i < kinds.Length; i++)
                            if (kinds[i] != (int)TreeParts.Limb.Root)
                                throw new System.IO.InvalidDataException("Tree branch beyond its root fan.");
                    }
                }
                var path = read(run);
                return keep < 0 ? path : path.AsSpan(0,column < limb ? rings : keep).ToArray();
            }
            return new TreeStock(Mounted);
        }

        // The builds these woods need, the stock must have them all by now.
        public static List<int> Wanted(Woods woods)
        {
            var used = new bool[TreeSpecies.Count];
            for (int i = 0; i < woods.Count; i++) used[TreeSpecies.Index(woods[i])] = true;
            var wanted = new List<int>();
            for (int i = 0; i < used.Length; i++) if (used[i]) wanted.Add(i);
            return wanted;
        }

        // Resolve foliage colour once at mount. The original draw still
        // selects the physical build and the bearing still turns it.
        readonly byte[] tones;
        public Forest(IIsland island, Woods woods, TreeStock stock, Func<Point, float> ground = null)
        {
            Woods = woods; Stock = stock;
            Heights = new float[woods.Count];
            var atlas = (island as ILayeredIsland)?.Atlas;
            if (woods.StandHistory) tones = new byte[woods.Count];
            for (int i = 0; i < Heights.Length; i++)
            {
                ref readonly var tree = ref woods[i];
                Heights[i] = (ground == null ? island.Sample(tree.At).Y : ground(tree.At)) - .03f;
                if (tones == null) continue;
                int cell = SurveyGrid.Index(island.Frame.ToGeographic(tree.At));
                tones[i] = LeafTone(tree, atlas.Land[cell], atlas.Ruins[cell], atlas.Regrowth[cell]);
            }
        }

        internal static byte LeafTone(in Trunk tree, in LandCell bed, in RuinCell ruins, in PlantCell plant)
        {
            if (tree.Kind == Timber.Snag) return tree.Draw;
            // A shaded sapling receives the surveyed understorey light.
            // Salt, heat and dry wind bleach an exposed crown. Leave a
            // little individual variation inside a stand.
            float moisture = Math.Max(bed.Moisture, ruins.Damp) / 255f;
            float dry = Rules.Ease((.70f - moisture) * 1.75f);
            float sun = tree.Young ? plant.Light / 255f : bed.Sun / 255f * (1 - .52f * tree.Closed / 255f);
            float heat = Rules.Ease((bed.Temperature10 - 125) / 150f);
            float salt = Rules.Ease(bed.Salt / 125f);
            float wind = bed.Wind / 255f * (.35f + .65f * dry);
            float pigment = .12f + .39f * dry + .18f * sun + .14f * heat + .13f * salt + .12f * wind;
            if (FieldGuide.Plant(tree.Species).Form == GrowthForm.Conifer) pigment -= .17f;
            if (tree.Young) pigment += .09f;
            pigment += .24f * (tree.Draw / 255f - .5f);
            return (byte)(Rules.Clamp(pigment, 0, 1) * 255 + .5f);
        }

        public Fit Fitted(int i, TreeStock.Build build) =>
            new Fit(Woods[i], build, Woods.RegionalFlora, tones == null ? Woods[i].Draw : tones[i]);

        public TreeStock.Build Of(in Trunk t) => Stock[TreeSpecies.Index(t)];
        // Fit all three axes of the same built tree. A short tree on a
        // windy shoulder can retain long lateral branches. Use its own
        // butt radius where the player can bump into it. The eight floats
        // sent to either renderer still cover the entire instance.
        internal readonly struct Fit
        {
            public readonly float Size, Across, Draw;
            public readonly byte Tone;
            public Fit(in Trunk tree, TreeStock.Build build, bool regional, byte tone)
            {
                var habit = build.Habit;
                Size = tree.Height / habit.Height;
                Across = 1;
                Tone = tone;
                Draw = tone / 255f;
                if (!regional || tree.Kind == Timber.Snag) return;
                // Use the envelope of all three built levels, including the
                // longest branch. The workshop pads it 1% above and 2% out.
                // Across is horizontal scale relative to the fitted height.
                Size = tree.Height / build.Tall;
                Across = MathF.Min(tree.Crown / Size, 32) / build.Wide;
                float butt = tree.Radius / (habit.Bole * Size * Across);
                // Negative draws carry the colour byte in the whole part
                // and the radial correction at the root in the fraction.
                Draw = -(tone + Rules.Clamp(butt * .25f, .001f, .999f)) / 256;
            }
        }

        static ushort Share(float metres) => (ushort)(Rules.Clamp(metres / 32, 0, 1) * 65535 + .5f);

        public PlateCorner[] Plates(out int[] faces)
        {
            var all = new PlateCorner[Woods.Count * 4];
            faces = new int[Woods.Count * 6];
            for (int i = 0; i < Woods.Count; i++)
            {
                var t = Woods[i];
                var build = Of(t);
                var fit = Fitted(i, build);
                ushort wide = Share(build.Wide * fit.Across), tall = Share(build.Tall);
                // The low bit in each corner coordinate locates the
                // vertex. The eight bits above them carry the leaf tone.
                for (int k = 0; k < 4; k++)
                    all[4 * i + k] = new PlateCorner { X = t.At.X, Y = Heights[i], Z = t.At.Z, Size = fit.Size,
                        Side = (byte)((k & 1) | ((fit.Tone & 127) << 1)),
                        Rise = (byte)((k >> 1) | ((fit.Tone >> 7) << 1)), Form = (byte)build.Index, Draw = t.Turn,
                        Wide = wide, Tall = tall };
                int f = 6 * i, v = 4 * i;
                faces[f] = v; faces[f + 1] = v + 1; faces[f + 2] = v + 3; faces[f + 3] = v; faces[f + 4] = v + 3; faces[f + 5] = v + 2;
            }
            return all;
        }
    }
}
