using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Checks.Program;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static partial void CheckMeadow(SurveyedIsland island) => DistrictChecks.Meadow(island);
    }

    internal static partial class DistrictChecks
    {
        // The same rotated crossing on the nursery's sloping meadow.
        // Vary only the height and breadth of its timber. A broad deck
        // over a high underpass leaves the original head in place.
        sealed class BridgedNursery : Yard, IIsland, ILayeredIsland, IIslandRelief
        {
            public IslandAtlas Atlas { get; }
            public IslandRelief Relief { get; }
            readonly Nursery source;
            IReadOnlyList<Stem> IIsland.Trees => ((IIsland)source).Trees;
            Surface IIsland.Sample(Point p) => ((IIsland)source).Sample(p);

            public BridgedNursery(Nursery original, float height, byte breadth)
            {
                source = original;
                var slab = new SiteRecord
                {
                    At = SurveyGrid.At(source.Meadow), Y = height, Direction = new Point(0,1),
                    Kind = Feature.Bridge, Height = .28f, Radius = 8, Subtype = breadth
                };
                var chart = source.Atlas;
                Atlas = new IslandAtlas(chart.Land,chart.Plants,chart.Animals,
                    chart.Ancients.AppendSites(new[] { slab }),chart.Ruins,
                    chart.Regrowth,chart.Wildlife,chart.Town);
                Relief = new IslandRelief(Atlas,Frame);
            }
        }

        static void CheckUnderpass()
        {
            var nursery = new Nursery(rooted:true);
            int cell = nursery.Meadow;
            Require(PlantSupport.VisibleFlower(nursery,nursery.Atlas,cell,out var old),
                    "Missing tree-side control");
            var high = new BridgedNursery(nursery,3,70);
            var low = new BridgedNursery(nursery,.28f,30);
            var closed = new BridgedNursery(nursery,.28f,70);
            Require(PlantSupport.VisibleFlower(high,high.Atlas,cell,out var clear) && clear.Equals(old),
                    "A high crossing displaced an intact pollination site");
            Require(!PlantSupport.VisibleFlower(closed,closed.Atlas,cell,out _),
                    "An inaccessible blossom remained in the timber");
            Require(PlantSupport.VisibleFlower(low,low.Atlas,cell,out var gap) && gap.Cell == cell &&
                    gap.At.Distance(old.At) > .01f && gap.Height == old.Height && gap.Source == old.Source,
                    "A flower failed to find the open shoulder");
            var beam = low.Relief.Masonry.Single(b => b.Kind == Feature.Bridge);
            Point foot = low.Frame.ToWorld(gap.At);
            PlantSupport.Bloom(gap,out var tip,out float y);
            Require(!beam.Blocks(foot,gap.Y,low.Frame.ToWorld(tip),y,.013f,.04f) &&
                    gap.At.Distance(SurveyGrid.At(cell)) > gap.Radius+.26f,
                    "New flower in a root or beam");
            var stand = new PlantCut(low);
            var patch = stand.Resolve(SurveyGrid.Owner(gap.At)).Single(p => p.Sample == cell &&
                        p.Tier == PlantTier.Herb);
            Require(patch.Site.Equals(gap) && PlantSupport.VisibleFlower(low,low.Atlas,nursery.Hollow,out var far) &&
                    PlantSupport.VisibleFlower(high,high.Atlas,nursery.Hollow,out var control) && far.Equals(control),
                    "The two owners disagree or a flower moved outside the span");
            // Retain a measured living neighbour even when a new channel
            // or a timber cut removes the tree from a surveyed pocket.
            var bedside = new Workshop(nursery);
            _ = bedside.Landscape().ToArray();
            bedside.SurveyTreeBed();
            bedside.CheckStandingFlower(cell,old,true,true);
        }

        internal static void Meadow(SurveyedIsland island)
        {
            CheckUnderpass();
            var shop = new Workshop(island);
            shop.SurveyRefuges(new WildlifeRoutes(island));
            _ = shop.Landscape().ToArray();
            shop.SurveyTreeBed();
            shop.CheckPaving();
            shop.Masonry();
            if (shop.HasMesh) shop.PlantWalls(shop.Take());

            var visited = new Dictionary<(int,PlantTier),int>();
            int blades = 0, flowers = 0, longest = 0, peak = 0, triangles = 0, packets = 0;
            long packed = 0;
            bool varied = false;
            for (int tile = 0; tile < SurveyGrid.Chunks*SurveyGrid.Chunks; ++tile)
            {
                var bed = shop.PlantBed(tile).ToArray();
                Require(bed.Length <= 4,"Additional draw per plant tile");
                int count = 0;
                foreach (var mesh in bed)
                {
                    CheckMesh(mesh);
                    if (mesh.PlantDetail) shop.CheckBeamEdges(mesh);
                    Require(mesh.Vertices.Length < 65536,"Wide plant batch");
                    peak = Math.Max(peak,mesh.Vertices.Length);
                    packed += 32L*mesh.Vertices.Length+2L*mesh.Indices.Length;
                    count += mesh.Indices.Length/3;
                    for (int i = 0; i < mesh.LeafCorners.Length; i += 4)
                    {
                        byte layer = mesh.LeafCorners[i];
                        if (layer != 5 && layer != 9) continue;
                        V start = At(mesh.Vertices[i]), end = At(mesh.Vertices[i+1]);
                        shop.CheckTillers(start,end);
                        if (layer == 5) ++blades;
                        else ++flowers;
                    }
                }
                packets += bed.Length;
                triangles += count;
                longest = Math.Max(longest,count);
                var shrub = shop.CheckShoots(tile,visited);
                if (varied || !shrub.HasValue) continue;
                var sheltered = shop.Brush(shrub.Value,0);
                var exposed = shop.Brush(shrub.Value,1);
                foreach (var mesh in sheltered.Concat(exposed)) CheckMesh(mesh);
                V Toe(Chunk baseWood) =>
                    (At(baseWood.Vertices[1])+At(baseWood.Vertices[2])+At(baseWood.Vertices[3]))/3;
                Require(V.Distance(Toe(sheltered[0]),Toe(exposed[0])) < .00025f &&
                        !Same(sheltered[1],exposed[1]) && sheltered[1].CastsShadow &&
                        sheltered[2].PlantDetail,"Exposure lost the root or left the silhouette unchanged");
                var again = shop.PlantBed(tile).ToArray();
                Require(again.Length == bed.Length && again.Zip(bed,Same).All(x => x),
                        "Exposure challenge changed the original stand");
                varied = true;
            }
            CheckPollination(island);
            shop.CheckNectar();
            shop.CheckRootPockets(visited);
            var box = shop.WindowBed(0);
            var beside = shop.WindowBed(1.71f);
            CheckMesh(box);
            CheckMesh(beside);
            Require(Same(box,shop.WindowBed(0)) &&
                    !box.Vertices.Select(v => v.Y).SequenceEqual(beside.Vertices.Select(v => v.Y)),
                    "Unstable or repeated window garden");
            Require(varied && blades > 0 && flowers > 0,"Missing field controls");
            Console.WriteLine($"Meadow {island.Seed} groups={visited.Count} grass={blades} flowers={flowers} "+
                              $"tris={triangles} draws={packets} peaks={longest}/{peak} packed={packed}");
        }
    }
}

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        void CheckPavingEdges()
        {
            // Keep the two shoulders fixed while changing the underlying
            // bed and then closing the passage between them.
            V a = new V(1,-3,1), b = a+Z*.16f;
            Point at = Horizontal((a+b)*.5f), across = new Point(1,0);
            void Bevel(V rise, bool walked = false)
            {
                RegisterFlag(a,b,b+rise,walked);
                RegisterFlag(b+rise,a+rise,a,walked);
            }
            Bevel(X*.026f+Y*.011f);
            Require(!Groove(at,across,-3.003f,out _),"Herb anchored on one lip");
            Bevel(-X*.026f+Y*.011f);
            Require(Groove(at,across,-3.003f,out float bed) && bed > -3 && bed < -2.997f &&
                    !Groove(at,across,-3.014f,out _),"Joint ignored the soil beneath it");
            Bevel(X*.026f+Y*.011f,true);
            Require(!Groove(at,across,-3.003f,out _),"Herb in a walked joint");

            // A sheet of paving to one side of the groove. On the
            // outside a frond can brush the lip under wind. A tilted
            // petiole in the pool must touch the silt on all flanks.
            a = new V(-.3f,-3,-.3f);
            b = a+Z*.6f;
            Bevel(X*.6f);
            Require(!Groove(default,across,-3.003f,out _),"Herb on sealed lining");
            V heel = new V(.44f,-3.6f,0), tip = new V(.36f,-2.99f,0);
            Require(ClearSpray(heel,Z*.04f,tip,Z*.08f,0) &&
                    !ClearSpray(heel,Z*.04f,tip,Z*.08f,1) &&
                    ClearSpray(heel+Y,Z*.04f,tip+Y,Z*.08f,1),"Frond ignored height or wind at a lining");
            V bloom = new V(.077f,-2.837f,0);
            WaterFlower(-Y*3.07f,bloom,X,.1f,Corolla(63),0x668144);
            var flower = Take();
            int landed = 0;
            foreach (var v in flower.Vertices)
            {
                Require(v.Y > -3,"Petiole flange through the lining");
                if (v.Y < -2.999f) ++landed;
            }
            Require(landed == 3 && flower.Vertices.Any(v => v.X == bloom.X && v.Y == bloom.Y && v.Z == bloom.Z),
                    "Detached petiole or displaced lily");
        }

        // Fit each court in isolation. Its eroded sides and holes may
        // differ from the nominal half-metre seats. Challenge the actual
        // interiors, then release them before building the full district.
        internal void CheckPaving()
        {
            Require(!HasMesh && flags.Count == 0,"Occupied paving control");
            CheckPavingEdges();
            flags.Clear();
            // A single sloping face at negative world Y. Test an
            // interior disc, a rounded corner miss, the straight flank
            // between two distant endcaps and a clear vertical passage.
            RegisterFlag(new V(-1,-3,-1),new V(-1,-3,1),new V(1,-2,-1));
            Point seat = new Point(-.5f,-.5f), off = new Point(1.05f,-1.05f);
            Require(PavingTop(seat,seat,.2f,-3,-2,out float high) && Abs(high+2.65f) < .0001f &&
                    !PavingTop(off,off,.06f,-4,0,out _) && !PavingTop(seat,seat,.2f,-2,0,out _) &&
                    PavingTop(new Point(-2,-.5f),new Point(2,-.5f),.1f,-3,-2,out high) &&
                    Abs(high+2.2f) < .0001f &&
                    PavingSeat(seat,new Point(-.2f,-.5f),.1f,new Point(.5f,0),-3,-2,out high) &&
                    Abs(high+2.75f) < .0001f,"Wrong support on a sloping flag");
            flags.Clear();
            westFlag = southFlag = float.PositiveInfinity;
            eastFlag = northFlag = float.NegativeInfinity;
            var atlas = ((ILayeredIsland)island).Atlas;
            int checkedFaces = 0;
            foreach (var site in atlas.Ancients.Sites)
            {
                if (site.Kind is not (Feature.Cistern or Feature.Canal or Feature.Terrace)) continue;
                PavedCourt(atlas,site);
                if (!HasMesh) continue;
                var cut = Take();
                V Corner(int i)
                {
                    var v = cut.Vertices[cut.Indices[i]];
                    return new V(v.X,v.Y,v.Z);
                }
                for (int i = 0; i < cut.Indices.Length; i += 3)
                {
                    V a = Corner(i), b = Corner(i+1), c = Corner(i+2);
                    if (V.Cross(b-a,c-a).Y < .00001f) continue;
                    V centre = (a+b+c)/3;
                    Point at = Horizontal(centre);
                    if (!PavingTop(at,at,0,centre.Y-.003f,centre.Y+.003f,out _))
                        Require(false,$"Open soil on {island.Seed} in {site.Kind} at {centre}");
                    ++checkedFaces;
                }
                flags.Clear();
                westFlag = southFlag = float.PositiveInfinity;
                eastFlag = northFlag = float.NegativeInfinity;
                Point before = Horizontal(Corner(0));
                Require(!PavingTop(before,before,.01f,-100,500,out _),"Stale paving after release");
            }
            Require(checkedFaces > 0,"No surviving court");
        }

        internal void CheckTillers(V start, V end)
        {
            Require(!OnStone(Horizontal(start),Horizontal(end),0),"Basal line crosses surviving paving");
            // Check interior points independently of the fitter's exact
            // triangle edge walk. Both ends must remain pinned under wind.
            for (int i = 0; i <= 4; ++i)
            {
                V at = V.Lerp(start,end,i*.25f);
                if (!roots.Bearing(Horizontal(at),out V bed,out _) ||
                    at.Y > bed.Y+.001f || at.Y < bed.Y-.114f)
                    Require(false,$"Air gap or buried fan on {island.Seed} between {start} and {end} at {at}, soil {bed}");
            }
        }

        // Challenge the packed result with the same swept-segment
        // clip used by movement. Neither a rigid stem nor the moving
        // side of a fan may enter the volume of the timber.
        internal void CheckBeamEdges(Chunk chunk)
        {
            foreach (var beam in spans)
            {
                var reach = beam.Bounds;
                V At(int index)
                {
                    var v = chunk.Vertices[index];
                    return new V(v.X,v.Y,v.Z);
                }
                for (int i = 0; i < chunk.Indices.Length; i += 3)
                {
                    int ia = chunk.Indices[i], ib = chunk.Indices[i+1], ic = chunk.Indices[i+2];
                    V a = At(ia), b = At(ib), c = At(ic);
                    float pad = chunk.LeafFlex.Length == 0 ? 0 :
                        WindReach(Max(chunk.LeafFlex[ia],Max(chunk.LeafFlex[ib],chunk.LeafFlex[ic]))/255f);
                    V lo = V.Min(a,V.Min(b,c)), hi = V.Max(a,V.Max(b,c));
                    if (hi.Y+pad < beam.Bottom || lo.Y-pad > beam.Top ||
                        lo.X-pad > beam.Center.X+reach.X || hi.X+pad < beam.Center.X-reach.X ||
                        lo.Z-pad > beam.Center.Z+reach.Z || hi.Z+pad < beam.Center.Z-reach.Z) continue;
                    bool Cuts(V start, V end) => beam.Blocks(Horizontal(start),start.Y-pad,
                                                Horizontal(end),end.Y-pad,pad,2*pad);
                    if (Cuts(a,b) || Cuts(b,c) || Cuts(c,a))
                        Require(false,$"Shoot crosses timber on {island.Seed} between {a}, {b} and {c}");
                }
            }
        }

        internal PlantObservation? CheckShoots(int tile, Dictionary<(int,PlantTier),int> visited)
        {
            PlantObservation? shrub = null;
            foreach (var p in patch)
            {
                if (p.Tier is PlantTier.Tree or PlantTier.Litter) continue;
                Require(visited.TryAdd((p.Sample,p.Tier),tile) && SurveyGrid.Owner(p.Site.At) == tile,
                        "Plant emitted by more than one owner");
                if (p.Tier == PlantTier.Shrub && p.Site.Height > .8f &&
                    roots.Bearing(World(p.Site.At),out _,out _)) shrub = p;
                if (p.Support == Rooting.Rock && !HasFace(p) &&
                    FieldGuide.Plant(p.Site.Subtype).Form == GrowthForm.Fern)
                    Require(ExposedRock(habitat.Land[p.Sample]),"A bark fern survived without a host");
            }
            return shrub;
        }

        internal Chunk[] Brush(PlantObservation shrub, float exposure)
        {
            Require(roots.Bearing(World(shrub.Site.At),out V foot,out _),"Root outside survey");
            Thicket(shrub,foot,Heading(shrub.Site),exposure);
            var stem = new Chunk(0,vertices.Take(),indices.Take(),castsShadow:false,plantDetail:true);
            foreach (var shoot in leaders) shoot.Open(this);
            leaders.Clear();
            var distant = TakeCards(true);
            foreach (var shoot in fieldBlades) shoot.Open(this);
            fieldBlades.Clear();
            return new[] { stem,distant,TakeCards(false) };
        }

        internal void CheckNectar()
        {
            foreach (var home in habitat.Wildlife.Homes)
            {
                if (FieldGuide.Animal(home.Species).Activity != Behaviour.Pollinate ||
                    !PlantSupport.VisibleFlower(island,habitat,home.Food,out var flower)) continue;
                PlantSupport.Bloom(flower,out var tip,out float pollen);
                Point at = World(tip);
                foreach (var span in spans)
                    Require(!span.Blocks(World(flower.At),flower.Y,at,pollen,.013f,.04f),
                            $"Feeding contact in a span on {island.Seed} at {home.Food}");
                // Test the actual occupants of the road edge. A new
                // channel can move the route and put moss in a former
                // feeding cell without changing the pollinator rule.
                if (OnStone(at,at,flower.Radius+.06f))
                    CheckStandingFlower(home.Food,flower,true,false);
                if (!flags.TryGetValue((Bin(at.X),Bin(at.Z)),out var slabs)) continue;
                foreach (var slab in slabs)
                    Require(!slab.Crosses(at,at,0) || pollen > slab.Level(at),
                            $"Feeding contact under a tread on {island.Seed} at {home.Food}");
            }
        }

        void CheckOpening(int cell, int id, PlantTier tier, Dictionary<(int,PlantTier),int> visited)
        {
            var growth = habitat.Regrowth[cell];
            if ((tier == PlantTier.Shrub ? growth.Shrub : growth.Herb) != id) return;
            Require(visited.TryGetValue((cell,tier),out int tile),"Lost the rooted cohort");
            patch.Clear();
            stand.Read(tile,patch,FitShoot);
            var plant = patch.Single(p => p.Sample == cell && p.Tier == tier);
            Require(plant.Site.Cell == cell && plant.Site.Subtype == id,"Root escaped its quadrat");
            GroundPlant(plant);
            if (FieldGuide.Plant(id).Form == GrowthForm.Reed && OnStone(World(plant.Site.At),World(plant.Site.At),.19f))
            {
                var rush = Take();
                Require(rush.Indices.Length >= 26*3,"Incomplete rush on a flooded lining");
                foreach (var v in rush.Vertices)
                {
                    Point at = new Point(v.X,v.Z);
                    Require(!PavingTop(at,at,0,plant.Site.Y-.1f,plant.Site.Y+.5f,out float bed) ||
                            v.Y > bed,"Rush emerges through stone");
                }
                Inspect(rush);
                if (smallLeaves.Count+leaders.Count+fieldBlades.Count == 0) return;
            }
            if (FieldGuide.Plant(id).Form == GrowthForm.Lily)
            {
                Require(plant.Support == Rooting.StillWater && HasMesh,"Missing lily over silt");
                var pads = Take();
                Require(pads.Indices.Length >= 3*61,"Lost the submerged stem, pads or flower");
                Inspect(pads);
                return;
            }
            if (FieldGuide.Plant(id).Form == GrowthForm.Moss)
            {
                Require(plant.Support == Rooting.Masonry && HasFace(plant) && HasMesh,
                        "Missing stone under a cushion");
                var cushion = Take();
                Require(cushion.Indices.Length == 24,"Incomplete cushion");
                Inspect(cushion);
                return;
            }
            if (HasMesh) Inspect(Take());
            Require(smallLeaves.Count+leaders.Count+fieldBlades.Count > 0,
                    $"Lost {FieldGuide.Plant(id).Name} foliage on {island.Seed} at {cell}");
            foreach (var leaf in smallLeaves) leaf.Open(this);
            foreach (var shoot in leaders) shoot.Open(this);
            foreach (var shoot in fieldBlades) shoot.Open(this);
            smallLeaves.Clear();
            leaders.Clear();
            fieldBlades.Clear();
            Inspect(TakeCards(false));

            void Inspect(Chunk chunk)
            {
                CheckBeamEdges(chunk);
                if (chunk.LeafCorners.Length > 0 && FieldGuide.Plant(plant.Site.Subtype).Form == GrowthForm.Grass)
                {
                    for (int k = 0; k < chunk.Vertices.Length; k += 4)
                    {
                        Point End(int j) => new Point(chunk.Vertices[k+j].X,chunk.Vertices[k+j].Z);
                        for (int n = 0; n <= 4; ++n)
                        {
                            float t = n*.11f;
                            Point p = End(0)+(End(3)-End(0))*t;
                            Point q = End(1)+(End(2)-End(1))*t;
                            Require(!OnStone(p,q,0),"A leaning grass sheath pierces a flag");
                        }
                    }
                }
                foreach (var v in chunk.Vertices)
                    if (!AmongRoots(new Point(v.X,v.Z),0,v.Y))
                        Require(false,$"Cut into bark on {island.Seed} in cell {cell} at {v.X},{v.Y},{v.Z}");
            }
        }

        // Field review regressions. The samples here are observations
        // from the ordinary survey. They do not enter the generator.
        internal void CheckRootPockets(Dictionary<(int,PlantTier),int> visited)
        {
            if (island.Seed == 0 && habitat.Regrowth[41101].Herb == 53)
                Require(!visited.ContainsKey((41101,PlantTier.Herb)),"A lost eaves fern grew back in earth");
            switch (island.Seed)
            {
                case 0:
                    CheckOpening(47807,52,PlantTier.Herb,visited);
                    CheckOpening(69656,52,PlantTier.Herb,visited);
                    CheckOpening(69656,24,PlantTier.Shrub,visited);
                    break;
                case 3: CheckOpening(67924,69,PlantTier.Herb,visited); break;
                case 5:
                    CheckOpening(50674,70,PlantTier.Herb,visited);
                    CheckOpening(31233,49,PlantTier.Herb,visited);
                    CheckOpening(38686,49,PlantTier.Herb,visited);
                    break;
                case 6: CheckOpening(39728,25,PlantTier.Shrub,visited); break;
                case 7:
                    CheckOpening(68623,52,PlantTier.Herb,visited);
                    CheckOpening(45107,34,PlantTier.Herb,visited);
                    break;
                case 8: CheckOpening(63778,69,PlantTier.Herb,visited); break;
                case 9:
                    CheckOpening(55870,43,PlantTier.Herb,visited);
                    CheckOpening(56223,42,PlantTier.Herb,visited);
                    break;
                case 12: CheckOpening(98019,45,PlantTier.Herb,visited); break;
                case 14: CheckOpening(51381,62,PlantTier.Herb,visited); break;
                case 15: CheckOpening(63435,46,PlantTier.Herb,visited); break;
                case 16: CheckOpening(56627,54,PlantTier.Herb,visited); break;
                case 18: CheckOpening(58167,69,PlantTier.Herb,visited); break;
                case 19: CheckOpening(56597,46,PlantTier.Herb,visited); break;
                case 45: CheckOpening(76036,50,PlantTier.Herb,visited); break;
                case ulong.MaxValue: CheckOpening(71779,69,PlantTier.Herb,visited); break;
            }
            int cell = island.Seed switch
            {
                3 => 50992, 5 when habitat.Regrowth[54547].Herb == 70 => 54547,
                _ => -1
            };
            if (cell < 0) return;
            Require(PlantSupport.VisibleFlower(island,habitat,cell,out var offer),
                    $"Missing root pocket on {island.Seed} at {cell}");
            bool routed = habitat.Wildlife.Homes.Any(h => h.Food == cell &&
                          FieldGuide.Animal(h.Species).Activity == Behaviour.Pollinate);
            Require(!routed,"A flower without visitors gained a feeding route");
            CheckStandingFlower(cell,offer,island.Seed != 5,stand.TryTree(cell,out _));
        }

        internal void CheckStandingFlower(int cell, SiteRecord offer, bool exposed, bool besideBark)
        {
            patch.Clear();
            stand.Read(SurveyGrid.Owner(offer.At),patch,FitShoot);
            var plant = patch.Single(p => p.Tier == PlantTier.Herb && p.Sample == cell);
            Require(plant.Site.At.Equals(offer.At) && plant.Site.Y == offer.Y,"Art and wildlife roots differ");
            PlantSupport.Bloom(offer,out var contact,out float height);
            V head = At(World(contact),height);
            GroundPlant(plant);
            var stem = Take();
            V Corner(int i) => new V(stem.Vertices[i].X,stem.Vertices[i].Y,stem.Vertices[i].Z);
            bool touches = false, grounded = false;
            for (int i = 0; i < stem.Vertices.Length; ++i)
            {
                V v = Corner(i);
                if (v == head) touches = true;
                Point at = Horizontal(v);
                if (!roots.Bearing(at,out V bed,out _)) continue;
                if (v.Y <= bed.Y+.001f)
                {
                    Require(!OnStone(at,at,0),"Stalk emerges through stone");
                    grounded = true;
                }
                else if (v.Y < bed.Y+.024f && PavingTop(at,at,.0001f,bed.Y-.001f,bed.Y+.024f,out float seat))
                {
                    Require(v.Y > seat,"Collar below paving");
                    if (v.Y < seat+.0015f) grounded = true;
                }
            }
            Require(grounded && touches == exposed,
                    $"Missing stem or buried blossom on {island.Seed} at {cell}");
            if (besideBark)
            {
                Require(stand.TryTree(cell,out _),$"Lost the bark neighbour on {island.Seed} at {cell}");
                Require(fieldBlades.Count > 0,$"The flower beside bark on {island.Seed} lost its runners at {cell}");
                foreach (var blade in fieldBlades) blade.Open(this);
                var leaves = TakeCards(false);
                foreach (var v in leaves.Vertices)
                    Require(AmongRoots(new Point(v.X,v.Z),0,v.Y),"A runner ends inside bark");
            }
            fieldBlades.Clear();
        }

        internal Chunk WindowBed(float offset)
        {
            V soil = Z*.071f+X*offset;
            WindowGarden(soil,X,Z,island.Seed);
            var bed = Take();
            int outer = 0;
            var planted = new List<Point>();
            for (int i = 0; i < bed.Vertices.Length; ++i)
            {
                var v = bed.Vertices[i];
                float wind = WindReach(bed.LeafFlex[i]/255f);
                // A planted casement has a reduced sill. Keep leaves
                // ahead of the timber and out of the passing sleeves.
                if (v.Z-wind < .083f || v.Z+wind > .23f)
                    Require(false,$"Garden clipped a casing or sleeve at {v.X}, {v.Y}, {v.Z}, wind {wind}");
                if (v.Z+wind > .20f) ++outer;
                if (v.Y > 0) continue;
                Require(Abs(v.X-offset) <= .526f && Abs(v.Z-soil.Z) <= .080f && bed.LeafFlex[i] == 0,
                        "Planter root outside the soil");
                // The three corners of the same stalk share one collar.
                Point foot = new Point(v.X,v.Z);
                if (!planted.Any(p => p.Distance(foot) < .014f)) planted.Add(foot);
            }
            Require(bed.Indices.Length <= 512*3 && bed.Vertices.Length <= 570 && bed.LeafFlex.Max() > 0,
                    "Oversized or rigid window garden");
            Require(planted.Count == 13 && outer*20 <= bed.Vertices.Length,"Missing or overhanging planter");
            return bed;
        }
    }
}
