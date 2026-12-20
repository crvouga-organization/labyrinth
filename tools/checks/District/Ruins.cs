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
        static void Ruins(IngredientLibrary library, Yard yard, Chunk wall, Chunk foliage, Chunk worn)
        {
            foreach (var cut in library.Load("ashlar").Models)
            {
                CheckMesh(cut.Geometry);
                Require(cut.Min.Y == 0 && cut.Max.Y == .295f &&
                        MathF.Max(-cut.Min.X,cut.Max.X) <= .63f && MathF.Max(-cut.Min.Z,cut.Max.Z) <= .215f &&
                        cut.Geometry.Indices.Length <= 64*3,"damaged ashlar changed its course or budget");
            }

            // Empty air between the two arch rings lets a shutter rise.
            // Both rear faces of the spandrels must close above the opening,
            // or the second arch floats against the sky when approached.
            var gate = yard.Works.Entrance;
            foreach (int side in new[] { -1,1 })
            {
                int sides = 0;
                foreach (var p in wall.Vertices)
                {
                    var d = new Point(p.X,p.Z)-gate.Center;
                    if (MathF.Abs(d.Dot(gate.Outward)-side*.84f) < .001f &&
                        MathF.Abs(d.Dot(gate.Outward.Right)) < .4f && p.Y > gate.Base+4.7f &&
                        side*new Point(p.NX,p.NZ).Dot(gate.Outward) < -.99f) sides++;
                }
                Require(sides >= 4,"missing rear surface of the arch");
            }

            // Keep the eroded upper contour in its original bearing after
            // stripping away growth by changing only the wear at the ruin.
            static V[] Crest(Chunk c) => c.Vertices.Where(v => v.Material == 0 && v.Y > 5.54f &&
                v.NY > .87f && MathF.Abs(v.X) > 5).Select(v => At(v)).ToArray();
            var crest = Crest(wall);
            Require(crest.Length > 0 && crest.Max(v => v.Y) == 6 && crest.Min(v => v.Y) < 5.91f &&
                    crest.SequenceEqual(Crest(worn)),"wear changed a bearing or lost the chipped contour");

            int rooted = 0;
            Require(foliage.CastsShadow && foliage.LeafCorners.Length > 0,"missing ruin foliage");
            for (int i = 0; i < foliage.Vertices.Length; i++)
            {
                ref readonly var leaf = ref foliage.Vertices[i];
                var d = new Point(leaf.X,leaf.Z)-gate.Center;
                float travel = .111f*foliage.LeafFlex[i]/255;
                Require(MathF.Abs(d.Dot(gate.Outward)) > 1.15f+travel ||
                        MathF.Abs(d.Dot(gate.Outward.Right)) >= gate.HalfWidth+travel ||
                        leaf.Y >= gate.Base+2.15f+travel,"climber in a working opening");
                if (i%4 != 0) continue;
                V root = (At(leaf)+At(foliage.Vertices[i+1]))*.5f;
                if (root.Y < .75f) continue;
                Require(wall.Vertices.Any(v => v.Material == 0 && V.Distance(At(v),root) < .021f),
                        "climber detached from its stem");
                rooted++;
            }
            Require(rooted > 0,"no hanging shoots on wet stone");
        }
    }
}
