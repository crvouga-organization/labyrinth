using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // An occupied foundation can consume a rock. Every consumer tests
        // the same zero-based record before fitting an obstruction. One
        // north-up record owns the entire block even at a 64 m section edge.
        IEnumerable<Chunk> RockSteps(GroundGrid grid)
        {
            IslandAtlas atlas = ((ILayeredIsland)island).Atlas;
            var sites = geology.Sites;
            var mounted = IslandRelief.For(island).Rocks;
            // A model has a single shader. A loose block carries mineral
            // colour. An attached bed carries traffic, bare rock and tillage
            // in those same three bytes, like the bank under it.
            var attached = new Workshop(island) { shadeMeshes = false };
            int index = 0;
            for (int i = 0; i < sites.Count; i++)
            {
                var site = sites[i];
                if ((site.Kind != Feature.Boulder && site.Kind != Feature.Outcrop) || !atlas.Exposed(i))
                    continue;
                LandCell source = geology[site.Source];
                var rock = index < mounted.Count ? mounted[index++] :
                           new RockProfile(site,island.Frame,geology,atlas.JointedRock,island.Sample,atlas.BeddedRock);
                if (rock.Joints == null) FitBlock(rock,source,site.Why,grid);
                else if (atlas.BeddedRock && site.Kind == Feature.Outcrop) attached.FitJoints(rock,source,grid,true);
                else FitJoints(rock,source,grid,false);
                Reserve(rock.Center,rock.Radius,rock.Width,true);
                if (index%8 == 0) yield return null;
            }
            hollows?.Finish(attached);
            hollows = null;
            bedRock = null;
            if (attached.HasMesh)
                foreach (var step in attached.WeldSteps())
                    if (step == null) yield return null;
                    else bedRock = step;
            atlasRock = null;
            if (!HasMesh) yield break;
            shadeMeshes = false;
            try
            {
                foreach (var step in WeldSteps())
                    if (step == null) yield return null;
                    else atlasRock = step;
            }
            finally { shadeMeshes = true; }
        }

        // Bare mineral carries neither a journey nor a field of its own.
        static int ExposureFacts(float bare) => Byte(255*bare)<<8;

        // Keep the abrupt normal change across fresh fracture planes.
        // Abrasion moves a corner normal toward the adjacent facets in
        // proportion to its angle on each. The positions and indices are
        // the ones used by the mounted contact mesh.
        void FitJoints(RockProfile block, LandCell source, GroundGrid grid, bool attached)
        {
            JointBlock joints = block.Joints;
            var smooth = new V[joints.Count];
            var normals = new V[joints.Triangles];
            var color = new int[joints.Count];
            var edge = attached ? new float[joints.Count] : null;
            int mineral = Mineral(source.Rock);
            bool layered = source.Rock is Lithology.Shale or Lithology.Sandstone or Lithology.Tuff;
            float frequency = layered ? 24 : source.Rock == Lithology.Limestone ? 11 : 4;
            float sun = source.Sun / 255f, wet = island.Sample(block.Center).Moisture;
            float softness = attached ? .54f + .34f * joints.Wear : .11f + .81f * joints.Wear;
            int warm = Mix(0x3b4643,0x875b39,sun);
            V Position(int i) => At(joints[i].At,joints[i].Y);

            void Weight(int i, V a, V b, V normal)
            {
                V u = V.Normalize(a), v = V.Normalize(b);
                smooth[i] += normal * Acos(Rules.Clamp(V.Dot(u,v),-1,1));
            }

            for (int i = 0; i < normals.Length; i++)
            {
                int a = joints.Index(3*i), b = joints.Index(3*i+1), c = joints.Index(3*i+2);
                V u = Position(a), v = Position(b), w = Position(c);
                V face = normals[i] = V.Normalize(V.Cross(v-u,w-u));
                // The buried back of a peeling bed cannot smooth
                // the lit edge of the face above it.
                if (attached && i >= joints.RoofFaces) continue;
                Weight(a,v-u,w-u,face);
                Weight(b,w-v,u-v,face);
                Weight(c,u-w,v-w,face);
            }
            for (int i = 0; i < joints.Count; i++)
            {
                var p = joints[i];
                float bed = grid.Bearing(p.At,out V foot,out V normal,out float depth) ? foot.Y : island.Sample(p.At).Y;
                float rise = p.Y - bed;
                float contact = Rules.Ease((.36f-rise)*3.21f);
                float damp = Rules.Ease((depth+.18f-rise)*4.5f);
                // Preserve bedding across a shared fracture. The attached
                // layers dip with the underlying section, irrespective of
                // which of the two pieces supplied the visible corner.
                float layer = attached ? bed * (layered ? .17f : .35f) : joints.Dip.Dot(p.At-block.Center);
                float seam = Cos(frequency*(p.Y-layer));
                float stain = Rules.Ease(wet*.9f+.26f*seam+.57f*damp-.25f);
                int skin = Mix(mineral,warm,.41f*stain);
                skin = Mix(skin,0x414236,.43f*contact+.12f*damp);
                float light = .94f + .10f*seam + .06f*sun - .43f*contact - .13f*damp;
                color[i] = attached ? ExposureFacts(.94f+.08f*seam-.09f*damp) : Tint(skin,light);
                if (smooth[i].LengthSquared() > .000001f) smooth[i] = V.Normalize(smooth[i]);
                if (attached && grid.RockFoot(p.At,out var bank))
                {
                    // At daylight pick up the fitted bank's actual wear
                    // and normal. Bare mineral replaces soil as it rises.
                    edge[i] = 1-Rules.Ease((rise+.08f)*1.96f);
                    int soil = Byte(bank.R*255)<<16 | Byte(bank.G*255)<<8 | Byte(bank.B*255);
                    color[i] = Mix(color[i],soil,edge[i]);
                    V up = new V(bank.NX,bank.NY,bank.NZ);
                    smooth[i] = V.Normalize(V.Lerp(smooth[i],up,edge[i]));
                }
            }
            int Corner(int i, V face)
            {
                float facing = V.Dot(smooth[i],face);
                float weight = softness * Rules.Ease(.68f + facing);
                // A common joint can have two opposing heels under a
                // single bank. Fade the bank normal out as it becomes
                // tangent to a face, including an exactly vertical heel.
                if (attached)
                {
                    weight = Max(weight,edge[i])*Rules.Ease(5*facing);
                    // On steep faces with one clear strike, keep all
                    // corners on the same side of the projection seam.
                    // Otherwise a bank normal can turn the grain end-on.
                    bool x = Abs(face.X) > Abs(face.Z);
                    float axis = x ? face.X : face.Z;
                    float cross = Abs(x ? face.Z : face.X);
                    if (Abs(axis) > 2*Max(cross,Abs(face.Y)))
                    {
                        float margin = Abs(axis)-cross;
                        V s = smooth[i];
                        float over = Abs(x ? s.Z : s.X)-System.MathF.Sign(axis)*(x ? s.X : s.Z);
                        if (over > -.03f*margin) weight = Min(weight,.97f*margin/(margin+over));
                    }
                }
                V n = V.Normalize(V.Lerp(face,smooth[i],weight));
                return Add(Position(i),n,color[i],attached ? Earth : Matte);
            }
            for (int i = 0; i < normals.Length; i++)
            {
                V face = normals[i];
                Face(Corner(joints.Index(3*i),face),Corner(joints.Index(3*i+1),face),
                     Corner(joints.Index(3*i+2),face));
            }
        }

        internal readonly partial struct GroundGrid
        {
            // The original triangle carries exposure, rain, shadows and
            // soil wear. Interpolate it at a bearing rather than shading
            // a second fictitious bank underneath each slab.
            internal bool RockFoot(Point p, out Vertex bank)
            {
                int i = Cell(x,p.X), j = Cell(z,p.Z);
                bank = default;
                if (i < 1 || i+2 >= x.Length || j < 1 || j+2 >= z.Length) return false;
                int cell = j*x.Length+i;
                for (int k = cells[cell]; k < cells[cell+1]; k += 3)
                {
                    ref readonly var a = ref ground.Vertices[ground.Indices[k]];
                    ref readonly var b = ref ground.Vertices[ground.Indices[k+1]];
                    ref readonly var c = ref ground.Vertices[ground.Indices[k+2]];
                    Point u = new Point(a.X,a.Z), v = new Point(b.X,b.Z), w = new Point(c.X,c.Z);
                    double wa = Turn(v,w,p), wb = Turn(w,u,p), wc = Turn(u,v,p);
                    if (wa < 0 || wb < 0 || wc < 0 || wa+wb+wc <= 0) continue;
                    if (wb+wc == 0) bank = a;
                    else
                    {
                        Vertex bc = new Vertex(b,c,(float)(wc/(wb+wc)),default);
                        bank = new Vertex(a,bc,(float)((wb+wc)/(wa+wb+wc)),default);
                    }
                    return true;
                }
                return false;
            }
        }

        void FitBlock(RockProfile block, LandCell source, Cause reason, GroundGrid grid)
        {
            // Seat below every supporting terrain triangle, including the
            // downhill corner of an outcrop and the deepest edge of a bar.
            float heel = Min(block.Base,grid.Lowest(block.Center,block.Radius))-.043f;
            int mineral = Mineral(source.Rock);
            float wet = island.Sample(block.Center).Moisture;
            bool water = reason == Cause.Deposition;
            bool layered = source.Rock == Lithology.Shale || source.Rock == Lithology.Sandstone;
            float worn = water ? .71f : reason == Cause.Rockfall ? .36f : layered ? .12f : .24f;
            float oxide = source.Sun/255f;
            int stain = Mix(0x3b4444,0x77563a,oxide);
            float dip = layered ? 14.8f : 3.53f;

            int AddCorner(V p, V face)
            {
                Point here = new Point(p.X,p.Z), d = here-block.Center;
                Point radial = block.Axis*(d.Dot(block.Axis)/(block.Radius*block.Radius))+
                               block.Axis.Right*(d.Dot(block.Axis.Right)/(block.Width*block.Width));
                float rise = Max(0,(p.Y-block.Base)/block.Height);
                V rounded = V.Normalize(At(radial*block.Height,Max(.01f,rise*rise)));
                V n = V.Normalize(V.Lerp(face,rounded,worn));
                float seam = Cos(dip*(p.Y+.13f*d.Dot(block.Axis)));
                float patina = Rules.Ease((wet+.36f*seam+.16f*oxide-.28f)*1.17f);
                int skin = Mix(mineral,stain,patina*(water ? .49f : .31f));
                float under = Rules.Ease((block.Base+.24f-p.Y)*2.57f);
                float light = .91f+.077f*seam+.05f*oxide-.31f*under;
                return Add(p,n,Tint(skin,light),Matte);
            }

            void RockFace(V a, V b, V c)
            {
                V n = V.Normalize(V.Cross(b-a,c-a));
                Face(AddCorner(a,n),AddCorner(b,n),AddCorner(c,n));
            }

            V PointOn(int side, float scale)
            {
                Point p = block.Edge(side,scale);
                return At(p,block.Roof(p));
            }

            V peak = At(block.Center,block.Top);
            for (int side = 0; side < 8; side++)
            {
                V a = PointOn(side,block.Crown), b = PointOn(side+1,block.Crown);
                V c = PointOn(side,block.Shoulder), d = PointOn(side+1,block.Shoulder);
                V e = PointOn(side,1), f = PointOn(side+1,1);
                V g = new V(e.X,heel,e.Z), h = new V(f.X,heel,f.Z);
                RockFace(peak,a,b);
                RockFace(a,c,d);
                RockFace(d,b,a);
                RockFace(c,e,f);
                RockFace(f,d,c);
                RockFace(e,g,h);
                RockFace(h,f,e);
            }
        }
    }
}
