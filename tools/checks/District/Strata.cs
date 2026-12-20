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
            internal Bank(float strength, float wind = 0)
            {
                this.strength = strength;
                this.wind = wind;
            }

            public Bedrock RockAt(Point p)
            {
                if (p.X > 65 && p.Z > 24 && p.Z < 88) return new Bedrock(strength,.61f,.85f);
                return new Bedrock(.4f,p.Distance(Trees[1].At) < 7 ? wind : .5f,0);
            }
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
            int stains = 0;
            for (int i = 0; i < hard[3].Vertices.Length; ++i)
            {
                ref readonly var a = ref hard[3].Vertices[i];
                ref readonly var b = ref soft[3].Vertices[i];
                Require(At(a) == At(b) && Normal(a) == Normal(b),"resistance displaced a bearing");
                if (a.R == b.R && a.G == b.G && a.B == b.B) continue;
                Require(a.X > 65 && a.Z > 24 && a.Z < 88,"colour escaped the changed bed");
                ++stains;
            }
            static Chunk Rock(Chunk[] chunks) =>
                chunks.Single(c => !c.CastsShadow && c.Group == 0 && c.LeafCorners.Length == 0);
            int High(Chunk rock) => rock.Vertices.Count(v => v.X > 65 &&
                v.Y-bank.Sample(new Point(v.X,v.Z)).Y > .62f);
            Chunk ledge = Rock(hard);
            CheckMesh(ledge);
            int caps = High(ledge), weak = High(Rock(soft));
            Require(caps > weak && stains > 10,"hard strata did not survive stripping");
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
                    Require(MathF.Abs(root.Y+.022f-BedHeight(chunks[3],root)) < .001f,
                            "floating understorey");
                    var key = new Point(MathF.Round(p.X*100),MathF.Round(p.Z*100));
                    plants.TryGetValue(key,out float height);
                    plants[key] = MathF.Max(height,c.Vertices[i+2].Y-root.Y);
                }
                return plants;
            }
            var sheltered = Grove(hard);
            var exposed = Grove(wind);
            var shared = sheltered.Keys.Intersect(exposed.Keys).ToArray();
            Require(Same(hard.First(c => c.Bark),wind.First(c => c.Bark)),"wind moved a trunk");
            Require(shared.Length > 0 && shared.All(p => sheltered[p] > exposed[p]+.01f),
                    $"lost shelter response at {shared.Length} common roots");
            Console.WriteLine($"Bank corners over 62 cm {weak} to {caps}, growth " +
                $"{shared.Average(p => sheltered[p]-exposed[p]):F2} m taller in shelter.");
        }
    }
}
