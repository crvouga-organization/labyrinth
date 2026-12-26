using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;
using Ship = Labyrinth.Contracts.ShipLayout;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // A two-ended handspike windlass. The pawl falls against the
        // central ratchet. The loaded cable runs out of the starboard
        // hawse. Its tail returns to the cable tier below the foredeck.
        void GroundTackle(V deck)
        {
            V root = deck+At(Ship.Windlass.Center,0), axle = root+Y*.684f;
            int tarred = 0x393331, dark = 0x304947, bright = 0xc99c5e;
            Spar(axle-X*1.22f,axle+X*1.22f,.187f,.187f,Oak,Wood,12);
            foreach (int side in Sides)
            {
                V along = X*side;
                V bed = root+along*.884f;
                Box(bed+Y*.073f,.285f,.146f,.686f,Teak);
                Box(bed+Y*.513f,.208f,1.021f,.235f,dark);
                Box(bed+Y*1.048f,.25f,.077f,.275f,Oak);
                Box(bed+Y*.955f,.222f,.059f,.249f,Copper,Metal);
                foreach (int s in Sides)
                {
                    V cheek = bed+Z*(s*.185f);
                    Beam(cheek+Z*(s*.109f)+Y*.111f,bed+Y*.633f,.126f,Oak,Wood,.153f);
                    Spar(cheek+Y*.142f,cheek+Y*.168f,.027f,.027f,Brass,Metal,6);
                }
                foreach (float d in new[] { .221f,.717f,.999f })
                {
                    V hoop = axle+along*d;
                    Spar(hoop,hoop+along*.054f,.21f,.21f,Iron,Metal,12);
                }
                V hub = axle+along*1.067f;
                Spar(hub,hub+along*.241f,.158f,.208f,Teak,Wood,8);
                Spar(hub+along*.217f,hub+along*.251f,.217f,.217f,Iron,Metal,8);
                Spar(hub+along*.252f,hub+along*.255f,.121f,.121f,Oak,Wood,8);
                for (int i = 0; i < 8; i++)
                {
                    float a = Tau*i/8;
                    V radial = Y*Cos(a)+Z*Sin(a);
                    V center = axle+along*1.169f+radial*.171f;
                    Beam(center-along*.04f,center+along*.04f,.061f,Pitch);
                }
                V cheekPin = axle+along*.894f-Z*.154f;
                Spar(cheekPin,cheekPin-Z*.015f,.045f,.04f,Gold,Metal,8);
            }
            Spar(axle-X*.101f,axle+X*.101f,.258f,.258f,Iron,Metal,18);
            for (int i = 0; i < 18; i++)
            {
                float a = Tau*i/18;
                V r = Y*Cos(a)+Z*Sin(a), t = V.Cross(X,r);
                Beam(axle+r*.242f-t*.041f,axle+r*.312f+t*.03f,.064f,Copper,Metal,.157f);
            }
            V pin = root-Z*.238f;
            Box(pin+Y*.177f,.259f,.344f,.156f,dark);
            pin += Y*.306f;
            Spar(pin-X*.192f,pin+X*.192f,.066f,.066f,Brass,Metal,9);
            Beam(pin,axle-Z*.269f-Y*.035f,.096f,Iron,Metal,.119f);
            // Four turns bite the drum. A chafing collar sits at each lead.
            V TurnAt(float t)
            {
                float angle = (4.25f*t-.25f)*Tau;
                return axle+X*(.323f+.348f*t)+(Z*Sin(angle)-Y*Cos(angle))*.221f;
            }
            for (int i = 0; i < 60; i++)
                Spar(TurnAt(i/60f),TurnAt((i+1)/60f),.043f,.043f,Hemp,Rope,6,false);
            V pipe = root+X*.319f-Z*.297f+Y*.04f;
            Spar(pipe-Y*.03f,pipe+Y*.047f,.116f,.098f,Brass,Metal,10);
            Cord(pipe,TurnAt(0),.019f,.043f,Hemp,6);
            V fair = deck+new V(.677f,.389f,Harbor.ShipHalfLength);
            Spar(fair-Z*.167f,fair+Z*.171f,.152f,.159f,Iron,Metal,12);
            foreach (int side in Sides)
            {
                V rim = fair+Z*(side*.164f);
                Hoop(rim,X,Y,.135f,.027f,bright,Metal,12);
                Spar(rim,rim+Z*(side*.018f),.099f,.095f,Pitch,Metal,12);
            }
            Cord(TurnAt(1),fair,.012f,.043f,Hemp,9);
            // Continue below the rendered water, clear of the walking
            // and rowing lanes. No claim is made about a buried anchor.
            Cord(fair,fair+new V(1.96f,-2.492f,3.155f),.291f,.041f,tarred,8);
            Kedge(deck);
        }

        void Kedge(V deck)
        {
            V root = deck+At(Ship.Cathead.Center,0), bit = root-X*.339f;
            Box(bit+Y*.087f,.278f,.174f,.313f,Teak);
            Beam(bit,bit+Y*1.304f,.154f,Oak);
            V arm = root+Y*1.097f;
            Beam(arm-X*.426f,arm+X*.477f+Y*.124f,.162f,Oak);
            Beam(bit+Y*.406f,arm+X*.291f,.117f,Teak);
            V sheave = arm+X*.384f+Y*.094f;
            Spar(sheave-Z*.095f,sheave+Z*.095f,.079f,.079f,Brass,Metal,9);
            V ring = sheave-Y*.317f;
            Hoop(ring,X,Y,.098f,.024f,Iron,Metal,12);
            foreach (int s in Sides)
                Cord(sheave+X*(s*.048f),ring+Y*.097f+X*(s*.027f),.006f,.02f,Hemp,3);
            V stock = ring-Y*.27f, crown = ring-Y*1.281f;
            Spar(ring-Y*.092f,crown,.041f,.071f,Iron,Metal,8);
            Beam(stock-Z*.644f,stock+Z*.644f,.097f,Teak,Wood,.135f);
            foreach (int s in Sides)
            {
                V outwards = X*s;
                V bend = crown+outwards*.243f+Y*.065f, lip = crown+outwards*.34f+Y*.217f;
                Beam(crown,bend,.084f,Iron,Metal);
                Beam(bend,lip,.066f,Iron,Metal);
                Tri(lip-Y*.042f-Z*.126f,lip-Y*.042f+Z*.126f,lip+Y*.179f,outwards,Iron,Metal);
                Tri(lip-Y*.042f+Z*.126f,lip-Y*.042f-Z*.126f,lip+Y*.179f,-outwards,Iron,Metal);
                var band = stock+Z*(s*.468f);
                Box(band,.135f,.115f,.055f,Iron,Metal);
                Cord(band,band-X*.32f+Y*.152f,.022f,.021f,Hemp,5);
            }
        }
    }
}
