using static System.MathF;

namespace Labyrinth.Contracts
{
    public readonly partial struct Interior
    {
        // A closed range can take one end of the serving board. Its
        // cupboard and range together retain the whole original solid.
        // Keep the iron pipe away from the sash and between the roof ties.
        public const float RangeWidth = .486f, PipeWidth = .154f;
        public float TieOffset => Depth * .5f * (Depth > 5 ? .214f : .58f);

        Point Cooker(int side) => Cupboard.Center + Cupboard.Face.Right *
            (side * (Cupboard.Length - RangeWidth) * .5f);
        Point Vent(int side) => Cooker(side) + Cupboard.Face.Right * (.094f * side) - Cupboard.Face * .136f;

        public Point Flue => RangeSide == 0 ? default : Vent(RangeSide);
        public Point RangeCenter => RangeSide == 0 ? default : Cooker(RangeSide);
        public Fitting Dresser => RangeSide == 0 ? Cupboard :
            new Fitting(Cupboard.Center - Cupboard.Face.Right * (RangeSide * RangeWidth * .5f),
                Cupboard.Face, Cupboard.Length - RangeWidth, Cupboard.Depth, Cupboard.Height);

        sbyte FitRange(Trade work)
        {
            // Grain and meal stores stay cold. The kitchen and smithy
            // have their own masonry hood. Old narrow rooms keep the jug.
            if (work is Trade.Grain or Trade.Mill or Trade.Inn ||
                HalfWidth < 3 || Depth < 6.5f || Loft.Built) return 0;
            sbyte best = 0;
            float clearance = 0;
            for (sbyte side = -1; side <= 1; side += 2)
            {
                Point pipe = Vent(side);
                float along = (pipe - Door).Dot(Outward) + Depth * .5f;
                float frame = Abs(Abs(along) - TieOffset);
                float light = Cupboard.Face.Equals(Outward) ?
                    Abs((pipe - Door).Dot(Outward.Right)) : Abs(Abs(along) - Depth * .25f);
                float clear = Min(frame - .206f, light - .702f);
                if (clear <= clearance || pipe.Distance(Window) < .93f || pipe.Distance(Bed) < 1.43f) continue;
                best = side;
                clearance = clear;
            }
            return best;
        }
    }
}
