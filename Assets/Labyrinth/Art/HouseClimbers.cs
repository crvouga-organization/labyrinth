using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        readonly struct Climber
        {
            public readonly V Foot, Out;
            public readonly float Height, Spread, Wet;
            public readonly ulong Key;

            public Climber(V foot, V outward, float height, float spread, float wet, ulong key)
            {
                Foot = foot; Out = outward; Height = height; Spread = spread; Wet = wet; Key = key;
            }
        }

        readonly List<Climber> climbers = new List<Climber>();

        // A cutting pushed in by the wall when the house was new. It wants damp
        // soil and shelter, and keeps to the pier between two openings.
        void RootClimber(V foot, V n, float eave, float room, in Frontage face, float wet, ulong key)
        {
            if (face.Weather(n) || room < .5f) return;
            Surface soil = island.Sample(new Point(foot.X + n.X * .3f, foot.Z + n.Z * .3f));
            float thrive = .55f * wet + .5f * soil.Moisture + .14f - .35f * soil.Wear;
            if (soil.Depth > 0 || Rules.Unit(key, 71) > thrive) return;
            V root = foot;
            root.Y = Min(foot.Y + .1f, HouseBed(foot + n * .1f));
            float height = Min(eave + foot.Y - root.Y - .12f, 1.7f + 2.4f * thrive * (.5f + Rules.Unit(key, 72)));
            climbers.Add(new Climber(root, n, height, Min(1.25f, room) * (.6f + .5f * thrive), thrive, key));
        }

        // Leaves for the houses just built, as one cut-out batch. The village
        // keeps its place among the batches: these follow the mill wheel.
        internal readonly List<Chunk> Vines = new List<Chunk>();

        void Climbers()
        {
            foreach (var vine in climbers)
            {
                V n = vine.Out, u = V.Cross(Y, n);
                int first = vertices.Count, count = (int)Rules.Clamp(vine.Height * vine.Spread * 19, 18, 76);
                int old = Mix(0x4a5230, 0x2c4326, vine.Wet), young = Mix(0x8a8f4c, 0x6d8a44, vine.Wet);
                float lean = .5f * (Rules.Unit(vine.Key, 1) - .5f);
                for (int i = 0; i < count; i++)
                {
                    ulong key = Rules.Stream(vine.Key, (ulong)(i + 90));
                    // Thick at the stem, then feeling its way along the wall.
                    float rise = (i + Rules.Unit(key, 1)) / count;
                    float reach = vine.Spread * (.22f + .78f * Sin(PI * Min(1, .12f + .8f * rise)));
                    float x = 2 * Rules.Unit(key, 2) - 1;
                    x = x * Abs(x) * reach + lean * rise * vine.Height * .4f;
                    float y = rise * vine.Height * (1 - .25f * Abs(x) / vine.Spread);
                    float size = (.30f + .22f * Rules.Unit(key, 3)) * (1.1f - .35f * rise);
                    V root = vine.Foot + u * x + Y * y + n * (.015f + .05f * Rules.Unit(key, 4));
                    float turn = 1.7f * (Rules.Unit(key, 5) - .5f) + x * .5f;
                    V up = V.Normalize(Y * Cos(turn) + u * Sin(turn) + n * (.10f + .38f * Rules.Unit(key, 6)));
                    V side = V.Normalize(V.Cross(up, n)) * (size * .56f);
                    V normal = V.Normalize(n + Y * .32f + u * (.5f * (Rules.Unit(key, 7) - .5f)));
                    int leaf = Mix(old, young, .15f + .5f * rise * Rules.Unit(key, 8) + .2f * Rules.Unit(key, 9));
                    // Corners run round from the foot of the leaf, so turn the
                    // card about its own rib until it looks away from the wall.
                    if (V.Dot(V.Cross(side, up), normal) > 0) side = -side;
                    V tip = root + up * size;
                    int a = Add(root + side, normal, Tint(leaf, .62f), Leaf);
                    Add(root - side, normal, Tint(leaf, .62f), Leaf);
                    Add(tip - side, normal, leaf, Leaf);
                    Add(tip + side, normal, leaf, Leaf);
                    Face(a, a + 1, a + 2); Face(a, a + 2, a + 3);
                }
                WeightCards(first, 1, .10f);
            }
            climbers.Clear();
            if (HasMesh) Vines.Add(TakeCards(true));
        }
    }
}
