using static System.MathF;

namespace Labyrinth.Contracts
{
    public static partial class PlantSupport
    {
        // Project a buttress on the fitted island. Positions are world
        // metres. Radius covers the outer section, HeelRadius the inner.
        public readonly struct RootArm
        {
            public readonly Point Bend, Toe, Spur;
            public readonly float Reach, Rise, HeelRadius, Radius, TipRadius;
            public readonly bool HasSpur;

            internal RootArm(Point origin, Point ray, float height, float reach,
                             float twist, float pull, bool stilts, bool tall, bool spur)
            {
                Reach = reach;
                Toe = origin+ray*reach;
                Rise = height*(stilts ? .19f : tall ? .157f : .091f)*(1+pull*.83f);
                HeelRadius = stilts ? .016f*height*(1+pull*.58f) : height*(.024f+.009f*pull);
                Radius = HeelRadius*(stilts ? .7744f : .74f);
                TipRadius = HeelRadius*(stilts ? .53f : .4f);
                Bend = origin+(ray*(stilts ? .74f : .61f)+ray.Right*((stilts ? .17f : .085f)*twist))*reach;
                HasSpur = stilts && spur;
                Spur = HasSpur ? Toe+(ray.Right*.38f-ray*.17f)*reach : Toe;
            }
        }

        // Terrain, lanes and stone can suppress an arm. The planned
        // footprint includes those rays so travel never needs art data.
        public readonly struct RootFan
        {
            const float Tau = 2*PI;
            public readonly Point Origin;
            public readonly float Vigour, Turn, Span;
            public readonly int Count;
            readonly float height;
            readonly Point aim, lee;
            readonly bool stilts, tall;

            public RootFan(IIsland island, in SiteRecord tree)
            {
                var type = FieldGuide.Plant(tree.Subtype);
                var bed = ((ILayeredIsland)island).Atlas.Land[tree.Cell];
                height = tree.Height;
                stilts = type.Form == GrowthForm.Mangrove;
                tall = tree.Subtype == 7;
                Count = type.Form == GrowthForm.Palm ? 0 :
                    stilts ? (tree.Subtype == 16 ? 6 : 4) : tall ? 5 : height > 8 ? 4 : 3;
                float wind = bed.Wind/255f;
                Vigour = Rules.Ease((height/type.Height-.68f)*3.8f);
                // Buds on a thick crown make more turns around the leader.
                // The same prevailing wind and slope turn the roots.
                Turn = Tau*(.74f*Vigour+bed.Slope+.41f*wind+.42f*bed.Moisture/255f);
                Point d = Outward(tree);
                Origin = island.Frame.ToWorld(tree.At);
                aim = island.Frame.North.Right*d.X+island.Frame.North*d.Z;
                lee = island is IRockSurvey survey ? survey.PrevailingWind*wind : default;
                Span = RootSpan(tree);
            }

            public RootArm this[int index]
            {
                get
                {
                    if ((uint)index >= Count) throw new System.ArgumentOutOfRangeException(nameof(index));
                    float phase = index*Tau/Count;
                    float twist = Sin(phase+Turn);
                    float angle = phase+.39f*twist;
                    Point ray = aim*Cos(angle)+aim.Right*Sin(angle);
                    float pull = .16f*ray.Dot(lee)+.21f*ray.Dot(aim)+.13f*Cos(phase*2+Turn);
                    return new RootArm(Origin,ray,height,Span*(1+pull),twist,pull,stilts,tall,index%2 == 0);
                }
            }
        }
    }
}
