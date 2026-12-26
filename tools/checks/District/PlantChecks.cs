using System;
using System.Collections.Generic;
using System.Linq;
using V = System.Numerics.Vector3;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        // Two standing trees from the curved yard, one still pool, a
        // sheltered wall, a sparse meadow and three ownership boundaries.
        sealed class Nursery : Yard, IIsland, ILayeredIsland
        {
            public IslandAtlas Atlas { get; }
            public readonly int Grove, Pool, Meadow, Joint, Verge;
            readonly IReadOnlyList<Stem> mounted;
            IReadOnlyList<Stem> IIsland.Trees => mounted;
            readonly bool wet, buried, lip;
            readonly Works installed;
            Works IIsland.Works => installed;
            public readonly int Hollow = SurveyGrid.Index(new Point(264,196));
            Surface IIsland.Sample(Point p)
            {
                // A low flower is rooted on the floor of a hollow. The
                // sparse distant terrain can bridge this shallow dip.
                float gap = p.Distance(Frame.ToWorld(SurveyGrid.At(Hollow)));
                if (gap < 42)
                    return new Surface(MathF.Min(.72f,gap*gap*.51f),Harbor.Sea,.46f,.7f,.04f,.35f,0,default);
                if (buried && p.Distance(Frame.ToWorld(SurveyGrid.At(Meadow))) < 1)
                    return new Surface(.74f,Harbor.Sea,.21f,.35f,.04f,.18f,0,default);
                var at = Frame.ToWorld(SurveyGrid.At(Pool));
                if (!wet || p.Distance(at) > 3.2f || lip && (p-at).Dot(Frame.North.Right) < .36f) return Sample(p);
                return new Surface(0,.56f,.99f,.69f,.8f,.4f,0,default);
            }

            public Nursery(bool flow = false, bool stone = true, bool paved = false, bool wet = false,
                           bool buried = false, bool visits = false, bool shortcut = false, bool lip = false,
                           bool rooted = false, bool jointedRock = true)
                : base(walls:stone ? null : Array.Empty<Block>())
            {
                this.wet = wet;
                this.lip = lip;
                this.buried = buried;
                var soil = new LandCell[SurveyGrid.Count];
                var growth = new PlantCell[SurveyGrid.Count];
                var wreck = new RuinCell[SurveyGrid.Count];
                var occupation = new TownCell[SurveyGrid.Count];
                var sites = new List<SiteRecord>();
                foreach (var stem in Trees)
                {
                    Point root = Frame.ToGeographic(stem.At);
                    int cell = SurveyGrid.Index(root);
                    growth[cell] = new PlantCell
                    {
                        Tree = 2, Cover = 175, Litter = 144, Canopy = 192, Light = 84, Source = cell
                    };
                    soil[cell].Moisture = 169;
                    sites.Add(new SiteRecord
                    {
                        At = root, Y = Sample(stem.At).Y, Radius = 2.5f, Height = stem.Height,
                        Kind = Feature.Tree, Subtype = 2, Why = Cause.Competition,
                        Direction = new Point(.6f,.8f), Source = cell, From = Epoch.Plants
                    });
                }
                Grove = sites[0].Cell;
                growth[Grove].Climber = 59;
                Meadow = SurveyGrid.Index(new Point(0,36));
                installed = Works;
                if (shortcut)
                {
                    var gate = new Portal(Frame.ToWorld(SurveyGrid.At(Meadow)),new Point(0,1),0);
                    installed = new Works(Works.Entrance,default,gate,default,default,default,default,
                                          default,default,default,default,default,default);
                }
                growth[Meadow] = new PlantCell { Herb = 26, Cover = 201, Nectar = 130, Light = 196, Source = Meadow-1 };
                soil[Meadow].Moisture = 103;
                mounted = Trees;
                if (rooted)
                {
                    // An otherwise identical daisy trying to emerge
                    // through a living bole at the chunk boundary.
                    var at = SurveyGrid.At(Meadow);
                    var stem = new Stem(Frame.ToWorld(at),7,47);
                    mounted = Trees.Append(stem).ToArray();
                    growth[Meadow].Tree = 2;
                    sites.Add(new SiteRecord
                    {
                        Kind = Feature.Tree, Subtype = 2, At = at, Source = Meadow, Height = stem.Height,
                        Radius = 2, Y = Sample(stem.At).Y, Direction = new Point(.6f,.8f)
                    });
                }
                if (paved) occupation[Meadow].Clearing = 255;
                Verge = SurveyGrid.Index(new Point(0,24));
                growth[Verge] = new PlantCell { Herb = 34, Cover = 193, Source = Verge };
                growth[Verge-1].Light = 255;
                // Force a westward growth bias at a boundary, where a
                // tile-local gradient would face exactly north instead.
                soil[Verge-1].Fertility = 255;
                Pool = SurveyGrid.Index(new Point(-8,36));
                growth[Pool] = new PlantCell { Herb = 62, Cover = 182, Light = 199, Source = Pool };
                soil[Pool] = new LandCell
                {
                    WaterCm = 56, Form = Landform.Pond, Vx = (sbyte)(flow ? 1 : 0), Moisture = 252
                };
                var front = new Point(8,51.35f);
                Joint = SurveyGrid.Index(Frame.ToGeographic(front));
                growth[Joint] = new PlantCell { Herb = 54, Climber = 58, Cover = 191, Light = 68, Source = Joint };
                soil[Joint].Moisture = 156;
                var courses = new AncientCell[SurveyGrid.Count];
                var foundation = new SiteRecord[Walls.Count];
                var remnant = new SiteRecord[Walls.Count];
                // The opening splits this wall into two east-west runs.
                // Both banks keep the chart order and its one-based links.
                for (int i = 0; i < Walls.Count; i++)
                {
                    var wall = Walls[i];
                    Point center = Frame.ToGeographic(wall.Center);
                    int cell = SurveyGrid.Index(center);
                    float bed = Sample(wall.Center).Y;
                    float rise = wall.Top-bed;
                    soil[cell].Rock = Lithology.Limestone;
                    var block = new SiteRecord
                    {
                        Kind = Feature.Wall, At = center, Source = cell, Y = bed, Height = rise+.37f,
                        Direction = new Point(Frame.North.Z,Frame.North.X), Radius = wall.Half.X,
                        Subtype = (byte)soil[cell].Rock, From = Epoch.Land, Why = Cause.Foundation
                    };
                    foundation[i] = block;
                    block.Kind = Feature.Ruin;
                    block.From = Epoch.Ancients;
                    block.Why = Cause.Weather;
                    block.Height = rise;
                    block.Parent = i+1;
                    block.Year = 3200;
                    remnant[i] = block;
                    void Record(Point contact)
                    {
                        int here = SurveyGrid.Index(Frame.ToGeographic(contact));
                        ushort height = (ushort)MathF.Round(100*(wall.Top-Sample(contact).Y));
                        courses[here] = new AncientCell { WallCm = (ushort)(height+37), Bond = 205 };
                        wreck[here] = new RuinCell { WallCm = height, Shade = 179, Fracture = 22, Damp = 156 };
                    }
                    for (int metre = -6; metre <= 6; metre += 2)
                        Record(wall.Center+new Point(metre,0));
                    if (wall.Center.X != front.X) continue;
                    Record(front);
                    sites.Add(new SiteRecord
                    {
                        Kind = Feature.Vine, At = Frame.ToGeographic(front), Y = bed, Height = 3,
                        Direction = block.Direction, From = Epoch.Ruins, Source = Joint, Parent = i+1,
                        Radius = .58f, Why = Cause.Support, Subtype = growth[Joint].Climber
                    });
                }
                foreach (int i in new[] { 0, SurveyGrid.Count-1 })
                    growth[i] = new PlantCell { Herb = 26, Cover = 230, Nectar = 132, Source = i };
                growth[Hollow] = new PlantCell { Herb = 26, Cover = 196, Nectar = 85, Source = Hollow-1 };
                AnimalMap visitors = null;
                if (visits)
                {
                    int id = Enumerable.Range(1,FieldGuide.AnimalCount)
                        .First(i => FieldGuide.Animal(i).Activity == Behaviour.Pollinate);
                    var colony = new Colony { Species = (byte)id, Population = 4, Cell = Hollow-1,
                        Root = SurveyGrid.At(Hollow-1), Food = Hollow, Water = -1, Home = Refuge.Hive };
                    visitors = new AnimalMap(new LayerMap<AnimalCell>(new AnimalCell[SurveyGrid.Count]),
                                             new[] { colony });
                }
                var plants = new LayerMap<PlantCell>(growth,sites.ToArray());
                Atlas = new IslandAtlas(new LayerMap<LandCell>(soil),plants,null,
                    new LayerMap<AncientCell>(courses,foundation),new LayerMap<RuinCell>(wreck,remnant),
                    plants,visitors,new LayerMap<TownCell>(occupation),jointedRock:jointedRock);
            }
        }

        static void CheckMountedTrees(IngredientLibrary library)
        {
            var family = library.Load("trees");
            var sample = new TreeStock(i => family.Runs[i]);
            var mounted = Forest.MountedStock(i => family.Runs[i]);
            var builds = new[] { (int)Timber.Oak*TreeSpecies.Forms, (int)Timber.Beech*TreeSpecies.Forms,
                                 (int)Timber.Palm*TreeSpecies.Forms };
            foreach (int _ in sample.Prepare(builds)) { }
            foreach (int _ in mounted.Prepare(builds)) { }
            int removed = 0;
            foreach (int build in builds)
            for (int level = 0; level < 3; level++)
            {
                var free = sample[build].Levels[level];
                var kept = mounted[build].Levels[level];
                Require(kept.Corners.SequenceEqual(free.Corners.Take(kept.Corners.Count)) &&
                        kept.Faces.SequenceEqual(free.Faces.Take(kept.Faces.Count)),
                        "root fit changed the trunk or crown");
                int difference = free.Triangles-kept.Triangles;
                Require(difference >= 0 && (level == TreeParts.Near || difference == 0) &&
                        kept.Corners.Any(c => c.Slice == 0 && c.Position.Y < -.05f),
                        "root removal cut through the foot or a distant tree");
                removed += difference;
            }
            Require(removed > 0,"mounted trees still carry free-standing roots");
        }

        // Moisture changes the local dye before the rib is shaded. Neither
        // should let a dark toe switch scan halfway up to a bright ridge.
        static void CheckRootDyes()
        {
            var colours = new HashSet<int>();
            for (Timber timber = 0; timber < Timber.Count; timber++)
            {
                int skin = TreeSpecies.Habit((int)timber*TreeSpecies.Forms).Skin;
                for (int shape = 1; shape < TreeSpecies.Forms; shape++)
                    Require(TreeSpecies.Habit((int)timber*TreeSpecies.Forms+shape).Skin == skin,
                            "the shape of a tree changed its bark");
                colours.Clear();
                for (int species = 1; species <= FieldGuide.PlantCount; species++)
                for (int wet = 0; wet <= 255; wet++)
                {
                    var site = new SiteRecord { Subtype = (byte)species, Kind = Feature.Tree };
                    int Dye(byte sun) => Workshop.RootDye(timber,new PlantObservation(site,PlantTier.Tree,
                        Rooting.Bank,0,0,0,255,sun,(byte)wet));
                    int bark = Dye(0);
                    Require(Dye(255) == bark,"sun bleached the permanent root dye");
                    if (!colours.Add(bark)) continue;
                    // Includes the exact four buttress shades and the full
                    // range from shaded to sun-facing sides of stilt roots.
                    for (int light = 27; light <= 113; light++)
                    {
                        var v = new Vertex(default,V.UnitY,Workshop.Tint(bark,light*.01f),1);
                        var root = new DistrictCorner(v,null,0,false,bark:true,meadow:true);
                        var board = new DistrictCorner(v,null,0,false);
                        var rail = new DistrictCorner(v,null,0,false,meadow:true);
                        Require(root.Pigment == skin+1 && root.Detail == 17,"the root changed bark below the trunk");
                        Require((board.Pigment == (int)Skin.Planks+1 || board.Pigment == (int)Skin.Paint+1) &&
                                board.Pigment == rail.Pigment && board.Detail == rail.Detail,
                                "a board in the same colour acquired bark");
                    }
                }
            }
        }

        static void CheckFittedFans(Workshop bare, Nursery stand, Workshop grown)
        {
            Chunk[] Nearby(Workshop shop) => shop.WildGround().Where(c => c.PlantDetail).ToArray();
            var before = Nearby(bare);
            var after = Nearby(grown);
            var site = stand.Atlas.Regrowth.Sites.Single(s => s.Kind == Feature.Tree && s.Cell == stand.Meadow);
            var fan = new PlantSupport.RootFan(stand,site);
            var prior = before.SelectMany(c => c.Vertices).ToArray();
            var all = after.SelectMany(c => c.Vertices).ToArray();
            bool Distant(Vertex v) => new Point(v.X,v.Z).Distance(fan.Origin) > 3;
            Require(prior.Length > 0 && prior.All(Distant) && all.Where(Distant).SequenceEqual(prior),
                    "a new root moved a distant support");
            int arms = 0;
            for (int arm = 0; arm < fan.Count; arm++)
            {
                var toe = fan[arm].Toe;
                arms += all.Count(v => new Point(v.X,v.Z).Distance(toe) < .001f);
            }
            Require(arms > 0 && arms <= fan.Count && all.Length-prior.Length == 10*arms,
                    "meadow roots missed the surveyed fan or duplicated a neighbour");
            var trees = Woods.For(stand);
            int Foot(Vertex v)
            {
                int tree = Enumerable.Range(0,trees.Count).Where(k => trees[k].Surveyed)
                    .OrderBy(k => trees[k].At.Distance(new Point(v.X,v.Z))).First();
                return TreeSpecies.Habit(TreeSpecies.Index(trees[tree])).Skin;
            }
            foreach (var chunk in after)
            {
                CheckMesh(chunk);
                Require(!chunk.CastsShadow && chunk.LeafCorners.Length == 0,"root entered a shadow or leaf batch");
                var corners = new ChunkCorners(chunk,null,default,stand);
                for (int i = 0; i < corners.Length; i++)
                    Require(corners[i].Pigment == Foot(chunk.Vertices[i])+1 && corners[i].Detail == 17,
                            "a living root was sawn into planks");
            }
        }

        static void CheckUndergrowth(IngredientLibrary library)
        {
            CheckMountedTrees(library);
            CheckRootDyes();
            var bare = Array.Empty<Vertex>();
            var faces = Array.Empty<int>();
            Reject(() => new Chunk(0,bare,faces,plantDetail:true),"shadowed meadow");
            Reject(() => new Chunk(1,bare,faces,castsShadow:false,plantDetail:true),"moving meadow");
            Require(!new Chunk(0,bare,faces,castsShadow:false).PlantDetail &&
                    new Chunk(0,bare,faces,castsShadow:false,plantDetail:true).PlantDetail,
                    "bare cliffs mixed with close growth");
            Require(MeshPolicy.NearPlants(0,0,0,32,4,32) && MeshPolicy.NearPlants(-107,2,0,32,4,32) &&
                    !MeshPolicy.NearPlants(107.01f,2,0,32,4,32) &&
                    MeshPolicy.NearPlants(77,4,92,32,4,32) && !MeshPolicy.NearPlants(77,5,92,32,4,32),
                    "meadow clip missed the closest corner or its vertical extent");
            var stand = new Nursery();
            int north = SurveyGrid.Owner(SurveyGrid.At(stand.Meadow));
            int west = north-1;
            var cut = new PlantCut(stand);
            var a = cut.Resolve(north);
            var b = cut.Resolve(west);
            var reverse = new PlantCut(stand);
            Require(b.SequenceEqual(reverse.Resolve(west)) && a.SequenceEqual(reverse.Resolve(north)) &&
                    a.SequenceEqual(PlantCut.Resolve(stand,north)), "growth depends on chunk order or neighbours");
            Require(cut.Resolve(0).Any(p => p.Sample == 0) &&
                    !cut.Resolve(SurveyGrid.Chunks*SurveyGrid.Chunks-1).Any(p => p.Sample == SurveyGrid.Count-1),
                    "outer ownership boundary");
            var seen = new HashSet<(int,PlantTier)>();
            for (int i = 0; i < SurveyGrid.Chunks*SurveyGrid.Chunks; i++)
                foreach (var p in cut.Resolve(i))
                    Require(SurveyGrid.Owner(p.Site.At) == i && p.Site.Cell == p.Sample &&
                            seen.Add((p.Sample,p.Tier)), "duplicate or displaced plant");
            var flower = a.Single(p => p.Sample == stand.Meadow);
            Require(flower.Site.At.X == 0 && flower.Site.Kind == Feature.Flower && flower.Donor == stand.Meadow-1 &&
                    PlantSupport.Flower(stand.Atlas,stand.Meadow,out var bloom) && bloom.Equals(flower.Site),
                    "pollen and root disagree");
            Require(b.Any(p => p.Sample == stand.Verge && p.Site.At.X < 0) &&
                    b.Any(p => p.Sample == stand.Pool && p.Support == Rooting.StillWater),
                    "edge bias or still pool missing");
            var shifted = new Nursery(buried:true);
            Require(PlantSupport.VisibleFlower(stand,stand.Atlas,stand.Meadow,out var open) &&
                    open.Equals(flower.Site) &&
                    !PlantSupport.VisibleFlower(shifted,shifted.Atlas,shifted.Meadow,out _) &&
                    PlantSupport.Flower(shifted.Atlas,shifted.Meadow,out var covered) && covered.Equals(open),
                    "mounted grade failed to cover the head or rewrote the earlier stand");
            var wooded = new Nursery(rooted:true);
            Require(PlantSupport.VisibleFlower(wooded,wooded.Atlas,wooded.Meadow,out var gap) &&
                    gap.Cell == open.Cell && gap.Source == open.Source && gap.Subtype == open.Subtype &&
                    gap.At.Distance(open.At) > gap.Radius+.26f && gap.Height == open.Height &&
                    PlantSupport.Flower(wooded.Atlas,wooded.Meadow,out var survey) && survey.Equals(open),
                    "a stem failed to find open soil beside the trunk or changed its owner");
            var across = new PlantCut(wooded);
            var moved = across.Resolve(west).Concat(across.Resolve(north))
                .Single(p => p.Sample == wooded.Meadow && p.Tier == PlantTier.Herb);
            Require(moved.Site.Equals(gap) && moved.Donor == stand.Meadow-1 &&
                    across.Resolve(north).Where(p => p.Sample != wooded.Meadow)
                          .SequenceEqual(a.Where(p => p.Sample != wooded.Meadow)),
                    "tree clearance duplicated a plant or moved a distant stem");
            var obstructed = new Nursery(rooted:true,shortcut:true);
            Require(!PlantSupport.VisibleFlower(obstructed,obstructed.Atlas,obstructed.Meadow,out _),
                    "root competition rescued a buried or built-over bloom");
            var gated = new Nursery(shortcut:true);
            Require(!PlantSupport.VisibleFlower(gated,gated.Atlas,gated.Meadow,out _) &&
                    PlantSupport.Flower(gated.Atlas,gated.Meadow,out var original) && original.Equals(open) &&
                    PlantSupport.VisibleFlower(gated,gated.Atlas,gated.Hollow,out _),
                    "a gate kept a feeding head in the opening or disturbed a remote flower");
            var flowing = new PlantCut(new Nursery(flow:true));
            Require(!flowing.Resolve(west).Any(p => p.Sample == stand.Pool) &&
                    a.SequenceEqual(flowing.Resolve(north)), "lily in moving water or dry growth moved");
            int joint = SurveyGrid.Owner(SurveyGrid.At(stand.Joint));
            var cleared = new PlantCut(new Nursery(stone:false));
            var runner = cut.Resolve(joint).Single(p => p.Site.Kind == Feature.Vine && p.Support == Rooting.Masonry);
            var support = stand.Atlas.Ruins.Sites[runner.Site.Parent-1];
            Require(support.Kind == Feature.Ruin && stand.Atlas.Ancients.Sites[support.Parent-1].Kind == Feature.Wall &&
                    !cleared.Resolve(joint).Any(p => p.Sample == stand.Joint && p.Site.Kind == Feature.Vine),
                    "climber supported by missing wall");
            var road = new Nursery(paved:true);
            Require(!PlantSupport.Flower(road.Atlas,road.Meadow,out _) &&
                    !PlantCut.Resolve(road,north).Any(p => p.Sample == stand.Meadow) &&
                    PlantCut.Resolve(road,north,Epoch.Ruins).SequenceEqual(a), "traffic leaked into regrowth");
            int grove = SurveyGrid.Owner(stand.Frame.ToGeographic(stand.Trees[0].At));
            var tree = cut.Resolve(grove).Single(p => p.Sample == stand.Grove && p.Tier == PlantTier.Tree);
            var vine = cut.Resolve(grove).Single(p => p.Sample == stand.Grove && p.Tier == PlantTier.Climber);
            Require(vine.Support == Rooting.Tree && vine.Stem == tree.Stem && tree.Stem > 0 &&
                    vine.Site.At.Equals(tree.Site.At), "climber detached from trunk");
            Reject(() => cut.Resolve(-1),"plant tile outside island");
            FittedBeds(stand,library,tree.Site,flower.Site);
            CheckForks(stand,library);
        }

        // The mounted authority gives each pollinator a rest contact. The
        // cover has to stand an open flower there: its head on the contact,
        // its foot in the ground beside the surveyed root, whole and at its
        // finest for as far off as the insect itself is drawn.
        internal static void CheckPollination(IIsland island)
        {
            if (!(island is ILayeredIsland layer) || layer.Atlas?.Wildlife == null) return;
            var atlas = layer.Atlas;
            var contacts = new Dictionary<V,SiteRecord>();
            float lowered = 0, tallest = 0;
            foreach (var home in atlas.Wildlife.Homes)
            {
                if (FieldGuide.Animal(home.Species).Activity != Behaviour.Pollinate ||
                    !PlantSupport.VisibleFlower(island,atlas,home.Food,out var blossom)) continue;
                PlantSupport.Bloom(blossom,out var tip,out float height);
                Point rest = island.Frame.ToWorld(tip);
                contacts[new V(rest.X,height,rest.Z)] = blossom;
                // On the ground as it stands, not as it was surveyed.
                float above = height-island.Sample(island.Frame.ToWorld(blossom.At)).Y;
                Require(above < blossom.Height+.002f,
                        $"an insect rests {above:F2} m over the ground on a flower of {blossom.Height:F2} m at {home.Food} on {island.Seed}");
                tallest = MathF.Max(tallest,above);
                if (PlantSupport.Flower(atlas,home.Food,out var surveyed) && surveyed.At.Equals(blossom.At))
                    lowered = MathF.Max(lowered,surveyed.Y-blossom.Y);
            }
            var plan = RunPlan.For(island,0);
            if (Apiary.For(island,plan) is Apiary yard)
                foreach (var trip in yard.Flights) contacts[trip.Flower] = trip.Head;
            var survey = new CoverSurvey(island,plan);
            var scatter = new CoverScatter(island,survey,Stones.For(island,plan));
            var sorted = Enumerable.Range(0,3*Strewn.Kinds).Select(_ => new List<Strewn>()).ToArray();
            int bare = 0;
            float widest = 0, stray = 0, least = float.MaxValue, most = 0;
            foreach (var (rest,blossom) in contacts)
            {
                bool Heads(in Strewn t, out float gap)
                {
                    gap = float.MaxValue;
                    if (!t.Planted || CoverPlants.Petals((PlantKind)(t.Part-Scans.Count)).X < 0) return false;
                    gap = V.Distance(t.Place(CoverPlants.Head((PlantKind)(t.Part-Scans.Count))),rest);
                    return gap < .03f;
                }
                var flower = default(Strewn);
                float near = float.MaxValue;
                var bed = scatter.Survey(SurveyGrid.Owner(blossom.At));
                foreach (var t in bed)
                    if (Heads(t,out float gap) && gap < near) { near = gap; flower = t; }
                if (near == float.MaxValue) { bare++; continue; }
                var foot = new Point(flower.At.X,flower.At.Z);
                float moved = foot.Distance(island.Frame.ToWorld(blossom.At));
                Require(flower.At.Y < survey.Level(foot)+.005f && moved < .12f && flower.Size < 1.5f,
                        $"a visited flower hangs {flower.At.Y-survey.Level(foot):F3} m over the ground, {moved:F2} m from its root, {flower.Size:F1} times its size, at {foot.X:F1},{foot.Z:F1}");
                foreach (var t in bed)
                    Require(!t.Planted || t.Visited || !scatter.Hides(new Point(t.At.X,t.At.Z),(PlantKind)(t.Part-Scans.Count),t.Size),
                            $"a {(PlantKind)(t.Part-Scans.Count)} grows through a visited flower");
                widest = MathF.Max(widest,near); stray = MathF.Max(stray,moved);
                least = MathF.Min(least,flower.Size); most = MathF.Max(most,flower.Size);

                // As a player sees it: through the beds laid round them and
                // the choice made for one frame.
                foreach (float away in new[] { 1.5f, Farthest-.1f })
                {
                    var eye = rest+V.Normalize(new V(blossom.Radius,.2f,1))*away;
                    while (!scatter.Follow(new Point(eye.X,eye.Z),8192)) { }
                    scatter.Choose(eye,(_,_) => true,sorted);
                    Require(sorted.Where((_,k) => k%3 == 0).Any(l => l.Any(t => t.Size == flower.Size && Heads(t,out _))),
                            $"a visited flower is thinned out or coarser at {away:F1} m");
                }
            }
            Require(bare == 0,$"{bare}/{contacts.Count} exposed pollination contacts have no flower");
            Console.WriteLine($"Surveyed {contacts.Count} distinct pollination contacts on open flowers, the farthest head {1000*widest:F1} mm off, "+
                              $"feet up to {100*stray:F0} cm from the root, {least:F2} to {most:F2} of their size. "+
                              $"None rests over {tallest:F2} m from the ground, which went down by up to {lowered:F2} m after the survey.");
        }

        // How far off the largest visitor is still drawn, by either renderer.
        static float Farthest => Enumerable.Range(1,FieldGuide.AnimalCount).Select(i => FieldGuide.Animal((byte)i))
            .Where(s => s.Activity == Behaviour.Pollinate)
            .Max(s => AnimalWild.Knows(s,out var kind) ? 1.1f*AnimalSheet.Metres(kind) : 295*s.Length);

        // A head is where the painting has petals, on every level of the
        // plant. Nothing else here knows what the picture shows.
        static void CheckPetals(IngredientLibrary library)
        {
            Require(Farthest < Strewn.Stay,$"insects show for {Farthest:F1} m and their flowers for {Strewn.Stay} m");
            var page = library.Load("foliage").Surfaces[Leaves.At(Leaves.Find("daisy")).Slice];
            var stream = new SurfaceStream(page.Colour,0);
            byte[] picture = null;
            foreach (bool ready in stream.Decode())
                if (ready && stream.Size >> stream.Level == LeafCell.Page) picture = (byte[])stream.Texels.Clone();
            Require(picture != null,"the flowers were not painted at full size");
            int open = 0;
            for (byte species = 1; species <= FieldGuide.PlantCount+1; species++)
            {
                if (species <= FieldGuide.PlantCount && FieldGuide.Plant(species).Form is not (GrowthForm.Flower or GrowthForm.Herb)) continue;
                // Any of them may stand on a long stem instead.
                var kind = species <= FieldGuide.PlantCount ? CoverScatter.Wears(species) : PlantKind.Marguerite;
                Require(CoverPlants.Petals(kind).X >= 0,$"a {kind} is a plant without a flower");
                CoverPlants.Build(kind,0,out var fine,out _);
                CoverPlants.Build(kind,1,out var coarse,out _);
                // The page is one cell of the mesh's own coordinates.
                CoverPlants.Bears(kind,fine,out int ring,out float across,out float up);
                float u = (fine[ring].U+(fine[ring+1].U-fine[ring].U)*across)/65535f*LeafCell.Page;
                float v = (fine[ring].V+(fine[ring+2].V-fine[ring].V)*up)/65535f*LeafCell.Page;
                int petals = 0, seen = 0;
                for (int j = -14; j <= 14; j++)
                for (int i = -14; i <= 14; i++)
                {
                    if (i*i+j*j > 200) continue;
                    int at = 4*(((int)v+j)*LeafCell.Page+(int)u+i);
                    int r = picture[at], g = picture[at+1], b = picture[at+2];
                    seen++;
                    if (picture[at+3] > 128 && (r > 1.2f*g || r >= g && r > 2.5f*b || b > 1.15f*g || Math.Min(r,Math.Min(g,b)) > 130)) petals++;
                }
                Require(petals > .65f*seen,$"only {petals} of {seen} texels round the head of a {kind} are petals");
                for (int c = 0; c < ring+4; c++)
                    Require(CoverPlants.Place(fine[c]) == CoverPlants.Place(coarse[c]),$"the flower of a {kind} moves with its level");
                open++;
            }
            Console.WriteLine($"Painted {open} species with a flower where the insects rest, whole up to {Strewn.Stay} m for insects drawn to {Farthest:F1} m.");
        }

        static void FittedBeds(Nursery stand, IngredientLibrary library, SiteRecord tree, SiteRecord flower)
        {
            var parts = new DistrictParts(library);
            Workshop Fit(Nursery site)
            {
                var shop = new Workshop(site,parts);
                _ = shop.Landscape().ToArray();
                return shop;
            }
            var forest = Fit(stand);
            int orchard = SurveyGrid.Owner(tree.At), pasture = SurveyGrid.Owner(flower.At);
            int bank = SurveyGrid.Owner(SurveyGrid.At(stand.Pool));
            int masonry = SurveyGrid.Owner(SurveyGrid.At(stand.Joint));
            var dry = forest.PlantBed(bank).ToArray();
            var unbuilt = forest.PlantBed(masonry).ToArray();
            forest.Masonry();
            var stone = forest.Take();
            forest.PlantWalls(stone);

            static bool Identical(Chunk[] a, Chunk[] b) =>
                a.Length == b.Length && a.Zip(b,Same).All(x => x);
            static bool Touch(Chunk[] meshes, Point p, float level) =>
                meshes.SelectMany(c => c.Vertices).Any(v =>
                    V.DistanceSquared(new V(v.X,v.Y,v.Z),new V(p.X,level,p.Z)) < .00000025f);
            var tiles = new[] { orchard, pasture, bank, masonry }.Distinct().ToArray();
            var forward = tiles.ToDictionary(i => i,i => forest.PlantBed(i).ToArray());
            foreach (int tile in tiles.Reverse())
            {
                var fitted = forward[tile];
                Require(fitted.Length <= 4 && fitted.Sum(c => c.Indices.Length)/3 < 1300 &&
                        Identical(fitted,forest.PlantBed(tile).ToArray()),"heavy or order-sensitive stand");
                foreach (var mesh in fitted) CheckMesh(mesh);
            }
            PlantSupport.Perch(tree,out var branch,out float perch,out _);
            var wood = forward[orchard].Where(c => c.Bark).ToArray();
            Require(Touch(wood,stand.Frame.ToWorld(branch),perch),"perch off the bark");
            PlantSupport.Bloom(flower,out var blossom,out float pollen);
            var stems = forward[pasture].Where(c => c.PlantDetail && c.LeafCorners.Length == 0).ToArray();
            Require(Touch(stems,stand.Frame.ToWorld(blossom),pollen),"pollinator misses rigid flower");
            var wooded = new Nursery(rooted:true);
            var thicket = Fit(wooded);
            CheckFittedFans(forest,wooded,thicket);
            Require(PlantSupport.VisibleFlower(wooded,wooded.Atlas,wooded.Meadow,out var gap),
                    "missing flower among the roots");
            PlantSupport.Bloom(gap,out Point point,out float crown);
            var beside = thicket.PlantBed(SurveyGrid.Owner(gap.At)).Where(c => c.PlantDetail &&
                c.LeafCorners.Length == 0).ToArray();
            Require(Touch(beside,wooded.Frame.ToWorld(point),crown),
                    "pollinator visited the old tree centre instead of the represented flower");
            Require(!Identical(unbuilt,forward[masonry]),"missing growth on fitted wall");
            var pond = Fit(new Nursery(wet:true)).PlantBed(bank).ToArray();
            var flow = Fit(new Nursery(flow:true,wet:true)).PlantBed(bank).ToArray();
            foreach (var mesh in pond) CheckMesh(mesh);
            Require(!Identical(pond,flow) && Identical(dry,flow),"unsupported pads or absent pool");
            var edge = new Nursery(wet:true,lip:true);
            var trim = Fit(edge).PlantBed(bank).ToArray();
            Require(!Identical(trim,dry) && !Identical(trim,pond) &&
                    Identical(trim,Fit(new Nursery(wet:true,lip:true)).PlantBed(bank).ToArray()) &&
                    Identical(dry,Fit(new Nursery(wet:true,lip:true,flow:true)).PlantBed(bank).ToArray()),
                    "wet margin missed the surviving pool or switched cells in flowing water");
            foreach (var mesh in trim) CheckMesh(mesh);
            var occupied = new Nursery(visits:true);
            var busy = Fit(occupied);
            Require(PlantSupport.VisibleFlower(occupied,occupied.Atlas,stand.Hollow,out var low) &&
                    PlantSupport.VisibleFlower(stand,stand.Atlas,stand.Hollow,out var untouched) && low.Equals(untouched),
                    "hollow has no pollination contact");
            PlantSupport.Bloom(low,out var visited,out float head);
            int flowerTile = SurveyGrid.Owner(low.At);
            var contact = stand.Frame.ToWorld(visited);
            // Resolving the surveyed slopes now exposes this head even without
            // a visitor. A bee must still find its exact feeding point.
            Require(Touch(forest.PlantBed(flowerTile).ToArray(),contact,head) &&
                    Touch(busy.PlantBed(flowerTile).ToArray(),contact,head) &&
                    Identical(busy.PlantBed(bank).ToArray(),dry),
                    "slope fit buried the hollow flower or moved a distant bed");

            // The earlier mesh has no adaptive relief. Only the visit resolves
            // this hollow there, so retain the independent refinement control.
            var coarse = Fit(new Nursery(jointedRock:false));
            var before = coarse.PlantBed(bank).ToArray();
            var visitedCoarse = Fit(new Nursery(visits:true,jointedRock:false));
            Require(!Touch(coarse.PlantBed(flowerTile).ToArray(),contact,head) &&
                    Touch(visitedCoarse.PlantBed(flowerTile).ToArray(),contact,head) &&
                    Identical(visitedCoarse.PlantBed(bank).ToArray(),before),
                    "occupied feeding head missed its ground refinement or moved a distant bed");
        }
    }
}
