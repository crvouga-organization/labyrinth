using System;
using System.IO;
using System.Linq;
using Labyrinth.Art;
using Labyrinth.Contracts;
using V = System.Numerics.Vector3;

namespace Labyrinth.Baking
{
    internal static class SchoonerChecks
    {
        internal static void Equipment(IngredientFamily family)
        {
            Cutter(family.Model("cutter").Geometry);
            var gear = family.Model("davits").Geometry.Vertices;
            var quarters = family.Model("quarters").Geometry;
            var room = quarters.Vertices;
            bool Near(Vertex[] points, V at, float radius) => points.Any(p => V.DistanceSquared(new V(p.X,p.Y,p.Z),at) < radius*radius);
            foreach (int side in new[] {-1,1})
            {
                if (!Near(gear,new V(side*.995f,Harbor.Deck+.681f,9.44f),.223f))
                    throw new InvalidDataException("Windlass spindle missing at bitt " + side);
                if (!Near(room,new V(side*1.666f,ShipLayout.Floor+.41f,5.154f),.101f))
                    throw new InvalidDataException("Missing cushioned mess seat " + side);
                Hollow(quarters, side*.515f, 5.479f, .11f, .169f, .01f, .034f, "plate");
                Hollow(quarters, side*.614f, 5.781f, .056f, .078f, .103f, .141f, "cup");
            }
            if (!Near(gear,new V(2.91f,Harbor.Deck+.88f,7.32f),.13f) ||
                !Near(gear,new V(.67f,Harbor.Deck+.382f,10.48f),.23f) ||
                !gear.Any(p => p.Z > 13 && p.Y < Harbor.Sea-.7f))
                throw new InvalidDataException("Spare kedge, starboard hawse or rode missing");
        }

        // Check the actual decoded panels against every face used by
        // the waterline. The swept plank also has to fit between the
        // frames when flat, when raised and on the way up to the jetty.
        static void Cutter(Chunk mesh)
        {
            var faces = new System.Collections.Generic.HashSet<(V,V,V)>();
            var index = mesh.Indices;
            V At(int i) => Position(mesh.Vertices[index[i]]);
            for (int i = 0; i < index.Length; i += 3) faces.Add((At(i),At(i+1),At(i+2)));
            int traced = 0;
            District.CutterPlanks(mesh, (a,b,c) =>
            {
                if (!faces.Contains((a,b,c))) throw new InvalidDataException("Cutter waterline left its plank");
                traced++;
            });
            if (traced == 0) throw new InvalidDataException("Empty cutter section");
            var half = new V(Tender.Landing-.05f,.018f,Tender.BrowLength*.5f-.002f);
            var centre = new V(0,-.019f,-Tender.BrowLength*.5f);
            for (int j = 0; j <= 16; j++)
            {
                var pose = new BoatPose(default,0,davits:true,headY:Tender.Drop*j/16);
                var body = TenderRig.Frame(TenderPart.Brow,default,pose,default);
                var inv = System.Numerics.Quaternion.Conjugate(body.Turn);
                V Into(V p) => V.Transform(p-body.At,inv);
                foreach (var (a,b,c) in faces)
                    if (MathF.Max(a.Z,MathF.Max(b.Z,c.Z)) > pose.Heel-.08f &&
                        Intersects(Into(a),Into(b),Into(c),centre,half))
                        throw new InvalidDataException($"Brow through the cutter at {j}/16: {a} {b} {c}");
            }
        }

        // The inside of a hollow profile must face upwards and back
        // towards its centre. Look for the return in all four quadrants.
        static void Hollow(Chunk mesh, float x, float z, float inner, float outer, float low, float high, string name)
        {
            var origin = new V(x, ShipLayout.Floor+.76f, z);
            var index = mesh.Indices;
            V At(int i) => Position(mesh.Vertices[index[i]]) - origin;
            int quadrants = 0;
            for (int i = 0; i < index.Length; i += 3)
            {
                if (mesh.Vertices[index[i]].Material != 2) continue;
                V a = At(i), b = At(i+1), c = At(i+2);
                V mid = (a+b+c)/3;
                float r = mid.X*mid.X + mid.Z*mid.Z;
                if (mid.Y < low || mid.Y > high || r < inner*inner || r > outer*outer) continue;
                V n = V.Cross(b-a, c-a);
                if (n.Y > 0 && n.X*mid.X+n.Z*mid.Z < 0)
                    quadrants |= 1 << ((mid.X > 0 ? 1 : 0) + (mid.Z > 0 ? 2 : 0));
            }
            if (quadrants != 15)
                throw new InvalidDataException($"Missing inside of mess {name} at {x:F3}, {z:F3}");
        }

        // Test the finished ship independently of the station table. A
        // shroud can cross the opening with both of its ends outside.
        internal static void Verify(Chunk hull)
        {
            const float bow = Harbor.ShipHalfLength;
            var vertices = hull.Vertices;
            void Require(bool pass, string what)
            {
                if (!pass) throw new InvalidDataException("Schooner " + what);
            }
            Require(hull.Group == 0 && vertices.Length < 65536, "mesh budget");
            Require(MathF.Abs(vertices.Min(p => p.Y)-Harbor.Sea+ShipLayout.Draught) < .002f, "draught");
            // The narrow stemhead projects above its foot. Ignore the
            // bowsprit and bobstay when measuring the timber below it.
            var stem = vertices.Where(p => p.Material == 1 && p.Z > bow+1 &&
                p.Y < Harbor.Deck+.9f && p.Y > Harbor.Deck+.7f).ToArray();
            Require(stem.Length > 0 && stem.All(p => MathF.Abs(p.X) < .2f), "stemhead");
            float foot = vertices.Where(p => p.Material == 1 && p.Y < Harbor.Sea+.01f).Max(p => p.Z);
            Require(stem.Max(p => p.Z) > foot+.65f, "stem rake");
            Require(vertices.Any(p => p.Z > bow+3.8f && p.Material == 1 && p.Y > Harbor.Deck+1.6f), "bowsprit");
            Require(vertices.Any(p => p.Z < -bow-.65f && p.Y < Harbor.Sea-.7f), "rudder");
            foreach (var step in new[] { ShipLayout.Foremast, ShipLayout.Mainmast })
            {
                float height = step.Z > 0 ? Pennants.ForeHeight : Pennants.MainHeight;
                V truck = new V(step.X,Harbor.Deck,step.Z) + Pennants.Rake(height);
                Require(vertices.Any(p => p.Material == 2 && V.DistanceSquared(Position(p),truck) < .014f), "truck");
                Require(vertices.Any(p => p.Material == 3 && p.Z < step.Z-1 && p.Z > step.Z-3 &&
                    p.Y > Harbor.Deck+2.7f && p.Y < Harbor.Deck+4), "furled sail");
            }
            // No cloth spread above the lowered gaff except the masthead pennants.
            Require(!vertices.Any(p => p.Material == 3 && p.Y > Harbor.Deck+4.3f &&
                p.Y < Harbor.Deck+Pennants.ForeHeight-1), "sail aloft");

            const float port = -ShipLayout.HalfDeck;
            Clear(new V(port-.07f,Harbor.Deck+.008f,Tender.Station-Tender.Gap+.001f),
                new V(port+.23f,Harbor.Deck+2.15f,Tender.Station+Tender.Gap-.001f));
            Clear(new V(port,Harbor.Deck+.008f,Tender.Station-.5f),
                new V(-1.04f,Harbor.Deck+2.15f,Tender.Station+.5f));

            // Bound every occupied tender pose until the entire boat has
            // passed the bowsprit. Include the raised steps and a standing
            // carrier even at the narrow ends of the open boat.
            var harbour = new Harbor(default,Harbor.WorkingBays,davits:true);
            float reach = vertices.Max(p => p.Z);
            float alongside = float.NegativeInfinity, turning = float.NegativeInfinity;
            for (int t = 0; t <= 2*harbour.Crossing; t++)
            {
                var pose = harbour.Passage(t);
                Point delta = pose.Center-harbour.Ship;
                float sin = MathF.Abs(pose.Forward.X), cos = MathF.Abs(pose.Forward.Z);
                float stern = delta.Z-cos*Tender.HalfLength-sin*Tender.HalfBeam;
                float starboard = delta.X+sin*Tender.HalfLength+cos*Tender.HalfBeam;
                if (stern <= bow) alongside = MathF.Max(alongside,starboard);
                else if (stern <= reach) turning = MathF.Max(turning,starboard);
            }
            Require(float.IsFinite(alongside) && float.IsFinite(turning), "missing tender transit");
            V low = new V(Tender.Offset-Tender.HalfBeam-.42f,Harbor.Deck-Tender.Drop-Tender.Depth,
                Tender.Station-Tender.HalfLength-.12f);
            Clear(low,new V(alongside+.025f,Harbor.Deck+3.9f,reach));
            low.Z = bow;
            Clear(low,new V(turning+.025f,Harbor.Deck+3.9f,reach));

            void Clear(V lo, V hi)
            {
                var faces = hull.Indices;
                for (int i = 0; i < faces.Length; i += 3)
                {
                    V a = Position(vertices[faces[i]]), b = Position(vertices[faces[i+1]]),
                      c = Position(vertices[faces[i+2]]);
                    if (Intersects(a,b,c,(lo+hi)*.5f,(hi-lo)*.5f))
                        throw new InvalidDataException($"Schooner boarding obstruction {a} {b} {c}");
                }
            }
        }

        static V Position(Vertex p) => new V(p.X,p.Y,p.Z);

        // Separating axes for a triangle and an axis-aligned box.
        static bool Intersects(V a, V b, V c, V centre, V half)
        {
            a -= centre; b -= centre; c -= centre;
            bool Outside(V n)
            {
                float span = V.Dot(V.Abs(n),half);
                float x = V.Dot(a,n), y = V.Dot(b,n), z = V.Dot(c,n);
                return MathF.Min(x,MathF.Min(y,z)) > span || MathF.Max(x,MathF.Max(y,z)) < -span;
            }
            bool Separate(V edge) => Outside(V.Cross(edge,V.UnitX)) ||
                Outside(V.Cross(edge,V.UnitY)) || Outside(V.Cross(edge,V.UnitZ));
            return !(Outside(V.UnitX) || Outside(V.UnitY) || Outside(V.UnitZ) ||
                Outside(V.Cross(b-a,c-a)) || Separate(b-a) || Separate(c-b) || Separate(a-c));
        }
    }
}
