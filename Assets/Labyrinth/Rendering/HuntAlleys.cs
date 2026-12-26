using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    internal sealed partial class Fittings
    {
        // On the curtain wall only the sockets, a nailed ledger and the
        // lime behind a torn-out upper floor remain. There is no room
        // behind this face, so it carries no doors or painted windows.
        static void LostFloor(Mason m, Side s, int way, float pick)
        {
            float baseY = 3.04f + .7f * pick, top = Min(s.Height - .16f, baseY + 2.4f + 1.4f * pick);
            if (top < baseY + 1) return;
            int start = (int)(pick * 4), end = System.Math.Min(10, start + 4 + (int)(4 * m.Roll()));
            var f = m.F;
            uint lime = Dye(Plasters[m.Index % Plasters.Length], 0x726f61, .32f);
            for (int i = start; i < end; i++)
            {
                float x = i - 5, h = top - m.Roll() * .63f;
                float low = baseY + .7f * m.Roll();
                f.Panel(s, x, baseY, x + 1, h, .046f, lime, Matte, DistrictPanels.Plaster);
                f.Board(s, x + .05f, (h + baseY) * .5f, .08f, .1f, h - baseY, .13f, Oak);
                f.Board(s, x + .5f, baseY, .13f, 1, .24f, .22f, Dark);
                if (m.Roll() > .35f)
                {
                    float length = .24f + .48f * m.Roll();
                    f.Board(s, x + .12f, baseY + .13f, length / 2, .18f, .2f, length, Cedar);
                    f.Panel(s, x + .04f, baseY + .04f, x + .2f, baseY + .22f, length + .006f, Ash, Wood);
                }
                else f.Panel(s, x + .42f, low, x + .60f, low + .19f, .053f, 0x514a41, Matte);
            }
            m.Keep(s, way, (start + end) * .5f - 5, (top + baseY) * .5f, end - start, top - baseY);
        }

        // One house, in its own frame. All dimensions are measured from the
        // standing walls, stair saddle and furniture that block a visitor.
        sealed class AlleyArt
        {
            readonly Mason m;
            readonly AlleyHouse h;
            readonly Vector3 across, back;
            readonly Fittings body, fine;
            readonly float w, d, plate, ridge;
            readonly uint lime, beam, stain, slate;
            readonly ulong seed;

            internal AlleyArt(Mason mason, AlleyHouse room)
            {
                m = mason; h = room; body = m.F; fine = m.Fine;
                across = new Vector3(h.Along.X, 0, h.Along.Z);
                back = new Vector3(-h.Out.X, 0, -h.Out.Z);
                w = h.Width; d = h.Depth;
                plate = h.Left.Top; ridge = h.Light?.Header.Top ?? h.Rear.Top;
                seed = Rules.Stream(m.Seed, (ulong)(int)(h.At(0, 0).Distance(m.Bay.At) * 100) + (ulong)h.Front);
                uint chalk = Plasters[(int)(Roll(1) * 5.99f)];
                lime = Dye(chalk, 0x514e3c, h.Use == AlleyUse.Broken ? .36f + .32f * h.Damp : .46f * h.Damp);
                beam = Dye(0x38281f, 0x76503a, Roll(2) * (1 - .62f * h.Damp));
                stain = (h.Upstairs ? h.Neighbour : h.Use) switch
                {
                    AlleyUse.Windlass => 0x305555, AlleyUse.Loom => 0x994c30,
                    AlleyUse.Winder => 0xa47b36, AlleyUse.Cloth => 0x486a64,
                    AlleyUse.Shelter => Dye(Wine, 0x685839, h.Damp),
                    AlleyUse.Broken or AlleyUse.Stores when h.Upstairs => 0x38506a,
                    _ => 0x91734a
                };
                slate = Slates[h.Lot.Face];
            }

            float Roll(int n) => Rules.Unit(seed, (ulong)n);
            Vector3 P(float x, float y, float z) => m.Put(h.At(x, z), y);
            float Bed(float x, float z) => m.Ground(h.At(x, z));

            // Pegged timbers also show their torn-off ends. Opposite faces
            // keep the correct winding on either hand of the house.
            static void Timber(Fittings f, Vector3 at, Vector3 a, Vector3 b, Vector3 c, uint color, byte kind = Wood, byte panel = 0, bool through = false)
            {
                void Pair(Vector3 n, Vector3 u, Vector3 v)
                {
                    if (Vector3.Dot(Vector3.Cross(u, v), n) < 0) u = -u;
                    Vector3 front = at + n, rear = at - n;
                    f.Face(front - u - v, front + u - v, front + u + v, color, kind, front - u + v, panel);
                    f.Face(rear + u - v, rear - u - v, rear - u + v, color, kind, rear + u + v, panel);
                }
                Pair(a, b, c);
                if (!through) Pair(b, c, a);
                Pair(c, a, b);
            }

            void Box(Fittings f, float x, float y, float z, float width, float height, float depth, uint color,
                     byte kind = Wood, bool through = false) =>
                Timber(f, P(x, y, z), across * (width / 2), Y * (height / 2), back * (depth / 2), color, kind, through: through);

            void Brace(Fittings f, Vector3 a, Vector3 b, float width, float height, uint color)
            {
                Vector3 axis = Vector3.Normalize(b - a);
                var side = Vector3.Normalize(Vector3.Cross(axis, Abs(axis.Y) > .98f ? back : Y));
                Timber(f, (a + b) * .5f, (b - a) * .5f, side * (width / 2), Vector3.Cross(axis, side) * (height / 2), color);
            }

            internal void Build()
            {
                Wall(h.Rear, h.Light != null); Wall(h.Left); Wall(h.Right);
                if (h.Light != null) Reveal(h.Light);
                if (h.Window >= 0) Shutter(m.Plan.Hazards[h.Window]);
                if (h.Use == AlleyUse.Broken) { Breach(); return; }
                Frame();
                Roof();
                if (h.Gable) Gable();
                if (h.Upstairs) Landing();
                Bench();
            }

            // A surviving pair of corner posts carries the lintel. The
            // shutter and its load move from the pin in this same frame.
            void Shutter(Hazard pot)
            {
                Point right = pot.Along.Right;
                var outwards = new Vector3(pot.Along.X, 0, pot.Along.Z);
                var along = new Vector3(right.X, 0, right.Z);
                float span = Abs(h.Lintel.Half.Dot(right));
                float offset = (h.Lintel.At - pot.WindowFoot).Dot(right);
                Scar(pot);
                float seat = pot.Sill;
                Vector3 On(float x, float y, float z) => m.Put(pot.WindowFoot + right * x + pot.Along * z, seat + y);
                void Piece(float x, float y, float z, float width, float high, float depth, uint color) =>
                    Timber(body, On(x, y, z), along * (width * .5f), Y * (high * .5f), outwards * (depth * .5f), color);
                Piece(offset, -.095f, -.09f, span * 2, .19f, .26f, beam);
                foreach (int sign in Sides)
                {
                    float x = offset + sign * (span - .09f);
                    float drop = seat - h.Lot.Bottom;
                    Timber(body, On(x, -drop / 2, -.09f), along * .095f, Y * (drop / 2), outwards * .105f, beam, through: true);
                    float post = sign * (Hazard.Shutter * .5f + .067f);
                    Piece(post, .39f, .27f, .129f, .78f, .60f, beam);
                    Brace(body, On(post, -.17f, -.04f), On(post, -.08f, .43f), .09f, .10f, Cedar);
                    // Finish the reveal against the stub of its old floor.
                    // Even a lost wall leaves the diagonal from the plate.
                    float reach = Abs(x - post);
                    if ((x - post) * sign < .36f) continue;
                    float stop = post + sign * Min(reach, sign == h.Hand ? 1.03f : .58f);
                    Brace(body, On(stop, -.04f, -.08f), On(post, .79f, .04f), .13f, .137f, beam);
                    if (reach > .75f && sign == h.Hand)
                    {
                        float size = Abs(stop - post);
                        Piece(post + sign * size * .41f, .09f, -.09f, size * .82f, .18f, .14f, Cedar);
                        Piece(post + sign * size * .26f, .25f, -.09f, size * .52f, .14f, .14f, Ash);
                    }
                }
                Piece(0, -.058f, Hazard.SillLip / 2, Hazard.Casing, .116f, Hazard.SillLip, Cedar);
                Piece(0, .39f, .018f, Hazard.Shutter, .78f, .07f, Dark);
                Piece(0, .84f, .265f, Hazard.Casing + .11f, .12f, .79f, beam);
            }

            // Old pieces of glazed collars driven into the joints below
            // the window. Follow each paving stone or the exposed earth;
            // there is no floating disc when the lane falls away.
            void Scar(Hazard pot)
            {
                for (int i = 0; i < 6; i++)
                {
                    Point chip = Point.Forward(i * 2.4f + .7f);
                    var at = pot.At + chip * (pot.Reach * (.23f + .51f * Roll(94 + i)));
                    float y = m.Ground(at);
                    float stone = PavedAt(m.Plan, m.Island, pot.Bay, at);
                    if (!float.IsNaN(stone)) y = Max(y, stone);
                    if (Abs(y - pot.Y) > .26f) continue;
                    Vector3 p = m.Put(at, y + .011f);
                    var a = new Vector3(chip.X, 0, chip.Z);
                    var b = Vector3.Cross(a, Y);
                    float size = .042f + .032f * Roll(101 + i);
                    fine.Face(p - a * size, p + b * size, p + a * (.6f * size) + Y * .019f,
                        i % 3 == 0 ? 0xc6a570u : 0x9b563bu, Matte);
                }
            }

            void Wall(in Built wall, bool covered = false)
            {
                float sill = Min(wall.Top - .18f, h.High + .19f + .48f * h.Damp);
                var foot = X * wall.Half.X;
                var end = Z * wall.Half.Z;
                Timber(body, m.Put(wall.At, (sill + wall.Bottom) / 2), foot, Y * ((sill - wall.Bottom) / 2), end,
                    0x766d60, Matte, Courses(h.Lot.Face), through: true);
                Timber(body, m.Put(wall.At, (wall.Top + sill) / 2), foot, Y * ((wall.Top - sill) / 2), end,
                    lime, Matte, DistrictPanels.Plaster, through: covered);
                // Both end cuts meet another stud, and the ledge at the
                // stonework is only a finger wide. Keep its exposed faces.
                bool east = wall.Half.X > wall.Half.Z;
                var longEdge = east ? foot : end;
                var outer = (east ? end + Z * .016f : foot + X * .016f);
                Timber(fine, m.Put(wall.At, sill), outer, longEdge, Y * .07f, beam, through: true);
            }

            void Reveal(GalleryLight light)
            {
                float x = light.X, width = light.Width, low = h.Rear.Top;
                float high = light.Header.Bottom, z = d - AlleyHouse.Back / 2;
                const float stud = .112f, head = .148f;

                // Plaster stops at the timber shoulders. Lining the
                // opening with both would leave two faces in one plane.
                void Lime(float a, float b, float foot, float top) =>
                    Timber(body, P((a + b) / 2, (foot + top) / 2, z), across * ((b - a) / 2),
                        Y * ((top - foot) / 2), back * (AlleyHouse.Back / 2), lime, Matte, DistrictPanels.Plaster);
                Lime(-w / 2, x - width / 2 - stud, low, high + head);
                Lime(x + width / 2 + stud, w / 2, low, high + head);
                Lime(-w / 2, w / 2, high + head, light.Header.Top);

                // An inset sill and bearing lintel, with their housings
                // caught in the posts. Keep the measured opening empty.
                Box(body, x, low - .062f, z - .014f, width + .34f, .124f, .262f, Cedar);
                Box(body, x, high + head / 2, z, width + .42f, head, .232f, beam);
                foreach (int sign in Sides)
                {
                    float side = x + sign * (width + stud) / 2;
                    Box(body, side, (low + high) / 2, z, stud, high - low, .227f, beam, through: true);
                    Box(fine, side, low - .054f, z - .02f, .038f, .10f, .276f, Iron, Metal);
                    Box(fine, side, high + .066f, z, .044f, .05f, .26f, Ash);
                }
            }

            void Frame()
            {
                float x = (w - AlleyHouse.Post) / 2;
                foreach (int sign in Sides)
                {
                    float leg = x * sign, y = Bed(leg, .13f) - .17f;
                    Box(body, leg, (plate + y) / 2, .12f, .21f, plate - y, .25f, beam, through: true);
                    Box(fine, leg, plate - .19f, .12f, .23f, .12f, .28f, stain);
                    float tail = h.High + .32f;
                    // One raking brace on the lane face and its corresponding
                    // sole plate. The post, rail and socket carry the canopy.
                    Brace(body, P(leg, plate - .53f, .14f), P(leg - sign * .52f, plate - .06f, .14f), .14f, .12f, Cedar);
                    Brace(fine, P(leg, tail, .23f), P(leg, plate - .15f, d - .27f), .23f, .12f, beam);
                    Box(fine, leg, plate - .08f, d / 2, .215f, .18f, d, beam);
                    if (h.Upstairs)
                        Box(fine, leg, h.Gallery.Top - .12f, d / 2, .235f, .2f, d, Cedar);
                }
                Box(body, 0, plate - .05f, .14f, w, .2f, .22f, beam);
                // The lime was applied around the frame, leaving the studs
                // and the head of the old recess visible at the back.
                Timber(fine, P(0, h.High + 1.82f, d - .205f), Y * .0575f, across * (w / 2), back * .07f, beam, through: true);
                foreach (int sign in Sides)
                    Box(fine, sign * (w * .5f - .25f), (h.High + ridge) * .5f, d - .22f, .145f, ridge - h.High, .16f, beam, through: true);
            }

            void Roof()
            {
                float edge = d - AlleyHouse.Back - h.Cover.Half.Dot(new Point(Abs(h.Out.X), Abs(h.Out.Z))) * 2;
                float rear = d - .1f, y = h.Cover.Bottom;
                float H(float at) => y + .11f + (ridge - y - .11f) * ((at - edge) / (rear - edge));
                int bays = h.Spans;
                for (int i = 0; i <= bays; i++)
                {
                    if (h.OpenRoof && i > 1 && i < bays - 1) continue;
                    float x = (w - .18f) * (i / (float)bays - .5f);
                    float start = i == 0 || i == bays ? .03f : edge * (.20f + .68f * Roll(11 + i));
                    var a = P(x, plate - .018f, start);
                    var end = P(x, ridge - .073f, rear + .07f);
                    Brace(body, a, end, .105f, .136f, beam);
                    if (start > .22f)
                        Brace(fine, P(x, plate - .025f, .09f), P(x + .015f, plate + .008f, start - .07f), .11f, .11f, Cedar);
                }
                // The old boards keep the weight. Some of the slate has
                // slipped off, leaving sun on the jagged ends of the joists.
                for (int i = 0; i < bays; i++)
                {
                    if (h.OpenRoof && i != 0 && i != bays - 1) continue;
                    float x = w * (i / (float)bays - .5f), u = x + w / bays;
                    float lip = edge - .03f - .14f * Roll(30 + i);
                    var a = P((x + u) / 2, H(lip) - .064f, lip);
                    var b = P((x + u) / 2, H(rear) - .064f, rear);
                    Timber(body, (a + b) / 2, across * ((u - x) / 2), Y * .041f, (b - a) / 2, Dye(0x57432c, beam, Roll(i + 36)));
                    for (int course = 0; course < 4; course++)
                    {
                        if (course == 0 && Roll(46 + i) < .33f) continue;
                        float front = lip + (rear - lip) * course / 4, end = lip + (rear - lip) * (course + 1) / 4;
                        uint tile = Dye(slate, 0x877356, Roll(53 + course * 10 + i) * .45f);
                        fine.Flat(P(x, H(front) + .042f, front), P(u, H(front) + .042f, front), P(u, H(end), end), P(x, H(end), end), tile, Matte, Courses(i + course));
                    }
                }
            }

            // The surviving half of a steep gable. The tie carries the
            // upright, the rake sits on the side pier and the last run of
            // boards lies on a pair of rafters, torn away towards the back.
            void Gable()
            {
                float height = h.King.Top - plate;
                float x = (w * .5f - .08f) * h.Hand;
                float high = h.King.Top, low = plate + .09f;
                float cheek = h.Cheek.Top - plate;
                float depth = Min(d * .46f, .37f + height * .51f);
                Box(body, 0, (h.King.Bottom + high) * .5f, .14f, .17f, high - h.King.Bottom, .20f, beam, through: true);
                float mid = (h.Cheek.At - h.Lot.At).Dot(h.Along);
                float extent = Abs(h.Cheek.Half.Dot(h.Along));
                Timber(body, m.Put(h.Cheek.At, plate + cheek * .5f), across * extent, Y * (cheek / 2),
                    back * .065f, lime, Matte, DistrictPanels.Plaster, through: true);
                Box(fine, mid, plate + cheek, .14f, extent * 2 + .1f, .105f, .19f, beam);
                Box(fine, mid + h.Hand * extent, plate + cheek * .5f, .14f, .145f, cheek + .12f, .206f, beam);
                Brace(fine, P(x * .56f, plate, .05f), P(.05f * h.Hand, plate + cheek, .05f), .08f, .094f, Cedar);
                // Two ends of the opposite roof, still pegged to the
                // higher pier and to the surviving ridge respectively.
                Brace(body, P(-x, low, .14f), P(-x * .73f, low + height * .24f, .14f), .14f, .13f, beam);
                Brace(body, P(0, high, .14f), P(-x * .25f, high - .28f * height, .14f), .14f, .14f, beam);
                float YAt(float t, float z) => high + (low - high) * t - .18f * (z - .14f);
                Vector3 At(float t, float z, float lift = 0) => P(t * x, YAt(t, z) + lift, z);
                // The ridge runs back down to a second post on the roof.
                float bearing = h.Cover.Top + (ridge - h.Cover.Top) * Max(0, depth - .5f) / (d - .5f);
                Brace(body, P(0, bearing - .10f, depth), At(0, depth), .15f, .17f, beam);
                Brace(body, At(0, -.49f), At(0, depth + .24f), .15f, .18f, Cedar);
                Brace(body, At(-.04f, .14f), At(1.14f, .14f), .20f, .17f, beam);
                Brace(body, At(-.04f, depth), At(1.12f, depth), .13f, .15f, beam);
                Brace(body, At(1, -.46f), At(1, depth + .10f), .17f, .14f, beam);
                for (int k = 0; k < 5; k++)
                {
                    float z = -.22f + .16f * (Roll(k + 67) - .5f);
                    float a = k * .226f, b = a + .224f;
                    Vector3 u = At(a, z, .12f), v = At(b, z, .12f);
                    float end = depth + Roll(k + 73) * .34f;
                    Vector3 r = At(b, end, .12f), q = At(a, end, .12f);
                    Vector3 lip = Y * .08f;
                    body.Flat(u, v, r, q, Dye(slate, Ash, Roll(k + 79) * .30f), Matte, Courses(k));
                    if (h.Hand < 0) { (u, v) = (v, u); (q, r) = (r, q); }
                    body.Face(u, u - lip, v - lip, Cedar, Wood, v);
                    body.Face(u - lip, q - lip, r - lip, 0x543b2e, Wood, v - lip);
                    body.Face(q, r, r - lip, Dark, Wood, q - lip);
                    if (k == (h.Hand > 0 ? 0 : 4)) body.Face(u, q, q - lip, Cedar, Wood, u - lip);
                    if (k == (h.Hand > 0 ? 4 : 0)) body.Face(v, v - lip, r - lip, Cedar, Wood, r);
                }
            }

            void Breach()
            {
                foreach (int sign in Sides)
                {
                    var part = sign == 1 ? h.Right : h.Left;
                    float z = d * .5f - (part.At - h.Lot.At).Dot(h.Out) - Abs(part.Half.Dot(h.Out));
                    float leg = sign * (w - .18f) / 2;
                    Brace(fine, P(leg, plate, z), P(leg, plate + .19f * Roll(sign + 13), d - .2f), .2f, .13f, beam);
                    Box(body, leg, plate + .18f, z + .14f, .14f, .48f, .16f, Dark);
                }
                for (int i = 0; i < 5; i++)
                {
                    float x = w * (i - 2) / 5;
                    Brace(fine, P(x, ridge - .14f, d - .04f), P(x - .04f, ridge - .19f - Roll(i + 17) * .27f,
                        d - .33f - Roll(i + 30) * .49f), .13f, .16f, beam);
                }
            }

            void Landing()
            {
                Steps(m, h.Stair.Treads);
                float y = h.Gallery.Top, z = d - AlleyHouse.Back - AlleyHouse.Landing;
                float width = Abs(h.Gallery.Half.Dot(h.Along)) * 2;
                float mid = -h.Hand * (AlleyHouse.Flight * .5f);
                // The boxed stair supports the landing. It has no invisible
                // den underneath the upper treads.
                float span = d - AlleyHouse.Back;
                Vector3 a = P(h.StairX, h.Lot.Bottom, z), b = P(h.StairX, y - .13f, span);
                Timber(body, (a + b) / 2, across * (AlleyHouse.Flight * .5f), Y * ((b.Y - a.Y) / 2),
                    back * (AlleyHouse.Landing / 2), beam);
                for (int i = 0; i < 5; i++)
                    Box(body, h.StairX, y - .066f, z + AlleyHouse.Landing * ((i + .5f) / 5), AlleyHouse.Flight, .13f, AlleyHouse.Landing / 5 - .006f, Cedar);
                var bottom = P(h.StairX, h.Stair.Top - h.Stair.Rise.Length - .15f, 0);
                var top = P(h.StairX, y - .15f, z);
                foreach (int sign in Sides)
                {
                    var edge = across * (sign * (.5f * AlleyHouse.Flight - .02f));
                    Vector3 low = P(h.StairX, h.Lot.Bottom, 0) + edge, high = P(h.StairX, h.Lot.Bottom, z) + edge;
                    if (sign < 0) body.Face(bottom + edge, top + edge, high, beam, Wood, low);
                    else body.Face(top + edge, bottom + edge, low, beam, Wood, high);
                    Box(body, mid + sign * (width / 2 - .065f), y + .26f, z - .05f, .12f, 1, .12f, beam);
                }
                Box(body, mid, y + .69f, z - .05f, width, .12f, .12f, beam);
                for (int i = -2; i <= 2; i++)
                    Box(fine, mid + width * i / 6, y + .32f, z - .05f, .07f, .66f, .07f, beam, through: true);
                Box(fine, mid, y - .065f, z - .05f, width, .17f, .12f, Cedar);
                Mending(mid, width, z, y);
                Pegs(mid, y);
            }

            // A homespun cover hung over the rail. A pale selvedge
            // follows the folds and the shortened, uneven warp ends.
            void Mending(float x, float width, float z, float y)
            {
                float span = width * (h.Damp > .23f ? .27f : .36f);
                float drop = Min(.68f, .42f + h.Damp * .8f);
                Vector3 Pile(int i, int edge)
                {
                    float u = i / 3f - 1;
                    float gather = .022f * ((i & 1) + .47f * Roll(280 + i));
                    float fall = drop * (1 - .11f * u * u - .07f * u);
                    float b = edge switch { 0 => .52f, 1 or 2 => .76f, 3 => .84f, 4 => .91f, _ => 1 };
                    return edge == 0 ? P(x + u * span, y + .76f - fall * b, z + .016f + .29f * gather) :
                           edge == 1 ? P(x + u * span, y + .763f, z + .016f) :
                           edge == 2 ? P(x + u * span, y + .763f, z - .116f) :
                           P(x + u * span + .017f * b, y + .76f - fall * b, z - .118f - gather);
                }
                for (int i = 0; i < 6; i++)
                {
                    for (int j = 0; j < 5; j++)
                    {
                        uint wool = j == 3 ? Canvas : i % 3 == 0 ? Dye(stain, Canvas, .20f) : stain;
                        var a = Pile(i, j); var b = Pile(i + 1, j); var c = Pile(i + 1, j + 1); var end = Pile(i, j + 1);
                        fine.Face(a, b, c, wool, Weave, end);
                        fine.Face(end, c, b, wool, Weave, a);
                    }
                    Vector3 low = Pile(i, 5), hem = (Pile(i + 1, 5) - low) * .17f;
                    Vector3 tie = low - Y * (.04f + .055f * Roll(292 + i));
                    fine.Face(low, low + hem, tie, Canvas, Weave);
                    fine.Face(low + hem, low, tie, Canvas, Weave);
                }
            }

            // When the street emptied, the pegs, repaired apron and a
            // few bobbins were left up beyond the damp lower courses.
            // Nothing hangs more than 6 cm off the rear wall.
            void Pegs(float x, float y)
            {
                float z = d - AlleyHouse.Back;
                const float at = 1.63f;
                bool weaver = h.Neighbour is AlleyUse.Winder or AlleyUse.Loom or AlleyUse.Cloth;
                Box(fine, x, y + at, z - .011f, 1.05f, .113f, .023f, Cedar);
                float bib = x - .21f * h.Hand;
                foreach (int sign in Sides)
                    Box(fine, bib + sign * .105f, y + at, z - .031f, .035f, .039f, .055f, Ash);

                float foot = y + (weaver ? .59f : .77f);
                // Straps hold the bib. A lighter patch is sewn over
                // the corner nearest the wearer's working hand.
                foreach (int sign in Sides)
                    Brace(fine, P(bib + sign * .105f, y + at, z - .047f),
                        P(bib + sign * .065f, y + 1.42f, z - .031f), .023f, .011f, Canvas);
                // The straps pull two high folds into the bib. Below
                // the belt they relax and the worn skirt hangs askew.
                Vector3 Fold(int i, float level, float a, float lip = 0)
                {
                    float u = i / 3f - 1, slack = Rules.Clamp((y + 1.29f - level) / .46f, 0, 1);
                    float pinch = (i & 1) == 0 ? -.006f : .006f + .009f * slack;
                    return P(bib + u * a + .022f * h.Hand * slack,
                        level + slack * (.016f * u + .012f * u * u),
                        z - .032f - pinch * (1 - .48f * u * u) - lip);
                }
                void Panel(float top, float a, float bottom, float b, uint color, float lip = 0)
                {
                    for (int i = 0; i < 6; i++)
                    {
                        var l = Fold(i, top, a, lip); var r = Fold(i + 1, top, a, lip);
                        var k = Fold(i + 1, bottom, b, lip); var end = Fold(i, bottom, b, lip);
                        fine.Face(l, r, k, color, Weave, end);
                        fine.Face(end, k, r, color, Weave, l);
                    }
                }
                Panel(y + 1.43f, .10f, y + 1.13f, .155f, stain);
                Panel(y + 1.13f, .155f, foot, .253f, stain);
                Panel(y + 1.16f, .167f, y + 1.12f, .169f, Canvas, .006f);
                Panel(foot + .06f, .236f, foot + .037f, .241f, Canvas, .006f);
                float patch = bib + .115f * h.Hand;
                Box(fine, patch, foot + .17f, z - .046f, .12f, .14f, .009f, Dye(stain, Canvas, .47f), Weave);
                for (int j = -2; j <= 2; j++)
                    Box(fine, patch + j * .023f, foot + .231f, z - .051f, .013f, .004f, .003f, Canvas, Weave);
                for (int i = 0; i < (weaver ? 3 : 1); i++)
                {
                    float u = x + h.Hand * (.12f + i * .148f);
                    float length = i == 1 ? .37f : .27f;
                    float top = y + at, baseY = top - length;
                    Box(fine, u, top, z - .031f, .033f, .034f, .056f, Ash);
                    if (weaver)
                    {
                        var start = P(u, baseY, z - .031f);
                        fine.Rod(start, start + Y * length, .013f, .011f, Ash, Wood, 6);
                        fine.Rod(start + Y * .024f, start + Y * .035f, .029f, .029f, Cedar, Wood, 7);
                        fine.Rod(start + Y * (length - .08f), start + Y * (length - .069f),
                            .028f, .028f, Cedar, Wood, 7);
                        fine.Rod(start + Y * .035f, start + Y * (length - .08f), .025f, .023f,
                            i == 1 ? stain : Canvas, Weave, 8);
                    }
                    else
                    {
                        Brace(fine, P(u, top, z - .047f), P(u + .16f * h.Hand, baseY, z - .041f), .028f, .018f, Canvas);
                        Brace(fine, P(u, top, z - .047f), P(u - .11f * h.Hand, baseY, z - .041f), .028f, .018f, Canvas);
                        Box(fine, u + .023f * h.Hand, baseY - .11f, z - .029f, .3f, .23f, .053f, 0x87492d, Weave);
                        Box(fine, u + .027f * h.Hand, baseY - .065f, z - .044f, .298f, .13f, .03f, 0x65311f, Weave);
                    }
                }
            }

            void Bench()
            {
                float top = h.Table.Top;
                float x = (h.Table.At - h.Lot.At).Dot(h.Along);
                float z = d - .49f;
                float half = Abs(h.Table.Half.Dot(h.Along));
                foreach (int sign in Sides)
                {
                    float leg = x + sign * (half - .08f);
                    float floor = Min(top - .13f, Bed(leg, z) - .06f);
                    Box(body, leg, (floor + top) / 2, z, .12f, top - floor, .47f, beam, through: true);
                }
                Box(body, x, top - .06f, z, half * 2, .12f, .56f, Cedar);
                Box(fine, x, top - .17f, z - .24f, half * 2, .13f, .065f, stain);
                switch (h.Use)
                {
                    case AlleyUse.Windlass: Keys(x, top, z, half); break;
                    case AlleyUse.Shelter: Blanket(x, top, z, half); break;
                    case AlleyUse.Loom: Warp(x, top, z, half); break;
                    case AlleyUse.Winder: Reel(x, top, z); break;
                    case AlleyUse.Cloth: Parcels(x, top, z, half); break;
                    default: Bins(x, top, z, half); break;
                }
            }

            // A maker's relief under the broken slates. The actual widths
            // of the runner, pan and jambs set the scale. The two loads
            // sit on the same brass pan, which shares the spindle above.
            void Keys(float x, float y, float z, float half)
            {
                var gate = m.Island.Works.Lock;
                float scale = Min(.146f, half * 1.72f / (2 * (gate.HalfWidth + Foundations.PanHalf) + 1.24f));
                float pan = Foundations.PanHalf * scale, load = Foundations.BallastHalf * scale;
                float gap = gate.HalfWidth * scale;
                float a = x - gap - .55f * scale, b = x + pan + .55f * scale, spindle = y + .8f;
                Box(body, x, y + .51f, z + .14f, half * 2, 1.02f, .13f, beam);
                Box(fine, x, y + .51f, z + .07f, half * 2 - .1f, .88f, .042f, 0x254247);
                Box(fine, x, y + .98f, z + .08f, half * 2, .08f, .21f, Cedar);
                foreach (int sign in Sides)
                {
                    float u = x + sign * (half - .04f);
                    Box(fine, u, y + .46f, z + .05f, .074f, .92f, .17f, Copper, Metal);
                    Box(fine, u, y + .07f, z, .094f, .14f, .29f, Cedar);
                }
                // The runner, strapped stone and raised toe and cuff of a boot.
                float line = y + .26f, stone = a - .37f * pan;
                Box(fine, a, line - .024f, z, 2 * pan, .048f, .16f, Bright, Metal);
                Box(fine, stone, line + load, z, 2 * load, 2 * load, .14f, 0xdfbe78, Matte);
                Box(fine, stone, line + load, z - .07f, load * .40f, 2 * load, .019f, Iron, Metal);
                float boot = a + .55f * pan;
                Box(fine, boot, line + .20f, z + .01f, .41f * pan, .30f, .12f, 0xc0713b);
                Box(fine, boot, line + .37f, z + .01f, .55f * pan, .068f, .15f, 0xf3c381);
                Box(fine, boot - .12f * pan, line + .052f, z, .66f * pan, .098f, .15f, 0xe6a967);
                Box(fine, boot - .12f * pan, line + .014f, z - .02f, .73f * pan, .028f, .17f, Iron, Metal);
                // A lifted grille between two guides. Both pinions run in
                // the same plane and sit on the same transverse shaft.
                float raised = spindle - GateSize.Grille.Height * scale * .61f;
                for (int i = -2; i <= 2; i++)
                    Box(fine, b + i * gap * .39f, (spindle + raised) / 2, z, .024f, spindle - raised, .109f, 0xb5ada0, Metal);
                foreach (int sign in Sides)
                {
                    Box(fine, b + gap * sign, y + .43f, z + .02f, .056f, .72f, .136f, Ash, Matte);
                    Box(fine, b, raised + .055f + sign * .056f, z - .01f, 1.92f * gap, .035f, .126f, Copper, Metal);
                }
                Box(fine, (a + b) * .5f, spindle, z, b - a, .040f, .076f, Bright, Metal);
                Box(fine, a - pan * .86f, (line + spindle) * .5f, z + .018f, .022f, spindle - line, .069f, Copper, Metal);
                Box(fine, a - pan * .43f, spindle, z, pan * .86f, .037f, .076f, Copper, Metal);
                foreach (float u in new[] { a, b })
                {
                    fine.Rod(P(u, spindle, z + .046f), P(u, spindle, z - .079f), .094f, .094f, Copper, Metal, 12);
                    fine.Rod(P(u, spindle, z - .075f), P(u, spindle, z - .106f), .042f, .042f, Bright, Metal, 8);
                }
            }

            void Blanket(float x, float y, float z, float half)
            {
                float span = half - .1f;
                Box(fine, x, y + .04f, z, span * 2, .08f, .49f, 0x87704d, Weave);
                Box(fine, x + span * .19f, y + .10f, z, span * 1.46f, .08f, .46f, stain, Weave);
                Box(fine, x + span * .19f, y - .015f, z - .265f, span * 1.46f, .29f, .063f, stain, Weave);
                Box(fine, x + span * .19f, y - .10f, z - .30f, span * 1.46f, .022f, .01f, 0xc5a976, Weave);
                for (int j = 0; j < 3; j++)
                {
                    float t = z - .21f + .14f * j;
                    fine.Rod(P(x - span + .14f, y + .18f, t), P(x - span + .14f, y + .18f, t + .14f), .12f, .12f,
                        j == 1 ? beam : Canvas, Weave, 9, j == 0, j == 2);
                }
            }

            void Warp(float x, float y, float z, float half)
            {
                float span = half - .21f;
                foreach (int sign in Sides) Box(fine, x + span * sign, y + .54f, z, .08f, 1.08f, .10f, Ash);
                Box(fine, x, y + .99f, z, span * 2 + .22f, .09f, .12f, beam);
                Box(fine, x, y + .15f, z, span * 2 + .22f, .09f, .12f, beam);
                for (int i = -6; i <= 6; i++)
                {
                    Vector3 low = P(x + i * span / 7, y + .57f, z), high = low + Y * .40f;
                    Vector3 hem = across * .009f;
                    uint yarn = i % 3 == 0 ? Ash : 0xd0b882u;
                    fine.Face(low - hem, low + hem, high + hem, yarn, Weave, high - hem);
                    fine.Face(low + hem, low - hem, high - hem, yarn, Weave, high + hem);
                }
                Box(fine, x, y + .39f, z, span * 1.69f, .38f, .04f, stain, Weave);
                Box(fine, x, y + .44f, z - .03f, span * 1.69f, .036f, .02f, Canvas, Weave);
                Brace(fine, P(x - span - .06f, y + .48f, z - .08f), P(x + span + .06f, y + .62f, z - .08f), .06f, .053f, Cedar);
            }

            void Reel(float x, float y, float z)
            {
                // A winding swift turned by hand between two cheeks.
                Box(body, x, y + .05f, z, 1.08f, .10f, .30f, beam);
                Box(body, x, y + .33f, z + .07f, .16f, .66f, .13f, Ash);
                Vector3 hub = P(x, y + .56f, z - .06f);
                float phase = Roll(23) * .9f;
                Vector3 Pin(int i)
                {
                    float a = phase + i * PI / 3;
                    return hub + (Y * Cos(a) + across * Sin(a)) * .434f;
                }
                for (int j = 0; j < 6; j++)
                {
                    var tip = Pin(j);
                    if (j < 3) Brace(body, tip, Pin(j + 3), .068f, .065f, Cedar);
                    Timber(fine, tip, across * .033f, Y * .034f, back * .105f, Dark);
                    Vector3 a = Pin(j), b = Pin(j + 1);
                    var wrap = back * .078f;
                    uint wool = j == 2 ? Canvas : stain;
                    fine.Face(a + wrap, b + wrap, b - wrap, wool, Weave, a - wrap);
                    fine.Face(b + wrap, a + wrap, a - wrap, wool, Weave, b - wrap);
                }
                fine.Rod(hub + back * .11f, hub - back * .12f, .082f, .065f, Ash, Wood, 8);
            }

            void Parcels(float x, float y, float z, float half)
            {
                float width = 2 * half - .16f;
                for (int k = 0; k < 3; k++)
                {
                    float u = x + (Roll(9 + k) - .5f) * .06f;
                    float v = y + .044f + k * .089f;
                    float span = width - .05f * k;
                    uint cloth = k == 0 ? Canvas : k == 1 ? Wine : stain;
                    Box(body, u, v, z, span, .087f, .44f, cloth, Weave);
                    Box(fine, u, v, z - .221f, span * .88f, .031f, .012f, Dark, Weave);
                }
                foreach (int sign in Sides)
                {
                    float tie = x + sign * width * .29f;
                    Box(fine, tie, y + .27f, z, .054f, .018f, .464f, Canvas, Weave);
                    Box(fine, tie, y + .14f, z - .234f, .054f, .28f, .017f, Canvas, Weave);
                }
            }

            void Bins(float x, float y, float z, float half)
            {
                foreach (int sign in Sides)
                {
                    float u = x + sign * half * .48f;
                    float high = .2f + .16f * Roll(16 + sign);
                    float wide = half * .60f;
                    Box(fine, u, y + .02f, z, wide, .04f, .36f, beam);
                    foreach (int e in Sides)
                    {
                        Box(fine, u + e * (wide * .5f - .026f), y + high / 2, z, .052f, high, .36f, Cedar);
                        for (int i = 0; i < 2; i++)
                            Timber(fine, P(u, y + high * (.21f + .57f * i), z + e * .188f), Y * (.205f * high),
                                across * (.5f * wide - .016f), back * .02f, i == 0 ? Dark : Ash, through: true);
                    }
                }
            }
        }
    }
}
