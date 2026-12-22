using System;

namespace Labyrinth.Contracts
{
    public sealed partial class Woods
    {
        // Give a stem that is far from its climate to a kind that belongs
        // there. It keeps its root and the girth of its bole, so whoever
        // walked past the old tree walks past the new one, and a saved run
        // finds every way as open as it left it. Only the tree on top of the
        // bole is another. Under frost no broad leaf is left.
        static Trunk[] AtHome(IIsland island, Trunk[] trunks, bool frost)
        {
            var atlas = (island as ILayeredIsland)?.Atlas;
            if (atlas?.Regrowth == null || atlas.Land == null) return trunks;
            var map = new Open(island.Frame);
            ulong key = Rules.Stream(island.Seed, 0x574f4f4453UL);
            int sea = (int)Math.Round((double)Harbor.Sea * 100);
            var all = new Trunk[trunks.Length];
            for (int i = 0; i < all.Length; i++)
            {
                all[i] = trunks[i];
                var t = trunks[i];
                var (x, z) = map.Cm(t.At);
                if (t.Kind == Timber.Snag || (uint)x >= Span * 200 || (uint)z >= Span * 200) continue;
                int cell = Cell(x, z), warm = atlas.Land[cell].Temperature10;
                var old = Habits[t.Species];
                if (frost ? old.Needles : Abroad(old, warm) <= Hardy) continue;
                int id = Settler(atlas, cell, x, z, t, key, sea, frost);
                if (id == 0) continue;
                var habit = Habits[id];
                int height = (int)Math.Round((double)t.Height * 100);
                // What wind and flocks have pressed to a shrub gets no lower.
                if (!t.Young) height = Math.Min(habit.Most * 11 / 10, Math.Max(Tall(t, habit), Math.Min(height, 100)));
                all[i] = new Trunk(t.At, height * .01f, t.Radius, height * (habit.Crown + (t.Young ? 4 : 0)) * 1e-4f, habit.Kind, (byte)id,
                    t.Turn, t.Draw, t.Closed, t.Young, t.Surveyed);
            }
            return all;
        }

        // How far outside the climate of its kind, in tenths of a degree.
        static int Abroad(in Habit h, int warm) => Math.Max(0, Math.Max(h.Cool * 10 - warm, warm - h.Warm * 10));

        // The height at which a tree of this habit has such a bole, in cm.
        static int Tall(in Trunk t, in Habit h) => (int)Math.Round((double)t.Radius * 1e5) / h.Bole;

        // Whoever lives best on this soil and has such a bole at some age.
        static int Settler(IslandAtlas atlas, int cell, int x, int z, in Trunk t, ulong key, int sea, bool frost)
        {
            var land = atlas.Land[cell];
            var plant = atlas.Regrowth[cell];
            int donor = plant.Source >= 0 && plant.Source < SurveyGrid.Count ? atlas.Regrowth[plant.Source].Tree : 0;
            if (frost) land.Temperature10 = Math.Max((short)0, Math.Min(land.Temperature10, (short)Frost));
            int best = int.MaxValue, id = 0;
            for (int s = 1; s <= Inland; s++)
            {
                var habit = Habits[s];
                int abroad = Abroad(habit, land.Temperature10);
                if (abroad > Hardy || frost && !habit.Needles || t.Young && habit.Kind == Timber.Palm) continue;
                int cost = Niches[s].Hardship(land, land.BedCm - sea) + abroad;
                if (!t.Young)
                {
                    int tall = Tall(t, habit);
                    cost += (Math.Max(0, tall - habit.Most) + Math.Max(0, habit.Least / 2 - tall)) * 150 / habit.Most;
                }
                // Kinds gather in stands, around the seed trees of the survey.
                cost += Lie(key + (ulong)s, x, z, 6100) / 3 - (donor == s ? 34 : 0);
                if (cost >= best) continue;
                best = cost; id = s;
            }
            return id;
        }
    }
}
