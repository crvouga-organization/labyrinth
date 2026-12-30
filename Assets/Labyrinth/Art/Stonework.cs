using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Measured returns share a strip of stone at their intersection. Give
        // each coplanar strip to one wall so two faces never fight in the light.
        const float Mortar = .055f;
        readonly Dictionary<(int, int), List<int>> courses = new Dictionary<(int, int), List<int>>();
        IReadOnlyList<Block> finishedWalls;
        float bond;

        static int Bay(float x) => (int)Floor(x / Stonework.Bay);

        internal void SurveyWalls()
        {
            finishedWalls = island.FittedWalls();
            float metres = 0;
            for (int i = 0; i < finishedWalls.Count; i++)
            {
                Block b = finishedWalls[i];
                metres += 2 * Max(b.Half.X, b.Half.Z);
                Point a = b.Center - b.Half, c = b.Center + b.Half;
                for (int z = Bay(a.Z - 9); z <= Bay(c.Z + 9); z++)
                for (int x = Bay(a.X - 9); x <= Bay(c.X + 9); x++)
                {
                    if (!courses.TryGetValue((x,z),out var list))
                        courses.Add((x,z),list = new List<int>());
                    list.Add(i);
                }
            }
            // Denser districts use broad quarry lifts. Reserve the fine work
            // for human height and for the four structural openings.
            bond = Rules.Clamp(Sqrt(metres / 1620), 1, 2.93f);
        }

        void TrimFace(int index, Point normal, Point right, float extent, ref float left, ref float end)
        {
            Block wall = finishedWalls[index];
            float lo = left, hi = end;
            Point Mid(float s) => wall.Center + normal * extent + right * s;
            void Trim(Point sample)
            {
                if (!courses.TryGetValue((Bay(sample.X),Bay(sample.Z)),out var neighbours)) return;
                foreach (int other in neighbours)
                {
                    if (index == other) continue;
                    Block b = finishedWalls[other];
                    if (b.Top < wall.Top || b.Top == wall.Top && index < other) continue;
                    Point dp = b.Center - wall.Center;
                    float x = dp.Dot(right), r = Abs(b.Half.Dot(right));
                    if (dp.Dot(normal) + Abs(b.Half.Dot(normal)) < extent - .0002f ||
                        dp.Dot(normal) - Abs(b.Half.Dot(normal)) > extent - Mortar) continue;
                    if (x - r <= lo && x + r > lo) lo = x + r - Mortar;
                    if (x + r >= hi && x - r < hi) hi = x - r + Mortar;
                }
            }
            Trim(Mid(left)); Trim(Mid(end));
            left = lo; end = hi;
        }

        // One hill gave all the stone. Damp and moss changed it since.
        internal static int OneQuarry(Chunk walls)
        {
            float r = 0, g = 0, b = 0;
            int count = 0;
            foreach (var v in walls.Vertices)
            {
                if (v.Material != Matte) continue;
                r += v.R; g += v.G; b += v.B; ++count;
            }
            if (count == 0) return 0;
            float scale = 255f / count;
            return (int)(r * scale) << 16 | (int)(g * scale) << 8 | (int)(b * scale) | 1;
        }

        internal void Masonry() { foreach (var _ in MasonrySteps()) { } }

        // All the old works in one go would hold a browser for most of a
        // second. Null marks each place to rest, as it does in the landscape.
        internal IEnumerable<Chunk> MasonrySteps()
        {
            if (island is ILayeredIsland { Atlas: { } atlas })
            {
                foreach (var rest in SurvivingWorks(atlas)) yield return rest;
                yield break;
            }

            // Keep the original course, gate and loose-stone recipes together
            // for issued charts. They have no records of the builders or decay.
            for (int i = 0; i < finishedWalls.Count; i++)
            {
                Block block = finishedWalls[i];
                Point a = block.Center - block.Half, b = block.Center + block.Half;
                float foot = Min(Min(island.Sample(a).Y, island.Sample(b).Y),
                                 Min(island.Sample(new Point(a.X,b.Z)).Y, island.Sample(new Point(b.X,a.Z)).Y));
                Surface ground = island.Sample(block.Center);
                foot = Min(foot, ground.Y) - .47f;
                float rise = island.Walls[i].Top - foot;
                if (rise < .04f) continue;
                ulong key = Rules.Stream(island.Seed, (ulong)i + 0x53746f6e65);
                int chalk = Mix(0xb39b75,0x7b827d,.19f+.36f*ground.Moisture+.42f*Rules.Unit(key,1));
                float lip = Min(.49f+.23f*Rules.Unit(key,2),rise*.17f);
                int rows = (int)Rules.Clamp(Ceiling((rise-lip) / (1.044f*bond)), 2, 17);
                bool lateral = block.Half.X >= block.Half.Z;
                Point along = lateral ? new Point(1,0) : new Point(0,1);
                Point across = along.Right;
                float length = Max(block.Half.X, block.Half.Z), width = Min(block.Half.X, block.Half.Z);
                foreach (int s in Sides)
                {
                    Facing(i, across*s, along, width, length, foot, lip, rows, chalk, Rules.Stream(key,(ulong)(5+s)));
                    Facing(i, along*s, across, length, width, foot, lip, rows, chalk, Rules.Stream(key,(ulong)(9+s)));
                }
                float erosion = Rules.Clamp(.44f+.43f*ground.Moisture+.23f*ground.Flood,0,1);
                Coping(At(block.Center,block.Top-lip),At(along,0),At(across,0),length,width,lip,erosion,chalk,key);
                yield return null;
            }
            var works = island.Works;
            Gatehouse(works.Entrance, true, false);
            Gatehouse(works.Lock, false, false);
            Gatehouse(works.Shortcut, false, false);
            Gatehouse(works.Sluice, false, true);
            Bearings(works);
            FallenStone();
        }

        void Facing(int index, Point normal, Point right, float extent, float half, float foot, float lip,
                    int rows, int chalk, ulong key)
        {
            Block block = finishedWalls[index];
            float start = Mortar - half, end = half - Mortar;
            TrimFace(index, normal, right, extent, ref start, ref end);
            float span = end - start;
            if (span <= .015f) return;
            Point mid = block.Center + normal * (extent-Mortar);
            V u = At(right,0), n = At(normal,0);
            bool rebate = extent > half && Abs(GateDistance(block.Center+normal*extent)) < .001f;
            float bed = island.Walls[index].Top - lip;
            float h = bed - foot;
            int upper = (int)Round((block.Top - island.Walls[index].Top) / Stonework.Thickness);
            // Low lifts are laid close. Let each quarry bed set its own
            // pitch above them. Additional through-stones retain their
            // measured thickness and work down from the fitted coping.
            float low = foot;
            for (int j = 0; j < rows + upper; j++)
            {
                ulong row = Rules.Stream(key,(ulong)j+10);
                float offset = j+1 < rows ? .36f*(Rules.Unit(row,1)-.5f) : 0;
                float t = (j+1+offset)/rows;
                float high = j+1 < rows ? foot+h*t*(.678f+.322f*t) :
                    bed + (j + 1 - rows) * Stonework.Thickness;
                float scale = low-foot < 3 ? 1.47f : 1.89f;
                int count = (int)Rules.Clamp(Round(span/((scale+.82f*Rules.Unit(row,2))*bond)),1,14);
                float pitch = span/count;
                bool shift = j % 2 == 1 && count > 1;
                float x = start;
                for (int k = 0; k < count + (shift ? 1 : 0); k++)
                {
                    ulong stone = Rules.Stream(row,(ulong)k+8);
                    float next = k == count - (shift ? 0 : 1) ? end :
                        start + pitch*(k + (shift ? .5f : 1) + .47f*(Rules.Unit(stone,1)-.5f));
                    Point site = mid + right*((x+next)*.5f) + normal*Mortar;
                    Surface rock = island.Sample(site);
                    float above = low - rock.Y;
                    if (high > rock.Y - .65f - (next-x)*.42f)
                    {
                        // Moisture rises into the bottom of a block first.
                        // Grade and flood height vary along the same bed.
                        float wet = Max(rock.Water,rock.Y+.54f*rock.Flood);
                        float wick = wet+.36f+.92f*rock.Moisture+.24f*Rules.Unit(stone,3);
                        float top = Rules.Ease((wick+.41f-high)*.81f);
                        float baseDamp = Rules.Ease((wick+.41f-low)*.81f);
                        int dry = Tint(chalk,.793f+.333f*Rules.Unit(stone,2));
                        int algae = Mix(0x584c34,0x344c3d,rock.Moisture);
                        int face = Mix(dry,algae,.78f*top);
                        int shade = Mix(dry,algae,.75f*baseDamp);
                        float damp = Seepage(site,n,rock);
                        float moss = Rules.Ease((damp+.58f*Colony(site,.198f)-.66f)*2.83f);
                        float lipWash = Rules.Ease((high-block.Top+5.8f)*.21f);
                        face = Mix(face,0x4b5737,moss*(.16f+.37f*lipWash));
                        shade = Mix(shade,0x3d4d37,moss*(.18f+.46f*baseDamp));
                        bool close = above < 2.87f && high > rock.Y-.28f;
                        V heel = At(mid,low) + u*x;
                        if (close && !rebate && (span > 1 || bond < 1.4f) && Rules.Unit(stone,4)*bond < 1.27f)
                            Ashlar(heel,u,n,next-x,high-low,face,stone,rock.Water,shade);
                        else Course(heel,u,n,next-x,high-low,face,shade,stone);
                        if (close && above > -.6f && Rules.Unit(stone,5)*bond < .15f && next-x > .7f)
                            JointGrowth(heel + u*(next-x) + Y*(high-low),u,n,stone,rock,face);
                    }
                    x = next;
                }
                low = high;
            }
        }

        // Four broken arrises throw different shadows as the sun moves.
        // A corner lost to exfoliation leaves a broad triangular facet.
        void Ashlar(V a, V u, V n, float width, float rise, int face, ulong key,
                    float water = float.NegativeInfinity, int shade = -1, bool pier = false)
        {
            V b = a + u*width, c = b + Y*rise, d = a + Y*rise;
            float edge = Min(Min(width,rise)*.11f,.037f+.06f*Rules.Unit(key,9));
            float depth = Mortar*(.63f + .34f*Rules.Unit(key,10));
            // Small architectural fittings need a dressed return on all
            // four sides. Large coursed stone sits directly on the core.
            if (pier && parts != null && width >= .36f && width <= 1.65f && rise >= .18f && rise <= .66f)
            {
                var block = parts.Blocks[Rules.Stream(key,15) % (ulong)parts.Blocks.Length];
                V size = block.Max-block.Min;
                V pivot = a+u*(width*.5f)+Y*.005f+n*(depth-.12f);
                Place(block,pivot,V.Cross(Y,n)*((width-.012f)/size.X),Y*((rise-.01f)/size.Y),
                      n*(.12f/block.Max.Z),face,.55f);
                return;
            }
            V front = n*depth;
            float chip = Rules.Unit(key,16);
            float loss = edge*(.56f+Rules.Unit(key,15))*(chip < .37f ? 1.67f : 1);
            V p = a+front+u*(edge*(.28f+Rules.Unit(key,11)))+Y*(edge*(.2f+Rules.Unit(key,20)));
            V q = b+front-u*(edge*(.38f+Rules.Unit(key,12)))+Y*(edge*(.29f+Rules.Unit(key,21)));
            V r = c+front-u*(edge*(.29f+Rules.Unit(key,13)))-Y*(edge*(.32f+Rules.Unit(key,22)));
            V s = d+front+u*(loss*(.41f+Rules.Unit(key,14)))-Y*loss;
            int bed = Tint(face,.80f), heel = Tint(shade < 0 ? face : shade,.84f), sun = Tint(face,1.12f);
            Panel(a,b,q,p,n-Y,bed,Matte,heel);
            Panel(b,c,r,q,n+u,bed,Matte,Tint(face,.92f));
            if (chip < .37f)
            {
                V left = V.Lerp(s,p,.155f+.25f*Rules.Unit(key,17));
                V top = V.Lerp(s,r,.067f+.158f*Rules.Unit(key,18));
                Panel(p,q,r,left,n,heel,Matte,face);
                Tri(left,r,top,n,face);
                // A deep loss can twist the adjacent arrises far enough
                // that a single averaged normal points behind one triangle.
                Tri(a,d,left,n-u,bed,Matte,heel);
                Tri(left,p,a,n-u,heel,Matte,bed);
                Tri(d,c,r,n+Y,bed,Matte,sun);
                Tri(r,top,d,n+Y,sun,Matte,bed);
                Tri(d,left,top,n-u+Y,heel,Matte,sun);
            }
            else
            {
                Panel(p,q,r,s,n,heel,Matte,face);
                Panel(a,d,s,p,n-u,bed,Matte,heel);
                Panel(d,c,r,s,n+Y,bed,Matte,sun);
            }
            // Keep the tide deposit horizontal even on a spalled arris.
            if (water > a.Y+.19f && water < a.Y+rise*.47f && width > .71f)
            {
                float inset = .21f*width;
                V left = a+u*inset+n*(depth+.001f);
                V right = b-u*inset+n*(depth+.001f);
                V high = Y*(water-a.Y+.029f);
                Panel(left+Y*.13f,right+Y*.13f,right+high,left+high,n,0x2b4843,Matte,0x46685f);
                Panel(left+high,right+high,right+high+Y*.036f,left+high+Y*.031f,n,0x888f77,Matte,face);
            }
        }

        // Keep the mortar and stone disjoint, even at the furthest
        // depth precision. Two tapering fillets darken the head and bed
        // without adding a second coplanar layer behind the whole wall.
        void Course(V a, V u, V n, float width, float rise, int face, int shade, ulong key)
        {
            float edge = Min(.031f+.046f*Rules.Unit(key,11),Min(width,rise)*.13f);
            V b = a+u*width, c = b+Y*rise, d = a+Y*rise;
            V corner = c-u*(edge*(.62f+Rules.Unit(key,12)))-Y*edge;
            Panel(a,b,corner,d,n,Tint(shade,.82f),Matte,face);
            // These wedges share their mitre. Reuse the two corners
            // across the full height of the rough upper works.
            int i = Add(b,n,Tint(shade,.86f),Matte);
            Add(c,n,Tint(face,.84f),Matte);
            Add(corner,n,Tint(face,.91f),Matte);
            Add(d,n,Tint(face,.82f),Matte);
            if (V.Dot(V.Cross(u,Y),n) > 0)
            {
                Face(i,i+1,i+2);
                Face(i+1,i+3,i+2);
            }
            else
            {
                Face(i,i+2,i+1);
                Face(i+1,i+2,i+3);
            }
        }

        void Coping(V center, V u, V v, float half, float width, float lip, float erosion, int color, ulong key)
        {
            half -= Mortar; width -= Mortar;
            if (half <= .01f || width <= .01f) return;
            int count = (int)Rules.Clamp(Ceiling(half/(1.13f*bond)),2,12);
            int crown = Mix(color,0xd6b67a,.19f);
            // The central through-stone still carries the measured height.
            // Outer corners retreat further where the coping has spalled.
            V left = center-u*half, back = default, front = default;
            for (int i = 0; i <= count; i++)
            {
                ulong id = Rules.Stream(key,200+(ulong)i);
                float offset = i == 0 || i == count ? 0 : .47f*(Rules.Unit(id,1)-.5f);
                V right = center+u*(half*(2*(i+offset)/count-1));
                float loss = i == count/2 ? 0 : Min(lip*.91f,.49f)*erosion*Rules.Unit(id,2);
                float inset = width*(.97f-.34f*erosion*Rules.Unit(id,3));
                V a = right-v*inset+Y*(lip-loss);
                V b = right+v*inset+Y*(lip-loss*(.45f+.55f*Rules.Unit(id,4)));
                int c = Mix(crown,0x65693e,Rules.Unit(id,5)*.82f);
                if (i == 0 || i == count)
                    Panel(right-v*width,right+v*width,b,a,i == 0 ? -u : u,Tint(color,.90f),Matte,c);
                if (i > 0)
                {
                    Panel(left-v*width,right-v*width,a,back,-v,Tint(c,.87f),Matte,c);
                    Panel(left+v*width,right+v*width,b,front,v,Tint(c,.87f),Matte,c);
                    Panel(back,a,b,front,Y,Tint(c,1.09f));
                    IvyRoot(V.Lerp(left,right,Rules.Unit(id,6))-v*width,u,-v,Rules.Stream(id,7),true);
                    IvyRoot(V.Lerp(left,right,Rules.Unit(id,8))+v*width,u,v,Rules.Stream(id,9),true);
                }
                left = right; back = a; front = b;
            }
        }
    }
}
