using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        static void RockSurvey(SurveyedIsland island)
        {
            FittedBank();
            RockContacts();
            ExposedBank();
            RockShelter();
            SurveyFold();
            CheckSmallCrossings();
            // Cross the shared diagonal of a four-metre cell. The east
            // vertex carries eroded rock and the north one a deposit.
            var hill = new Terrain(0,0,default,default);
            int sw = Terrain.Index(new Point(-4,-4));
            ref var east = ref hill.Cells[sw+1];
            east.Bed = 300;
            east.Rock = 420;
            east.Resistance = 204;
            east.Exposure = 102;
            hill.Cells[sw+Terrain.Size].Bed = 64;
            var p = new Point(-1,-3);
            var q = new Point(-3,-1);
            var stone = hill.RockAt(p);
            Require(MathF.Abs(stone.Loss-.6f) < 1e-6f && MathF.Abs(hill.RockAt(q).Loss+.32f) < 1e-6f &&
                    stone.Resistance == .4f && stone.Exposure == .2f,"rock triangle or centimetre units");
            var bed = hill.Sample(p);
            east.Resistance = 51;
            Require(hill.RockAt(p).Resistance == .1f && hill.Sample(p).Equals(bed) &&
                    hill.RockAt(q).Resistance == 0,"resistance changed the ground or the opposite face");

            // A port may be rotated away from north. A world-space query
            // still retrieves the original survey, before any earthworks.
            IRockSurvey chart = island;
            var drift = chart.PrevailingWind;
            var north = island.Frame.North;
            Require(MathF.Abs(drift.Length-1) < .0002f && MathF.Abs(north.X) > .05f &&
                    new Point(drift.Dot(north.Right),drift.Dot(north)).Distance(island.Land.Wind) < .0002f,
                    "wind lost the survey bearing or included port translation");
            int at = Terrain.Index(island.Frame.ToGeographic(island.Port.Center));
            ref readonly var raw = ref island.Land.Cells[at];
            var mounted = chart.RockAt(island.Frame.ToWorld(Terrain.At(at)));
            Require(MathF.Abs(raw.Resistance/255f-mounted.Resistance) < .0001f &&
                    MathF.Abs(raw.Exposure/255f-mounted.Exposure) < .0001f &&
                    MathF.Abs((raw.Rock-raw.Bed)*.01f-mounted.Loss) < .0001f,
                    "rock sample lost its geographical frame");
        }

        // The ordinary yard also exercises the historic pages without
        // geological samples. Here all three have the same eastern scarp
        // and a western grove, with no changes to the occupied survey.
        sealed class Bank : Yard, IRockSurvey
        {
            readonly float strength, wind;
            public Point PrevailingWind { get; }
            internal Bank(float strength, float wind = 0, float east = 1, Block[] walls = null)
                : base(walls:walls)
            {
                this.strength = strength;
                this.wind = wind;
                PrevailingWind = new Point(east,0);
            }

            public Bedrock RockAt(Point p)
            {
                if (p.X > 65 && p.Z > 24 && p.Z < 88) return new Bedrock(strength,.61f,.85f);
                return new Bedrock(.4f,p.Distance(Trees[1].At) < 7 ? wind : .5f,0);
            }
        }

        // Compare the same trunks under a reversed historical bearing.
        // Fit the wood alone to keep the crowns separate from bushes.
        static void CheckGrowth(IngredientLibrary library)
        {
            var parts = new DistrictParts(library);
            var grove = new Bank(1);
            // A pair straddles a grid boundary. The shorter tree gives
            // more ground. A third, outside their reach, stays vertical.
            var gap = Workshop.ClearSky(new[] {
                new Stem(new Point(-1,1),6,23), new Stem(new Point(1,1),9,47), grove.Trees[0]
            });
            Require(gap[0].X < -gap[1].X && gap[1].X > 0 && gap[0].Z == 0 && gap[2].Squared == 0,
                    "crown competition crossed open ground or missed a neighbour");
            var stem = grove.Trees[1];
            var bed = grove.Sample(stem.At);
            (Chunk wood, Chunk crown) Stand(float exposure, float bearing)
            {
                var shop = new Workshop(new Bank(1,exposure,bearing),parts);
                shop.SurveyWalls();
                var wood = shop.Woodland().ToArray();
                var trunk = Array.FindIndex(wood,c => c.Bark && c.Vertices[0].X < 0);
                Require(trunk >= 0 && wood[trunk+1].LeafCorners.Length > 0,"missing test crown");
                var crown = wood[trunk+1];
                CheckMesh(wood[trunk]);
                CheckMesh(crown);
                Require(MathF.Abs(crown.Vertices.Max(p => p.Y)-bed.Y-stem.Height) < .0001f,
                        "a wind-shaped tree lost its survey height");
                return (wood[trunk],crown);
            }
            var calm = Stand(0,1);
            var lee = Stand(0,-1);
            var east = Stand(1,1);
            var west = Stand(1,-1);
            Require(Same(calm.wood,lee.wood) && Same(calm.crown,lee.crown),
                    "the prevailing wind reached a sheltered tree");
            float Centroid(Chunk part) => part.Vertices.Average(p => p.X);
            float sway = Centroid(east.crown)-Centroid(west.crown);
            Require(sway > .53f && Centroid(east.wood) > Centroid(west.wood)+.24f,
                    "an exposed wood did not grow leeward");
            // The low ring stays registered even as the crown changes.
            foreach (var trunk in new[] { east.wood,west.wood })
                Require(calm.wood.Vertices.Take(4).SequenceEqual(trunk.Vertices.Take(4)),
                        "wind shifted the root collar");
            var wall = new Block(stem.At+new Point(1.88f,0),new Point(.42f,4),11);
            var packed = new Workshop(new Bank(1,1,1,new[] { wall }),parts);
            packed.SurveyWalls();
            var fitted = packed.Woodland().ToArray();
            Require(east.crown.Vertices.Any(v => wall.Contains(new Point(v.X,v.Z))),
                    "the exposed control does not reach the wall");
            foreach (var chunk in fitted)
            {
                CheckMesh(chunk);
                for (int i = 0; i < chunk.Vertices.Length; ++i)
                {
                    var v = chunk.Vertices[i];
                    float travel = chunk.Bark ? 0 : chunk.LeafFlex[i]*.111f/255;
                    Require(!wall.Contains(new Point(v.X,v.Z),travel),"wood or foliage grew through stone");
                }
            }
            Console.WriteLine($"Reversing the prevailing wind shifted exposed foliage {sway:F2} m.");
        }

        static void CheckBeds(IngredientLibrary library)
        {
            var bank = new Bank(1);
            var hard = District.Build(bank,library).ToArray();
            var soft = District.Build(new Bank(0),library).ToArray();
            var wind = District.Build(new Bank(1,1),library).ToArray();
            foreach (int i in new[] { 0,1,2,4,5,6,7 })
                Require(Same(hard[i],soft[i]) && Same(hard[i],wind[i]),"geology moved the port");
            Require(Same(soft.Last(c => c.CastsShadow),hard.Last(c => c.CastsShadow)),
                    "rock resistance moved the gate");
            Require(hard[3].Indices.AsSpan().SequenceEqual(soft[3].Indices),"resistance changed ground topology");
            // The ground carries measured facts in place of paint, and this
            // chart has no surveyed bed to read them from. GroundFactChecks
            // holds a layered island's bare rock to its own cells.
            Require(Same(hard[3],soft[3]),"resistance displaced a bearing or leaked into its facts");
            static Chunk Rock(Chunk[] chunks) =>
                chunks.Single(c => !c.CastsShadow && c.Group == 0 && c.LeafCorners.Length == 0);
            int High(Chunk rock) => rock.Vertices.Count(v => v.X > 65 &&
                v.Y-bank.Sample(new Point(v.X,v.Z)).Y > .62f);
            Chunk ledge = Rock(hard);
            CheckMesh(ledge);
            int caps = High(ledge), weak = High(Rock(soft));
            Require(caps > weak,"hard strata did not survive stripping");
            // Recover both ends of exposed cross sections independently
            // against their supporting triangles, after vertex compaction.
            int rear = 0, toe = 0;
            foreach (var v in ledge.Vertices)
            {
                if (rear >= 5 && toe >= 5) break;
                if (v.X < 65 || v.Y >= bank.Sample(new Point(v.X,v.Z)).Y) continue;
                float depth = BedHeight(hard[3],At(v))-v.Y;
                if (MathF.Abs(depth-.17f) < .001f) ++rear;
                if (MathF.Abs(depth-.23f) < .001f) ++toe;
            }
            Require(rear >= 5 && toe >= 5,"ledge disconnected from bank");

            // A larger sweep can lose a neighbouring site. Compare only
            // the same rooted plants, using each plant's highest spray.
            Dictionary<Point,float> Grove(Chunk[] chunks)
            {
                var plants = new Dictionary<Point,float>();
                foreach (var c in chunks.Where(c => c.CastsShadow && c.LeafCorners.Length > 0))
                for (int i = 0; i < c.Vertices.Length; i += 4)
                {
                    var root = (At(c.Vertices[i])+At(c.Vertices[i+1]))*.5f;
                    var p = new Point(root.X,root.Z);
                    if (p.Distance(bank.Trees[1].At) > 6 || root.Y > bank.Sample(p).Y+.27f) continue;
                    Require(MathF.Abs(root.Y+.022f-BedHeight(hard[3],root)) < .001f,
                            "floating understorey");
                    var key = new Point(MathF.Round(p.X*100),MathF.Round(p.Z*100));
                    plants.TryGetValue(key,out float height);
                    plants[key] = MathF.Max(height,c.Vertices[i+2].Y-root.Y);
                }
                return plants;
            }
            // The district leaves its woods to the forest. Ask the recipe for
            // the thicket itself, on the same bank as above.
            var parts = new DistrictParts(library);
            Chunk[] Thicket(Bank site)
            {
                var shop = new Workshop(site,parts);
                _ = shop.Landscape().ToArray();
                return shop.Woodland().ToArray();
            }
            var sheltered = Grove(Thicket(bank));
            var exposed = Grove(Thicket(new Bank(1,1)));
            var shared = sheltered.Keys.Intersect(exposed.Keys).ToArray();
            CheckGrowth(library);
            Require(shared.Length > 0 && shared.All(p => sheltered[p] > exposed[p]+.01f),
                    $"lost shelter response at {shared.Length} common roots");
            Console.WriteLine($"Bank corners over 62 cm {weak} to {caps}, growth " +
                $"{shared.Average(p => sheltered[p]-exposed[p]):F2} m taller in shelter.");
        }
    }
}
