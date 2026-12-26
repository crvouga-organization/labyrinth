using System;
using System.Linq;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static Labyrinth.Checks.Program;
using V = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        // On the same graded slope, change only the pre-settlement level.
        // The sill and corner post cannot move when a footing gets deeper.
        static void HouseBank(Workshop art, Chunk bank, IngredientLibrary stock)
        {
            // A narrow channel on 8147427626743219374 left 30 cm of
            // air beneath a stone with all four corners below the soil.
            Require(art.TestHollow(0) && !art.TestHollow(.30f),
                    "four supported corners bridged a hollow in the bank");
            V heel = new V(68.72f,4.1f,40.72f);
            var deep = new LayerMap<LandCell>(new LandCell[SurveyGrid.Count]);
            var cut = new LayerMap<LandCell>(Enumerable.Repeat(
                new LandCell { BedCm = 510 },SurveyGrid.Count).ToArray());
            var first = art.TestBank(heel,deep,true);
            var second = art.TestBank(heel,cut,true);
            Require(MathF.Abs(first.Vertices.Min(v => v.Y)+.12f) < .001f &&
                    second.Vertices.Min(v => v.Y) > 2.4f &&
                    MathF.Abs(first.Vertices.Max(v => v.Y)-second.Vertices.Max(v => v.Y)) < .0001f,
                    "the original bank moved the house or left a post in the fill");

            var faced = art.TestBank(heel,deep,false);
            var stones = art.TestPitching();
            var bare = art.TestBank(heel,cut,false);
            Require(stones != null && !stones.CastsShadow && art.TestPitching() == null,
                    "the stonework joined the house batch or spread onto cut ground");
            CheckMesh(stones);
            var previous = art.TestBank(heel,null,false);
            Require(previous.Vertices.SequenceEqual(bare.Vertices) &&
                    previous.Indices.SequenceEqual(bare.Indices),
                    "a survey without the original terrain invented a retaining bank");
            CheckMesh(faced);
            CheckMesh(bare);
            Require(MathF.Abs(faced.Vertices.Min(v => v.Y)+.18f) < .001f &&
                    bare.Vertices.Min(v => v.Y) > 2.4f &&
                    MathF.Abs(faced.Vertices.Max(v => v.Y)-bare.Vertices.Max(v => v.Y)) < .0001f,
                    "the bearing beneath the wall stopped at its dressed face");
            var worn = new Workshop(new Yard(ruinWear:.9f),new DistrictParts(stock));
            _ = worn.Landscape().First();
            var path = worn.TestBank(heel,deep,false);
            var pitched = stones.Vertices;
            Require(pitched.Length > 30 && stones.Indices.Length <= 40*10*3 &&
                    path.Indices.Length == faced.Indices.Length && worn.TestPitching() == null &&
                    art.TestPitching() == null && pitched.All(v => v.X < heel.X-1),
                    "the bank lost its stone, covered an approach or exceeded the stone budget");
            var basalt = new LayerMap<LandCell>(Enumerable.Repeat(
                new LandCell { Rock = Lithology.Basalt },SurveyGrid.Count).ToArray());
            var dark = art.TestBank(heel,basalt,false);
            var local = art.TestPitching();
            Require(pitched.Select(v => At(v)).SequenceEqual(local.Vertices.Select(v => At(v))) &&
                    pitched.Average(v => v.R) > local.Vertices.Average(v => v.R) &&
                    faced.Vertices.SequenceEqual(dark.Vertices),
                    "the local rock moved the bank or re-dressed the existing building");
            float high = 0, low = 0;
            foreach (var v in pitched)
            {
                float relief = v.Y-art.FittedAt(At(v));
                high = MathF.Max(high,relief);
                low = MathF.Min(low,relief);
            }
            Require(low < -.01f && high > .01f && high < .035f && pitched.All(v => v.NY > 0) &&
                    MathF.Abs(art.FittedAt(heel)-BedHeight(bank,heel)) < .001f,
                    "the bank moved or the edge of a stone was left unburied");
        }
    }
}

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        internal float FittedAt(V p) => HouseBed(p);
        internal Chunk TestPitching() => TakeBank();

        internal bool TestHollow(float drop)
        {
            // Keep the original yard sample and the four endpoints.
            // Only the common vertex of these ground triangles moves.
            V p = new V(8,0,26), u = X*.361f, n = Z*.169f;
            var points = new[] { p-u-n,p+u-n,p+u+n,p-u+n,p-Y*drop };
            var faces = new[] { 0,4,1, 1,4,2, 2,4,3, 3,4,0 };
            var ground = new Chunk(0,points.Select(q => new Vertex(q,Y,0,Earth)).ToArray(),faces);
            var cells = new int[16];
            Array.Fill(cells,faces.Length,6,10);
            var old = townGrid;
            townGrid = new GroundGrid(ground,new[] { 6f,7,9,10 },new[] { 24f,25,27,28 },
                cells,new Surface[cells.Length],new bool[cells.Length]);
            PitchStone(p,Z,X,.72f,.336f,.62f,0xb38a64,island.Seed,0);
            townGrid = old;
            return TakeBank() != null;
        }

        internal Chunk TestBank(V p, LayerMap<LandCell> before, bool post)
        {
            var old = geology;
            geology = before;
            if (post) Shoe(p,0xb38a64);
            else Footing(p,-X,1.55f,island.Seed,.21f);
            geology = old;
            return Take();
        }
    }
}
