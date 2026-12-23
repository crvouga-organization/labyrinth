using System;
using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    // Which leaves a tree wears: cells of the painted pages up close, and one
    // cell of the bough sheet further off.
    internal static class TreeLeaf
    {
        public const int Oak = 0, Beech = 1, Alder = 2, Pine = 3, Fir = 4, Holm = 5, Palm = 6, Count = 7;
        // Four boughs a row. Slices from here on are boughs.
        public const int Sheet = 1024, Cell = 256, Bough = 64;
        static readonly LeafKind[] Kinds = { LeafKind.Oak, LeafKind.Beech, LeafKind.Alder, LeafKind.Pine, LeafKind.Fir, LeafKind.Holm, LeafKind.Palm };
        // The pages are leaves in flat light. With this, in linear light, they
        // send back what leaves do: about .06 red, .10 green and .03 blue. LabyrinthTrees.hlsl has the same.
        public static readonly System.Numerics.Vector3[] Tint =
        {
            new System.Numerics.Vector3(1.30f, 1.55f, 1.60f), new System.Numerics.Vector3(1.60f, 1.80f, 1.65f), new System.Numerics.Vector3(1.30f, 1.65f, 1.65f),
            new System.Numerics.Vector3(1.15f, 1.80f, 1.85f), new System.Numerics.Vector3(1.50f, 1.95f, 2.40f), new System.Numerics.Vector3(1.75f, 2.05f, 1.45f),
            new System.Numerics.Vector3(1.30f, 1.25f, 1.30f)
        };
        public static int Pick(int leaf, float draw)
        {
            var (first, count) = Leaves.Of(Kinds[leaf]);
            return first + Math.Min(count - 1, (int)(draw * count));
        }
        public static int Many(int leaf) => Leaves.Of(Kinds[leaf]).Count;
        public static int Page(int leaf) => Leaves.At(Pick(leaf, 0)).Slice;

        // Where a cell lies: a painted page, or below zero one of the boughs.
        public static (int Slice, float U0, float V0, float U1, float V1) Patch(int cell)
        {
            if (cell >= 0)
            {
                ref readonly var c = ref Leaves.At(cell);
                return (c.Slice + 1, c.U0, c.V0, c.U1, c.V1);
            }
            const float side = Cell / (float)Sheet, rim = 1.5f / Sheet;
            float u = (~cell & 3) * side, v = (~cell >> 2) * side;
            return (Bough + 1, u + rim, v + rim, u + side - rim, v + side - rim);
        }
    }

    // How one build of tree grows. Metres, for a tree of the given height.
    internal sealed class TreeHabit
    {
        public Timber Kind;
        public float Height, Bole, Spread;     // bole and crown radius
        public float Bare;                     // share of the height without a crown
        public float Low, High;                // how the crown closes at its foot and its top
        public float Lobes, Bend, Lean;
        public int Points, Leaders = 1;
        public float Step = .3f, Reach = 2.6f, Kill = .62f, Up = .12f, Along = .45f, Leader = .75f;
        public float Card = .66f;              // metres across one spray
        public int Cards = 3;                  // sprays at the end of a twig
        public float Side = .8f;               // and on each piece of it before the end
        public float Lift = .7f;               // how much sprays turn to the sky
        public float Flare = .8f;
        public int Skin, Leaf;                 // slices of the scans and of the leaves
        public int Clouds;                     // foliage in flat pads instead of one crown
        public bool Whorls;                    // boughs in tiers up a straight leader
        public int Fronds;                     // one crown of long leaves and no branches
        public float Broken;                   // share of the height a dead tree has lost
    }

    // The builds that stand in for every tree of an island: two or three grown
    // in company, one grown in the open and one that is still young. The dead
    // ones differ in how much of them has come down.
    internal static class TreeSpecies
    {
        public const int Forms = 4, Young = 3;
        public static int Form(in Trunk t) =>
            t.Kind == Timber.Snag ? t.Draw & 3 : t.Young ? Young : t.Closed < 96 ? 2 : (t.Draw & 1);
        public static int Index(in Trunk t) => (int)t.Kind * Forms + Form(t);
        public const int Count = (int)Timber.Count * Forms;

        public static TreeHabit Habit(int index)
        {
            var kind = (Timber)(index / Forms);
            int form = index % Forms;
            bool open = form == 2, young = form == Young && kind != Timber.Snag;
            var h = new TreeHabit { Kind = kind };
            switch (kind)
            {
                case Timber.Oak:
                    h.Height = open ? 15.5f : 17.5f; h.Spread = open ? 6.6f : 5.2f; h.Bole = open ? .40f : .38f;
                    h.Bare = open ? .17f : form == 0 ? .36f : .30f;
                    h.Low = .46f; h.High = open ? .52f : .42f; h.Lobes = .62f; h.Bend = .030f; h.Lean = .06f;
                    h.Points = open ? 2300 : 2000; h.Leaders = open ? 4 : 3; h.Leader = .3f; h.Step = .30f; h.Kill = .46f;
                    h.Along = .34f; h.Up = .10f; h.Card = .78f; h.Cards = 3; h.Skin = 6; h.Leaf = TreeLeaf.Oak; h.Flare = .85f;
                    break;
                case Timber.Beech:
                    h.Height = open ? 18 : 21; h.Spread = open ? 6.4f : 4.9f; h.Bole = .40f;
                    h.Bare = open ? .15f : form == 0 ? .40f : .33f;
                    h.Low = .50f; h.High = .62f; h.Lobes = .46f; h.Bend = .018f; h.Lean = .04f;
                    h.Points = open ? 2400 : 2100; h.Leader = .55f; h.Step = .30f; h.Kill = .46f;
                    h.Along = .60f; h.Up = .20f; h.Card = .80f; h.Cards = 3; h.Lift = 1.1f; h.Skin = 25; h.Leaf = TreeLeaf.Beech; h.Flare = 1.05f;
                    break;
                case Timber.Alder:
                    h.Height = open ? 12.5f : 14.5f; h.Spread = open ? 3.9f : 3.2f; h.Bole = .21f;
                    h.Bare = open ? .16f : .27f;
                    h.Low = .55f; h.High = .85f; h.Lobes = .5f; h.Bend = .032f; h.Lean = .08f;
                    h.Points = 1500; h.Leader = .8f; h.Step = .26f; h.Kill = .40f;
                    h.Along = .5f; h.Up = .16f; h.Card = .62f; h.Cards = 3; h.Skin = 6; h.Leaf = TreeLeaf.Alder; h.Flare = .5f;
                    break;
                case Timber.Pine:
                    h.Height = open ? 13.5f : 17; h.Spread = open ? 4.9f : 4.3f; h.Bole = .29f;
                    h.Bare = open ? .38f : form == 0 ? .58f : .52f;
                    h.Low = .5f; h.High = .4f; h.Bend = open ? .05f : .032f; h.Lean = open ? .16f : .07f; h.Clouds = open ? 15 : 14;
                    h.Points = 1700; h.Leader = .62f; h.Step = .27f; h.Kill = .36f; h.Reach = 3.4f;
                    h.Along = .42f; h.Up = .06f; h.Card = .52f; h.Cards = 4; h.Lift = 1.1f; h.Skin = 24; h.Leaf = TreeLeaf.Pine; h.Flare = .42f;
                    break;
                case Timber.Fir:
                    h.Height = open ? 15 : 18.5f; h.Spread = open ? 3.3f : 2.9f; h.Bole = .29f;
                    h.Bare = open ? .05f : form == 0 ? .28f : .16f; h.Whorls = true;
                    h.Bend = .008f; h.Lean = .02f; h.Card = .95f; h.Skin = 24; h.Leaf = TreeLeaf.Fir; h.Flare = .4f;
                    break;
                case Timber.Holm:
                    h.Height = open ? 9 : 10.5f; h.Spread = open ? 4.5f : 3.8f; h.Bole = .27f;
                    h.Bare = open ? .16f : .27f;
                    h.Low = .40f; h.High = .44f; h.Lobes = .66f; h.Bend = .055f; h.Lean = .16f;
                    h.Points = 1700; h.Leaders = open ? 4 : 3; h.Leader = .3f; h.Step = .25f; h.Kill = .40f;
                    h.Along = .22f; h.Up = .10f; h.Card = .60f; h.Cards = 3; h.Skin = 6; h.Leaf = TreeLeaf.Holm; h.Flare = .9f;
                    break;
                case Timber.Palm:
                    h.Height = open ? 9.5f : 11; h.Spread = 2.9f; h.Bole = .17f; h.Bare = .8f; h.Fronds = 26;
                    h.Bend = .05f; h.Lean = .22f; h.Skin = 24; h.Leaf = TreeLeaf.Palm; h.Flare = .5f;
                    break;
                default:
                    h.Height = 12; h.Spread = 3.1f; h.Bole = .27f; h.Bare = .3f; h.Low = .5f; h.High = .6f; h.Lobes = .7f; h.Bend = .03f; h.Lean = .10f;
                    h.Points = 90; h.Leader = .85f; h.Step = .42f; h.Kill = .9f; h.Reach = 5; h.Along = .5f; h.Up = .1f; h.Cards = 0; h.Skin = 24; h.Flare = .7f;
                    h.Broken = form == 1 ? .55f : form == 2 ? .34f : form == 3 ? .7f : 0;
                    break;
            }
            if (!young) return h;
            // A sapling is thin, whippy and in leaf nearly to the ground.
            float size = kind == Timber.Palm ? .42f : kind == Timber.Holm ? .42f : .36f;
            h.Height *= size; h.Spread *= size * .92f; h.Bole *= size * .62f;
            h.Bare = kind == Timber.Palm ? .55f : .16f; h.Bend *= 1.5f; h.Lean *= 1.2f; h.Leaders = 1; h.Leader = .8f;
            h.Points = 420; h.Step = .16f; h.Kill = .24f; h.Reach = 1.4f; h.Clouds = 0; h.Flare *= .3f;
            h.Low = .7f; h.High = .8f; h.Card *= .82f; h.Cards = Math.Min(h.Cards, 3);
            if (kind == Timber.Fir) h.Card *= .7f;
            if (kind == Timber.Palm) h.Fronds = 13;
            return h;
        }
    }
}
