using System;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static void CheckBankSections()
        {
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
            var landing = new Point(0, Harbor.PierLength * .5f);
            Array.Fill(terrain.Cells, new Earth { Bed = -850, Stage = -618 });
            terrain.Cells[ne].Stage = -561;
            for (int k = 0; k <= 29; k++)
            for (int j = -3; j <= 3; j++)
                Require(terrain.Sample(landing + new Point(j * .5f, -k * .5f)).Water < Harbor.Deck - .18f,
                        "Fixture no longer tests the space between samples");
            foreach (Point north in new[] { new Point(0, 1), new Point(.6f, .8f) })
            {
                var at = north * (Harbor.PierLength * .5f);
                terrain.Cells[ne].Stage = -561;
                Require(!Coast.PierClear(terrain, at, north), "Missed flood under a quay");
                terrain.Cells[ne].Stage = -563;
                Require(Coast.PierClear(terrain, at, north), "A lower stream lost its landing");
            }
        }

        static void CheckQuay(SurveyedIsland island)
        {
            // Independently sound the occupied rectangle, in the boat's frame.
            for (int i = 0; i <= 31; i++)
            for (int j = 0; j <= 145; j++)
            {
                Point p = island.Port.Landing + new Point((2 * i / 31f - 1) * Harbor.PierHalfWidth,
                                                         -j / 145f * Harbor.PierLength);
                Require(island.Sample(p).Water <= Harbor.Deck - .179f, "High water under occupied pier");
            }
        }

        static void CheckBankCopy(SurveyedIsland source, SurveyedIsland mounted)
        {
            Require(source.Land.ChannelBanks && mounted.Land.ChannelBanks, "Lost river bank recipe");
            Require(source.Atlas.JointedRock == mounted.Atlas.JointedRock &&
                    source.Atlas.BeddedRock == mounted.Atlas.BeddedRock, "Lost rock surface recipe");
            var first = source.Atlas.Land;
            var guest = mounted.Atlas.Land;
            for (int i = 0; i < Terrain.Length; i++)
                Require(first[i].CrossBank == guest[i].CrossBank, "Guest bank disagrees with the sounding");
        }
    }
}
