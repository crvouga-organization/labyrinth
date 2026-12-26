using System;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    internal static class Landfall
    {
        // Complete score in the same hundredths as Coast. The sounding owns
        // hull depth, fetch, river head and country. Compare usable resources
        // only on bearings that passed those physical tests.
        internal static int Score(Offer site, LayerMap<LandCell> land, LayerMap<PlantCell> regrowth,
                                  AnimalMap wildlife, LayerMap<RuinCell> ruins)
        {
            float timber = 0, game = 0, soil = 0, water = 0, access = 0, fish = 0;
            for (int x = -48; x <= 48; x += 8)
            for (int z = -48; z <= 96; z += 8)
            {
                var p = site.Frame.ToGeographic(site.Landing + new Point(x, z));
                int i = SurveyGrid.Index(p);
                if (i < 0) continue;
                var s = land[i];
                var a = wildlife.Map[i];
                if (z < 0) { fish += TownSurvey.Fish(s, a); continue; }
                if (TownSurvey.Fresh(s)) water = MathF.Max(water, 1 - MathF.Sqrt(x*x + z*z) / 120);
                var r = ruins[i];
                if (s.Depth > 0 || s.Height < Harbor.Deck || s.Slope > 0.45f ||
                    r.WallCm > 0 || r.FloodCm > 0) continue;
                var g = regrowth[i];
                float usable = (1 - TownSurvey.Danger(s, a, r)) * (1 - s.Slope) *
                               (1 + (r.Road - r.Debris) / 510f);
                access += usable;
                timber += usable * TownSurvey.Timber(g);
                game += usable * TownSurvey.Game(a);
                soil += usable * TownSurvey.Crop(s, g);
            }
            return site.Score + Round(100 * (water * 7 + access * 0.06f + fish * 0.18f +
                MathF.Min(5, timber * 0.25f) + MathF.Min(4, game * 0.24f) + soil * 0.18f));
        }

        internal static LayerMap<TownCell> Occupy(Plan plan, LayerMap<LandCell> land,
            LayerMap<PlantCell> regrowth, AnimalMap wildlife, LayerMap<AncientCell> ancients,
            LayerMap<RuinCell> ruins, CancellationToken token, Travel.Workspace scratch = null)
        {
            token.ThrowIfCancellationRequested();
            var town = new TownSurvey(plan, land, regrowth, wildlife, ancients, ruins) { Routes = scratch };
            Settlement.Found(town, token);
            Settlement.SeatBuildings(plan);
            Settlement.FitApproaches(town);
            plan.Drive = Millrace.Fit(plan);
            Settlement.CheckShaft(plan);
            Holding.Graze(plan, town);
            Travel.Connect(plan, token, town);
            Woodland.Plant(town, token);
            return town.Finish(token);
        }
    }
}
