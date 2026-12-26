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
                plate = h.Left.Top; ridge = h.Rear.Top;
                seed = Rules.Stream(m.Seed, (ulong)(int)(h.At(0, 0).Distance(m.Bay.At) * 100) + (ulong)h.Front);
                lime = Dye(Plasters[(int)(Roll(1) * 5.99f)], 0x6a6150, h.Use == AlleyUse.Broken ? .47f : .16f);
                beam = Dye(0x38281f, 0x76503a, Roll(2));
                stain = h.Use switch
                {
                    AlleyUse.Windlass => 0x305555, AlleyUse.Loom => 0x994c30,
                    AlleyUse.Shelter => 0x38506a, _ => 0x91734a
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

            void Box(Fittings f, float x, float y, float z, float width, float height, float depth, uint color, byte kind = Wood) =>
                Timber(f, P(x, y, z), across * (width / 2), Y * (height / 2), back * (depth / 2), color, kind);

            void Brace(Fittings f, Vector3 a, Vector3 b, float width, float height, uint color)
            {
                Vector3 axis = Vector3.Normalize(b - a);
                var side = Vector3.Normalize(Vector3.Cross(axis, Abs(axis.Y) > .98f ? back : Y));
                Timber(f, (a + b) * .5f, (b - a) * .5f, side * (width / 2), Vector3.Cross(axis, side) * (height / 2), color);
            }

            internal void Build()
            {
                Wall(h.Rear); Wall(h.Left); Wall(h.Right);
                if (h.Window >= 0) Shutter(m.Plan.Hazards[h.Window]);
                if (h.Use == AlleyUse.Broken) { Breach(); return; }
                Frame();
                Roof();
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
                }
                Piece(0, -.058f, Hazard.SillLip / 2, Hazard.Casing, .116f, Hazard.SillLip, Cedar);
                Piece(0, .39f, .018f, Hazard.Shutter, .78f, .07f, Dark);
                Piece(0, .84f, .265f, Hazard.Casing + .11f, .12f, .79f, beam);
            }

            void Wall(in Built wall)
            {
                float sill = Min(wall.Top - .18f, h.High + .31f);
                var foot = X * wall.Half.X;
                var end = Z * wall.Half.Z;
                Timber(body, m.Put(wall.At, (sill + wall.Bottom) / 2), foot, Y * ((sill - wall.Bottom) / 2), end,
                    0x766d60, Matte, Courses(h.Lot.Face), through: true);
                Timber(body, m.Put(wall.At, (wall.Top + sill) / 2), foot, Y * ((wall.Top - sill) / 2), end,
                    lime, Matte, DistrictPanels.Plaster);
                Timber(fine, m.Put(wall.At, sill), foot + X * .016f, Y * .07f, end + Z * .016f, beam);
            }

            void Frame()
            {
                float x = (w - AlleyHouse.Post) / 2;
                foreach (int sign in Sides)
                {
                    float leg = x * sign, y = Bed(leg, .13f) - .17f;
                    Box(body, leg, (plate + y) / 2, .12f, .21f, plate - y, .25f, beam);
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
                Box(fine, 0, h.High + 1.82f, d - .205f, w, .115f, .14f, beam);
                foreach (int sign in Sides)
                    Box(fine, sign * (w * .5f - .25f), (h.High + ridge) * .5f, d - .22f, .145f, ridge - h.High, .16f, beam);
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
                Box(fine, mid, y + .23f, z - .05f, width, .42f, .065f, stain);
                Box(fine, mid, y - .065f, z - .05f, width, .17f, .12f, Cedar);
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
                    Box(body, leg, (floor + top) / 2, z, .12f, top - floor, .47f, beam);
                }
                Box(body, x, top - .06f, z, half * 2, .12f, .56f, Cedar);
                Box(fine, x, top - .17f, z - .24f, half * 2, .13f, .065f, stain);
                switch (h.Use)
                {
                    case AlleyUse.Windlass: Keys(x, top, z, half); break;
                    case AlleyUse.Shelter: Blanket(x, top, z, half); break;
                    case AlleyUse.Loom: Warp(x, top, z, half); break;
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
                    Timber(fine, P(x + i * span / 7, y + .57f, z), across * .008f, Y * .405f, back * .011f,
                        i % 3 == 0 ? Ash : 0xd0b882, Weave, through: true);
                Box(fine, x, y + .39f, z, span * 1.69f, .38f, .04f, stain, Weave);
                Box(fine, x, y + .44f, z - .03f, span * 1.69f, .036f, .02f, Canvas, Weave);
                Brace(fine, P(x - span - .06f, y + .48f, z - .08f), P(x + span + .06f, y + .62f, z - .08f), .06f, .053f, Cedar);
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
                            Box(fine, u, y + high * (.21f + .57f * i), z + e * .19f, wide, .41f * high, .04f, i == 0 ? Dark : Ash);
                    }
                }
            }
        }
    }
}
