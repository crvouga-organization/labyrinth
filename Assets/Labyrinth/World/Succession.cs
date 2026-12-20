using System;
using System.Collections.Generic;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.Contracts.SurveyGrid;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    // A stand lives for one compilation. Rank adult niches before a species
    // can disperse into poorer ground. The next stratum sees the actual
    // surviving crowns, their shade, root demand and shed leaves.
    internal sealed partial class Succession
    {
        internal static LayerMap<PlantCell> Grow(ulong seed, LayerMap<LandCell> land,
            LayerMap<PlantCell> previous, LayerMap<RuinCell> ruins, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if ((previous == null) != (ruins == null)) throw new ArgumentException("Incomplete growth history");
            // The island seed has already acted through the land survey.
            return new Succession(land, previous, ruins, token).Run();
        }

        enum Layer { Tree, Shrub, Herb, Climber }

        [Flags]
        enum Mark : byte { Active = 1, Stone = 2, Fallen = 4, Cavern = 8 }

        readonly struct Patch
        {
            internal readonly int Cell;
            internal readonly PlantHabitat Bed;
            internal readonly RuinCell Ruin;
            internal Patch(int i, PlantHabitat bed, RuinCell ruin) { Cell = i; Bed = bed; Ruin = ruin; }
        }

        readonly LayerMap<LandCell> land;
        readonly LayerMap<PlantCell> previous;
        readonly LayerMap<RuinCell> ruins;
        readonly CancellationToken token;
        readonly PlantCell[] plants = new PlantCell[Count];
        readonly Mark[] marks = new Mark[Count];
        readonly List<Patch> patches;
        readonly int[] bole = new int[Count];
        readonly List<SiteRecord> trees = new List<SiteRecord> { default };
        readonly Dictionary<int, int> walls = new Dictionary<int, int>();

        Succession(LayerMap<LandCell> land, LayerMap<PlantCell> previous, LayerMap<RuinCell> ruins,
                   CancellationToken token)
        {
            this.land = land;
            this.previous = previous;
            this.ruins = ruins;
            this.token = token;
            patches = new List<Patch>(previous == null ? Count / 3 : 2048);
        }

        LayerMap<PlantCell> Run()
        {
            foreach (var site in land.Sites)
            {
                if (site.Kind == Feature.Cavern) Protect(site);
                if (site.Kind == Feature.Outcrop || site.Kind == Feature.Boulder) marks[site.Cell] |= Mark.Stone;
            }
            if (previous == null)
            {
                for (int i = 0; i < Count; i++)
                {
                    if ((i & 2047) == 0) token.ThrowIfCancellationRequested();
                    var l = land[i];
                    plants[i].Light = l.Sun;
                    plants[i].Source = -1;
                    if (l.Depth <= pool.Depth) Open(i);
                }
            }
            else
            {
                ((ICollection<PlantCell>)previous.Cells).CopyTo(plants, 0);
                Disturb();
                if (patches.Count == 0)
                {
                    var intact = new SiteRecord[previous.Sites.Count];
                    ((ICollection<SiteRecord>)previous.Sites).CopyTo(intact, 0);
                    return new LayerMap<PlantCell>(plants, intact);
                }
                Survivors();
            }

            var queue = new List<Contest>(patches.Count);
            Recruit(Layer.Tree, queue);
            Understory();
            Recruit(Layer.Shrub, queue);
            Recruit(Layer.Herb, queue);
            Recruit(Layer.Climber, queue);
            return Seal();
        }

        bool Wet(int i) => land[i].Depth > 0 || ruins != null && ruins[i].FloodCm > 0;

        PlantHabitat Conditions(int i, RuinCell ruin)
        {
            var l = land[i];
            bool bank = l.Depth == 0 && ruin.FloodCm == 0 &&
                        (Wet(i - 1) || Wet(i + 1) || Wet(i - Side) || Wet(i + Side));
            return new PlantHabitat(l, ruin, bank, (marks[i] & Mark.Stone) != 0);
        }

        // The border is a shared corner without the complete neighbourhood
        // needed to resolve the root triangle or the banks on all four sides.
        void Open(int i)
        {
            if ((uint)i >= Count || (marks[i] & Mark.Active) != 0 || i < Side || i >= Count - Side ||
                i % Side == 0 || i % Side == Side - 1) return;
            marks[i] |= Mark.Active;
            var ruin = ruins == null ? default : ruins[i];
            patches.Add(new Patch(i, Conditions(i, ruin), ruin));
        }

        void Disturb()
        {
            for (int n = 0; n < ruins.Sites.Count; n++)
            {
                var site = ruins.Sites[n];
                if (site.Kind == Feature.FallenTree)
                {
                    marks[site.Source] |= Mark.Fallen;
                    Open(site.Source);
                }
                if (site.Kind == Feature.Wall || site.Kind == Feature.Ruin)
                    walls[site.Cell] = n + 1;
            }
            for (int i = 0; i < Count; i++)
            {
                if ((i & 2047) == 0) token.ThrowIfCancellationRequested();
                var r = ruins[i];
                if (r.WallCm == 0 && r.FloodCm == 0 && r.Road == 0 && r.Debris == 0 &&
                    r.Roots == 0 && r.Shade == 0 && (r.Damp == 0 || r.Damp <= land[i].Moisture)) continue;
                Open(i);
                if (r.FloodCm == 0 || land[i].Depth > 0) continue;
                Open(i - 1); Open(i + 1); Open(i - Side); Open(i + Side);
            }
        }

        bool Rootable(int i, in RuinCell r) => (marks[i] & (Mark.Stone | Mark.Fallen | Mark.Cavern)) == 0 &&
            r.WallCm == 0 && r.Road < 96 && r.Debris < 128;

        void Survivors()
        {
            foreach (var tree in previous.Sites)
            {
                if (tree.Kind != Feature.Tree) continue;
                int i = tree.Cell;
                if ((marks[i] & Mark.Active) != 0)
                {
                    var r = ruins[i];
                    var bed = Conditions(i, r);
                    if (!Rootable(i, r) || !bed.Fits(pool.Flora[tree.Subtype], bed.Sun))
                    {
                        plants[i].Tree = 0;
                        plants[i].Source = -1;
                        Crown(tree, open: true);
                        continue;
                    }
                }
                bole[i] = trees.Count;
                trees.Add(tree);
            }
            // A mature survivor is its own seed bank after the parent falls.
            for (int j = 1; j < trees.Count; j++)
            {
                int i = trees[j].Cell;
                ref var p = ref plants[i];
                if (plants[p.Source].Tree != p.Tree) p.Source = i;
            }
        }

        void Understory()
        {
            foreach (var patch in patches)
            {
                int i = patch.Cell;
                ref var p = ref plants[i];
                p = new PlantCell { Tree = p.Tree, Source = p.Tree == 0 ? -1 : p.Source, Light = patch.Bed.Sun };
            }
            // Paint in geographic order even when a new tree filled a gap.
            // No shade, yield or donor outside the changed neighbourhood is
            // recomputed, except when its immediate parent has disappeared.
            for (int i = 0; i < Count; i++)
            {
                if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                ref var p = ref plants[i];
                if (previous != null && p.Source >= 0 && (marks[i] & Mark.Active) == 0 &&
                    p.Tree == 0 && Leading(p) != 0 && (marks[p.Source] & Mark.Active) != 0) p.Source = i;
                if (bole[i] != 0) Crown(trees[bole[i]], open: false);
            }
            foreach (var patch in patches)
            {
                int i = patch.Cell;
                ref var p = ref plants[i];
                p.Light = (byte)((p.Light * (255 - p.Canopy) + 127) / 255);
                p.Litter = (byte)(p.Canopy / 2);
                if (p.Tree == 0)
                {
                    if (p.Litter == 0) p.Source = -1;
                    continue;
                }
                var tree = trees[bole[i]];
                ref readonly var species = ref pool.Flora[p.Tree];
                Contribute(ref p, species, tree.Height, tree.Height / species.Height);
            }
        }

        static byte Yield(byte current, byte potential, float growth) =>
            (byte)Math.Min(255, current + Round(potential * growth));

        static void Contribute(ref PlantCell p, in PlantSpecies species, float height, float growth)
        {
            p.HeightCm = (ushort)Math.Max(p.HeightCm, Round(height * 100));
            p.Fruit = Yield(p.Fruit, species.Fruit, growth);
            p.Seeds = Yield(p.Seeds, species.Seeds, growth);
            p.Nectar = Yield(p.Nectar, species.Nectar, growth);
            p.Leaves = Yield(p.Leaves, species.Leaves, growth);
            p.Litter = Yield(p.Litter, species.Leaves, .22f * growth);
            float fill = growth * (species.Spread / (.4f + species.Spread));
            p.Cover = (byte)(p.Cover + Round((255 - p.Cover) * fill));
        }

        LayerMap<PlantCell> Seal()
        {
            var sites = new List<SiteRecord>(trees.Count * 2);
            for (int i = 0; i < Count; i++)
            {
                if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                if (bole[i] != 0) sites.Add(trees[bole[i]]);
                if (plants[i].Climber != 0) sites.Add(Vine(i));
            }
            return new LayerMap<PlantCell>(plants, sites.ToArray());
        }
    }
}
