using System;
using System.Collections.Generic;
using static System.MathF;

namespace Labyrinth.Contracts
{
    public readonly partial struct Interior
    {
        // Horizontal sizes in metres. Face points out of the working
        // edge of a piece, into the room. Height is above the floor.
        public readonly struct Fitting
        {
            public readonly Point Center, Face;
            public readonly float Length, Depth, Height;

            internal Fitting(Point center, Point face, float length, float depth, float height)
            {
                Center = center;
                Face = face;
                Length = length;
                Depth = depth;
                Height = height;
            }

            public Block On(float floor) => Span(Center, Face, Length, Depth, floor + Height);
        }

        static Block Span(Point at, Point n, float width, float depth, float top) =>
            new Block(at, new Point(Abs(n.Z) * width + Abs(n.X) * depth,
                                    Abs(n.X) * width + Abs(n.Z) * depth) * .5f, top);

        // Allow the same tenth of a millimetre at every step edge.
        // At survey distances separately rounded centres and half spans
        // can leave a hairline gap between two abutting planks.
        public const float SupportTolerance = .0001f;

        // The foot of the lining is 160 mm in from the outside edge.
        // The boards start 200 mm beyond the door, over the sill.
        public Block Boards => Span(Door - Outward * (Depth * .5f + .02f), Outward,
                                    2 * HalfWidth - .32f, Depth - .36f, Floor);
        public Block Threshold => Span(Door + Outward * .044f, Outward, 1.446f, .488f, Sill);
        public Block Bedding => Span(Bed, Headward, MatWidth, MatLength, MatY);
        public float Lintel => Sill + 2.18f;
        // Only the working window is open. Its sill, cheek pieces and
        // lintel enclose an actual hole through the wall and the lining.
        public const float WindowWidth = .844f, WallThickness = .16f, HalfJambDepth = .173f;
        public Point Window => Bench.Face.Equals(Outward) ? Door - Outward * Depth : Bench.Center - Bench.Face * .61f;
        public float WindowFoot => Sill + (Bench.Face.Equals(Outward) ? .953f : .947f);
        public float WindowHead => WindowFoot + 1.002f;

        public IEnumerable<(Block Span, float Base)> Headers(float top, bool treads = true)
        {
            yield return (Span(Door, Outward, 2 * HalfOpening, .349f, top), Lintel);
            if (!Furnished) yield break;
            if (RangeSide != 0)
                yield return (Span(Flue, Cupboard.Face, PipeWidth, PipeWidth, top), Floor + Cupboard.Height);
            if (Hearth.Length > 0)
            {
                yield return (Span(Hearth.Center, Hearth.Face, .843f, .497f, top), Floor + Hearth.Height);
                yield return (Span(Tap, Counter.Face, .606f, .58f, Floor + Counter.Height + .684f), Floor + Counter.Height);
            }
            if (Service.Grindstone.Length > 0)
                yield return (Service.StoneBearer.On(Floor), Floor + Service.Grindstone.Height);
            if (Service.Forge.Length > 0)
            {
                yield return (Span(Service.Forge.Center, Service.Forge.Face, .497f, .54f, top), Floor + Service.Forge.Height);
                yield return (Service.IronRack.On(Floor), Floor + ServiceBay.ToolFoot);
                yield return (Service.JacketRack.On(Floor), Floor + ServiceBay.ShelfFoot);
            }
            yield return (Span(Window + Bench.Face * .08f, Bench.Face, WindowWidth, WallThickness, top), WindowHead);
            if (!Loft.Built) yield break;
            foreach (var part in Loft.Boards())
                yield return (part, part.Top > Loft.Level ? Loft.Level : Loft.Level - InnLoft.Deck);
            yield return (Loft.Headboard, Loft.Level);
            if (Loft.Berths == 2)
            {
                yield return (Loft.LinenChest, Loft.Level);
                yield return (Loft.Ewer, Loft.LinenChest.Top);
                yield return (Loft.Basin, Loft.LinenChest.Top);
            }
            for (int i = 0; i <= Loft.Berths; i++) yield return (Loft.Divider(i), Loft.Level);
            foreach (var rail in Loft.Rails())
            {
                yield return (new Block(rail.Center, rail.Half, Loft.Level + InnLoft.FootRail), Loft.Level);
                yield return (rail, rail.Top - InnLoft.Cap);
                int gaps = InnLoft.Gaps(rail);
                for (int i = 0; i <= gaps; i++)
                    yield return (Loft.Upright(rail, i), Loft.Level + InnLoft.FootRail);
            }
            yield return (Loft.Hanger(true), Loft.Level);
            yield return (Loft.Hanger(false), Loft.Level);
            if (treads)
                for (int i = 0; i < InnLoft.Steps; i++) yield return (Loft.Step(i), Floor);
        }

        IEnumerable<Block> Side(Point p, Point face, float width, float top)
        {
            if (!Bench.Face.Equals(face))
            {
                yield return Span(p + face * .08f, face, width, WallThickness, top);
                yield break;
            }
            Point edge = Window + face * .08f;
            yield return Span(edge, face, WindowWidth, WallThickness, WindowFoot);
            float along = (Window - p).Dot(face.Right);
            for (int s = -1; s <= 1; s += 2)
            {
                float length = (width - WindowWidth) * .5f - s * along;
                Point at = edge + face.Right * (s * .5f * (length + WindowWidth));
                yield return Span(at, face, length, WallThickness, top);
            }
        }

        // Both posts stand proud of the wall and share the threshold.
        public Block Jamb(int side) =>
            Span(Door + Outward.Right * (.641f * side), Outward, .15f, 2 * HalfJambDepth, Lintel);

        // Mounted once per address. Public walking routes still avoid
        // private property. Resident feet, players and sight all encounter
        // these same upright footprints. A low sleeping pallet is walkable.
        public IEnumerable<Block> Solids(Block walls)
        {
            Point u = Outward.Right;
            float half = HalfWidth, high = walls.Top;
            foreach (var part in Side(Door - Outward * Depth, Outward, 2 * half, high)) yield return part;
            for (int s = -1; s <= 1; s += 2)
            {
                Point end = Door - Outward * (Depth * .5f) + u * (s * half);
                foreach (var part in Side(end, -u * s, Depth, high)) yield return part;
                yield return Span(Door - Outward * .08f + u * (s * (half + HalfOpening) * .5f),
                                  Outward, half - HalfOpening, WallThickness, high);
                yield return Jamb(s);
            }
            // Three enclosing steps along the 1.11 m open door. Stop the
            // first one behind the clear line of the jamb.
            for (int i = 0; i < 3; i++)
            {
                float t = (i + .5f) * .37f;
                Point at = Door - u * (.626f + .28f * t) - Outward * (.204f + .96f * t);
                yield return Span(at, Outward, i == 0 ? .22f : .34f, .41f, Sill + 2.139f);
            }
            if (!Furnished) yield break;
            yield return Bench.On(Floor);
            yield return Seat.On(Floor);
            yield return Cupboard.On(Floor);
            foreach (var fit in PublicFittings()) yield return fit.On(Floor);
            if (Loft.Built)
            {
                yield return Loft.EndWall;
                foreach (var part in Loft.Cheek()) yield return part;
            }
        }
    }
}
