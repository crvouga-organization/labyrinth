using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Labyrinth.Art;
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
            foreach (string name in new[] { "ashlar", "bower", "houses", "leafage", "skerries", "flagship" })
            foreach (var m in library.Load(name).Models)
            {
                hash.AppendData(MemoryMarshal.AsBytes(m.Geometry.Vertices.AsSpan()));
                hash.AppendData(MemoryMarshal.AsBytes(m.Geometry.Indices.AsSpan()));
                hash.AppendData(m.Geometry.LeafFlex);
            }
            return hash.GetHashAndReset();
        }

        static bool Same(Chunk a, Chunk b) => a.Group == b.Group &&
            a.Indices.AsSpan().SequenceEqual(b.Indices) && a.LeafFlex.AsSpan().SequenceEqual(b.LeafFlex) &&
            MemoryMarshal.AsBytes(a.Vertices.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(b.Vertices.AsSpan()));

        static void CheckMesh(Chunk chunk)
        {
            var vertices = chunk.Vertices;
            int[] faces = chunk.Indices;
            Require(vertices.Length > 0 && faces.Length > 0 && faces.Length%3 == 0,"empty district batch");
            Require(chunk.LeafFlex.Length == 0 || chunk.LeafFlex.Length == vertices.Length,"partial wind channel");
            for (int i = 0; i < vertices.Length; i++)
            {
                ref readonly var v = ref vertices[i];
                Require(MathF.Abs(Normal(v).LengthSquared()-1) < .0001f && Rules.Finite(At(v).LengthSquared()) &&
                        v.R >= 0 && v.R <= 1 && v.G >= 0 && v.G <= 1 && v.B >= 0 && v.B <= 1 &&
                        v.Material >= 0 && v.Material <= 6 && v.Material == (int)v.Material,"invalid corner");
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
                        "district winding, area or material seam");
            }
        }

        static void Clearances(Yard yard, Chunk[] chunks)
        {
            var gate = yard.Works.Entrance;
            foreach (var v in chunks[9].Vertices)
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
                Require(MathF.Abs(h.X) > Harbor.PierHalfWidth || h.Z < -Harbor.PierLength || h.Z > .38f,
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
            var chunks = District.Build(island,library).ToArray();
            Require(chunks.Length == 10,"incomplete surveyed district");
            foreach (var batch in chunks) CheckMesh(batch);
            observe?.Invoke(island,chunks);
            Require(original.AsSpan().SequenceEqual(Contents(library)),"placements mutated shared ingredients");
            Console.WriteLine($"Surveyed district {island.Seed}, {chunks.Sum(c => c.Indices.Length)/3} triangles.");
        }

        static void YardChecks(IngredientLibrary library)
        {
            var yard = new Yard();
            Reject(() => District.Build(yard,null).First(),"district without a library");
            Reject(() => new Chunk(0,new Vertex[2],Array.Empty<int>(),new byte[1]),"partial wind weights");
            var built = District.Build(yard,library).ToArray();
            var study = District.Build(yard).ToArray();
            Require(built.Select(c => c.Group).SequenceEqual(new byte[] { 0,1,0,0,2,0,0,3,0,0 }),"district owners");
            foreach (var batch in built) CheckMesh(batch);
            foreach (int i in new[] { 1,2,3,4,7 }) Require(Same(built[i],study[i]),"support, water or drive changed");
            var fleet = library.Fleet(new Harbor(yard.Port.Landing)).ToArray();
            Require(Same(built[0],fleet[0]) && ReferenceEquals(built[1],fleet[1]),"ship frame or launch ownership");
            bool Fitted(int i, string family, string prefix) => library.Load(family).Models.Any(
                model => model.Name.StartsWith(prefix,StringComparison.Ordinal) && Find(built[i],model,out _,out _));
            Require(Fitted(5,"skerries","outcrop-"),"missing fitted outcrop");
            Require(Fitted(9,"ashlar","block-") &&
                    !library.Load("ashlar").Models.Any(m => Find(study[9],m,out _,out _)),"cut stone identity");
            Require(Fitted(8,"bower","near-") && Fitted(8,"bower","far-"),"missing canopy tier");
            Require(TrunkGap(study[3],study[8]) > .1f && TrunkGap(built[3],built[8]) <= -.05f,
                    "trunk base misses the rendered bank");
            foreach (string name in new[] { "casement","loft","awning","inn","fishmonger" })
                Require(Fitted(6,"houses",name),"missing fitted " + name);
            var fronds = library.Load("leafage").Models;
            Require(fronds.Any(part => Rooted(yard,built[3],built[5],part)),"missing rooted frond");
            JointRoots(built[9]);
            Clearances(yard,built);

            var dry = District.Build(new Yard(rain:0),library).ToArray();
            Require(!Same(dry[5],built[5]) && !fronds.Any(part => Find(dry[5],part,out _,out _)),
                    "sheltered ground did not respond to rain");
            for (int i = 0; i < built.Length; i++)
                if (i != 5) Require(Same(built[i],dry[i]),"rain changed unrelated batch " + i);
            var vacant = District.Build(new Yard(vacant:true),library).ToArray();
            var houses = library.Load("houses");
            Require(Find(vacant[6],houses.Model("shutter"),out _,out _) &&
                    !Find(vacant[6],houses.Model("casement"),out _,out _) &&
                    Same(vacant[8],built[8]) && Same(vacant[9],built[9]),"vacancy crossed ownership");
            int triangles = built.Sum(c => c.Indices.Length)/3;
            int bytes = built.Sum(c => c.Vertices.Length*40+c.Indices.Length*4+c.LeafFlex.Length);
            Require(triangles < 400000 && bytes < 24<<20,"district yard budget");
            Console.WriteLine($"District yard {triangles} triangles, {bytes} bytes, six families, rain and vacancy controls.");
        }
    }
}
