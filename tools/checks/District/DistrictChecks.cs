using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Labyrinth.Art;
using Labyrinth.Audio;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Checks.Program;
using V = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        static byte[] Contents(IngredientLibrary library)
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (string name in new[] { "ashlar", "bower", "houses", "skerries", "flagship" })
            foreach (var m in library.Load(name).Models)
            {
                hash.AppendData(MemoryMarshal.AsBytes(m.Geometry.Vertices.AsSpan()));
                hash.AppendData(MemoryMarshal.AsBytes(m.Geometry.Indices.AsSpan()));
                hash.AppendData(m.Geometry.LeafFlex);
            }
            return hash.GetHashAndReset();
        }

        static bool Same(Chunk a, Chunk b) => a.Group == b.Group && a.Bark == b.Bark &&
            a.LeafCorners.AsSpan().SequenceEqual(b.LeafCorners) &&
            a.Indices.AsSpan().SequenceEqual(b.Indices) && a.LeafFlex.AsSpan().SequenceEqual(b.LeafFlex) &&
            MemoryMarshal.AsBytes(a.Vertices.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(b.Vertices.AsSpan()));

        // Only one input changes. Compare the browser batches on both
        // sides of the water, including the bed and the later village.
        static void CheckWaterSheet(IIsland island, IngredientLibrary library)
        {
            var routes = new WildlifeRoutes(island);
            IEnumerable<Chunk> Batches(bool sheet) => District.Finished(District.Steps(island, library,
                groupByStreet: true, wildlife: routes, supports: new WildSupports(),
                undergrowth: false, waterSheet: sheet));
            using var land = Batches(false).GetEnumerator();
            int water = 0;
            foreach (var full in Batches(true))
            {
                if (full.Group == 2) { ++water; continue; }
                Require(land.MoveNext() && Same(full,land.Current) &&
                        full.Waterline.AsSpan().SequenceEqual(land.Current.Waterline),
                        "leaving the water sheet out changed the district");
            }
            Require(water > 0 && !land.MoveNext(), "expected just the water sheet to go");
        }

        // Read the tint the renderer receives. Ask the chart directly
        // on both sides of a bite. Beyond the pasture the old roads
        // also paint the blue channel.
        static void CheckPasture(IIsland island, Chunk ground)
        {
            var pasture = new GrazingArea(island);
            int grazed = 0, open = 0;
            foreach (var v in ground.Vertices)
            {
                var p = new Point(v.X,v.Z);
                bool browsed = Farmstead.Browsed(island,p,0);
                Require(pasture.Browsed(p) == browsed, "grass and ground disagree at a grazing station");
                if (Farmstead.Cultivated(island.Farm,p,.48f)) continue;
                if (!Farmstead.Browsed(island,p,.5f)) continue;
                if (browsed)
                {
                    float patch = .35f*(1-island.Sample(p).Wear);
                    Require(v.B == (int)(255*patch+.5f)/255f, "lost a grazed corner");
                    if (v.B > 0) ++grazed;
                }
                else
                {
                    Require(v.B == 0, "pasture spread beyond the stations");
                    ++open;
                }
            }
            Require(grazed > 0 && open > 0, "need grazed and open ground");
        }

        static void CheckMesh(Chunk chunk)
        {
            var vertices = chunk.Vertices;
            int[] faces = chunk.Indices;
            Require(vertices.Length > 0 && faces.Length > 0 && faces.Length%3 == 0,"empty district batch");
            Require(chunk.LeafFlex.Length == 0 || chunk.LeafFlex.Length == vertices.Length,"partial wind channel");
            if (chunk.Bark) Require(vertices.All(v => v.Material == 1) && chunk.LeafFlex.Length == 0,
                                    "trunk contains non-wood geometry or wind");
            if (chunk.LeafCorners.Length > 0) CutoutMesh(chunk);
            for (int i = 0; i < vertices.Length; i++)
            {
                ref readonly var v = ref vertices[i];
                Require(MathF.Abs(Normal(v).LengthSquared()-1) < .0001f && Rules.Finite(At(v).LengthSquared()) &&
                        v.R >= 0 && v.R <= 1 && v.G >= 0 && v.G <= 1 && v.B >= 0 && v.B <= 1 &&
                        v.Material >= 0 && v.Material <= Rendering.Finishes.DugSoil && v.Material == (int)v.Material,"invalid corner");
                Require(chunk.LeafFlex.Length == 0 || chunk.LeafFlex[i] == 0 || v.Material == 4,"moving stone");
            }
            for (int i = 0; i < faces.Length; i += 3)
            {
                ref readonly var a = ref vertices[faces[i]];
                ref readonly var b = ref vertices[faces[i+1]];
                ref readonly var c = ref vertices[faces[i+2]];
                V normal = V.Cross(At(b)-At(a),At(c)-At(a));
                Require(V.Dot(normal,Normal(a)) > 0 && V.Dot(normal,Normal(b)) > 0 &&
                        V.Dot(normal,Normal(c)) > 0 && a.Material == b.Material && a.Material == c.Material,
                        FormattableString.Invariant($"district winding, area or material seam in {chunk.Group} at {At(a)} {At(b)} {At(c)}: materials {a.Material}/{b.Material}/{c.Material}, normals {Normal(a)} {Normal(b)} {Normal(c)}"));
            }
        }

        // A one-sided mesh has to turn inwards at the lip. The only
        // open edges of the place setting belong on the table itself.
        static void CheckSetting(IIsland island)
        {
            var shop = new Workshop(island);
            shop.PlaceAtTable(V.Zero, V.UnitX, V.UnitZ);
            var dishes = shop.Take();
            CheckMesh(dishes);
            Require(dishes.Vertices.All(v => v.Material == 1 || v.Material == Rendering.Finishes.FiredClad) &&
                    dishes.Vertices.Any(v => v.Material == Rendering.Finishes.FiredClad),
                    "The glazed bowl or its wooden spoon borrowed wall stone");
            var edges = new HashSet<(V, V)>();
            // Weld the spoon handle's independently cut faces to 0.01 mm.
            V Corner(int i)
            {
                V p = At(dishes.Vertices[dishes.Indices[i]]) * 100000f;
                return new V(MathF.Round(p.X), MathF.Round(p.Y), MathF.Round(p.Z));
            }
            void Edge(V a, V b)
            {
                if (!edges.Remove((b, a)))
                    Require(edges.Add((a, b)), "Doubled or reversed lip in the table setting");
            }
            for (int i = 0; i < dishes.Indices.Length; i += 3)
            {
                V a = Corner(i), b = Corner(i+1), c = Corner(i+2);
                Edge(a, b);
                Edge(b, c);
                Edge(c, a);
            }
            Require(edges.All(e => e.Item1.Y == 0 && e.Item2.Y == 0),
                    "Light through the side of the bowl or spoon");
        }

        // Move the same glazed bowl and timber spoon from the kitchen
        // to the landing, the street and the open sky. The scan, wet
        // materials, grain and contact positions must keep their meaning.
        static void CheckHouseCover(IIsland island, IngredientLibrary library)
        {
            if (!(island is ILayeredIsland land)) return;
            var rows = new Rendering.PigmentRows(new Rendering.DistrictTiles(library));
            var cloth = new Pennants(island.Port.Harbor);
            var shop = new Workshop(island);
            int halls = 0;
            foreach (var plot in island.Plots)
            {
                if (!Interior.Shell(island,plot,out var room) || !room.Furnished) continue;
                var on = plot.Walls.Center;
                Test(on,room.Floor+.85f,true);
                Test(room.Door+room.Outward,room.Floor+.85f,false);
                Test(on,plot.Walls.Top+.85f,false);
                if (room.Loft.Built)
                {
                    Test(room.Loft.Landing,room.Loft.Level+.85f,true);
                    ++halls;
                }
            }
            Require(halls > 0,"No elevated room tested for shelter");

            void Test(Point at, float y, bool under)
            {
                shop.PlaceAtTable(new V(at.X,y,at.Z),V.UnitX,V.UnitZ);
                var piece = shop.Take();
                var fit = new Rendering.ChunkCorners(piece,rows,cloth,land);
                var bare = new Rendering.ChunkCorners(piece,rows,cloth,null);
                for (int i = 0; i < piece.Vertices.Length; ++i)
                {
                    var a = fit[i];
                    var b = bare[i];
                    int mark = under ? Rendering.DistrictCorner.Roofed : 0;
                    Require(a.Pigment == (b.Pigment | mark) && a.Detail == b.Detail &&
                            a.LeafFlex == b.LeafFlex && a.Material == b.Material &&
                            a.Normal == b.Normal && a.Position == b.Position,
                            "Roof mark disagrees with the room or changed a surface");
                }
            }
        }

        // Same wall, course spacing and high cross-section. Slide a single
        // return off the joint without moving the listener or opening.
        internal static void UpperCourses()
        {
            var span = new Point(6.65f, .65f);
            var rise = new Point(.65f, 6.65f);
            var main = new Block(new Point(0, 24), span, 24);
            var west = new Block(new Point(-6, 30), rise, 22);
            Yard Bay(float x) => new Yard(walls: new[] { main, west, new Block(new Point(x, 30), rise, 22) });
            var held = Bay(6);
            var free = Bay(8);
            Block cap = held.FittedWalls()[0];
            Require(held.Walls[0].Equals(main) && free.FittedWalls()[0].Equals(main) &&
                    cap.Center.Equals(main.Center) && cap.Half.Equals(main.Half) &&
                    MathF.Abs(cap.Top - 29.2f) < .001f && held.FittedWalls()[1].Equals(west) &&
                    held.Works.Entrance.Equals(free.Works.Entrance), "upper courses changed the survey or lost a return");

            float Height(Yard site)
            {
                var workshop = new Workshop(site);
                workshop.SurveyWalls();
                int walls = 0;
                foreach (var rest in workshop.MasonrySteps())
                {
                    Require(rest == null, "part of an unfinished wall was published");
                    walls++;
                }
                Require(walls == site.FinishedWalls.Count, "cannot pause loading between fitted walls");
                var mesh = workshop.Take();
                CheckMesh(mesh);
                return mesh.Vertices.Where(v => MathF.Abs(v.X) < 4 && MathF.Abs(v.Z - 24) < .65f)
                    .Max(v => v.Y);
            }
            Require(MathF.Abs(Height(held) - cap.Top) < .001f && MathF.Abs(Height(free) - main.Top) < .001f,
                    "coping misses its contact surface");

            var from = new Point(0, 22);
            var to = new Point(0, 26);
            void Check(Yard site, float y, bool clear)
            {
                var scene = new AcousticScene(from, y, 0);
                var call = new SoundContact(Cue.Bird, to, y).Screened(site, scene);
                Require((call.Obstruction == 0) == clear &&
                        new Life.Ground(site, false).Visible(from, y, to, y) == clear,
                        "masonry disagrees with sight or acoustic screen");
            }
            Check(held, 26, false);
            Check(free, 26, true);
            Check(held, 30, true);
            Check(free, 2, false);

            // Hold the same returns. Only the measured height of the
            // adjoining run changes. Its last course can carry one more
            // coping thickness, without replacing the breast of the wall.
            var bank = new Block(main.Center, main.Half, 18.5f);
            var right = new Block(new Point(6, 30), rise, bank.Top);
            var left = new Block(west.Center, rise, bank.Top);
            var run = new Block(new Point(12, 24), span, 22);
            var low = new Yard(walls: new[] { bank, left, right, new Block(run.Center, span, 16) });
            var tied = new Yard(walls: new[] { bank, left, right, run });
            var lone = new Yard(walls: new[] { bank, left, new Block(new Point(-6, 18), rise, 22), run });
            var reversed = new Yard(walls: new[] { run, right, left, bank });
            float crown = bank.Top + 2 * Stonework.Thickness;
            Require(MathF.Abs(low.FittedWalls()[0].Top - bank.Top - Stonework.Thickness) < .001f &&
                    MathF.Abs(tied.FittedWalls()[0].Top - crown) < .001f &&
                    MathF.Abs(Height(tied) - crown) < .001f && tied.Walls[0].Equals(bank) &&
                    reversed.FittedWalls()[3].Equals(tied.FittedWalls()[0]) &&
                    tied.FittedWalls()[1].Equals(low.FittedWalls()[1]) &&
                    lone.FittedWalls()[0].Equals(bank), "upper bond ignored its load or raised the free end");
            Check(low, 20.5f, true);
            Check(tied, 20.5f, false);
            Check(lone, 20.5f, true);
        }

        static void Clearances(Yard yard, Chunk[] chunks)
        {
            var gate = yard.Works.Entrance;
            int stone = 0;
            for (int i = 0; i < chunks.Length; i++)
                if (chunks[i].CastsShadow) stone = i;
            foreach (var v in chunks[stone].Vertices)
            {
                var d = new Point(v.X,v.Z)-gate.Center;
                Require(MathF.Abs(d.Dot(gate.Outward)) > 1.15f ||
                        MathF.Abs(d.Dot(gate.Outward.Right)) >= gate.HalfWidth || v.Y >= gate.Base+2.15f,
                        "stone or foliage crossed the working opening");
            }
            var ground = chunks[5];
            var tree = yard.Trees[0];
            var f = yard.Farm;
            for (int i = 0; i < ground.Vertices.Length; i++)
            {
                var v = ground.Vertices[i];
                var p = new Point(v.X,v.Z);
                var h = p-yard.Port.Landing;
                Require(MathF.Abs(h.X) > Harbor.PierHalfWidth || h.Z < -yard.Port.Harbor.PierLength || h.Z > .38f,
                        "growth through the landing");
                if (v.Material != 4) continue;
                float travel = .111f*ground.LeafFlex[i]/255;
                Require(p.Distance(tree.At) >= .039f*tree.Height+travel,"gust through a tree trunk");
                Require(MathF.Abs(p.X-f.Crop.X) >= 1.25f+travel || p.Z < f.Gate.Z || p.Z > f.Far.Z,
                        "growth in the drill");
                var pen = p-f.Shelter;
                Require(MathF.Abs(pen.Dot(f.Outward)) >= 2.11f+travel ||
                        MathF.Abs(pen.Dot(f.Outward.Right)) >= 1.51f+travel,"growth through the fold");
            }
            var door = yard.Plots[0].Door;
            foreach (var v in chunks[6].Vertices)
            {
                var d = new Point(v.X,v.Z)-door;
                Require(MathF.Abs(d.X) >= .56f || d.Z < -1.1f || d.Z > 0 || v.Y < .1f || v.Y >= 2.215f,
                        "window, awning or board obstructs the doorway");
            }
        }

        internal static void Run(IngredientLibrary library, Action<IIsland,IReadOnlyList<Chunk>> observe = null)
        {
            var original = Contents(library);
            YardChecks(library);
            // Survey one actual landfall. The scene checks can consume these
            // exact batches without fitting them or reading a chart twice.
            var island = Surveyor.Survey(7,1,null,default);
            CheckWallPages(island);
            CheckRoadCorners(island.Atlas);
            CheckPilotSurvey(island);
            RockSurvey(island);
            var chunks = District.Build(island,library).ToArray();
            Require(chunks.Length >= 10 && chunks[1].Group == 1 && chunks[4].Group == 2 && chunks[7].Group == 3,
                    "incomplete surveyed district");
            foreach (var batch in chunks) CheckMesh(batch);
            CheckSetting(island);
            CheckHouseCover(island,library);
            CheckGroundFolds(chunks);
            CheckPasture(island,chunks.First(c => c.Waterline.Length > 0));
            Planted(island,chunks[3],library,p => island.Sample(p).Y,240);
            CheckWater(island,chunks[4]);
            CheckWaterSheet(island,library);
            CheckPetals(library);
            CheckPollination(island);
            CheckSections(chunks,island,library);
            var bearings = new Workshop(island);
            bearings.BearingBeds(island.Works);
            var runner = bearings.Take();
            CheckMesh(runner);
            var works = island.Works;
            Point rail = works.Pan - works.Ballast;
            int polished = 0;
            foreach (var v in runner.Vertices)
            {
                var at = new Point(v.X, v.Z);
                if (at.Distance(works.Latch) < .7f) continue;
                Point delta = at - works.Ballast;
                float along = delta.Dot(rail.Unit);
                Require(MathF.Abs(delta.Dot(rail.Unit.Right)) <= Foundations.RunnerHalf + .001f &&
                        along >= -Foundations.BallastHalf - .001f &&
                        along <= rail.Length - Foundations.PanHalf + .001f &&
                        v.Y <= works.Lock.Base + Foundations.Lip + .001f, "runner leaves contact strip");
                if (v.Material == 2 && MathF.Abs(v.Y - works.Lock.Base - Foundations.Lip) < .001f) polished++;
            }
            Require(polished > 0 && runner.Indices.Length < 900, "missing or over-budget runners");
            CheckRodCovers(island);
            observe?.Invoke(island,chunks);
            Require(original.AsSpan().SequenceEqual(Contents(library)),"placements mutated shared ingredients");
            Console.WriteLine($"Surveyed district {island.Seed}, {chunks.Sum(c => c.Indices.Length)/3} triangles.");
        }

        // A top at the right elevation on flat ground can cut across a
        // slope, or stop short of the cheek. Measure the finished covers
        // separately from the original runner and crank footprint.
        internal static void CheckRodCovers(IIsland island)
        {
            var w = island.Works;
            var shop = new Workshop(island);
            var bed = new CoastProbe(shop.Landscape().First(),w.Lock.Center);
            shop.LinkCovers(w);
            var covers = shop.Take();
            CheckMesh(covers);
            Require(covers.Indices.Length <= 900*3, "linkage cover budget");
            var skin = new CoastProbe(covers,w.Lock.Center);
            void Flush(V p)
            {
                float rise = p.Y - bed.Height(new Point(p.X,p.Z));
                Require(rise >= .0003f && rise <= Foundations.Lip + .0001f,
                        $"cover on {island.Seed} at {p} stands {rise*1000:F2} mm above its bed");
            }
            V Corner(int i) => At(covers.Vertices[covers.Indices[i]]);
            for (int i = 0; i < covers.Indices.Length; i += 3)
            {
                V a = Corner(i), b = Corner(i+1), c = Corner(i+2);
                Flush(a); Flush(b); Flush(c); Flush((a+b+c)/3);
                Flush((a+b)*.5f); Flush((b+c)*.5f); Flush((c+a)*.5f);
            }

            // Sweep the middle and both shoulders every 25 mm. Include
            // the sockets, but count only the run exposed on the slope.
            float length = 0;
            void Run(Point a, Point b, bool exposed = true)
            {
                Point delta = b-a;
                int n = (int)MathF.Ceiling(delta.Length/.025f);
                V previous = default;
                for (int i = 0; i <= n; ++i)
                for (int side = -1; side <= 1; ++side)
                {
                    Point p = a + delta*(i/(float)n) + delta.Unit.Right*(side*.12f);
                    Flush(new V(p.X,skin.Height(p),p.Z));
                    if (side != 0 || !exposed) continue;
                    V sample = new V(p.X,bed.Height(p),p.Z);
                    if (i > 0) length += V.Distance(previous,sample);
                    previous = sample;
                }
            }
            Point Cheek(Portal g, Point source)
            {
                Point u = g.Outward.Right;
                float side = (source-g.Center).Dot(u) < 0 ? -1 : 1;
                return g.Center + u*(side*(g.HalfWidth+.35f));
            }
            void Jamb(Point a, Point toe, Point normal)
            {
                Point face = toe+normal*(Stonework.Thickness*.5f);
                Run(a,face);
                Run(face,face-normal*.04f,exposed:false);
            }
            Jamb(w.Pan+w.Lock.Outward*Foundations.PanHalf,Cheek(w.Lock,w.Pan),-w.Lock.Outward);
            Point d = w.Sluice.Outward;
            Jamb(w.Plate+d*Foundations.PlateHalf,Cheek(w.Sluice,w.Plate),-d);
            Point toe = Cheek(w.Sluice,w.Latch);
            Point pivot = w.Latch-d*.14f;
            Point elbow = toe+d*(pivot-w.Sluice.Center).Dot(d);
            Point edge = pivot+(elbow-pivot).Unit*.279f;
            Run(pivot+(elbow-pivot).Unit*.002f,edge,exposed:false);
            Run(edge,elbow);
            Jamb(elbow,toe,d);
            Console.WriteLine($"Link covers {covers.Indices.Length/3} triangles, {length:F3} m exposed on three beds.");
        }

        static void YardChecks(IngredientLibrary library)
        {
            var yard = new Yard();
            Reject(() => District.Build(yard,null).First(),"district without a library");
            Reject(() => new Chunk(0,new Vertex[2],Array.Empty<int>(),new byte[1]),"partial wind weights");
            Reject(() => new Chunk(0,new Vertex[2],Array.Empty<int>(),leafCorners:new byte[1]),"partial leaf corners");
            var built = District.Build(yard,library).ToArray();
            var study = District.Build(yard).ToArray();
            int masonry = Array.FindLastIndex(built,c => c.CastsShadow);
            var plainMasonry = study.Last(c => c.CastsShadow);
            Require(built.Take(8).Select(c => c.Group).SequenceEqual(new byte[] { 0,1,0,0,2,0,0,3 }) &&
                    masonry > 8 && built[masonry].Group == 0,"district owners");
            foreach (var batch in built) CheckMesh(batch);
            CheckWater(yard,built[4]);
            CheckStrand(library,built);
            CheckBeds(library);
            CheckUndergrowth(library);
            foreach (int i in new[] { 1,2,3,4,7 }) Require(Same(built[i],study[i]),"support, water or drive changed");
            var fleet = library.Fleet(yard.Port.Harbor).ToArray();
            Require(Same(built[0],fleet[0]) && ReferenceEquals(built[1],fleet[1]),"ship frame or launch ownership");
            bool Fitted(int i, string family, string prefix) => library.Load(family).Models.Any(
                model => model.Name.StartsWith(prefix,StringComparison.Ordinal) && Find(built[i],model,out _,out _));
            Require(Fitted(5,"skerries","outcrop-"),"missing fitted outcrop");
            Require(Fitted(masonry+1,"skerries","outcrop-"),"hard bed left no exposed stone");
            Require(Fitted(masonry,"ashlar","block-") &&
                    !library.Load("ashlar").Models.Any(m => Find(plainMasonry,m,out _,out _)),"cut stone identity");
            // The forest draws every trunk and crown from the same stems. A
            // second copy here would stand inside it.
            Require(!built.Any(c => c.Bark) && !Enumerable.Range(8,masonry-8).Any(i =>
                    Fitted(i,"bower","near-") || Fitted(i,"bower","far-")),"the wood is drawn twice");
            Planted(yard,built[3],library,p => BedHeight(built[3],new V(p.X,0,p.Z)),8);
            foreach (string name in new[] { "casement","loft","awning","inn","fishmonger" })
                Require(Fitted(6,"houses",name),"missing fitted " + name);
            var fronds = library.Load("bower").Models.Where(m => m.Name.StartsWith("frond-",StringComparison.Ordinal)).ToArray();
            Require(fronds.Count(part => Rooted(yard,built[3],built[5],part)) > 0,"no frond rooted on a curved bank");
            JointRoots(built[masonry]);
            Clearances(yard,built);
            var worn = District.Build(new Yard(ruinWear:1),library).ToArray();
            Ruins(library,yard,built[masonry],built[masonry-1],worn.Last(c => c.CastsShadow));
            int Hanging(Chunk c) => c.Vertices.Count(v => v.Material == 4 && v.Y > 3.5f);
            Require(Hanging(built[masonry]) > Hanging(worn.Last(c => c.CastsShadow)) && Same(built[7],worn[7]),
                    "worn ruin canopy or independent wheel");

            var dry = District.Build(new Yard(rain:0),library).ToArray();
            SeasonalCover(yard,built,dry);
            HouseWeather(built[6],dry[6]);
            Require(!Same(dry[5],built[5]) && !fronds.Any(part => Find(dry[5],part,out _,out _)),
                    "sheltered ground did not respond to rain");
            for (int i = 0; i < 8; i++)
                if (i != 5 && i != 6) Require(Same(built[i],dry[i]),"rain changed unrelated batch " + i);
            // The ivy and the stone under it come last, after whatever the
            // rain has let climb the houses.
            int walls = Array.FindLastIndex(dry,c => c.CastsShadow);
            Require(Same(built[masonry],dry[walls]) && Same(built[masonry-1],dry[walls-1]),"rain moved the masonry");
            int Climbing(Chunk[] all, int end) => all.Take(end-1).Skip(8).Sum(c => c.LeafCorners.Length/4);
            Require(Climbing(built,masonry) > Climbing(dry,walls),"a dry wall kept its climbers");
            var vacant = District.Build(new Yard(vacant:true),library).ToArray();
            CheckSetts(built,vacant);
            var houses = library.Load("houses");
            foreach (string name in new[] { "russets", "pears", "greens" })
                Require(Fitted(6, "houses", name) && !Find(vacant[6], houses.Model(name), out _, out _),
                        "produce did not follow stall occupancy");
            Require(Find(vacant[6],houses.Model("shutter"),out _,out _) &&
                    !Find(vacant[6],houses.Model("casement"),out _,out _) &&
                    vacant.Length > masonry && Same(vacant[masonry],built[masonry]),"vacancy crossed ownership");
            for (int i = 8; i < masonry; i++)
                Require(Same(vacant[i],built[i]),"vacancy crossed the wood");
            int triangles = built.Sum(c => c.Indices.Length)/3;
            int bytes = built.Sum(c => c.Vertices.Length*40+c.Indices.Length*4+c.LeafFlex.Length+c.LeafCorners.Length);
            Require(triangles < 400000 && bytes < 24<<20,"district yard budget");
            Console.WriteLine($"District yard {triangles} triangles, {bytes} bytes, six families, rain and vacancy controls.");
        }
    }
}
