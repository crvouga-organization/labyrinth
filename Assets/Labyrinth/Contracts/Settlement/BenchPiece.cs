namespace Labyrinth.Contracts
{
    // A measured length of the tool or material on the worktop. The
    // maker builds the two ends. A worker only handles the safe portion
    // between Grip and Stop, clear of the iron or the loose thread.
    public readonly struct BenchPiece
    {
        public readonly Point A, B;
        public readonly float Start, End, Radius, Grip, Stop;

        BenchPiece(Point a, float start, Point b, float end, float radius, float grip, float stop)
        {
            A = a; B = b;
            Start = start; End = end; Radius = radius;
            Grip = grip; Stop = stop;
        }

        // Across the top from the centre towards the place where a
        // worker sits. The long end is left clear for the oil lamp.
        public static float Offset(MarketRole role) => role switch
        {
            MarketRole.Fisher => .125f, MarketRole.Sailor => .12f, MarketRole.Farmer => .18f,
            MarketRole.Gardener => .09f, MarketRole.Miller => .27f, MarketRole.Hunter => .118f,
            MarketRole.Forester => .179f, MarketRole.Shopkeeper or MarketRole.Merchant => .236f,
            MarketRole.Innkeeper => .113f, _ => 0
        };

        public static BenchPiece Needle => new BenchPiece(new Point(-.266f, .151f), .012f, new Point(-.026f, .193f), .012f, .021f, .38f, .87f);
        public static BenchPiece Seam => new BenchPiece(new Point(.51f, 0), .010f, new Point(-.271f, .318f), .013f, .014f, .39f, .69f);
        public static BenchPiece Sickle => new BenchPiece(new Point(-.223f, .131f), .028f, new Point(.107f, .131f), .028f, .0225f, .28f, .60f);
        public static BenchPiece Trowel => new BenchPiece(new Point(.328f, .21f), .027f, new Point(.124f, .21f), .027f, .024f, .13f, .60f);
        // Keep 15 mm of plank behind the two feet. The tilted hoop
        // leaves room for an elbow between the sieve and the stool.
        public const float SieveFoot = -.2f, SieveZ = SieveFoot + .108f;
        public const float SieveHeight = .319f, SieveLean = .26f;
        public const float SieveR = .329f, Binding = .017f, SieveRear = -.011f, SieveDepth = .134f;

        // Bury the paddle in the meal and support the shaft on the lip.
        // The seven-sided lip reaches .86 to .95 of the bowl radius.
        public const float MealAt = .677f, MealRadius = .236f, MealLip = .135f;
        public static BenchPiece Scoop
        {
            get
            {
                var outwards = new Point(-.8f, .6f);
                Point rim = new Point(MealAt, 0) + outwards * (.90f * MealRadius);
                const float radius = .02f, slope = .18f, inside = .145f, overhang = .164f;
                float y = MealLip + radius * System.MathF.Sqrt(1 + slope * slope);
                return new BenchPiece(rim - outwards * inside, y - inside * slope,
                    rim + outwards * overhang, y + overhang * slope, radius, .65f, .89f);
            }
        }

        public static BenchPiece Shaft(int i) => new BenchPiece(new Point(.43f, .059f + .075f * i), .019f,
            new Point(-.362f, .059f + .075f * i), .019f, .009f, .23f, .46f);
        public static BenchPiece Log(int i)
        {
            float x = .474f + (i == 2 ? 0 : (i * 2 - 1) * .094f);
            float y = i == 2 ? .245f : .09f;
            return new BenchPiece(new Point(x, -.255f), y, new Point(x, .255f), y, .092f, .80f, .97f);
        }
        public static BenchPiece Handle(int i) => new BenchPiece(new Point(-.58f, i * .117f), .09f,
            new Point(.42f + i * .094f, i * .117f), .09f, .035f, .45f, .64f);

        public static BenchPiece On(in Interior room, MarketRole role)
        {
            if (room.Counter.Length > 0)
                return room.Service.Fitted && room.Service.Work == Trade.Market ? Handle(1) : default;
            return role switch
            {
                MarketRole.Fisher => Needle, MarketRole.Sailor => Seam,
                MarketRole.Farmer => Sickle, MarketRole.Gardener => Trowel,
                MarketRole.Miller => Scoop, MarketRole.Hunter => Shaft(2),
                MarketRole.Forester => Log(0), _ => default
            };
        }
    }
}
