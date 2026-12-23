using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        const float BeamSeat = .49f;

        // What a place does to the stone that stands there: wet earth and old
        // floods from below, rain through the broken coping from above, salt
        // where the wind dries it. All of it changes from one place to the next
        // and none of it at a line, so walls and corners can share it.
        int OldStone(IslandAtlas atlas, StoneArm arm, Point at, Point outward, float y, WallUse use, float shelter)
        {
            Point p = island.Frame.ToGeographic(at);
            var cell = atlas.Ruins[SurveyGrid.Index(p)];
            var land = atlas.Land[arm.Ruin.Cell];
            float damp = cell.Damp / 255f, salt = land.Salt / 255f, grain = Quarried(p, y), head = arm.Spring;
            float fracture = Min(1, arm.Loss * (.51f + grain * .73f) + cell.Roots / 255f * (arm.Ruin.Why == Cause.Roots ? .57f : .23f));
            int rock = Mix(arm.Rock, 0xc58b56, .32f * grain * (1 - arm.Hard));
            if (use == WallUse.Water) rock = Mix(rock, 0x527467, .36f);
            if (use == WallUse.Store) rock = Mix(rock, 0xc9a472, .42f);
            rock = Tint(rock, (.85f + .16f * grain) * (1 - .17f * cell.Shade / 255f));
            if (y > shelter)
            {
                float wind = island is IRockSurvey survey ? Max(0, -outward.Dot(survey.PrevailingWind)) : 0;
                float exposure = (.25f + .75f * wind) * land.Wind / 255f;
                float cut = Vein(p, arm.Wall.Top, arm.Hard), run = Rules.Ease(1 - (head - y) / (3.5f + exposure * 8));
                float flow = run * (.18f + exposure + cell.Fracture / 255f * .54f) * cut;
                rock = Mix(rock, Mix(0x795239, 0x294537, damp), flow * (.29f + .49f * damp));
                rock = Mix(rock, 0xdbc9a8, salt * exposure * (1 - damp) * (.54f - cut * .32f));
            }
            float soil = StoneBed(at);
            if (cell.FloodCm > 0) soil = Max(soil, island.Sample(at).Water);
            float soak = soil + damp * (.66f + fracture + (arm.Ruin.Why == Cause.Seepage ? .65f : 0));
            float wet = .72f * Rules.Ease((soak - y + .63f) * .82f) + .42f * damp * Rules.Ease((y - head + 2.5f) / 3);
            return Mix(rock, Mix(0x734a32, 0x34523a, damp), wet);
        }

        // One bed of rock is not the next. It turns over some metres, far wider
        // than a stone, so two pieces that meet agree on it wherever they are cut.
        static float Quarried(Point p, float y)
        {
            float x = p.X / 5.3f, h = y / 4.1f, z = p.Z / 5.3f, i = Floor(x), j = Floor(h), k = Floor(z), sum = 0;
            for (int c = 0; c < 8; ++c)
            {
                int a = c & 1, b = c >> 1 & 1, d = c >> 2;
                float share = Rules.Ease(a == 0 ? 1 - x + i : x - i) * Rules.Ease(b == 0 ? 1 - h + j : h - j) * Rules.Ease(d == 0 ? 1 - z + k : z - k);
                sum += share * Rules.Unit((ulong)(uint)((int)i + a) << 32 | (uint)((int)k + d), (uint)((int)j + b));
            }
            return sum;
        }

        // Heights at which the colour of a wall is taken, closer together where
        // the damp climbs from the ground and where the rain comes off the coping.
        static IEnumerable<(float low, float high)> Beds(float low, float high, float floor, float head)
        {
            if (high - low < .0001f) yield break;
            float at = low;
            for (int mark = 0; mark < 4; ++mark)
            {
                float bed = mark == 0 ? floor + .8f : mark == 1 ? floor + 2.6f : mark == 2 ? head - 1.8f : high;
                if (mark < 3 && (bed - at < .7f || high - bed < .7f)) continue;
                int rows = (int)Max(1, Ceiling((bed - at) / 3.2f));
                float rise = (bed - at) / rows, from = at;
                for (int row = 1; row <= rows; ++row)
                {
                    float to = row == rows ? bed : from + rise * row;
                    yield return (at, to);
                    at = to;
                }
            }
        }

        // An old wall is one flush face, from corner to corner and from its foot
        // to its coping. The shader lays the courses and the scan carries their
        // relief. Neither knows this mesh: a stone, a margin or a thicker bed
        // cut in here would run askew through the stones that are drawn on it.
        sealed class WallFace
        {
            readonly Workshop shop;
            readonly IslandAtlas atlas;
            readonly StoneArm arm;
            readonly Point face, normal;
            readonly V u, n, mid;
            readonly float end, head, foot, floor, shelter;
            readonly SiteRecord roof;
            readonly WallUse use;
            readonly bool covered, plate;

            public WallFace(Workshop shop, IslandAtlas atlas, StoneArm arm, Point normal, WallBay room)
            {
                this.shop = shop;
                this.atlas = atlas;
                this.arm = arm;
                this.normal = normal;
                u = At(arm.Along, 0);
                n = At(normal, 0);
                mid = At(arm.Wall.Center, 0);
                end = arm.End;
                head = arm.Spring;
                foot = arm.Foot;
                face = arm.Wall.Center + normal * WallRadius;
                floor = shop.StoneBed(face);
                use = room.Use;
                covered = room.Cover.Kind == Feature.Roof;
                roof = covered ? room.Cover : room.Original;
                shelter = room.Shelter;
                plate = roof.Kind == Feature.Roof && roof.Y > foot && roof.Y + roof.Height < head;
            }

            public void Build()
            {
                float at = foot;
                if (plate)
                {
                    Lay(foot, roof.Y);
                    at = roof.Y + Landing(roof.Y);
                }
                Lay(at, head);
            }

            void Lay(float low, float high)
            {
                int count = (int)Max(1, Ceiling(end * 2 / 3.1f));
                foreach (var (at, to) in Beds(low, high, floor, head))
                    for (int k = 0; k < count; ++k)
                        Field(-end + 2 * end * k / count, k + 1 == count ? end : -end + 2 * end * (k + 1) / count, at, to);
            }

            void Field(float left, float right, float low, float high)
            {
                V At(float x, float y) => mid + u * x + Y * y + n * WallRadius;
                shop.Shaded(At(left, low), At(right, low), At(right, high), At(left, high), n,
                    Stone(left, low), Stone(right, low), Stone(right, high), Stone(left, high));
            }

            int Stone(float x, float y) =>
                shop.OldStone(atlas, arm, face + arm.Along * x, normal, y, use, shelter);

            float Landing(float lintel)
            {
                // An end wall meets the raked fascia. The header
                // sockets belong only to the walls along the gallery.
                if (Abs(shop.WorkAxis(roof.Direction).Dot(arm.Along)) < .99f)
                {
                    Lay(lintel, lintel + roof.Height);
                    return roof.Height;
                }
                // Partition the actual landing at the two arrises of
                // every timber. Omit the buried stone behind each end.
                V rise = Y * (roof.Height * BeamFraction);
                V a = mid + Y * lintel + n * WallRadius;
                V b = a - n * (WallRadius - BeamSeat);
                void Rebate(float x, float z, bool opening)
                {
                    V l = a + u * x, r = a + u * z;
                    if (covered && opening) return;
                    if (!covered && !opening)
                    {
                        shop.Panel(l, r, r + rise, l + rise, n, Tint(arm.Rock, .78f), Matte, arm.Rock);
                        return;
                    }
                    V g = b + u * Min(end - .142f, z), h = b + u * Max(.142f - end, x);
                    shop.Panel(l, r, g, h, Y, arm.Rock);
                    shop.Panel(h, g, g + rise, h + rise, n, Tint(arm.Rock, .59f));
                    shop.Panel(l + rise, r + rise, g + rise, h + rise, -Y, Tint(arm.Rock, .52f));
                    if (opening || x == -end) shop.Panel(l, h, h + rise, l + rise, u, arm.Rock);
                    if (opening || z == end) shop.Panel(r, g, g + rise, r + rise, -u, arm.Rock);
                }
                float length = roof.Radius * 2, start = -end;
                int bays = HeaderCount(length);
                for (int i = 0; i < bays; ++i)
                {
                    float x = (i + .5f) * (length / bays) - roof.Radius;
                    Rebate(start, x - BeamWidth / 2, false);
                    Rebate(x - BeamWidth / 2, x + BeamWidth / 2, true);
                    start = x + BeamWidth / 2;
                }
                Rebate(start, end, false);
                return covered ? roof.Height : rise.Y;
            }
        }

        // A flat piece with a colour of its own at each corner.
        void Shaded(V a, V b, V c, V d, V outward, int p, int q, int r, int s)
        {
            V n = V.Normalize(V.Cross(c - a, d - b));
            if (V.Dot(n, outward) < 0) { (a, b) = (b, a); (d, c) = (c, d); (p, q) = (q, p); (s, r) = (r, s); n = -n; }
            int i = Add(a, n, p, Matte);
            Add(b, n, q, Matte);
            Add(c, n, r, Matte);
            Add(d, n, s, Matte);
            Face(i, i + 1, i + 2); Face(i, i + 2, i + 3);
        }
    }
}
