using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    // What the survey knows about a spot of ground, as fractions. The colour
    // bytes of a ground vertex hold wear, bare rock and tilled soil, fitted
    // on the fine town grid. These three follow the chart's own cells.
    public readonly struct GroundFacts
    {
        public readonly byte Sand, Litter, Moisture;
        // The same triangle supplies soil and its vegetation. Fractions
        // except root depth in cm and local temperature in degrees Celsius.
        public readonly float SoilCm, HeatC, Salt, Wind, Sun, Bank, Rubble;
        public readonly float Cover, Light, Cleared, Browsed;
        // Share opened to sunlight by felling beyond the maintained tread.
        public readonly float Opening;
        readonly float stripping;

        static byte Fraction(float x) => (byte)(Rules.Clamp(x,0,1)*255+.5f);

        // Both the planted stems and the ground seen past them use the
        // same exclusions and vigour. A clear but exhausted bed retains
        // its furrows and stubble. A flooded or busy crossing has neither.
        public static bool GrainGrowth(IIsland island, FieldMargin field, Point p, in Surface s, out float growth)
        {
            growth = 0;
            if (field == null || s.Depth > 0 || s.Wear > .32f || !field.Free(p,.266f)) return false;
            float moisture = 1-.83f*Abs(s.Moisture-.62f);
            float strength = s.Fertility*moisture*(1-s.Flood);
            var atlas = (island as ILayeredIsland)?.Atlas;
            int cell = SurveyGrid.Index(island.Frame.ToGeographic(p));
            if (atlas?.Town != null && cell >= 0)
            {
                LandCell land = atlas.Land[cell];
                float root = Rules.Ease((land.SoilCm-4)/32f);
                float sun = .62f+.38f*land.Sun/255f;
                float drill = atlas.Town[cell].Cultivation/255f;
                strength *= root*sun*(1-land.Salt/255f)*(.38f+.62f*drill);
            }
            growth = Rules.Clamp(1.78f*strength*(1-Rules.Ease(s.Wear*2.85f)),0,1);
            return true;
        }

        // Continuous patch shared by the ground mesh and the living sward.
        internal static float Colony(ulong islandSeed, Point p, float rate)
        {
            float u = (.8f*p.X+.6f*p.Z)*rate, v = (.8f*p.Z-.6f*p.X)*rate;
            int x = (int)Floor(u), z = (int)Floor(v);
            float a = Rules.Ease(u-x), b = Rules.Ease(v-z);
            ulong seed = islandSeed ^ 0x534f494cUL;
            float Row(int j)
            {
                ulong key = unchecked((ulong)(uint)j << 32);
                return Rules.Unit(seed,key | unchecked((uint)x))*(1-a) +
                       Rules.Unit(seed,key | unchecked((uint)(x+1)))*a;
            }
            return Row(z)*(1-b)+Row(z+1)*b;
        }

        // A hard bed weathers more slowly and breaks into exposed blocks.
        // Let it dip in geographic space, independent of the landing frame.
        internal const float BedsPerMetre = .139f;
        internal static float Bedding(Point site, float elevation, float patch)
        {
            float dip = site.X*.0097f-site.Z*.0043f;
            return elevation*BedsPerMetre+dip+.36f*patch;
        }

        internal static float HardBed(Point p, float elevation, float patch) =>
            .5f+.5f*Cos(2*PI*Bedding(p,elevation,patch));

        // The nearest four-metre bed names the mineral. Its measured resistance
        // and the same dipping seam as a projecting scarp set how much of
        // the face can stay intact when the soil above it has gone.
        public static bool Outcrop(ILayeredIsland chart, Point p, float height, out Lithology stone, out float intact)
        {
            stone = default; intact = 0;
            if (chart is not IIsland island || chart.Atlas?.Land == null) return false;
            Point site = chart.Frame.ToGeographic(p);
            int i = SurveyGrid.Index(site);
            if (i < 0) return false;
            var rock = chart.Atlas.Land[i];
            if (rock.Rock is Lithology.Sediment or Lithology.Alluvium) return false;
            stone = rock.Rock;
            // RockSites records talus only at a fall's actual resting cell.
            if ((rock.Form & Landform.Talus) != 0) return true;
            float band = HardBed(site,height,Colony(island.Seed,p,.044f));
            intact = (rock.Resistance/255f)*(.28f+.72f*band);
            return true;
        }

        // A shallow mantle and a steep face expose stone. A bare face
        // has no continuous root mat even where the surface stays damp.
        static float Thin(in LandSurface bed) =>
            (24-bed.Soil)*.045f+.32f*bed.Area(Landform.Cliff | Landform.Canyon | Landform.Ravine);

        static float Bare(float bed, float slope, float patch) =>
            Rules.Ease(bed+slope*1.14f+.42f*(patch-.5f));

        internal static float Bare(in LandSurface bed, V up, float patch) => Bare(Thin(bed),1-up.Y,patch);

        // The material receives this value on its fitted vertices. Blades
        // sample it every half metre. Slope is 1 minus the upward normal
        // component. Skip noise when its full range gives the same answer.
        public float Rock(ulong seed, Point p, float slope) => Rock(stripping, seed, p, slope);

        static float Rock(float stripping, ulong seed, Point p, float slope)
        {
            float low = stripping + slope*1.14f;
            if (low <= -.21f) return 0;
            if (low >= 1.21f) return 1;
            return Bare(stripping, slope, Colony(seed,p,.044f));
        }

        static byte SandAt(in LandSurface s, float height, float rise, out float inland)
        {
            float above = height-Harbor.Sea;
            float beach = s.Area(Landform.Beach);
            // Waves leave sand in any gentle corner of the shore.
            float drift = Rules.Ease((1.15f-above)*.9f)*Rules.Ease((rise-.90f)*14);
            inland = s.Area(Landform.Lake | Landform.Pond | Landform.Marsh | Landform.Channel);
            return Fraction(Max(Rules.Ease(beach*1.7f),.8f*drift*(1-inland)));
        }

        // The exposed fraction at which a sole hits stone, and the lower
        // edge for a continuing contact. RoadStone uses the same interval.
        public const float StrikeStone = .65f, KeepStone = .49f;

        // A sole needs the rock under its patch of sand, without looking
        // up crowns or living cover. Take the same two-metre gradient as
        // the fitted ground. Dry soil can be trampled as hard as stone.
        public static float Underfoot(IIsland island, Point p, float height)
        {
            if (island is not ILayeredIsland chart || chart.Atlas?.Land == null ||
                !LandSurface.Sample(chart.Atlas.Land, chart.Frame.ToGeographic(p), out var bed)) return 0;
            float strip = Thin(bed);
            if (strip <= -1.35f) return 0;
            float y = Gradient(island, p).Y;
            float rock = Rock(strip, island.Seed, p, 1-y);
            return rock * (1-SandAt(bed, height, y, out _)/255f);
        }

        internal static V Gradient(IIsland island, Point p)
        {
            var levels = island as IIslandLevels;
            float Level(Point at) => levels != null ? levels.Elevation(at,out _) : island.Sample(at).Y;
            Point east = new Point(1,0), north = new Point(0,1);
            return V.Normalize(new V(Level(p-east)-Level(p+east),2,Level(p-north)-Level(p+north)));
        }

        public GroundFacts(ILayeredIsland chart, Point world, float height, float rise, Woods woods = null)
        {
            this = default;
            var atlas = chart?.Atlas;
            if (atlas?.Land == null) return;
            Point g = chart.Frame.ToGeographic(world);
            if (!LandSurface.Sample(atlas.Land,g,out var s)) { Sand = 255; return; }
            stripping = Thin(s);
            Sand = SandAt(s,height,rise,out var inland);
            Moisture = Fraction((s.A.Moisture*s.U+s.B.Moisture*s.V+s.C.Moisture*s.W)/255);
            var plants = atlas.Regrowth ?? atlas.Plants;
            if (plants == null) return;
            float x = g.X/SurveyGrid.Step+SurveyGrid.Half, z = g.Z/SurveyGrid.Step+SurveyGrid.Half;
            int i = (int)Rules.Clamp(Floor(x),0,SurveyGrid.Side-2), j = (int)Rules.Clamp(Floor(z),0,SurveyGrid.Side-2);
            float u = Rules.Clamp(x-i,0,1), v = Rules.Clamp(z-j,0,1);
            int a = j*SurveyGrid.Side+i;
            int b = a+1, c = a+SurveyGrid.Side, d = c+1;
            float Blend(float sw, float se, float nw, float ne) =>
                ((sw*(1-u)+se*u)*(1-v)+(nw*(1-u)+ne*u)*v)/255;
            float fallen;
            if (atlas.RegionalFlora)
            {
                // Interpolate occupation and vegetation over the same four
                // nodes as the leaves they disturb. Streambanks follow the
                // diagonal of the actual channel, like sand and moisture.
                var ruins = atlas.Ruins;
                Moisture = (byte)Max(Moisture,Fraction(Blend(ruins[a].Damp,ruins[b].Damp,ruins[c].Damp,ruins[d].Damp)));
                var town = atlas.Town;
                static float Used(TownCell t) => Max(t.Cultivation,t.Traffic);
                static float Cut(TownCell t) => Max(t.Clearing,Used(t));
                // Felling beside the haul opens at most 65% of a cell.
                // A complete clearance under a building or landing leaves
                // the bed stripped. Fade out at the edge of those works.
                static float Release(TownCell t) =>
                    Max(0,t.Clearing-Used(t)) * Rules.Ease((255-t.Clearing)/(.35f*255));
                Cleared = Blend(Cut(town[a]),Cut(town[b]),Cut(town[c]),Cut(town[d]));
                Opening = Blend(Release(town[a]),Release(town[b]),Release(town[c]),Release(town[d]));
                // Sweep only what was lying on the trampled corner. A path
                // beside a grove cannot remove leaves under its neighbour.
                float Left(int node) => plants[node].Litter * (1 - Cut(town[node])/255f);
                fallen = Blend(Left(a),Left(b),Left(c),Left(d));
                var wild = atlas.Wildlife.Map;
                static float Browse(AnimalCell t) => Max(t.Trail,.55f*t.Grazers);
                Browsed = Blend(Browse(wild[a]),Browse(wild[b]),Browse(wild[c]),Browse(wild[d]));
                Cover = Blend(plants[a].Cover,plants[b].Cover,plants[c].Cover,plants[d].Cover);
                Light = Blend(plants[a].Light,plants[b].Light,plants[c].Light,plants[d].Light);
                SoilCm = s.Soil;
                Wind = s.Wind;
                Sun = s.Sun;
                HeatC = (s.A.Temperature10*s.U+s.B.Temperature10*s.V+s.C.Temperature10*s.W)*.1f;
                Salt = (s.A.Salt*s.U+s.B.Salt*s.V+s.C.Salt*s.W)/255;
                Bank = inland;
                Rubble = s.Area(Landform.Talus | Landform.Cliff | Landform.Ravine);
            }
            else fallen = Blend(plants[a].Litter,plants[b].Litter,plants[c].Litter,plants[d].Litter);
            // Leaves lie where the crowns that dropped them stand. A lone
            // tree lets enough light in from the side to keep its grass.
            float crowns = chart is IIsland island ? (woods ?? Woods.For(island)).Canopy(world) : plants[a].Canopy/255f;
            Opening *= 1-Rules.Ease(crowns);
            Litter = Fraction(Max(fallen,.94f*Rules.Ease(crowns*1.45f-.45f)));
        }
    }
}
