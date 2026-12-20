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

        internal void Masonry()
        {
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
                int chalk = Mix(0xb69b73, 0x818679, .15f + .43f * ground.Moisture + .29f * Rules.Unit(key,1));
                float lip = Min(.36f, rise * .19f);
                int rows = (int)Rules.Clamp(Ceiling((rise-lip) / (1.18f*bond)), 2, 14);
                bool lateral = block.Half.X >= block.Half.Z;
                Point along = lateral ? new Point(1,0) : new Point(0,1);
                Point across = along.Right;
                float length = Max(block.Half.X, block.Half.Z), width = Min(block.Half.X, block.Half.Z);
                foreach (int s in Sides)
                {
                    Facing(i, across*s, along, width, length, foot, lip, rows, chalk, Rules.Stream(key,(ulong)(5+s)));
                    Facing(i, along*s, across, length, width, foot, lip, rows, chalk, Rules.Stream(key,(ulong)(9+s)));
                }
                Coping(At(block.Center, block.Top-lip), At(along,0), At(across,0), length, width, lip, chalk, key);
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
            // Keep the lower work at its original height. Each additional
            // through-stone course lies directly under the finished coping.
            float bed = island.Walls[index].Top - lip;
            float h = bed - foot;
            int upper = (int)Round((block.Top - island.Walls[index].Top) / Stonework.Thickness);
            // Low, close courses carry the heavier lifts. Broken vertical
            // joints keep a continuous load path from the cap down to rock.
            int count = (int)Rules.Clamp(Round(span/(2.03f*bond)),1,14);
            float pitch = span / count;
            float low = foot;
            for (int j = 0; j < rows + upper; j++)
            {
                ulong row = Rules.Stream(key,(ulong)j+10);
                float t = (j+1f) / rows;
                float high = j < rows ? foot + h * t * (.735f + .265f*t) :
                    bed + (j + 1 - rows) * Stonework.Thickness;
                bool shift = j % 2 == 1 && count > 1;
                float x = start;
                for (int k = 0; k < count + (shift ? 1 : 0); k++)
                {
                    ulong stone = Rules.Stream(row,(ulong)k+1);
                    float next = k == count - (shift ? 0 : 1) ? end :
                        start + pitch * (k + (shift ? .5f : 1) + .23f*(Rules.Unit(stone,1)-.5f));
                    Point site = mid + right*((x+next)*.5f) + normal*Mortar;
                    Surface rock = island.Sample(site);
                    float above = low - rock.Y;
                    if (high > rock.Y - .65f - (next-x)*.42f)
                    {
                        float wet = Max(rock.Water, rock.Y + rock.Flood*.66f);
                        float soak = Rules.Ease((wet + .84f + .63f*rock.Moisture - low) * .77f);
                        int baseTint = Mix(chalk, 0x41594c, .78f*soak);
                        int face = Tint(baseTint, .776f + .348f*Rules.Unit(stone,2));
                        bool close = above < 3.2f && high > rock.Y - .46f;
                        V heel = At(mid,low) + u*x;
                        if (close && (span > 1 || bond < 1.4f) && Rules.Unit(stone,4)*bond < 1.15f)
                            Ashlar(heel,u,n,next-x,high-low,face,stone,rock.Water);
                        else Course(heel,u,n,next-x,high-low,face);
                        if (close && above > -.6f && Rules.Unit(stone,5)*bond < .22f && next-x > .7f)
                            JointGrowth(heel + u*(next-x) + Y*(high-low),u,n,stone,rock,face);
                    }
                    x = next;
                }
                low = high;
            }
        }

        // Four worn arrises leave the mortar bed in shadow. A spalled corner
        // exposes a triangular patch of lighter stone with its own normal.
        void Ashlar(V a, V u, V n, float width, float rise, int face, ulong key,
                    float water = float.NegativeInfinity, bool pier = false)
        {
            V b = a + u*width, c = b + Y*rise, d = a + Y*rise;
            float edge = Min(Min(width,rise)*.20f,.061f);
            float depth = Mortar*(.55f + .43f*Rules.Unit(key,10));
            // Dress the piers and small courses with stock cut stone. Keep
            // the large quarry lifts individually fitted to their waterline.
            if (parts != null && width >= .36f && width <= 1.65f && rise >= .18f && rise <= .66f)
            {
                var block = parts.Blocks[Rules.Stream(key,15) % (ulong)parts.Blocks.Length];
                V size = block.Max-block.Min;
                // The pier already has a solid core. A curtain wall needs
                // mortar behind the exposed seams between chamfered blocks.
                if (!pier) Panel(a,b,c,d,n,Tint(face,.45f),Matte);
                V pivot = a+u*(width*.5f)+Y*.005f+n*(depth-.12f);
                Place(block,pivot,V.Cross(Y,n)*((width-.012f)/size.X),Y*((rise-.01f)/size.Y),
                      n*(.12f/block.Max.Z),face,.55f);
                return;
            }
            V front = n*depth;
            V p = a + front + u*(edge*(.31f+Rules.Unit(key,11))) + Y*(edge*.59f);
            V q = b + front - u*(edge*(.48f+Rules.Unit(key,12))) + Y*(edge*.73f);
            V r = c + front - u*(edge*(.31f+Rules.Unit(key,13))) - Y*(edge*.79f);
            V s = d + front + u*(edge*(.59f+Rules.Unit(key,14))) - Y*(edge*(.52f+Rules.Unit(key,15)));
            int bed = Tint(face,.45f), heel = Tint(face,.78f), sun = Tint(face,1.15f);
            Panel(a,b,q,p,n-Y,bed,Matte,heel);
            Panel(b,c,r,q,n+u,bed,Matte,Tint(face,.92f));
            if (Rules.Unit(key,16) < .31f)
            {
                V left = V.Lerp(s,p,.125f+.21f*Rules.Unit(key,17));
                V top = V.Lerp(s,r,.071f+.132f*Rules.Unit(key,18));
                Panel(p,q,r,left,n,heel,Matte,face);
                Tri(left,r,top,n,face);
                Panel(a,d,left,p,n-u,bed,Matte,heel);
                Panel(d,c,r,top,n+Y,bed,Matte,sun);
                Tri(d,left,top,n-u+Y,heel,Matte,sun);
            }
            else
            {
                Panel(p,q,r,s,n,heel,Matte,face);
                Panel(a,d,s,p,n-u,bed,Matte,heel);
                Panel(d,c,r,s,n+Y,bed,Matte,sun);
            }
            // A horizontal mineral deposit follows the local water surface.
            // Keep cuts beneath the upper corners of worn blocks.
            float stain = water+.085f-p.Y;
            if (stain > .04f && stain < rise*.67f && width > .38f)
            {
                V left = p + u*.052f + n*.002f;
                V right = q - u*.046f + n*.002f;
                V high = Y*stain;
                Panel(left,right,right+high,left+high,n,0x2b4843,Matte,0x46685f);
                Panel(left+high,right+high,right+high+Y*.036f,left+high+Y*.031f,n,0x888f77,Matte,face);
            }
        }

        void Course(V a, V u, V n, float width, float rise, int face)
        {
            float edge = Min(.045f,Min(width,rise)*.17f);
            V b = a + u*width, c = b + Y*rise, d = a + Y*rise;
            V p = b - u*edge, q = c - (Y+u)*edge, r = d - Y*edge;
            int shade = Tint(face,.49f);
            Panel(a,p,q,r,n,Tint(face,.79f),Matte,face);
            Panel(b,c,q,p,n,shade,Matte,Tint(face,.77f));
            Panel(d,c,q,r,n,shade,Matte,Tint(face,1.11f));
        }

        void Coping(V center, V u, V v, float half, float width, float lip, int color, ulong key)
        {
            half -= Mortar; width -= Mortar;
            if (half <= .01f || width <= .01f) return;
            int count = (int)Rules.Clamp(Ceiling(half/(1.36f*bond)),1,12);
            int crown = Mix(color,0xd6b67a,.28f);
            foreach (int s in Sides)
            {
                V p = center + u*(half*s);
                Panel(p-v*width,p+v*width,p+v*(.84f*width)+Y*lip,p-v*(.84f*width)+Y*lip,u*s,
                      Tint(color,.72f),Matte,crown);
            }
            for (int k = 0; k < count; k++)
            {
                V a = center + u*(half*(2f*k/count-1));
                V b = center + u*(half*(2f*(k+1)/count-1));
                int c = Mix(crown,0x777747,Rules.Unit(key,200+(ulong)k)*.76f);
                V edge = v*width, top = v*(.84f*width);
                foreach (int s in Sides)
                    Panel(a+edge*s,b+edge*s,b+top*s+Y*lip,a+top*s+Y*lip,v*s,Tint(c,.69f),Matte,c);
                Panel(a-top+Y*lip,b-top+Y*lip,b+top+Y*lip,a+top+Y*lip,Y,c);
            }
        }
    }
}
