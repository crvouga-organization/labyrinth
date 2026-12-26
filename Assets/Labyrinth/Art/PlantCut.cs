using System;
using System.Collections.Generic;
using System.IO;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Art
{
    public enum PlantTier : byte { Tree, Shrub, Herb, Climber, Litter }

    // One measured tree or one group of shoots sharing a resource. The
    // site is geographic. Sample and tier identify the original cohort
    // even when a vine attaches to the neighbouring face of a stone.
    public readonly struct PlantObservation
    {
        public readonly SiteRecord Site;
        public readonly PlantTier Tier;
        public readonly Rooting Support;
        public readonly int Sample, Donor, Stem;
        public readonly byte Cover, Light, Moisture;

        internal PlantObservation(SiteRecord site, PlantTier tier, Rooting support, int sample, int donor,
                                  int stem, byte cover, byte light, byte moisture)
        {
            Site = site; Tier = tier; Support = support;
            Sample = sample; Donor = donor; Stem = stem;
            Cover = cover; Light = light; Moisture = moisture;
        }
    }

    // Index a stand once. Cutting an adjacent tile only reads the same
    // maps. Camera position, tile loading order and seed play no part here.
    public sealed class PlantCut
    {
        readonly IslandAtlas atlas;
        readonly IIsland fitted;
        readonly LayerMap<PlantCell> growth;
        readonly bool occupied, renewed;
        readonly int[] stems = new int[SurveyGrid.Count], vines = new int[SurveyGrid.Count];

        public PlantCut(ILayeredIsland island, Epoch epoch = Epoch.Town)
        {
            atlas = island?.Atlas ?? throw new ArgumentException("Missing plant atlas.",nameof(island));
            occupied = epoch == Epoch.Town;
            renewed = occupied || epoch == Epoch.Ruins;
            if (!renewed && epoch != Epoch.Plants)
                throw new ArgumentException("Use plants, ruins or town.",nameof(epoch));
            growth = renewed ? atlas.Regrowth : atlas.Plants;
            // The installed chart owns the trunk inventory. Grading,
            // dwellings and routes can remove stems after the last regrowth.
            Dictionary<int,Stem> boles = null;
            if (occupied && island is IIsland mounted)
            {
                fitted = mounted;
                boles = new Dictionary<int,Stem>();
                foreach (var tree in mounted.Trees)
                    boles.Add(SurveyGrid.Index(island.Frame.ToGeographic(tree.At)),tree);
            }
            for (int i = 0; i < growth.Sites.Count; i++)
            {
                var tree = growth.Sites[i];
                if (tree.Kind == Feature.Vine)
                {
                    if (tree.Cell < 0 || vines[tree.Cell] != 0)
                        throw new InvalidDataException("Unmatched climbing site.");
                    vines[tree.Cell] = i+1;
                    continue;
                }
                if (tree.Kind != Feature.Tree) continue;
                int cell = tree.Cell;
                if (cell < 0 || tree.Subtype == 0 || growth[cell].Tree != tree.Subtype || stems[cell] != 0 ||
                    tree.Subtype > FieldGuide.PlantCount || tree.Height <= 0 || tree.Radius <= 0)
                    throw new InvalidDataException("Unmatched tree in plant survey.");
                if (boles != null)
                {
                    if (!boles.TryGetValue(cell,out var bole)) continue;
                    if (bole.Height != tree.Height || island.Frame.ToWorld(tree.At).Distance(bole.At) > .001f)
                        throw new InvalidDataException("Installed stem differs from plant survey.");
                    boles.Remove(cell);
                }
                stems[cell] = i+1;
            }
            if (boles != null && boles.Count != 0)
                throw new InvalidDataException("Installed stem has no plant survey.");
        }

        public static IReadOnlyList<PlantObservation> Resolve(ILayeredIsland island, int chunk,
                                                              Epoch epoch = Epoch.Town) =>
            new PlantCut(island,epoch).Resolve(chunk);

        public IReadOnlyList<PlantObservation> Resolve(int chunk)
        {
            var output = new List<PlantObservation>();
            Read(chunk,output);
            return output.AsReadOnly();
        }

        internal static bool AtWater(GrowthForm form) =>
            form == GrowthForm.Lily || form == GrowthForm.Aquatic ||
            form == GrowthForm.Reed || form == GrowthForm.Sedge;

        internal SiteRecord Stem(int index) => growth.Sites[index-1];

        internal bool TryTree(int cell, out SiteRecord tree)
        {
            int stem = stems[cell];
            tree = stem == 0 ? default : Stem(stem);
            return stem != 0;
        }

        public void Read(int chunk, List<PlantObservation> output,
                           Func<PlantObservation,PlantObservation?> attach = null, bool stemsOnly = false)
        {
            if ((uint)chunk >= SurveyGrid.Chunks*SurveyGrid.Chunks)
                throw new ArgumentOutOfRangeException(nameof(chunk));
            Point origin = SurveyGrid.Corner(chunk);
            const int edge = SurveyGrid.Chunk/SurveyGrid.Step;
            int x = ((int)origin.X+SurveyGrid.Span)/SurveyGrid.Step;
            int z = ((int)origin.Z+SurveyGrid.Span)/SurveyGrid.Step;
            // All roots stay within half a sample of their node. Read one
            // halo and assign the actual point once, including the west
            // and south boundaries and excluding the other two.
            for (int j = Math.Max(0,z-1); j <= z+edge; j++)
            for (int i = Math.Max(0,x-1); i <= x+edge; i++)
            {
                int cell = j*SurveyGrid.Side+i;
                int stem = stems[cell];
                if (stemsOnly && stem == 0) continue;
                var p = growth[cell];
                var land = atlas.Land[cell];
                if (stem != 0)
                {
                    SiteRecord tree = Stem(stem);
                    if (SurveyGrid.Owner(tree.At) == chunk)
                        output.Add(new PlantObservation(tree,PlantTier.Tree,Substrate(tree.Subtype,land),cell,
                            p.Source,stem,p.Canopy,land.Sun,land.Moisture));
                }
                if (stemsOnly || (p.Shrub | p.Herb | p.Climber | p.Litter) == 0) continue;
                var ruin = renewed && atlas.Ruins != null ? atlas.Ruins[cell] : default;
                var town = occupied && atlas.Town != null ? atlas.Town[cell] : default;
                byte cover = PlantSupport.Remaining(p.Cover,town);
                if (cover > 0)
                {
                    if (p.Shrub > 0) Shoot(p.Shrub,PlantTier.Shrub,cover);
                    if (p.Herb > 0) Shoot(p.Herb,PlantTier.Herb,cover);
                    if (p.Climber > 0) Shoot(p.Climber,PlantTier.Climber,cover);
                }
                byte litter = PlantSupport.Remaining(p.Litter,town);
                if (litter > 0)
                {
                    byte leaves = p.Tree != 0 ? p.Tree : p.Shrub != 0 ? p.Shrub : p.Herb;
                    if (leaves == 0 && (uint)p.Source < SurveyGrid.Count) leaves = growth[p.Source].Tree;
                    if (leaves != 0) Shoot(leaves,PlantTier.Litter,litter);
                }

                void Shoot(byte id, PlantTier tier, byte amount)
                {
                    bool fallen = tier == PlantTier.Litter;
                    var type = FieldGuide.Plant(id);
                    var form = type.Form;
                    Rooting support = fallen ? Rooting.Litter : Substrate(id,land);
                    int parent = 0;
                    bool wall = (type.Support & Rooting.Masonry) != 0 &&
                        (ruin.WallCm > 0 || ruin.Debris > 0);
                    if (!fallen && stem != 0 && (type.Support & Rooting.Tree) != 0)
                    {
                        parent = stem;
                        support = Rooting.Tree;
                    }
                    else if (!fallen && wall) support = Rooting.Masonry;
                    else if (!fallen && (form == GrowthForm.Vine || type.Support == Rooting.Tree)) return;
                    if (!fallen && form == GrowthForm.Lily)
                    {
                        float depth = Max(land.Depth,ruin.FloodCm*.01f);
                        if (land.Vx != 0 || land.Vz != 0 || (land.Form & (Landform.Channel | Landform.Sea)) != 0 ||
                            (land.Form & (Landform.Lake | Landform.Pond | Landform.Marsh)) == 0 && ruin.FloodCm == 0 ||
                            !type.Depth.Allows(depth) || depth <= 0 || land.Salt > 7) return;
                        support = Rooting.StillWater;
                    }
                    byte moisture = renewed ? Math.Max(ruin.Damp,land.Moisture) : land.Moisture;
                    if (!fallen && form == GrowthForm.Moss && (moisture < 128 || p.Light > 127)) return;
                    void Emit(SiteRecord record)
                    {
                        var patch = new PlantObservation(record,tier,support,cell,p.Source,parent,amount,p.Light,moisture);
                        if (attach != null && (support == Rooting.Masonry || support == Rooting.Rock ||
                                               tier == PlantTier.Shrub || tier == PlantTier.Herb &&
                                               (AtWater(form) || form is GrowthForm.Grass or GrowthForm.TallGrass or
                                                GrowthForm.Fern or GrowthForm.Succulent)))
                        {
                            var adjusted = attach(patch);
                            if (!adjusted.HasValue) return;
                            patch = adjusted.Value;
                        }
                        if (SurveyGrid.Owner(patch.Site.At) == chunk) output.Add(patch);
                    }
                    if (!fallen && form == GrowthForm.Vine && vines[cell] != 0)
                    {
                        Emit(Stem(vines[cell]));
                        return;
                    }
                    if (tier == PlantTier.Herb && (form == GrowthForm.Flower || form == GrowthForm.Herb) &&
                        PlantSupport.Flower(atlas,cell,out var flower,occupied ? Epoch.Town : renewed ? Epoch.Ruins : Epoch.Plants))
                    {
                        if (fitted != null && !PlantSupport.SeatFlower(fitted,stem == 0 ? default : Stem(stem),
                                                                     ref flower)) return;
                        Emit(flower);
                        return;
                    }
                    Point center = SurveyGrid.At(cell);
                    Point pull = Resource(cell,type,fallen);
                    Point direction = pull.Squared > .0001f ? pull.Unit : land.Current.Unit;
                    if (direction.Squared < .01f && (uint)p.Source < SurveyGrid.Count)
                        direction = (center-SurveyGrid.At(p.Source)).Unit;
                    Point at = parent != 0 ? Stem(parent).At :
                        center+pull*(1.4f/Max(1,pull.Length));
                    float vigour = .51f+.29f*(amount/255f)+.20f*(moisture/255f);
                    float radius = fallen ? .21f+.63f*(amount/255f) : type.Spread*vigour;
                    var site = new SiteRecord
                    {
                        Kind = fallen ? Feature.Litter : Category(form), Subtype = id, At = at,
                        Direction = direction, Y = land.Height, Height = fallen ? .02f : type.Height*vigour,
                        Radius = radius, Source = cell, Parent = parent,
                        From = renewed ? Epoch.Ruins : Epoch.Plants,
                        Why = parent != 0 || support == Rooting.Masonry ? Cause.Support :
                              fallen ? Cause.Deposition : p.Source == cell ? Cause.Competition : Cause.Dispersal
                    };
                    Emit(site);
                }
            }
        }

        // Estimate the bias of a small patch within its measured footprint.
        // Compare opposite neighbours. A high light demand favours clearings;
        // moisture-dependent shoots tend towards the water supply. Fallen
        // leaves collect downhill. Flat uniform ground produces zero bias.
        Point Resource(int cell, in PlantSpecies type, bool fallen)
        {
            float water = type.Moisture.Min+type.Moisture.Max-1;
            float light = type.Light.Min+type.Light.Max-1;
            float Score(int n)
            {
                var soil = atlas.Land[n];
                if (fallen) return -.32f*soil.Height;
                var other = growth[n];
                return (water*soil.Moisture+light*other.Light+.51f*other.Cover+.21f*soil.Fertility)/255f;
            }
            int col = cell%SurveyGrid.Side;
            return new Point(Score(col+1 < SurveyGrid.Side ? cell+1 : cell)-Score(col > 0 ? cell-1 : cell),
                Score(cell+SurveyGrid.Side < SurveyGrid.Count ? cell+SurveyGrid.Side : cell)-
                Score(cell >= SurveyGrid.Side ? cell-SurveyGrid.Side : cell));
        }

        static Rooting Substrate(byte id, in LandCell land)
        {
            var type = FieldGuide.Plant(id);
            var allowed = type.Support;
            bool Has(Rooting kind) => (allowed & kind) != 0;
            if (land.Depth > 0)
            {
                if (Has(Rooting.StillWater) && land.Current.Squared == 0) return Rooting.StillWater;
                if (Has(Rooting.Sea) && (land.Form & Landform.Sea) != 0) return Rooting.Sea;
                if (Has(Rooting.Stream) && land.Current.Squared > 0) return Rooting.Stream;
            }
            if (Has(Rooting.Marsh) && (land.Form & Landform.Marsh) != 0) return Rooting.Marsh;
            if (Has(Rooting.Bank) && (land.Flood > 0 || land.Depth > 0)) return Rooting.Bank;
            if (Has(Rooting.Sand) && (land.Form & Landform.Beach) != 0) return Rooting.Sand;
            if (Has(Rooting.Rock) && (!Has(Rooting.Soil) || land.SoilCm < 14)) return Rooting.Rock;
            if (Has(Rooting.Soil)) return Rooting.Soil;
            // A low bank without recent flooding may still adjoin a stream.
            if (Has(Rooting.Bank)) return Rooting.Bank;
            if (Has(Rooting.Sand)) return Rooting.Sand;
            return Has(Rooting.Marsh) ? Rooting.Marsh : allowed;
        }

        static Feature Category(GrowthForm form) => form switch
        {
            GrowthForm.Shrub => Feature.Thicket,
            GrowthForm.Flower => Feature.Flower,
            GrowthForm.Reed or GrowthForm.Sedge => Feature.Reed,
            GrowthForm.Moss => Feature.Moss,
            GrowthForm.Vine => Feature.Vine,
            GrowthForm.Lily => Feature.Lily,
            _ => Feature.Grass
        };
    }
}
