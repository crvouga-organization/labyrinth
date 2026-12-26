using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    public readonly partial struct Interior
    {
        // Keep the serving side opposite the bed. The through aisle
        // reaches the long table without crossing the kitchen.
        public Point Caller => Counter.Center + Counter.Face * .84f;
        public Point Host => Counter.Center - Counter.Face * .84f;
        public Point ServiceTurn => Door + Outward * (Host - Door).Dot(Outward);

        // A rush mat under the table and seats takes the wear from
        // passing feet. The weave sits just above the boards.
        public const float Weave = .008f;
        public Block Rushes => Table.Length > 0
            ? Span(Table.Center, Table.Face, Table.Length + .634f, Hearth.Length > 0 ? 2.464f : 1.628f, Floor + Weave)
            : default;

        public Fitting DiningBench(int side) =>
            new Fitting(Table.Center + Table.Face * (side * (Loft.Built && side < 0 ? 1.28f : .83f)), Table.Face,
                        Table.Length - .08f, .364f, .461f);

        // In a public hall screen the bolster from callers. The open
        // end of the screen stops short of the loaded approach to bed.
        public Fitting BedCurtain
        {
            get
            {
                Point face = Headward.Equals(-Outward) ? Table.Face : Outward;
                return new Fitting(Bed + Headward * .619f + face * .903f, face, .822f, .104f, 1.849f);
            }
        }

        public Point Tap => Counter.Center + Table.Face *
            (Service.Fitted && Service.Work == Trade.Inn ? -.667f : Counter.Length * .5f - .398f);

        // The narrower rooms on earlier charters still have their one
        // workbench. A serving area needs a complete second bay, a walk
        // behind the counter and access to the rear window.
        static (Fitting counter, Fitting table, Fitting hearth) PublicBays(
            Trade use, Point door, Point outward, Point bedSide, float half, float depth, bool loft)
        {
            bool inn = use == Trade.Inn;
            if ((!inn && use != Trade.Market) || half < (inn ? 5 : 4.5f) ||
                depth < (inn ? 8 : 7) || bedSide.Squared < .99f) return default;
            float bar = half - (loft ? 2.99f : 2.08f);
            var counter = new Fitting(door - outward * (.42f * depth) - bedSide * (.91f + .5f * bar),
                                      outward, bar, .75f, inn ? 1.012f : .918f);
            var table = new Fitting(door - outward * (.32f * depth) + bedSide * (half - (inn ? 1.75f : 1.40f)),
                                    -bedSide, inn ? 2.50f : 2.17f, .86f, inn ? .772f : .814f);
            var hearth = inn ? new Fitting(door - outward * (.735f * depth) - bedSide * 2.37f,
                                           outward, 1.70f, 1.08f, 2.046f) : default;
            return (counter, table, hearth);
        }

        public IEnumerable<Fitting> PublicFittings()
        {
            if (Counter.Length == 0)
            {
                if (Service.Fitted) yield return Service.Counter;
                if (Service.Grindstone.Length > 0) yield return Service.Grindstone;
                if (Service.Forge.Length > 0)
                {
                    yield return Service.Forge;
                    yield return Service.Screen;
                }
                yield break;
            }
            yield return Counter;
            yield return Table;
            yield return BedCurtain;
            if (Hearth.Length == 0) yield break;
            yield return Hearth;
            yield return DiningBench(-1);
            yield return DiningBench(1);
        }
    }
}
