using System.Collections.Generic;
using static System.MathF;

namespace Labyrinth.Contracts
{
    // A deployed ladder in metres. Forward points from a climber towards
    // the rungs. A pair of linked addresses can have a ladder at each end.
    public readonly struct LadderFlight
    {
        public readonly Point Foot, Forward;
        public readonly float Bottom, Height, Lean, First, Step, Width, Crown, Radius;
        public readonly int Count;
        public readonly float Ground, Edge; // heights of the two landings above the lower rail ends

        internal LadderFlight(Point foot, Point forward, float bottom, float height, float lean,
            float first, float step, int count, float width, float crown, float radius, float ground, float edge)
        {
            Foot = foot; Forward = forward; Bottom = bottom; Height = height; Lean = lean;
            First = first; Step = step; Count = count; Width = width; Crown = crown; Radius = radius;
            Ground = ground; Edge = edge;
        }

        public static float HandRise(float height) => height * .69f;
        public float Level(int rung) => First + Step * rung;
        public float Offset(float rise) => Lean * rise / Height;
        public Point Axis(float y) => Foot + Forward * Offset(y - Bottom);
        public float Span(float y) => Width + (Crown - Width) * ((y - Bottom) / Height);
        public static float ToEdge(in Spot s) => s.Arg == 2 ? .22f : .09f;
    }

    public sealed partial class RunPlan
    {
        readonly Dictionary<int, LadderFlight> ladders = new Dictionary<int, LadderFlight>();

        public bool Ladder(int index, out LadderFlight flight) => ladders.TryGetValue(index, out flight);

        // Only one end of a raised floor has rails. At a wall they lean
        // on both sides, bearing on the lower of the two measured feet.
        void FitLadders()
        {
            for (int i = 0; i < spots.Count; i++)
            {
                Spot s = spots[i];
                if (s.Kind != SpotKind.Ladder || s.Arg == 1 && spots[s.Link].Arg != 0) continue;
                bool floor = s.Arg == 2;
                float away = floor ? .53f : s.At.Distance(spots[s.Link].At) * .5f - Stonework.Thickness * .5f - .17f;
                Point foot = s.At + s.Facing * away, rail = s.Facing.Right * .24f;
                float low = Min(island.Sample(foot - rail).Y, island.Sample(foot + rail).Y) - .04f;
                float rise = Brow(s.Link) - low, tall = rise + (floor ? .75f : .25f);
                int count = (int)(tall / .32f);
                if (.25f + (count - 1) * .32f > tall - .1f) count--;
                ladders.Add(i, new LadderFlight(foot, s.Facing, low, tall, LadderFlight.ToEdge(s) * tall / rise,
                    .25f, .32f, count, .24f, .21f, .02f, Max(0, s.Y - low), rise));
            }
        }
    }
}
