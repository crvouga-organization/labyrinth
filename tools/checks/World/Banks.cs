using System;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Checks.Program;
using static Labyrinth.World.Terrain;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        // A narrow cut drains a sloping basin past a one-centimetre
        // submerged bar. Only the receiving side has room to spread.
        static void CheckOutfall()
        {
            int sill = Index(default), sea = sill + 1;
            Terrain Run(int length, int head, byte resistance)
            {
                var t = new Terrain(0, 0, default, default);
                var map = new LandCell[Length];
                var g = t.Cells;
                Array.Fill(g, new Earth { Bed = (short)(Tide - 1) });
                for (int z = -12; z <= 12; z++)
                for (int x = -length; x <= 0; x++)
                {
                    bool divide = x == -length || Math.Abs(z) == 12 || x == 0 && z != 0;
                    g[sill + z * Size + x].Bed = (short)(Tide + (divide ? 500 : head + 9 * Math.Abs(z) - 5 * x));
                }
                g[sea].Resistance = resistance;
                var drainage = new Drainage(g);
                drainage.Route(CancellationToken.None);
                drainage.Inundate(map, 160);
                Require(map[sill].Downstream == sea && map[sea].Downstream < 0 &&
                        g[sea].Stage == Tide && g[sill].Stage == (g[sill].Running ? Tide + head : Tide),
                        "The head or outlet moved");
                return t;
            }

            var slow = Run(20, 12, 0);
            var fast = Run(20, 160, 0);
            var hard = Run(20, 160, 255);
            var trace = Run(5, 12, 0);
            Require(slow.Cells[sill].Running && !trace.Cells[sill].Running &&
                    slow.Cells[sill].Bed > slow.Cells[sea].Bed && slow.Cells[sill].Bed < Tide &&
                    fast.Cells[sea].Bed < hard.Cells[sea].Bed && hard.Cells[sea].Bed < Tide - 1 &&
                    fast.Cells[sea + 1].Bed < Tide - 1 && fast.Cells[sea + Size].Bed == Tide - 1 &&
                    fast.Cells[sea + 2].Bed == Tide - 1 && trace.Cells[sea].Bed == Tide - 1,
                    "Missing or detached scour at a river mouth");
            foreach (float z in new[] { -.25f, 0, .25f })
            for (int k = 0; k <= 16; k++)
                Require(slow.Sample(At(sill) + new Point(k * Step / 16f, z)).Depth > 0,
                        "Dry sill across the final flowing reach");
        }

        static void CheckBankSections()
        {
            CheckOutfall();
            var terrain = new Terrain(0, 0, default, default);
            var survey = new LandCell[Terrain.Length];
            int sw = Terrain.Index(new Point(-4, -4)), se = sw + 1, nw = sw + Terrain.Size, ne = nw + 1;
            var dry = new Earth { Bed = 70, Stage = -75, Catchment = 1 };
            var stream = new Earth { Bed = -64, Vx = 20, Catchment = 500 };
            var center = new Point(-2, -2);
            foreach (int turn in new[] { sw, ne })
            foreach (int source in new[] { se, nw })
            {
                int far = turn == sw ? ne : sw;
                int end = source == se ? nw : se;
                Array.Fill(terrain.Cells, dry);
                terrain.Cells[se] = terrain.Cells[nw] = terrain.Cells[turn] = stream;
                Array.Clear(survey, 0, survey.Length);
                survey[source].Downstream = turn;
                survey[turn].Downstream = survey[end].Downstream = -1;
                terrain.FitBanks(survey);
                Require(!survey[sw].CrossBank && terrain.Sample(center).Depth == 0,
                        "Unrelated reaches joined across a divide");
                survey[turn].Downstream = end;
                terrain.Cells[far].Catchment = 0;
                terrain.FitBanks(survey);
                Require(!survey[sw].CrossBank, "A dry tidal outlet was closed");
                terrain.Cells[far] = dry;
                terrain.FitBanks(survey);
                Require(survey[sw].CrossBank, "Successive stream edges lost their common channel");
                foreach (int i in new[] { sw, nw, se, ne, ne + 2 })
                {
                    var s = terrain.Sample(Terrain.At(i));
                    Require(Math.Abs(s.Y - terrain.Cells[i].Height) < .00001f &&
                            Math.Abs(s.Water - terrain.Cells[i].Stage * .01f) < .00001f,
                            "Channel fit moved a sounding");
                }
                foreach (int i in new[] { source, end, turn })
                for (int k = 0; k <= 20; k++)
                {
                    var p = Terrain.At(i) + (Terrain.At(i == end ? source : i == turn ? end : turn) - Terrain.At(i)) * (k / 20f);
                    Require(terrain.Sample(p).Depth > .63f, "Channel lost continuity along a measured edge");
                }
            }

            // A local crest halfway between sounding stations just reaches the
            // timber. Neither the landing nor any half-metre sample detects it.
            var landing = new Point(0, Harbor.IssuedLength * .5f);
            Array.Fill(terrain.Cells, new Earth { Bed = -850, Stage = -618 });
            terrain.Cells[ne].Stage = -561;
            for (int k = 0; k <= 29; k++)
            for (int j = -3; j <= 3; j++)
                Require(terrain.Sample(landing + new Point(j * .5f, -k * .5f)).Water < Harbor.Deck - .18f,
                        "Fixture no longer tests the space between samples");
            foreach (Point north in new[] { new Point(0, 1), new Point(.6f, .8f) })
            {
                var at = north * (Harbor.IssuedLength * .5f);
                terrain.Cells[ne].Stage = -561;
                Require(!Coast.PierClear(terrain, at, north), "Missed flood under a quay");
                terrain.Cells[ne].Stage = -563;
                Require(Coast.PierClear(terrain, at, north), "A lower stream lost its landing");
            }
        }

        static void CheckQuay(SurveyedIsland island)
        {
            // A sandbar at the head of the shortest wharf should
            // require extra spans. Neither the course nor the walk to
            // the rail from the cradle should change.
            var water = new Terrain(0, 1, default, default);
            Array.Fill(water.Cells, new Earth { Bed = -1060, Stage = -618 });
            Point axis = new Point(0, 1);
            var shortPier = new Harbor(default, Coast.Berth(water, default, axis));
            water.Cells[Index(new Point(0, -24))].Bed = -570;
            var longPier = new Harbor(default, Coast.Berth(water, default, axis));
            Require(shortPier.Bays == Harbor.WorkingBays && longPier.Bays > shortPier.Bays &&
                    (longPier.Cradle - longPier.Ship).Distance(shortPier.Cradle - shortPier.Ship) < .0001f &&
                    longPier.Landing.Equals(shortPier.Landing) &&
                    MathF.Abs(longPier.Berth.Distance(longPier.Boat(0)) - Harbor.LaunchRun) < .0001f,
                    "Shoal did not move the berth independently of the landing and boat run");
            // A rock on the downwind side clears the original centre-line
            // launch but fouls the boat as it passes the port bow. Move only
            // that rock to starboard and the entire same berth should pass.
            var side = new Harbor(default, shortPier.Bays, davits: true);
            water.Cells[Index(new Point(0, -24))].Bed = -1060;
            int port = Index(new Point(-4, -52)), starboard = Index(new Point(4, -52));
            water.Cells[port].Bed = -697;
            Require(Coast.Sound(water, default, axis, .5f, shortPier) &&
                    !Coast.Sound(water, default, axis, .5f, side), "Port shoal missed the side launch");
            water.Cells[port].Bed = -1060;
            water.Cells[starboard].Bed = -697;
            Require(Coast.Sound(water, default, axis, .5f, side) && side.Ship.Equals(shortPier.Ship) &&
                    side.Cradle.Equals(shortPier.Cradle), "Unrelated shoal moved the ship or its cradle");
            var wharf = island.Port.Harbor;
            int n = (int)MathF.Ceiling(wharf.PierLength * 10);
            Require(wharf.Bays >= Harbor.WorkingBays && wharf.Bays <= Harbor.MaxBays &&
                    MathF.Abs(wharf.Berth.Distance(wharf.Toe) - wharf.LaunchHalfLength) < .001f &&
                    wharf.OnPier(wharf.Toe), "Broken link from the launch to the pier");
            // The survey used strips on the north-up chart. Ride each pose
            // instead, including the turn and both ends, on occupied ground.
            if (wharf.Davits)
            for (int tick = Tender.Lower; tick <= wharf.Crossing; tick++)
            {
                var pose = wharf.Passage(tick);
                for (int end = -3; end <= 3; end++)
                for (int edge = -1; edge <= 1; edge++)
                {
                    float dz = end * Tender.HalfLength / 3;
                    Point q = pose.World(new Point(edge * Tender.Beam(dz), dz));
                    var s = island.Sample(q);
                    Require(s.Y <= pose.Sole - Tender.Depth - .55f && MathF.Abs(s.Water - Harbor.Sea) < .01f,
                            "Tender grounding or entering a river on the way to the pier");
                }
            }
            // Independently sound the occupied rectangle, in the boat's frame.
            for (int i = 0; i <= 31; i++)
            for (int j = 0; j <= n; j++)
            {
                Point p = island.Port.Landing + new Point((2 * i / 31f - 1) * Harbor.PierHalfWidth,
                                                         -j / (float)n * wharf.PierLength);
                Require(island.Sample(p).Water <= Harbor.Deck - .179f, "High water under occupied pier");
            }
        }

        static void CheckBankCopy(SurveyedIsland source, SurveyedIsland mounted)
        {
            Require(source.Land.ChannelBanks && mounted.Land.ChannelBanks, "Lost river bank recipe");
            Require(source.Atlas.JointedRock == mounted.Atlas.JointedRock &&
                    source.Atlas.BeddedRock == mounted.Atlas.BeddedRock, "Lost rock surface recipe");
            Require(source.Atlas.RegionalFlora == mounted.Atlas.RegionalFlora &&
                    source.Atlas.StandHistory == mounted.Atlas.StandHistory &&
                    source.Port.Harbor.Bays == mounted.Port.Harbor.Bays &&
                    source.Port.Harbor.Davits == mounted.Port.Harbor.Davits &&
                    source.Port.Harbor.Wharf.FishSide == mounted.Port.Harbor.Wharf.FishSide &&
                    source.Port.Harbor.Wharf.Store == mounted.Port.Harbor.Wharf.Store &&
                    source.Port.Harbor.Ship.Equals(mounted.Port.Harbor.Ship), "Lost settlement survey");
            var first = source.Atlas.Land;
            var guest = mounted.Atlas.Land;
            for (int i = 0; i < Terrain.Length; i++)
                Require(first[i].CrossBank == guest[i].CrossBank, "Guest bank disagrees with the sounding");
        }
    }
}
