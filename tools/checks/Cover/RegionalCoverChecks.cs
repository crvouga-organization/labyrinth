using System;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using V = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // The road lookup is binned. Compare it with every actual segment,
        // including bends that put the next segment closer than this one.
        static void CheckRoadShoulders(IIsland island, CoverSurvey survey)
        {
            var road = island.Road;
            int inside = 0, outside = 0;
            for (int i = 1; i < road.Count; i++)
            {
                var step = road[i] - road[i - 1];
                if (step.Squared < .001f) continue;
                foreach (float offset in new[] { -5f, -3.5f, 2.5f, 4.5f })
                {
                    Point p = road[i - 1] + step * .5f + step.Unit.Right * offset;
                    float expected = 4;
                    for (int j = 1; j < road.Count; j++)
                        expected = MathF.Min(expected, Gap(p, road[j - 1], road[j]));
                    Require(MathF.Abs(survey.Lane(p) - expected) < .0001f,
                            $"A {expected:F2} m shoulder read as {survey.Lane(p):F2} m on {island.Seed}");
                    // The ground receives its value on a mesh vertex. The
                    // blade map skips patch noise on uniformly exposed or
                    // deep ground. Confirm the shortcut on an actual bank.
                    var chart = (ILayeredIsland)island;
                    if (LandSurface.Sample(chart.Atlas.Land,island.Frame.ToGeographic(p),out var raw))
                    {
                        float east = survey.Level(p + new Point(.5f,0)) - survey.Level(p - new Point(.5f,0));
                        float north = survey.Level(p + new Point(0,.5f)) - survey.Level(p - new Point(0,.5f));
                        V up = V.Normalize(new V(-east,1,-north));
                        var facts = new GroundFacts(chart,p,survey.Level(p),up.Y);
                        float painted = GroundFacts.Bare(raw,up,GroundFacts.Colony(island.Seed,p,.044f));
                        Require(painted == facts.Rock(island.Seed,p,1-up.Y),
                            $"Cover missed the fitted rock at {p} on {island.Seed}");
                    }
                    if (expected == 4) outside++;
                    else if (expected > 3) inside++;
                }
            }
            Require(inside > 0 && outside > 0, "The road survey never reached the open meadow");
        }

        // Follow every strip back to a rooted rod. At a fork the tips
        // must share both their centreline and their phase in the wind.
        static void CheckSprays(PlantKind kind, PlantCorner[] corners)
        {
            V Centre(int i) => (CoverPlants.Place(corners[i])+CoverPlants.Place(corners[i+1]))*.5f;
            int rooted = 0, forks = 0;
            for (int i = 0; i < corners.Length; i += 2)
            {
                if (i > 0 && corners[i].V > corners[i-2].V) continue;
                V foot = Centre(i);
                if (MathF.Abs(foot.Y) < .001f) { rooted++; continue; }
                int j = 0;
                while (j < i && (V.Distance(foot,Centre(j)) > .001f || corners[i].Phase != corners[j].Phase)) j += 2;
                Require(j < i, $"A {kind} spray hangs free at {foot}");
                forks++;
            }
            Require(rooted > 0 && forks > 0, $"No rooted branches on {kind}");
        }

        static void CheckSucculent(PlantKind kind, PlantCorner[] corners, ushort[] faces)
        {
            // Shared tips are repeated vertices so that each leaf keeps
            // its own rolled normal. Follow actual joints and phase.
            var joints = new System.Collections.Generic.HashSet<V> { V.Zero };
            int left = faces.Length / 3;
            var seen = new bool[left];
            for (int old = -1; old != left;)
            {
                old = left;
                for (int i = 0; i < seen.Length; i++)
                {
                    if (seen[i]) continue;
                    V a = CoverPlants.Place(corners[faces[3*i]]);
                    V b = CoverPlants.Place(corners[faces[3*i+1]]);
                    V c = CoverPlants.Place(corners[faces[3*i+2]]);
                    if (!joints.Contains(a) && !joints.Contains(b) && !joints.Contains(c)) continue;
                    Require(V.Cross(b-a,c-a).LengthSquared() > 1e-12f, $"A collapsed leaf on {kind}");
                    joints.Add(a); joints.Add(b); joints.Add(c); seen[i] = true;
                    left--;
                }
            }
            Require(left == 0 && !CoverPlants.At(kind).Casts, $"A loose or oversized shoot on {kind}");
            foreach (var c in corners)
                Require(c.Skin == 128 && c.Phase == corners[0].Phase, $"A {kind} joint tears in the wind");
        }

        // Neighbouring controls in one north-up chart. Leave space for
        // interpolation around each node, including the bank's diagonal.
        sealed class CoverBeds : ILayeredIsland
        {
            public IslandAtlas Atlas { get; }
            public Geography Frame => new Geography(default, new Point(0, 1));
            public readonly int Forest, Cool, Dark, Gale, Cut, Trail, Bank, Estuary, Dune, Shingle, Dry;
            public readonly int Sand, Brine, Cliff, Moist, Fell, Crown, Path, Crops, Thin, Dust;

            public CoverBeds()
            {
                var land = new LandCell[SurveyGrid.Count];
                var plants = new PlantCell[SurveyGrid.Count];
                var town = new TownCell[SurveyGrid.Count];
                var wildlife = new AnimalCell[SurveyGrid.Count];
                int next = SurveyGrid.Index(default);
                int Bed(bool shade = true)
                {
                    int i = next;
                    next += 4;
                    land[i] = new LandCell
                    {
                        SoilCm = 42, Moisture = 208, Wind = 38, Sun = 175,
                        Temperature10 = 264, Fertility = 175
                    };
                    plants[i].Cover = 199;
                    plants[i].Light = 170;
                    plants[i].Litter = shade ? (byte)212 : (byte)0;
                    return i;
                }

                Forest = Bed();
                Cool = Bed(); land[Cool].Temperature10 = 137;
                Dark = Bed(); plants[Dark].Light = 64;
                Gale = Bed(); land[Gale].Wind = 234;
                Cut = Bed(); town[Cut].Clearing = 248;
                int Open()
                {
                    int i = Bed(false);
                    town[i].Clearing = 162;
                    return i;
                }
                Fell = Open();
                Crown = Open(); plants[Crown].Canopy = 255;
                Path = Open(); town[Path].Traffic = 162;
                Crops = Open(); town[Crops].Cultivation = 162;
                Thin = Open(); land[Thin].SoilCm = 2;
                Dust = Open(); land[Dust].Moisture = 25;
                Trail = Bed(); wildlife[Trail].Trail = 236;
                Bank = Bed(false); land[Bank].Form = Landform.Channel;
                Estuary = Bed(false); land[Estuary] = land[Bank]; land[Estuary].Salt = 145;
                Dune = Bed(false); land[Dune].Form = Landform.Beach; land[Dune].Salt = 153;
                land[Dune].SoilCm = 9; land[Dune].Moisture = 85;
                Sand = Bed(false);
                land[Sand] = land[Dune]; land[Sand].Fertility = 125;
                land[Sand].BedCm = (short)MathF.Round((Harbor.Sea + 1.6f) * 100);
                land[Sand].WaterCm = (short)MathF.Round(Harbor.Sea * 100);
                Brine = Bed(false); land[Brine] = land[Sand]; land[Brine].Moisture = 196;
                Cliff = Bed(false); land[Cliff] = land[Sand]; land[Cliff].Form = Landform.Cliff;
                land[Cliff].Salt = 19;
                Moist = Bed(false);
                Dry = Bed(false); land[Dry].Moisture = 65;
                Shingle = Bed(false); land[Shingle] = land[Dry]; land[Shingle].SoilCm = 3;
                var growth = new LayerMap<PlantCell>(plants);
                var fauna = new AnimalMap(new LayerMap<AnimalCell>(wildlife), Array.Empty<Colony>());
                Atlas = new IslandAtlas(new LayerMap<LandCell>(land), growth, fauna,
                    new LayerMap<AncientCell>(new AncientCell[SurveyGrid.Count]),
                    new LayerMap<RuinCell>(new RuinCell[SurveyGrid.Count]), growth, fauna,
                    new LayerMap<TownCell>(town), regionalFlora: true);
            }

            public CoverSpot Read(int i, in Surface soil, bool pasture = false)
            {
                Point p = Frame.ToWorld(SurveyGrid.At(i));
                var bed = new GroundFacts(this,p,soil.Y,1);
                var spot = new CoverSpot
                {
                    Height = soil.Y, Bed = bed, Room = 1, Lane = 4,
                    Moisture = bed.Moisture/255f, Sand = bed.Sand/255f, Litter = bed.Litter/255f
                };
                RegionalCover.Grow(ref spot,p,soil,false,pasture);
                return spot;
            }
        }

        static void CheckRegionalCover()
        {
            var beds = new CoverBeds();
            CheckMeadow(beds);
            static Surface Soil(float water, float speed = 0, float y = 0) =>
                new Surface(y,water,.8f,.68f,0,.8f,0,new Point(speed,0));
            var dry = Soil(Harbor.Sea);
            CheckGroundTracks(beds,dry);
            var warm = beds.Read(beds.Forest,dry);
            var cool = beds.Read(beds.Cool,dry);
            var windy = beds.Read(beds.Gale,dry);
            PlantKind Kind(CoverSpot s) => RegionalCover.Colony(s,dry,.75f,.02f,out _,out _);
            Require(Kind(warm) == PlantKind.Broadleaf && Kind(cool) == PlantKind.Buckler &&
                    Kind(windy) == PlantKind.Fern && Kind(beds.Read(beds.Dark,dry)) == PlantKind.Laurel &&
                    warm.Moisture == cool.Moisture &&
                    warm.Litter == windy.Litter && windy.Tall < warm.Tall,
                    "Heat or exposure failed to change the forest floor independently");
            var cleared = beds.Read(beds.Cut,dry);
            var trail = beds.Read(beds.Trail,dry);
            Require(cleared.Litter < .1f && Kind(cleared) == PlantKind.Count &&
                    trail.Tall < .3f*warm.Tall && trail.Litter == warm.Litter &&
                    beds.Read(beds.Forest,dry,true).Tall < .3f*warm.Tall,
                    "Timber felling, animal traffic or pasture left the same thicket");
            var still = Soil(.09f,.08f);
            var pool = beds.Read(beds.Bank,still);
            var swift = beds.Read(beds.Bank,Soil(.09f,.89f));
            var salt = beds.Read(beds.Estuary,still);
            Require(pool.Reed > .8f && swift.Reed == 0 && salt.Reed == 0 &&
                    pool.Height == swift.Height && pool.Moisture == salt.Moisture &&
                    Kind(beds.Read(beds.Bank,dry)) == PlantKind.Willow &&
                    RegionalCover.Colony(pool,still,.75f,.02f,out _,out _) == PlantKind.Reed,
                    "Rushes failed to follow the slack fresh side of a bank");
            var dune = beds.Read(beds.Dune,Soil(Harbor.Sea,0,Harbor.Sea+1.6f));
            var wash = beds.Read(beds.Dune,Soil(Harbor.Sea,0,Harbor.Sea+.5f));
            Require(dune.Dune > .8f && wash.Dune == 0 && Kind(dune) == PlantKind.Thrift,
                    "A dune lost its flowers or rooted in the swash");
            var shore = Soil(Harbor.Sea,0,Harbor.Sea + 1.6f);
            bool Keeps(int i, byte species) => RegionalCover.TakesRoot(beds.Atlas,i,beds.Read(i,shore),species);
            Require(Keeps(beds.Sand,72) && !Keeps(beds.Sand,73) && Keeps(beds.Brine,73) && !Keeps(beds.Brine,72) &&
                    Keeps(beds.Cliff,71) && !Keeps(beds.Cliff,72) && Kind(beds.Read(beds.Forest,dry)) == Kind(warm),
                    "Changing only soil moisture did not exchange beach fig for glasswort, or altered a remote bed");
            var immersed = beds.Read(beds.Brine,Soil(shore.Y + .16f,0,shore.Y));
            Require(!RegionalCover.TakesRoot(beds.Atlas,beds.Brine,immersed,73) &&
                    CoverScatter.Brackish(default, pool, PlantKind.Bracken) &&
                    !CoverScatter.Brackish(default,pool,PlantKind.Reed),
                    "A terrestrial runner dipped below the channel or glasswort passed its rooting depth");
            var shale = beds.Read(beds.Shingle,dry);
            var loam = beds.Read(beds.Dry,dry);
            // Evaluate the same patch at the same grade on three soils.
            // Remove soil from dry loam. Then change only the water supply
            // to the deep soil. Neither change should move the woodland.
            var damp = beds.Read(beds.Moist,dry);
            float bare = 0, lean = 0, lush = 0;
            for (int i = 0; i < 64; ++i)
            {
                var p = new Point(1.75f*i,-.5f*i);
                var m = new LandMottle(p);
                float Turf(in CoverSpot at) => m.Turf(at,.04f,at.Bed.Rock(387,p,.04f));
                bare += Turf(shale);
                lean += Turf(loam);
                lush += Turf(damp);
            }
            Require(bare < 4 && lean > bare + 16 && lush > lean + 8 &&
                    shale.Moisture == loam.Moisture && damp.Bed.SoilCm == loam.Bed.SoilCm &&
                    damp.Bed.Wind == loam.Bed.Wind && Kind(beds.Read(beds.Forest,dry)) == Kind(warm),
                    "Sod did not break over the stone and close over watered loam");
            var blocked = shale;
            blocked.Room = .5f;
            var farm = shale;
            farm.Grain = .08f;
            var cart = shale;
            cart.Lane = 2;
            var wet = shale;
            wet.Depth = .01f;
            Require(RegionalCover.Ravel(shale) && !RegionalCover.Ravel(loam) &&
                    !RegionalCover.Ravel(blocked) && !RegionalCover.Ravel(farm) &&
                    !RegionalCover.Ravel(cart) && !RegionalCover.Ravel(wet),
                    "Loose fragments left a bare ledge for sheltered or occupied ground");
            var verge = loam;
            verge.Lane = 3.5f;
            Require(Kind(verge) == PlantKind.Dandelion && Kind(loam) != PlantKind.Dandelion,
                    "The verge spread all the way across the meadow");
            Require(RegionalCover.Gravel(shale,.43f) > 4*RegionalCover.Gravel(loam,.43f) &&
                    shale.Tall < loam.Tall && Kind(beds.Read(beds.Forest,dry)) == Kind(warm),
                    "Thin soil concealed its stone or changed an independent forest");
        }
    }
}
