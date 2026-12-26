using System;
using System.Numerics;
using System.Linq;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using static Labyrinth.Checks.Program;
using V = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        static V At(in Vertex v) => new V(v.X,v.Y,v.Z);
        static V Normal(in Vertex v) => new V(v.NX,v.NY,v.NZ);

        // Recover a placement independently from four non-coplanar corners.
        // A lookalike or an unchanged count alone cannot pass this test.
        static bool Find(Chunk batch, IngredientModel part, out Matrix4x4 frame, out int face, int start = 0)
        {
            var source = part.Geometry;
            var v = source.Vertices;
            int Farthest(Func<V,float> score)
            {
                int best = 0;
                float max = 0;
                for (int j = 1; j < v.Length; j++)
                {
                    float s = score(At(v[j])-At(v[0]));
                    if (s > max) { best = j; max = s; }
                }
                return best;
            }
            int x = Farthest(d => d.LengthSquared());
            V along = At(v[x])-At(v[0]);
            int y = Farthest(d => V.Cross(along,d).LengthSquared());
            V normal = V.Cross(along,At(v[y])-At(v[0]));
            int z = Farthest(d => MathF.Abs(V.Dot(normal,d)));
            Matrix4x4 Basis(V p, V a, V b, V c)
            {
                a -= p; b -= p; c -= p;
                return new Matrix4x4(a.X,a.Y,a.Z,0,b.X,b.Y,b.Z,0,c.X,c.Y,c.Z,0,p.X,p.Y,p.Z,1);
            }
            Require(Matrix4x4.Invert(Basis(At(v[0]),At(v[x]),At(v[y]),At(v[z])),out var inverse),"planar stock part");
            // A rotated or repainted pair of corners may compact together.
            // Follow each index through the face stream after packing.
            int[] ids = source.Indices;
            var first = new int[v.Length];
            for (int j = ids.Length-1; j >= 0; j--) first[ids[j]] = j;
            for (int i = start; i <= batch.Indices.Length-ids.Length; i += 3)
            {
                V Corner(int k) => At(batch.Vertices[batch.Indices[i+first[k]]]);
                if (batch.Vertices[batch.Indices[i]].Material != v[ids[0]].Material) continue;
                int j = 0;
                while (j < ids.Length && batch.Indices[i+j] == batch.Indices[i+first[ids[j]]]) j++;
                if (j < ids.Length) continue;
                frame = inverse*Basis(Corner(0),Corner(x),Corner(y),Corner(z));
                if (frame.GetDeterminant() <= 0 || !Matrix4x4.Invert(frame,out var inv)) continue;
                var normals = Matrix4x4.Transpose(inv);
                for (j = 0; j < v.Length; j++)
                {
                    var actual = batch.Vertices[batch.Indices[i+first[j]]];
                    var n = V.Normalize(V.TransformNormal(Normal(v[j]),normals));
                    if (V.DistanceSquared(At(actual),V.Transform(At(v[j]),frame)) > 1e-6f ||
                        actual.Material != v[j].Material || V.Dot(n,Normal(actual)) < .9999f) break;
                }
                if (j != v.Length) continue;
                face = i;
                return true;
            }
            frame = default;
            face = -1;
            return false;
        }

        static float BedHeight(Chunk terrain, V foot)
        {
            var p = new Vector2(foot.X,foot.Z);
            V AtIndex(int i) => At(terrain.Vertices[terrain.Indices[i]]);
            static Vector2 Plan(V point) => new Vector2(point.X,point.Z);
            static float Cross(Vector2 a, Vector2 b) => a.X*b.Y-a.Y*b.X;
            for (int i = 0; i < terrain.Indices.Length; i += 3)
            {
                V a = AtIndex(i), b = AtIndex(i+1), c = AtIndex(i+2);
                float area = Cross(Plan(b-a),Plan(c-a));
                float s = Cross(Plan(b)-p,Plan(c)-p)/area;
                float t = Cross(Plan(c)-p,Plan(a)-p)/area;
                if (s >= -.0001f && t >= -.0001f && s+t <= 1.0001f)
                    return a.Y*s + b.Y*t + c.Y*(1-s-t);
            }
            throw new InvalidOperationException("No ground below plant.");
        }

        // The bank is drawn from wide triangles that miss the survey between
        // their corners. Set the forest down on `ground` and measure how far
        // the shallowest root of each level still reaches into that bank.
        static void Planted(IIsland island, Chunk terrain, IngredientLibrary library, Func<Point,float> ground, int most)
        {
            var stock = new TreeStock(run => library.Load("trees").Runs[run]);
            var woods = Woods.For(island);
            var forest = new Forest(woods,stock,ground);
            var feet = new System.Collections.Generic.Dictionary<int,float>();
            float worst = float.MinValue;
            string where = "";
            int step = Math.Max(1,woods.Count/most), count = 0;
            for (int i = 0; i < woods.Count; i += step)
            {
                var tree = woods[i];
                int kind = TreeSpecies.Index(tree);
                if (!feet.TryGetValue(kind,out float foot))
                {
                    foreach (int _ in stock.Prepare(new[] { kind })) { }
                    var build = stock[kind];
                    feet.Add(kind,foot = build.Levels.Max(level => level.Corners.Min(c => c.Position.Y)));
                }
                var fit = new Forest.Fit(tree, stock[kind], woods.RegionalFlora);
                float bed = BedHeight(terrain,new V(tree.At.X,0,tree.At.Z)), over = forest.Heights[i]+foot*fit.Size-bed;
                if (over > worst) (worst,where) = (over,$"{tree.Kind} at {tree.At}, ground {ground(tree.At):F2} m, drawn {bed:F2} m");
                count++;
            }
            Console.WriteLine($"Set {count} of {woods.Count} trees, the shallowest root {-worst:F3} m into the drawn bank.");
            Require(count >= Math.Min(island.Trees.Count,most) && worst < -.05f,"a trunk misses the rendered bank by " + worst.ToString("F2") + " m: " + where);
        }

        static bool Rooted(Yard yard, Chunk terrain, Chunk growth, IngredientModel part)
        {
            // Coastal deposits can change the first available site on
            // the bank. Check each placement and require a curved bed where
            // a direct height sample would actually miss the triangle.
            bool curved = false;
            int start = 0;
            while (Find(growth,part,out var frame,out int face,start))
            {
                V foot = frame.Translation;
                Require(MathF.Abs(foot.Y-BedHeight(terrain,foot)) < .0002f,"floating petiole");
                curved |= MathF.Abs(foot.Y-yard.Sample(new Point(foot.X,foot.Z)).Y) > .001f;
                bool moves = false, fixedBase = false;
                for (int i = 0; i < part.Geometry.Indices.Length; i++)
                {
                    byte weight = growth.LeafFlex[growth.Indices[face+i]];
                    if (At(part.Geometry.Vertices[part.Geometry.Indices[i]]).Length() < .005f)
                    {
                        Require(weight == 0,"wind detached a basal ring");
                        fixedBase = true;
                    }
                    if (weight != 0) moves = true;
                }
                Require(fixedBase && moves,"frond has no fixed base or moving tips");
                start = face+part.Geometry.Indices.Length;
            }
            return curved;
        }

        static void JointRoots(Chunk wall)
        {
            var indices = wall.Indices;
            V PointAt(int i) => At(wall.Vertices[indices[i]]);
            bool Leaf(int i) => wall.Vertices[indices[i]].Material == 4;
            bool Supported(V p)
            {
                for (int i = 0; i < indices.Length; i += 3)
                {
                    if (wall.Vertices[indices[i]].Material != 0) continue;
                    V a = PointAt(i), b = PointAt(i+1), c = PointAt(i+2);
                    V n = V.Normalize(V.Cross(b-a,c-a));
                    if (MathF.Abs(V.Dot(p-a,n)) < .0001f &&
                        V.Dot(V.Cross(b-a,p-a),n) >= -.00001f &&
                        V.Dot(V.Cross(c-b,p-b),n) >= -.00001f &&
                        V.Dot(V.Cross(a-c,p-c),n) >= -.00001f) return true;
                }
                return false;
            }

            // Each joint has six folded leaves sharing one attachment.
            int found = 0;
            for (int i = 0; i < indices.Length;)
            {
                if (!Leaf(i)) { i += 3; continue; }
                int start = i;
                while (i < indices.Length && Leaf(i)) i += 3;
                if (i-start != 24*3) continue;
                int count = 0;
                for (int j = start; j < i; j++)
                    if (PointAt(j) == PointAt(start)) count++;
                V root = PointAt(count == 12 ? start : start+1);
                int pinned = 0, moving = 0;
                for (int j = start; j < i; j++)
                {
                    if (wall.LeafFlex[indices[j]] != 0) moving++;
                    else if (PointAt(j) == root) pinned++;
                }
                Require(pinned == 12 && moving > 0 && Supported(root),"unattached wall foliage");
                found++;
            }
            Require(found > 0,"no wall foliage in the yard");
        }
    }
}
