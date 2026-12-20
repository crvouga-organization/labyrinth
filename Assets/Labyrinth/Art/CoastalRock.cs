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
        void FitRock(GroundGrid grid)
        {
            IslandAtlas atlas = ((ILayeredIsland)island).Atlas;
            var sites = geology.Sites;
            for (int i = 0; i < sites.Count; i++)
            {
                var site = sites[i];
                if ((site.Kind != Feature.Boulder && site.Kind != Feature.Outcrop) || !atlas.Exposed(i))
                    continue;
                LandCell source = geology[site.Source];
                var rock = new RockProfile(site,island.Frame,source.Rock);
                FitBlock(rock,source,site.Why,grid);
                Reserve(rock.Center,rock.Radius,rock.Width,true);
            }
            hollows?.Finish();
            hollows = null;
            shadeMeshes = false;
            atlasRock = HasMesh ? Take() : null;
            shadeMeshes = true;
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
