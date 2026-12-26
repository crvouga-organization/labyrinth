using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Carve the rim and teeth into the same moving batch as the
        // paddles. The pit wheel turns once per turn of the waterwheel.
        internal void PitWheel(GristMill gear)
        {
            if (!gear.Fitted) return;
            V axis = At(gear.Axis,0), cross = V.Cross(axis,Y), hub = At(gear.Hub,gear.Axle);
            V depth = axis*GristMill.Rim;
            float outer = gear.Radius, inner = outer*.738f;
            V Ray(float t) => Y*Cos(t*Tau)+cross*Sin(t*Tau);
            int rim = Market.For(island).LocalShafts ? 0xa76631 : 0x875234;
            Spar(At(gear.Wall+gear.Axis*MillShaft.End,gear.Axle),hub+axis*.148f,
                 .174f,.181f,Teak,Wood,10);
            Spar(hub+axis*.129f,hub+axis*.168f,.197f,.186f,Iron,Metal,10);
            for (int j = 0; j < 6; ++j)
            {
                V arm = Ray(j/6f);
                V side = V.Cross(arm,axis);
                Slab(hub+arm*(inner*.533f),arm*inner,axis*.112f,side*.088f,Oak);
                Spar(hub+arm*(inner*.76f)+axis*.053f,hub+arm*(inner*.76f)+axis*.071f,
                     .024f,.020f,Brass,Metal,5,false);
            }
            int count = gear.Teeth;
            for (int i = 0; i < count; ++i)
            {
                V a = Ray(i/(float)count), b = Ray((i+1)/(float)count);
                int color = Tint(rim,.93f+.10f*(i%3));
                foreach (int s in Sides)
                {
                    V p = hub+depth*s;
                    Panel(p+a*inner,p+b*inner,p+b*outer,p+a*outer,axis*s,Teak,Wood,color);
                }
                Panel(hub+a*outer-depth,hub+a*outer+depth,hub+b*outer+depth,hub+b*outer-depth,a+b,Iron,Metal);
                Panel(hub+a*inner-depth,hub+a*inner+depth,hub+b*inner+depth,hub+b*inner-depth,-a-b,Teak,Wood);
                V radial = Ray((i+.5f)/count);
                V peg = hub+radial*(outer*.871f);
                float length = GristMill.GearEnd-GristMill.Face-GristMill.Rim;
                Slab(peg+depth+axis*(length*.5f),radial*(outer*.136f),V.Cross(radial,axis)*.068f,
                     axis*length,0xe2a45d);
            }
        }

        // The horizontal pinion and runner live inside the timber case.
        // Gravity takes the grain down from the sack hoist to the eye
        // of the stones. The meal chute delivers at hand height.
        internal void GrindingFloor(GristMill gear, float ceiling, int frame, int dye, Residence? home)
        {
            V axis = At(gear.Axis,0), cross = V.Cross(axis,Y);
            V basePoint = At(gear.Center,gear.Floor);
            V stone = At(gear.Center,gear.Stone), vat = At(gear.Center,gear.Vat);
            V gate = At(gear.Center,gear.Crown), wheel = At(gear.Center,gear.Axle);
            float height = gear.Stone-gear.Floor;
            float polish = home.HasValue ? Rules.Ease(home.Value.Trips*.071f) : 0;
            int oak = Mix(Teak,0xc88851,.38f+.39f*polish);
            int flour = Mix(0x896141,0xefd8ab,polish);
            int shade = Mix(frame,Pitch,.39f);
            Slab(basePoint+Y*.068f,axis*.99f,Y*.136f,cross*1.161f,shade);
            Slab(stone-Y*.112f,axis*.986f,Y*.224f,cross*1.126f,oak);
            // A removable gate panel exposes the pinion for dressing.
            Slab(wheel+Y*(gear.Radius*.31f),axis*.974f,Y*(gear.Radius*.77f+.162f),
                 cross*.874f,shade);
            foreach (int s in Sides)
            {
                V rail = cross*(s*.491f);
                foreach (int t in Sides)
                {
                    V foot = basePoint+axis*(t*.396f)+rail;
                    V head = foot+Y*height;
                    Slab((foot+head)*.5f,axis*.148f,Y*height,cross*.158f,frame);
                    V pin = head-Y*.111f+cross*(s*.077f);
                    Spar(pin,pin+cross*(s*.014f),.049f,.043f,Brass,Metal,6);
                    Beam(head-Y*.283f,head-axis*(t*.236f)-Y*.134f,.116f,Teak);
                }
                V shutter = wheel+rail*.947f+Y*(gear.Radius*.31f);
                Batten(shutter,axis*.652f,Y*(gear.Radius*.72f+.127f),cross*(s*.053f),dye);
                for (int j = -1; j <= 1; j++)
                {
                    V gap = shutter+Y*(.105f*j)+cross*(s*.03f);
                    Batten(gap,axis*.423f,Y*.051f,cross*(s*.021f),Pitch,Iron);
                }
            }
            // A stone bed, staved tun and two wrought hoops. The fixed
            // lid protects the stones, leaving only the central feed eye.
            Turn(stone,Matte,14,(0,.491f,0x74675b),(.105f,.483f,0xafa28d));
            Turn(stone+Y*.104f,Wood,14,(0,.475f,Teak),(.217f,.473f,oak),(.239f,.482f,flour));
            foreach (float y in new[] { .134f,.287f })
                Spar(stone+Y*y,stone+Y*(y+.033f),.483f,.483f,Iron,Metal,14,false);
            Spar(vat,vat+Y*.034f,.155f,.128f,Pitch,Metal,10);
            foreach (int s in Sides)
            {
                V brace = cross*(s*.389f);
                Slab(vat+brace+Y*.038f,axis*.614f,Y*.076f,cross*.066f,Teak);
                foreach (int t in Sides)
                {
                    V post = brace+axis*(t*.271f);
                    Beam(vat+post+Y*.047f,gate+post-Y*.076f,.061f,oak);
                }
            }
            // The tapered hopper is open at the top. The throat stands
            // proud of the load hanging beneath the upper granary.
            int faces = 4;
            V Edge(int i) => axis*(i == 1 || i == 2 ? 1 : -1)+cross*(i >= 2 ? 1 : -1);
            bool loaded = home.HasValue && home.Value.Income > 0;
            for (int i = 0; i < faces; ++i)
            {
                V a = Edge(i), b = Edge((i+1)%faces), outwards = (a+b)*.5f;
                V toe = vat+Y*.022f;
                V highA = gate+a*.393f-Y*.045f, highB = gate+b*.393f-Y*.045f;
                Panel(toe+a*.083f,toe+b*.083f,highB,highA,outwards-Y*.61f,Teak,Wood,oak);
                Panel(toe+a*.083f,toe+b*.083f,highB,highA,Y*.61f-outwards,Pitch,Wood,flour);
                Beam(highA,highB,.086f,frame);
                if (!loaded) continue;
                V surface = gate-Y*.128f;
                Tri(surface+a*.341f,surface+b*.341f,surface+Y*.093f,Y,0xd79e55,Matte,0xf5cb82);
            }
            V feed = At(gear.Center,ceiling);
            Slab((feed+gate)*.5f-Y*.035f,axis*.234f,feed-gate+Y*.07f,cross*.234f,Teak);
            foreach (int s in Sides)
                Batten((feed+gate)*.5f+cross*(s*.117f),axis*.181f,feed-gate,cross*(s*.009f),oak);
            Slab(gate+Y*.095f,axis*.242f,Y*.104f,cross*.242f,Iron,Metal);

            // Keep a canvas sack on its own board below the outlet. The
            // descending pipe can reach the same sleeve on a high drive.
            V outlet = basePoint+axis*.394f;
            V lip = outlet+Y*.665f;
            V start = stone+axis*.32f;
            Beam(start,lip,.167f,Teak);
            Slab(lip,axis*.207f,Y*.094f,cross*.243f,Iron,Metal);
            Slab(outlet+Y*.082f,axis*.341f,Y*.157f,cross*.439f,oak);
            if (!home.HasValue) return;
            V bag = outlet+Y*.164f;
            Turn(bag,Cloth,9,(0,.141f,Hemp),(.106f,.172f,Hemp),(.336f,.158f,flour),
                 (.418f,.102f,Hemp),(.478f,.114f,flour));
            Spar(bag+Y*.429f,bag+Y*.449f,.111f,.122f,dye,Cloth,9,false);
        }
    }
}
