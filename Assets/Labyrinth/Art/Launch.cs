using Labyrinth.Contracts;
using static System.MathF;
using Ferry = Labyrinth.Contracts.LaunchLayout;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        internal void Launch()
        {
            V deck = Y*Harbor.Deck;
            Vessel(deck, true);
            V mast = deck + Pennants.Boat;
            Spar(mast, mast+Y*Ferry.MastHeight, .158f, .065f, Oak, Wood, 12);
            for (int i = 0; i < 4; i++)
            {
                float h = .27f + i*.63f;
                Spar(mast+Y*h, mast+Y*(h+.086f), .173f-i*.009f, .166f-i*.009f, Brass, Metal, 10);
            }
            V yard = mast+Y*2.53f-Z*.145f;
            Spar(yard-X*.55f, yard+X*2.79f, .088f, .058f, Pine);
            Furl(yard-X*.47f, yard+X*2.62f, Y, .082f, .158f, 6, Red);
            V peak = mast+Y*5.93f;
            Cord(peak, yard+X*2.66f, .06f, .021f);
            Cord(peak, deck+new V(-1.65f,.59f,2.82f), .12f, .019f, Tar);
            Cord(peak, deck+new V(1.67f,.59f,-3), .09f, .019f, Tar);
            Pennant(mast+Y*Pennants.BoatHeight, Pennants.BoatScale, Red);
            foreach (int end in Sides) LandingStage(deck, end);
            SideBenches(deck);
            Oilcloth(deck);
            Fairleads(deck);
        }

        void LandingStage(V deck, int end)
        {
            const float half = Harbor.BoatHalfWidth;
            const float outer = Harbor.BoatHalfLength - .007f, inner = Ferry.HalfHull - .031f;
            float aft = end < 0 ? -outer : inner, fore = end < 0 ? -inner : outer;
            V root = deck + Z*((aft+fore)*.5f);
            Box(root-Y*.079f, 2*half, Ferry.PlatformDepth-.013f, fore-aft, 0x4f3729);
            for (int i = -10; i <= 10; i++)
            {
                const float width = 2*half/21;
                V a = deck+X*(i*width)+Z*aft, b = a+Z*(fore-aft), u = X*(width*.5f-.004f);
                int c = Tint(Abs(i) < 6 ? 0xb18c60 : 0x784632, .86f+.18f*Rules.Unit(49,(ulong)(i+10)));
                Panel(a-u,a+u,b+u,b-u,Y,c,Wood,Tint(c,.89f));
            }
            Box(root+Z*(end*((fore-aft)*.5f-.024f))-Y*.047f, 2*half, .108f, .048f, 0xbc9755, Metal);
            foreach (int s in Sides)
            {
                V edge = root+X*(s*1.209f);
                Box(edge+Y*.03f, .128f, .06f, fore-aft, Teak);
                V hinge = edge-Z*(end*.369f);
                Spar(hinge-X*.102f+Y*.063f, hinge+X*.102f+Y*.063f, .044f, .044f, Iron, Metal);
                Box(hinge+Z*(end*.24f)+Y*.065f, .063f, .019f, .48f, Brass, Metal);
                V post = root+X*(s*1.735f)-Z*(end*.094f);
                Turn(post, Wood, 8, (0,.108f,Pine), (.48f,.098f,Pine), (.665f,.119f,Teak), (.712f,.085f,Oak));
                Spar(post+Y*.58f,post+Y*.638f,.119f,.121f,Brass,Metal);
                for (int i=0; i<3; ++i)
                    Spar(post+Y*(.34f+i*.047f),post+Y*(.383f+i*.047f),.118f,.118f,Hemp,Cloth,8,false);
                Cord(post+Y*.484f,deck+new V(s*(Ferry.Beam(end*Ferry.HalfHull)-.08f),.61f,end*Ferry.HalfHull),.052f,.021f);
            }
        }

        void SideBenches(V deck)
        {
            foreach (int s in Sides)
            {
                V foot = deck+At(Ferry.Bench(s),0);
                for (int board = -1; board <= 1; ++board)
                {
                    float half = Ferry.BenchHalf.Z;
                    void Plank(float aft, float fore) =>
                        Box(foot+X*(board*.149f)+Y*(Ferry.SeatHeight-.0305f)+Z*((aft+fore)*.5f),
                            .141f, .061f, fore-aft, board == 0 ? Teak : Oak);
                    if (s == -1 && board == -1)
                    {
                        float gear = Ferry.Wheel.Z-Ferry.BenchZ;
                        Plank(-half, gear-.459f);
                        Plank(gear+.459f,half);
                    }
                    else Plank(-half,half);
                }
                for (int i = -1; i <= 1; ++i)
                {
                    V leg = foot+Z*(i*1.595f);
                    Box(leg+Y*.188f, .312f, .376f, .098f, Pine);
                    Box(leg+Y*.356f, .447f, .061f, .123f, Umber);
                    foreach (int e in Sides)
                    {
                        V pin = leg+X*(e*.149f)+Y*Ferry.SeatHeight;
                        Spar(pin,pin+Y*.007f,.016f,.014f,Brass,Metal,6,false);
                    }
                }
                // Clip the paired sweeps outside the starboard rail.
                // The brake and its moving carriage need the port side clear.
                if (s > 0)
                {
                    V rack = deck+X*(Harbor.BoatHalfWidth+.145f)+Z*Ferry.BenchZ;
                    for (int tier = 0; tier < 2; ++tier)
                    {
                        V loom = rack+Y*(.339f+tier*.238f);
                        Spar(loom-Z*2.24f,loom+Z*1.74f,.044f,.061f,Oak);
                        Spar(loom-Z*2.53f,loom-Z*2.24f,.029f,.043f,Teak);
                        V blade = loom+Z*1.69f;
                        Beam(blade,blade+Z*.91f,.089f,0xb77d43,Wood,.171f);
                        Beam(blade+Z*.68f,blade+Z*.807f,.092f,Red,Wood,.174f);
                        foreach (int e in Sides)
                        {
                            float offset = e*1.335f;
                            V lockAt = loom+Z*offset;
                            V rail = lockAt-X*(lockAt.X-Ferry.Beam(Ferry.BenchZ+offset)+.073f);
                            Spar(rail,lockAt-X*.084f,.034f,.034f,Iron,Metal);
                            Hoop(lockAt,X,Y,.091f,.017f,Brass,Metal,10);
                            if (tier == 0) Box(rail-Y*.043f,.097f,.676f,.099f,Teak);
                        }
                    }
                }
                // Rope fenders between a painted plank and a wharf pile.
                foreach (float z in new[] { -2.39f, 2.42f })
                {
                    V cheek = deck+X*(s*(Ferry.Beam(z)+.12f))+Z*z;
                    Cord(cheek-X*(s*.18f)+Y*.32f,cheek+Y*.089f,.021f,.022f,Tar,4);
                    V footAt = cheek-Y*.57f;
                    Spar(footAt,cheek+Y*.115f,.118f,.128f,Hemp,Cloth,8);
                    for (int n=0; n<10; ++n)
                    {
                        V a = footAt+Y*(n*.068f);
                        float r = .116f+.038f*Sin(PI*n/9);
                        Spar(a,a+Y*.061f,r,r*.976f,n%7 == 1 ? Umber : 0xb19870,Cloth,8,false);
                    }
                }
                V pair = deck+new V(s*1.57f,0,2.85f);
                Mooring(pair);
                Coil(pair-Z*.49f,.193f);
                Cord(pair+Y*.203f,pair-Z*.483f+X*.151f+Y*.05f,.055f,.022f);
            }
        }

        // Shallow tensioned strips from a ridge spar to two side spars.
        // The lap and hem are sewn separately, the corners tied down.
        void Oilcloth(V deck)
        {
            const float h = ShipLayout.Ceiling, span = Ferry.Eaves;
            V PointOn(int side, float t, float f) => deck +
                X*(side*span*t) + Z*(Ferry.Aft+(Ferry.Fore-Ferry.Aft)*f) +
                Y*(h+.353f*(1-t)-.057f*Sin(PI*t)-.083f*Sin(PI*f));
            foreach (int s in Sides)
            {
                V front = PointOn(s,1,1), back = PointOn(s,1,0);
                Spar(back-Y*.032f,front-Y*.032f,.047f,.047f,Teak);
                foreach (V high in new[] { front, back })
                {
                    V low = new V(high.X,deck.Y,high.Z);
                    Spar(low,high,.057f,.048f,Pine);
                    Spar(low,low+Y*.18f,.069f,.064f,Brass,Metal,8,false);
                    Cord(high-X*(s*.265f),high-Y*.31f,.019f,.015f,Tar,4);
                }
                for (int seam=0; seam<8; ++seam)
                {
                    float t = seam*.125f, u = t+.125f;
                    int dye = seam == 7 || seam == 1 ? 0xae5336 : seam == 6 ? 0xe2c88e : Linen;
                    for (int i=0; i<8; ++i)
                    {
                        float p = i*.125f, q = p+.125f;
                        V a = PointOn(s,t,p), b = PointOn(s,u,p), c = PointOn(s,u,q), d = PointOn(s,t,q);
                        Panel(a,b,c,d,Y,dye,Cloth,Tint(dye,.93f));
                        Panel(a,b,c,d,-Y,Tint(dye,.67f),Cloth,Tint(dye,.59f));
                        Beam(a+Y*.004f,d+Y*.004f,.011f,Tint(dye,.78f),Cloth,.008f);
                    }
                }
                for (int i=0; i<24; ++i)
                {
                    V a = PointOn(s,1,i/24f), b = PointOn(s,1,(i+1)/24f);
                    V l = a-Y*(i%3==0 ? .128f : .186f);
                    V r = b-Y*(i%3==2 ? .128f : .186f);
                    Panel(a,b,r,l,X*s,0x934326,Cloth,0xad5135);
                    Panel(a,b,r,l,-X*s,Red,Cloth);
                    Panel(l+Y*.034f,r+Y*.034f,r,l,X*s,Linen,Cloth);
                }
                foreach (float t in new[] { 0f, 1f })
                    Beam(PointOn(s,0,t)-Y*.038f, PointOn(s,1,t)-Y*.038f, .063f, Oak);
            }
            Spar(PointOn(1,0,0)-Y*.04f,PointOn(1,0,1)-Y*.04f,.055f,.043f,Umber);
        }

        void Fairleads(V deck)
        {
            V p = deck + At(Ferry.Wheel,Ferry.Line);
            foreach (int end in Sides)
            {
                V frame = p+Z*(end*.535f);
                // The cable is carried outboard of both passengers and oars.
                Beam(frame+X*.435f-Y*.139f,frame-X*.15f-Y*.139f,.116f,Pine);
                Beam(frame+X*.48f-Y*.52f,frame-X*.063f-Y*.165f,.073f,Teak);
                foreach (int hand in Sides)
                {
                    V post = frame+X*(hand*.102f);
                    Beam(post-Y*.228f,post+Y*.166f,.068f,Iron,Metal);
                }
                Spar(frame-X*.127f-Y*.081f,frame+X*.134f-Y*.081f,.063f,.063f,Brass,Metal,12);
                Spar(frame-X*.127f+Y*.083f,frame+X*.134f+Y*.083f,.064f,.064f,Brass,Metal,12);
                V arm = p+X*.213f+Z*(end*.117f);
                Beam(arm-Y*.136f,arm+Y*.686f,.092f,Copper,Metal);
                Box(arm+Y*.684f,.105f,.061f,.13f,Brass,Metal);
                Beam(arm+Y*.347f,arm+X*.31f+Y*.197f,.065f,Iron,Metal);
            }
            V caseAt = p+X*.417f;
            Box(caseAt+Y*.057f,.263f,.621f,.857f,0x385549);
            Box(caseAt+Y*.368f,.296f,.052f,.91f,Teak);
            for (int i=0; i<5; ++i)
                Box(caseAt+X*.141f+Z*((i-2)*.136f)+Y*.096f,.035f,.283f,.053f,Brass,Metal);
            // A long brake handle, within reach from the open foredeck.
            V hinge = caseAt+X*.052f+Y*.182f+Z*.425f;
            V grip = hinge+Y*.633f+Z*.30f;
            Spar(hinge,grip,.038f,.03f,Iron,Metal);
            Spar(grip,grip+Y*.132f+Z*.061f,.048f,.043f,Teak);
            Spar(hinge-X*.138f,hinge+X*.091f,.07f,.069f,Brass,Metal);
        }

        // The exposed drive runs separately from the hull. Its lower rim
        // has a hemp-sized seat between retaining cheeks and brass pins.
        internal void TractionWheel()
        {
            V hub = At(Ferry.Wheel,Ferry.Axle);
            const float rim = Ferry.Pitch - Ferry.Radius;
            Spar(hub-X*.154f,hub+X*.364f,.074f,.074f,Iron,Metal,14);
            Spar(hub-X*.103f,hub+X*.105f,.128f,.128f,Brass,Metal,16);
            Spar(hub-X*.165f,hub-X*.125f,.061f,.069f,Gold,Metal,8);
            for (int i=0; i<8; ++i)
            {
                V radial = Y*Cos(i*Tau/8)+Z*Sin(i*Tau/8);
                Beam(hub+radial*.112f,hub+radial*(rim-.012f),.076f,i == 0 ? Linen : Red,Wood,.067f);
                V bolt = hub+radial*.279f;
                Spar(bolt-X*.087f,bolt+X*.087f,.021f,.021f,Gold,Metal,6);
            }
            Hoop(hub,Y,Z,rim-.034f,.034f,Iron,Metal,32);
            foreach (int side in Sides)
            {
                V face = hub+X*(side*.061f);
                Hoop(face,Y,Z,rim-.036f,.041f,0xa85234,Wood,32);
                Hoop(face,Y,Z,rim+.009f,.025f,Brass,Metal,32);
            }
        }

        // A tensioned haul line carries the double-ended launch back to
        // either bell. Both anchors belong to the same measured fairway.
        void HaulLine(V hull)
        {
            V head = hull+new V(Ferry.Pull,Ferry.Line,Ferry.Bow);
            V tail = hull+new V(Ferry.Pull,Ferry.Line,Ferry.Quay);
            Cord(head,tail,.012f,Ferry.Radius,0xcab285,32);
            foreach (int end in Sides)
            {
                V at = end < 0 ? head : tail;
                float reach = end < 0 ? .562f : -QuayFitting.Rail-Ferry.Pull;
                V bolted = at+X*reach;
                Beam(bolted-Y*.101f,at-X*.126f-Y*.101f,.159f,0x4c6456);
                Beam(bolted-Y*.623f,at-X*.041f-Y*.149f,.113f,Teak);
                Spar(bolted-Y*.469f,bolted+Y*.089f,.114f,.114f,Umber,Wood,10);
                Spar(bolted+Y*.061f,bolted+Y*.118f,.132f,.133f,Copper,Metal,10);
                foreach (int side in Sides)
                    Box(at+X*(side*.08f)+Y*.041f,.042f,.273f,.193f,Brass,Metal);
                Spar(at-X*.131f+Y*.066f,at+X*.132f+Y*.066f,.065f,.065f,Iron,Metal,12);
                Cord(at, bolted+Y*.032f+Z*(end*.129f), .024f, Ferry.Radius, Hemp, 5);
                for (int i=0; i<3; ++i)
                    Hoop(bolted+Y*(.031f-i*.045f),X,Z,.134f,.023f,Hemp,Cloth,14);
                Cord(bolted-Y*.062f+Z*(end*.131f),bolted+X*.147f-Y*.391f,.071f,.022f,Hemp,6);
            }
        }
    }
}
