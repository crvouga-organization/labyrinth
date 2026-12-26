using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // In portal space, +Z leads into the next court. Each moving block
    // hangs on two parts of the same line. The outboard end is made fast.
    // The two inboard ends wind together on one overhead shaft.
    internal readonly struct Hoist
    {
        public const float Gap = .010f, Cord = .029f, Drum = Art.District.LiftDrum, SpoolWidth = .454f;
        public readonly GateSize Section;
        public readonly int ReturnSide;
        public readonly bool Follower;
        public readonly float Half, Pin, Arm, Radius, Left, Right, Moisture, Depth;
        public float Axle => 2 * Section.Height + .42f;
        public float Winding => Arm - Radius;
        public float Standing => Arm + Radius;
        public bool Outer => Section.HalfDepth > .5f;

        public Hoist(IIsland island, Portal portal, GateSize size)
        {
            Section = size;
            ReturnSide = size.Grated || size.HalfDepth > .5f ? 0 :
                (island.Works.Latch - portal.Center).Dot(portal.Outward.Right) < 0 ? -1 : 1;
            Follower = ReturnSide != 0 && Art.District.HasGuideSockets(island);
            Half = portal.HalfWidth - Gap;
            Arm = Half - .64f;
            Pin = .84f + size.HalfDepth * .32f;
            Radius = .32f + size.HalfDepth * .024f;
            if (Arm <= Radius + .16f || size.Height < 1)
                throw new ArgumentException("No room for a hoist");

            // Some broken banks end well below full lift, others rise past
            // the axle. Seat each stock on its own surviving top. A higher
            // bank takes a socket let into the reveal instead.
            float Seat(int side)
            {
                Point p = portal.Center + portal.Outward.Right * (side * (portal.HalfWidth + .24f));
                float y = 0;
                var walls = island.FittedWalls();
                for (int i = 0; i < walls.Count; i++)
                    if (walls[i].Contains(p)) y = Max(y, walls.Profile(i).Head(p) - portal.Base);
                // Pre-survey gatehouses have their own continuous piers.
                return y > 0 ? y : size.Height;
            }
            Left = Seat(-1);
            Right = Seat(1);
            Surface ground = island.Sample(portal.Center);
            Moisture = ground.Moisture;
            // A level above the sill but buried inside a bank is dry.
            Depth = ground.Depth > 0 ? Max(0, ground.Water - portal.Base) : 0;
        }

        // Four tooth pitches to one turn on the smooth edge of the rack.
        public const float Roller = 2 * Fittings.Tooth / PI;
        public Vector3 Spindle => new Vector3(ReturnSide * (Half-.215f),
            Section.Height-.012f, Section.HalfDepth + Roller);

        public float Free(float lift) => Axle - (lift + Pin);
        public float Turn(float lift) => 2 * lift / Drum;
        public float Roll(float lift, int side) => -side * lift / Radius;
    }

    internal sealed partial class Fittings
    {
        const uint Scale = 0x384440, Oxide = 0x41655a, Rub = 0xdbaf6e;
        const uint Heart = 0x5c4838, Oak = 0x7f684f, Rope = 0xa58d68;

        static uint Wash(uint a, uint b, float amount)
        {
            uint Channel(int n) => (uint)Round(((a >> n) & 255) * (1 - amount) + ((b >> n) & 255) * amount);
            return Channel(16) << 16 | Channel(8) << 8 | Channel(0);
        }

        // Sawn stock and strap iron. The broad faces carry the grain along
        // the member, including the inclined forks under the axle pins.
        void Stock(Vector3 p, Vector3 x, Vector3 y, Vector3 z, uint color, byte kind)
        {
            x *= .5f; y *= .5f; z *= .5f;
            int cut = (int)(p.X*71 + p.Y*83 + p.Z*47) & 3;
            byte grain = kind != Wood ? (byte)0 :
                (byte)(cut << 6 | (x.LengthSquared() < y.LengthSquared() ? DistrictPanels.CrossGrain : DistrictPanels.Timber));
            Face(p-x-y+z, p+x-y+z, p+x+y+z, color, kind, p-x+y+z, grain);
            Face(p+x-y-z, p-x-y-z, p-x+y-z, color, kind, p+x+y-z, grain);
            Face(p+x-y+z, p+x-y-z, p+x+y-z, color, kind, p+x+y+z, grain);
            Face(p-x-y-z, p-x-y+z, p-x+y+z, color, kind, p-x+y-z, grain);
            byte board = kind != Wood ? (byte)0 :
                (byte)(cut << 6 | (x.LengthSquared() < z.LengthSquared() ? DistrictPanels.CrossGrain : DistrictPanels.Timber));
            Face(p-x+y+z, p+x+y+z, p+x+y-z, color, kind, p-x+y-z, board);
            Face(p-x-y-z, p+x-y-z, p+x-y+z, color, kind, p-x-y+z);
        }

        void Strap(Vector3 a, Vector3 b, float width, float gauge, uint color)
        {
            var along = b-a;
            var right = Vector3.Normalize(Vector3.Cross(along, Z));
            Stock((a+b)*.5f, right*width, along, Z*gauge, color, Metal);
        }

        // A moving sheave turns in its own fork. The pitch circle is at
        // the centre of the rope. Both bronze lips project past the bed.
        public static Fittings Sheave(Hoist h)
        {
            var f = new Fittings();
            const int count = 16;
            float r = h.Radius;
            Vector3 At(int i) => X * Cos(2*PI*i/count) + Y * Sin(2*PI*i/count);
            for (int i = 0; i < count; i++)
            {
                Vector3 a = At(i), b = At(i+1);
                var inside = r-.082f;
                var edge = r+.009f;
                var bed = r-Hoist.Cord;
                var lip = Z*.060f;
                f.Face(a*inside+lip, b*inside+lip, b*inside-lip, Heart, Metal, a*inside-lip);
                f.Face(a*bed-Z*.032f, b*bed-Z*.032f, b*bed+Z*.032f, Rub, Metal, a*bed+Z*.032f);
                foreach (int s in Sides)
                {
                    var u = s > 0 ? a : b; var v = s > 0 ? b : a;
                    var n = lip*s; var shoulder = Z*(.032f*s);
                    f.Face(u*inside+n, u*edge+n, v*edge+n, i%5 == 1 ? 0xa76935u : 0xbd8548u,
                           Metal, v*inside+n);
                    f.Face(u*edge+shoulder, v*edge+shoulder, v*edge+n, Rub, Metal, u*edge+n);
                    f.Face(u*bed+shoulder, v*bed+shoulder, v*edge+shoulder, Heart, Metal, u*edge+shoulder);
                }
            }
            for (int i = 0; i < 8; ++i)
                f.Strap(At(i*2)*.054f, At(i*2)*(r-.075f), i%4 == 0 ? .071f : .043f, .064f,
                        i%4 == 0 ? Brass : Oxide);
            f.Rod(-Z*.076f, Z*.076f, .089f, .089f, Brass, Metal, 12);
            return f;
        }

        // The bight stays with the pin. Only the clear straight portions
        // change length, so the groove, wrap and line diameter never stretch.
        void Bight(Hoist h, Vector3 pin)
        {
            const int steps = 8, ribs = 6;
            Vector3 At(int i, int j)
            {
                float turn = PI*i/steps, a = 2*PI*j/ribs;
                Vector3 radial = X*Cos(turn) - Y*Sin(turn);
                return pin + radial*(h.Radius+Hoist.Cord*Cos(a)) + Z*(Hoist.Cord*Sin(a));
            }
            for (int i = 0; i < steps; ++i)
            for (int j = 0; j < ribs; ++j)
                Face(At(i,j), At(i,j+1), At(i+1,j+1), Rope, Matte, At(i+1,j));
        }

        public static Fittings Lines(Hoist h)
        {
            var f = new Fittings();
            foreach (int side in Sides)
            foreach (float x in new[] { h.Standing, h.Winding })
            {
                Vector3 a = X * (x*side);
                f.Rod(a, a+Y, Hoist.Cord, Hoist.Cord, x == h.Standing ? Rope : 0xcca265u, Matte, 6, false, false);
            }
            return f;
        }

        // The buried shaft turns in both cheeks. From the far side the
        // two keys can be seen working in a pair of cast shoes. Build
        // both ends in one frame so they can never turn independently.
        // Both backs are let into dark sockets and never face a visitor.
        public static Fittings TransferWheel()
        {
            var drum = DrumWheel();
            var head = new Fittings();
            const float radius = Art.District.TransferRadius, axle = Art.District.TransferAxle;
            head.Rod(default, Z*.084f, axle, axle, Scale, Metal, 10, false, false);
            head.Rod(Z*.084f, Z*.096f, axle, .042f, Rub, Metal, 6, false);
            foreach (int sign in Sides)
            {
                var u = X * sign;
                // Strap through the hub. One polished end makes the
                // direction of the turn readable in the opposite light.
                head.Strap(u*.032f+Z*.043f, u*.264f+Z*.043f, .096f, .058f, sign > 0 ? Oxide : Brass);
                head.Rod(u*.183f+Z*.072f, u*.183f+Z*.082f, .021f, .017f, Rub, Metal, 6, false);
                Vector3 Ray(int i) => (X*Cos(i*PI/14) + Y*Sin(i*PI/14)) * sign;
                Vector3 front = Z*.078f, back = Z*.017f;
                float bore = radius-.084f;
                for (int i = -2; i < 2; i++)
                {
                    Vector3 a = Ray(i), b = Ray(i+1);
                    head.Face(a*bore+front, a*radius+front, b*radius+front, sign > 0 ? Scale : Brass, Metal, b*bore+front);
                    head.Face(a*radius+back, b*radius+back, b*radius+front, Rub, Metal, a*radius+front);
                    head.Face(b*bore+back, a*bore+back, a*bore+front, Oxide, Metal, b*bore+front);
                    if (i == -2) head.Face(a*bore+back, a*radius+back, a*radius+front, Rub, Metal, a*bore+front);
                    if (i == 1) head.Face(b*radius+back, b*bore+back, b*bore+front, Rub, Metal, b*radius+front);
                }
            }
            drum.Add(head, Matrix4x4.CreateRotationY(PI) *
                Matrix4x4.CreateTranslation(-Z * (2 * Art.District.TransferBack)));
            return drum;
        }

        // One wheel on the release, the other on the rising return.
        // Both take the same length of line through their buried drums.
        // The opposed keys bear on the vertical twice in each revolution.
        static Fittings DrumWheel()
        {
            var f = new Fittings();
            const float radius = Art.District.TransferRadius, axle = Art.District.TransferAxle;
            const int facets = 20;
            Vector3 Rim(int i) => X*Cos(2*PI*i/facets) + Y*Sin(2*PI*i/facets);
            Vector3 back = Z*.014f, front = Z*.072f;
            float bore = radius-.061f;
            for (int i = 0; i < facets; i++)
            {
                var a = Rim(i);
                var b = Rim(i+1);
                uint color = i == 0 || i == facets-1 ? Brass : i % 5 == 2 ? Oxide : 0x68503a;
                f.Face(a*bore+front, a*radius+front, b*radius+front, color, Metal, b*bore+front);
                f.Face(a*radius+back, b*radius+back, b*radius+front, Rub, Metal, a*radius+front);
                f.Face(b*bore+back, a*bore+back, a*bore+front, Scale, Metal, b*bore+front);
            }
            for (int i = 0; i < 6; i++)
            {
                float angle = i*PI/3;
                var arm = X*Cos(angle) + Y*Sin(angle);
                bool key = i % 3 == 0;
                f.Strap(arm*.041f+Z*.047f, arm*(key ? .308f : .274f)+Z*.047f,
                        key ? .082f : .047f, key ? .066f : .046f, i == 0 ? Brass : Oxide);
                if (key)
                {
                    var pin = arm*.221f;
                    f.Rod(pin+Z*.077f, pin+Z*.082f, .029f, .022f, Rub, Metal, 6, false);
                }
            }
            f.Rod(default, Z*.088f, axle, axle, Scale, Metal, 10, false);
            f.Rod(Z*.087f, Z*.097f, .043f, .034f, Rub, Metal, 6, false);
            return f;
        }

        // The side roller reads the smooth cheek of the toothed stile.
        // Its shaft enters the clutch through the bearing in the return jamb.
        public static Fittings Follower()
        {
            var f = new Fittings();
            f.Rod(-X*.024f, X*.024f, Hoist.Roller, Hoist.Roller, Brass, Metal, 16);
            foreach (int side in Sides)
                f.Stock(X*(side*.026f), X*.008f, Y*.132f, Z*.024f, Scale, Metal);
            return f;
        }

        public static Fittings Windlass(Hoist h)
        {
            var f = new Fittings();
            Vector3 end = X * (h.Half+.275f);
            f.Rod(-end, end, .112f, .112f, 0x684029, Wood, 12, false, false);
            foreach (int side in Sides)
            {
                Vector3 u = X*side;
                Vector3 spool = u*h.Winding;
                float bed = Hoist.Drum - Hoist.Cord;
                f.Rod(spool-u*.23f, spool+u*.23f, bed, bed, Rope, Matte, 12, false, false);
                foreach (int face in Sides)
                {
                    var flange = spool+X*(face*Hoist.SpoolWidth*.5f);
                    f.Rod(flange, flange+X*(face*.045f), .269f, .24f, Brass, Metal, 12);
                }
                // The keyed ends carry torque from the bearings. Long
                // flats make even a fraction of a turn visible from below.
                f.Stock(u*(h.Half-.22f)-Y*.112f, X*.49f, Y*.044f, Z*.067f, Brass, Metal);
                f.Rod(u*(h.Half-.096f), u*(h.Half+.089f), .155f, .155f, Scale, Metal, 10, false, false);
            }
            return f;
        }

        public static Fittings Bearings(Hoist h)
        {
            var f = new Fittings();
            foreach (int side in Sides)
            {
                Vector3 u = X*side;
                float top = side < 0 ? h.Left : h.Right;
                float sill = h.Axle-.235f;
                Vector3 post = u*(h.Half+.368f);
                if (sill > top)
                {
                    // The chart bounds the highest surviving crest. Key
                    // through the whole coping, including its eroded edge.
                    float socket = top - 1.03f;
                    float span = sill-socket;
                    f.Block(post+Y*((sill+socket-.053f)*.5f), .464f, span+.181f, .652f, Heart, Wood, .056f);
                    f.Stock(post+Y*(top-.373f), X*.674f, Y*.94f, Z*.929f, Scale, Metal);
                    if (sill - top > 1.32f)
                    {
                        // A rake on the outside of each post leaves the
                        // entire swept opening and both rubbing lands free.
                        f.Strap(post+u*.696f+Y*socket, post+Y*(sill-.37f), .195f, .282f, Oxide);
                        f.Stock(post+u*.587f+Y*(top-.36f), X*.462f, Y*.908f, Z*.525f, Scale, Metal);
                        f.Block(post+Y*(sill-.392f), .516f, .173f, .697f, Brass, Metal, .048f);
                    }
                }
                var axle = u*h.Half + Y*h.Axle;
                f.Block(axle+u*.104f, .743f, .57f, .993f, Oxide, Metal, .095f);
                f.Rod(axle-u*.337f+Z*Hoist.Drum, axle+u*.223f+Z*Hoist.Drum,
                      .22f, .22f, Rub, Metal, 12, topCap:false);
                var end = u*h.Standing + Y*h.Axle;
                f.Stock(end+u*.203f-Y*.115f, X*.545f, Y*.149f, Z*.195f, Scale, Metal);
                f.Rod(end-Y*.301f, end-Y*.164f, .067f, .095f, Brass, Metal, 8, topCap:false);
            }
            if (h.Follower)
            {
                // Cut face of the existing stepped jamb, x=.084 m into
                // stone and z=.204..502 m behind the centre of the gate.
                Vector3 u = X*h.ReturnSide, pin = h.Spindle;
                Vector3 seat = u*(h.Half+Hoist.Gap+.084f);
                seat.Y = pin.Y;
                f.Stock(seat-u*.035f + Y*.104f + Z*.36f, X*.07f, Y*.324f, Z*.27f, Scale, Metal);
                f.Block(seat-u*.089f + Y*.041f + Z*.305f, .112f, .224f, .149f, Oxide, Metal, .017f);
                f.Rod(pin + u*.031f, seat-u*.105f+Z*pin.Z, .031f, .031f, Scale, Metal, 8, false, false);
                f.Rod(pin-u*.056f, pin+u*.036f, .038f, .031f, Rub, Metal, 8, topCap:false);
            }
            return f;
        }

        public static Fittings Leaf(Hoist h)
        {
            var f = new Fittings();
            float half = h.Half, height = h.Section.Height, depth = h.Section.HalfDepth;
            float field = h.Winding-.061f, thickness = depth-.068f;
            uint foot = Wash(0x604331,0x27534a, h.Moisture);
            uint bronze = Wash(0xba733b,0x437767, h.Moisture);
            float tieY = height * (h.Outer ? .51f : h.Section.Grated ? .59f : .43f);
            f.Stock(Y*(height-.088f), X*(2*field+.024f), Y*.151f, Z*(depth*2-.084f), foot, Metal);
            if (h.Section.Grated)
            {
                int bars = (int)Ceiling(2*field/.269f);
                float pitch = field*2/bars;
                for (int i = 0; i < bars; i++)
                {
                    var p = X*((i+.5f)*pitch-field);
                    uint oak = i%2 == 0 ? 0x784928u : 0x583a27u;
                    float high = height-.032f;
                    float seam = Rules.Clamp(h.Depth,.196f,high);
                    if (seam > .196f)
                        f.Block(p+Y*((seam+.196f)*.5f), pitch*.371f, seam-.196f,
                                2*thickness, Wash(oak,0x203f34,.62f), Wood, .018f);
                    if (seam < high)
                        f.Block(p+Y*((high+seam)*.5f), pitch*.371f, high-seam,
                                2*thickness, oak, Wood, .018f);
                    f.Shoe(p, pitch, depth);
                }
            }
            else
            {
                // Closed leaves have a rebated panel. The narrow channels
                // either side take the hoisting lines behind the cross ties.
                int boards = (int)Ceiling(height/(h.Outer ? .581f : .379f));
                float pitch = height/boards;
                for (int i = 0; i < boards; ++i)
                {
                    float y = (i+.5f)*pitch;
                    float stain = h.Moisture * (1 - y/height);
                    uint cut = Wash(Heart, Oak, .18f+.53f*Abs(Sin(i*7.72f)));
                    uint wood = Wash(cut, 0x324334, stain*.68f);
                    // Split the actual board at its immersion line. A
                    // closed leaf carries that stain up when the sill clears.
                    float lo = i*pitch+.004f, hi = (i+1)*pitch-.004f;
                    float seam = Rules.Clamp(h.Depth,lo,hi);
                    void Board(float a, float b, uint tone)
                    {
                        if (b-a > .0001f)
                            f.Stock(Y*((a+b)*.5f), X*(2*field), Y*(b-a), Z*(2*thickness), tone, Wood);
                    }
                    Board(lo,seam,Wash(wood,0x1f3832,.64f));
                    Board(seam,hi,wood);
                }
                // Stop daylight through the tongue-and-groove joints.
                f.Stock(Y*(height*.5f), X*(2*field-.062f), Y*(height-.02f), Z*.05f, Dark, Wood);
                float dipped = Min(.206f, h.Depth);
                if (dipped > 0)
                    f.Block(Y*(dipped*.5f), 2*half-.037f, dipped, 2*depth-.024f,
                            Wash(foot, 0x19342f, .67f), Metal, .027f);
                if (dipped < .206f)
                    f.Block(Y*((.206f+dipped)*.5f), 2*half-.037f, .206f-dipped,
                            2*depth-.024f, foot, Metal, .027f);
            }
            foreach (int side in Sides)
            {
                Vector3 u = X*side;
                Vector3 pin = u*h.Arm + Y*h.Pin;
                Vector3 edge = u*(half-.128f);
                // Unbroken, flat running stile at the stone's two lands.
                // Keep every end cap and strap inboard of the 10 mm gap.
                bool rack = side == h.ReturnSide;
                float recess = rack ? .036f : 0;
                f.Stock(edge+Y*(height*.5f)-Z*(recess*.5f), X*.256f, Y*height,
                        Z*(depth*2-.04f-recess), foot, Metal);
                f.Stock(edge+Y*.251f-Z*recess, X*.255f, Y*.5f, Z*(2*(depth-recess)), bronze, Metal);
                f.Stock(edge+Y*(height-.18f)-Z*recess, X*.251f, Y*.34f, Z*(2*(depth-recess)), Scale, Metal);
                if (rack)
                {
                    f.Rack(edge, height, depth, bronze);
                    // Leave a full-height polished track alongside the teeth.
                    f.Stock(u*(half-.215f)+Y*(height*.5f)+Z*(depth-.031f),
                            X*.052f, Y*height, Z*.062f, 0xb2844f, Metal);
                }

                // The cap sits between the two slots. On a grille a
                // central bar keeps the broad winding channel closed.
                f.Stock(u*h.Arm+Y*(height-.124f), X*(2*h.Radius-.102f),
                        Y*.202f, Z*(2*depth-.092f), Scale, Metal);
                if (h.Section.Grated)
                {
                    float footY = h.Pin + h.Radius + .054f;
                    f.Stock(u*h.Arm+Y*((footY+height-.072f)*.5f), X*.122f,
                            Y*(height-.072f-footY), Z*(2*thickness), Heart, Wood);
                }
                else
                {
                    Vector3 bed = u*((half-.251f+field)*.5f);
                    f.Stock(bed+Y*(height*.5f)+Z*(thickness*.5f+.043f),
                            X*(half-.247f-field), Y*(height-.024f), Z*(thickness-.082f),
                            0x413428, Wood);
                }
                f.Bight(h,pin);
                f.Rod(pin-Z*(depth-.032f), pin+Z*(depth-.032f), .053f, .053f, Scale, Metal, 8, false, false);

                foreach (int face in Sides)
                {
                    Vector3 n = Z*face;
                    Vector3 boss = pin + n*(depth-.044f);
                    Vector3 heel = edge + Y*.30f + n*(depth-.044f);
                    if (rack && face > 0) heel -= u*.16f;
                    Vector3 toe = u*(field-.105f) + Y*.31f + n*(depth-.044f);
                    // The fork carries the tie directly at both sides of
                    // the wheel. Neither of the two lines takes a side load.
                    f.Strap(heel, boss, .11f, .054f, Scale);
                    f.Strap(toe, boss, .11f, .054f, bronze);
                    f.Rod(boss-n*.042f, boss+n*.02f, .116f, .106f, Scale, Metal, 10, false);
                    f.Rod(boss+n*.016f, boss+n*.044f, .067f, .052f, Rub, Metal, 6, false);

                    var brace = u*(field-.074f)+n*(depth-.047f);
                    if (h.Section.Grated)
                    {
                        // Opposed diagonals on the two faces resist racking.
                        float y = face == side ? height-.176f : .32f;
                        f.Strap(brace+Y*y, brace-u*(2*(field-.074f))+Y*tieY, .097f, .06f, bronze);
                    }
                    else if (h.Outer)
                    {
                        var knee = brace-u*(field*.57f)+Y*tieY;
                        f.Strap(brace+Y*(height-.176f), knee, .175f, .059f, bronze);
                        f.Strap(brace+Y*.33f, knee, .14f, .053f, Scale);
                    }
                    else
                        f.Strap(brace+Y*.315f, brace+Y*(height-.171f), .111f, .054f, bronze);
                }
            }
            foreach (int face in Sides)
            {
                Vector3 n = Z*face;
                int stop = face > 0 ? h.ReturnSide : 0;
                foreach (float y in new[] { Art.District.LowerTie, tieY, height-.171f })
                {
                    Vector3 tie = n*(depth-.046f)+Y*y;
                    f.Stock(tie-X*(stop*.111f), X*(2*half-.042f-.222f*Abs(stop)),
                            Y*.147f, Z*.073f, y < .4f ? foot : 0x354642, Metal);
                    foreach (int side in Sides)
                    {
                        var p = tie + X*((field-.075f)*side);
                        f.Stock(p+n*.027f, X*.192f, Y*.229f, Z*.036f, bronze, Metal);
                        var end = p+n*.046f;
                        f.Rod(p+n*.032f, end, .049f, .038f, Rub, Metal, 6, false);
                    }
                }
            }
            return f;
        }

        // The return rack runs beside the flat lands, on the same side
        // as the pump. Only Expedition knows how many teeth have been caught.
        internal const float Tooth = .125f;
        void Rack(Vector3 edge, float height, float depth, uint metal)
        {
            float bed = depth-.059f;
            Stock(edge+Z*bed+Y*(height*.5f), X*.157f, Y*height, Z*.026f, Scale, Metal);
            int teeth = (int)Floor(height/Tooth);
            for (int i = 0; i < teeth; i++)
            {
                Vector3 baseAt = edge + Y*((i+.57f)*Tooth) + Z*(bed+.012f);
                Vector3 a = baseAt-Y*.018f, b = baseAt+Z*.045f, c = baseAt+Y*.068f;
                Vector3 x = X*.065f;
                Face(a-x, a+x, b+x, Rub, Metal, b-x);
                Face(b-x, b+x, c+x, metal, Metal, c-x);
                Face(a+x, c+x, b+x, Scale, Metal);
                Face(a-x, b-x, c-x, Scale, Metal);
            }
        }

        // A concealed four-to-one drive returns the rack's displacement
        // to the scale. The draw irons slide on the two lands and remain
        // under at least two keepers each, including at both end stops.
        const float SlideAxis = PlateHalf - .296f;
        public static float PlateDraw(float lift) => lift*.25f;

        public static Fittings DrawIrons()
        {
            var f = new Fittings();
            foreach (int side in Sides)
            {
                var centre = X*(side*SlideAxis) - Z*(Tooth*3.5f);
                f.Stock(centre-Y*.0065f, X*.188f, Y*.003f, Z*1.14f, Oxide, Metal);
                foreach (int end in Sides)
                {
                    // Shoulders rub under the straps. A square key retains
                    // the buried cross pin that takes the return movement.
                    var shoulder = centre+Z*(end*.441f);
                    f.Stock(shoulder-Y*.0044f, X*.182f, Y*.0012f, Z*.224f, Rub, Metal);
                    f.Stock(shoulder-Y*.0034f, X*.074f, Y*.0008f, Z*.083f, Scale, Metal);
                }
                f.Stock(centre-Y*.0044f, X*.121f, Y*.0012f, Z*.302f, Copper, Metal);
            }
            return f;
        }

        void SlideBed(int side, float deck, uint edge)
        {
            var track = X*(side*SlideAxis);
            Stock(track-Y*.009f, X*.103f, Y*.002f, Z*(2*deck), edge, Metal);
            foreach (int flange in Sides)
            {
                var rim = track + X*(flange*.129f);
                Stock(rim-Y*.0062f, X*.052f, Y*.0076f, Z*(2*deck), Scale, Metal);
            }
            foreach (int end in Sides)
                for (int i = 0; i < 2; i++)
                {
                    var strap = track+Z*(end*(.26f+.52f*i));
                    Stock(strap-Y*.0016f, X*.414f, Y*.0016f, Z*.078f, edge, Metal);
                    foreach (int flange in Sides)
                    {
                        var pin = strap+X*(flange*.169f);
                        Rod(pin-Y*.01f,pin,.028f,.021f,Rub,Metal,6,false);
                    }
                }
        }

        // Both weighing surfaces are fixed collision beds with a dark
        // working joint around the deck. Nothing rises above the lip.
        internal const float RailStop = .55f;
        public static Fittings Pan(bool runner, float moisture)
        {
            float half = runner ? PanHalf : PlateHalf;
            float deck = half-.121f;
            var f = new Fittings();
            uint edge = Wash(0x805332,0x345948,moisture);
            uint grain = Wash(0x815739,0x504333,moisture);
            f.Stock(-Y*.085f, X*(2*half), Y*.15f, Z*(2*half), 0x241e19, Matte);
            float planks = runner ? deck : SlideAxis-.155f;
            int count = (int)Ceiling(2*deck/.303f);
            float pitch = 2*deck/count;
            for (int i = 0; i < count; i++)
            {
                float z = (i+.5f)*pitch - deck;
                uint oak = Wash(grain,0xad7649,.32f+.25f*Sin(i*34.64f));
                f.Stock(Z*z-Y*.014f, X*(2*planks),Y*.023f,Z*(pitch-.009f),oak,Wood);
            }
            foreach (int s in Sides)
            {
                float rim = (half-.044f)*s;
                f.Stock(X*rim-Y*.014f, X*.088f,Y*.025f,Z*(2*half),Scale,Metal);
                f.Stock(Z*rim-Y*.014f, X*(2*half-.176f), Y*.025f,Z*.088f,edge,Metal);
                if (!runner)
                {
                    f.SlideBed(s,deck,edge);
                    continue;
                }
                var hinge = X*((deck-.119f)*s);
                f.Stock(hinge-Y*.008f, X*.105f,Y*.015f,Z*(2*deck),edge,Metal);
                for (int i = -1; i <= 1; i++)
                {
                    var strap = hinge+Z*(i*(deck-.14f));
                    f.Stock(strap-Y*.006f-X*(s*.087f),X*.36f,Y*.0097f,Z*.106f,edge,Metal);
                    var pin = strap-X*(s*.207f);
                    f.Rod(pin-Y*.006f,pin,.029f,.024f,Rub,Metal,6,false);
                }
                f.Stock(X*((half-.128f)*s)-Y*.011f,X*.256f,Y*.018f,Z*.347f,edge, Metal);
                f.Rod(X*((half-.14f)*s)-Y*.011f,X*((half-.14f)*s),.092f,.085f,Rub,Metal,10);
                // Only polish the sliding distance actually reachable by
                // the forward end of the restrained ballast.
                float run = half + RailStop + Foundations.BallastHalf;
                var rail = X*(s*Art.District.SkidOffset)+Z*(run*.5f-half);
                for (int i = 1; i <= 4; i++)
                {
                    var brace = rail+Z*(run*(i*.219f-.5f));
                    f.Stock(brace-Y*.006f, X*.313f,Y*.009f,Z*.121f,edge,Metal);
                    var pin = brace+X*(s*.119f);
                    f.Rod(pin-Y*.01f,pin,.022f,.018f,Rub,Metal,6,false);
                }
                f.Stock(rail-Y*.011f, X*.126f, Y*.020f, Z*run, 0x383831, Metal);
                f.Stock(rail-Y*.005f, X*.069f, Y*.010f, Z*run, Art.District.PolishedIron, Metal);
                f.Stock(rail + Z*(run*.5f) - Y*.012f, X*.214f, Y*.022f, Z*.082f, edge, Metal);
            }
            // Collect both slides under a common shoe at the head of
            // the actual cover. The other end of the deck stays unconnected.
            if (!runner)
            {
                var shoe = Z*(half-.082f);
                f.Stock(shoe-Y*.0013f, X*(2*SlideAxis+.284f), Y*.001f, Z*.15f, Oxide, Metal);
                f.Stock(shoe-Y*.0004f, X*.384f, Y*.0008f, Z*.164f, Scale, Metal);
            }
            return f;
        }

        public static Fittings Ballast(float moisture)
        {
            var f = new Fittings();
            const float half = Foundations.BallastHalf, span = 2*half;
            uint stain = Wash(0x73492d, 0x39372a, moisture);
            uint band = Wash(0x88603c, 0x375f55, moisture);
            uint foot = Wash(0x9f7246, 0x645e47, moisture);

            // Forty-two kilograms including the sled. Leave the middle of
            // the cage open. A small stone is wedged low over the shoes.
            f.Block(Y*.226f, .281f, .136f, .256f, 0x89806c, Matte, .047f);
            f.Stock(Y*.303f, X*.427f, Y*.036f, Z*.172f, band, Metal);
            foreach (int s in Sides)
            {
                f.Stock(X*(s*.164f)+Y*.234f, X*.049f, Y*.189f, Z*.243f, stain, Wood);
                f.Stock(Z*(s*.069f)+Y*.144f, X*.825f, Y*.048f, Z*.125f, Heart, Wood);

                var skid = X*(s*Art.District.SkidOffset);
                f.Stock(skid+Y*.015f, X*.088f, Y*.030f, Z*(span-.054f), foot, Metal);
                f.Block(skid+Y*.073f, .139f, .096f, span, stain, Wood, .034f);
                f.Stock(skid+Y*.579f, X*.059f, Y*.899f, Z*.078f, Heart, Wood);
                f.Stock(skid+Y*.578f, X*.073f, Y*.094f, Z*(span-.117f), stain, Wood);
                f.Stock(skid+Y*1.018f, X*.112f, Y*.083f, Z*(span-.091f), stain, Wood);
                f.Stock(skid+Y*1.106f, X*.091f, Y*.020f, Z*(span-.068f), band, Metal);

                // The oak rails take a shoulder from either end. Only the
                // span between the ferrules is polished by repeated pushes.
                var bar = Y*.887f + Z*(s*(half-.064f));
                f.Rod(bar-X*.48f,bar+X*.48f,.049f,.049f,Heart,Wood,10);
                f.Rod(bar-X*.217f,bar+X*.217f,.055f,.055f,0xb78552,Wood,10);
                foreach (int t in Sides)
                {
                    var end = Z*t;
                    var post = skid+end*(half-.108f);
                    f.Stock(post+Y*.549f, X*.093f, Y*.885f, Z*.097f, stain, Wood);
                    f.Stock(post+Y*.589f+end*.054f, X*.058f, Y*1.028f, Z*.025f, band, Metal);
                    f.Stock(post+Y*1.079f+end*.059f, X*.09f, Y*.078f, Z*.037f, band, Metal);
                    f.Stock(post+Y*.143f+end*.056f, X*.101f, Y*.117f, Z*.032f, band, Metal);
                    foreach (float y in new[] { .15f,.578f,1.077f })
                    {
                        var p = post+Y*y+end*.058f;
                        f.Rod(p,p+end*.024f,.023f,.017f,Rub,Metal,6,false);
                    }
                    var grip = bar+X*(t*Art.District.SkidOffset);
                    f.Rod(grip-X*.052f,grip+X*.052f,.064f,.064f,band,Metal,10);
                    var head = skid+Z*(t*(half-.106f));
                    f.Rod(head+Y*1.093f,head+Y*span,.029f,.024f,Rub,Metal,6,false);
                }
                f.Stock(X*(s*(half-.029f))+Y*.177f, X*.058f, Y*.083f, Z*.986f, stain, Wood);
                f.Stock(X*(s*(half-.033f))+Y*.529f, X*.066f, Y*.091f, Z*.932f, Heart, Wood);
                f.Stock(Z*(s*.421f)+Y*.142f, X*span, Y*.074f, Z*.097f, Heart, Wood);
                f.Stock(Z*(s*.448f)+Y*.549f, X*1.036f, Y*.081f, Z*.056f, Oak, Wood);
                f.Stock(Z*(s*.445f)+Y*1.023f, X*span, Y*.087f, Z*.103f, stain, Wood);
                f.Strap(X*(s*.31f)+Z*(s*.417f)+Y*.185f, -X*(s*.31f)+Z*(s*.417f)+Y*.963f,
                        .055f, .035f, band);
            }
            // Narrow daylight joints separate the slats. Their grain and
            // fastenings run across the pair of through straps.
            const int boards = 6;
            const float pitch = (span - .083f)/boards;
            for (int i = 0; i < boards; i++)
            {
                float z = (i+.5f-boards*.5f)*pitch;
                var p = Y*1.081f + Z*z;
                uint wood = Wash(stain, 0xad7745, .34f+.29f*Cos(i*4.18f));
                f.Stock(p, X*span, Y*.046f, Z*(pitch-.014f), wood, Wood);
            }
            return f;
        }

        // A crank pin drives a slotted yoke. Its vertical motion is
        // taken up inside the fork. Only the horizontal throw reaches the
        // drawbar and the buried check can hold while the grip returns.
        public const float Crank = .080f;
        public static float Throw(float degrees) => Crank * Sin(degrees * PI/180);

        public static Fittings Drawbar()
        {
            var f = new Fittings();
            f.Stock(-Y*.099f+Z*.024f, X*.052f, Y*.014f, Z*.388f, 0xb38653, Metal);
            foreach (int side in Sides)
                f.Stock(-Y*.076f+Z*(side*.018f), X*.057f, Y*.044f, Z*.014f, Oxide, Metal);
            f.Stock(Z*.209f-Y*.085f, X*.079f, Y*.033f, Z*.027f, Scale, Metal);
            f.Rod(Z*.209f-Y*.07f, Z*.209f-Y*.065f, .013f,.010f, Rub, Metal, 6, false);
            return f;
        }

        const float LeverLean = .68f; // radians between the crank pin's own swing and the arm
        public static Fittings Lever()
        {
            // It stands up at rest, with the grip at the height of a chest, and
            // comes down to the belt. Nobody looks for a lever at their feet.
            var f = new Fittings();
            var arm = (Y*Sin(LeverLean) + Z*Cos(LeverLean))*1.1f;
            f.Rod(-X*.131f, X*.131f, .049f, .049f, Brass, Metal, 12, false, false);
            var crank = -Y*Crank;
            f.Rod(crank-X*.063f, crank+X*.063f, .010f,.010f, Rub, Metal, 8);
            foreach (int side in Sides)
                f.Stock(X*(side*.046f)-Y*.056f, X*.025f, Y*.067f, Z*.027f, Scale, Metal);
            foreach (int side in Sides)
            {
                var fork = X*(side*.087f);
                f.Rod(fork, fork+arm*.995f, .037f, .026f, Oxide, Metal, 8, false, false);
                f.Rod(fork+arm*.91f, fork+arm, .037f, .046f, Brass, Metal, 8, topCap:false);
            }
            f.Rod(arm*.45f-X*.09f, arm*.45f+X*.09f, .02f,.02f, Brass, Metal, 8, false, false);
            var handle = arm;
            f.Rod(handle-X*.215f, handle+X*.215f, .045f,.045f, Heart, Wood, 12, false, false);
            foreach (int s in Sides)
            {
                f.Rod(handle+X*(.115f*s), handle+X*(.208f*s), .049f, .051f, 0xc38547, Wood, 10, topCap:false);
                f.Rod(handle+X*(.204f*s), handle+X*(.227f*s), .054f, .049f, Rub, Metal, 8);
            }
            return f;
        }
    }

    // The room publishes each contact once, but several display frames
    // can pass before the handle finishes the stroke. Retain only its tick.
    internal struct LeverMotion
    {
        ulong? start;

        public float Degrees(ulong tick, Point latch, IReadOnlyList<PlayContact> contacts)
        {
            const int down = 4, up = 9;
            const float rest = 32;
            if (start > tick) start = null;
            for (int i = contacts.Count - 1; i >= 0; i--)
            {
                PlayContact c = contacts[i];
                if (c.Tick > tick || c.Source < 0 || c.Kind != ContactKind.Mechanism || !c.At.Equals(latch)) continue;
                if (!start.HasValue || c.Tick > start.Value) start = c.Tick;
                break;
            }
            if (!start.HasValue) return rest;
            ulong age = tick - start.Value;
            if (age >= down + up) return rest;
            float stroke = age <= down ? age / (float)down : (down + up - age) / (float)up;
            return rest - 34 * Rules.Ease(stroke);
        }
    }
}
