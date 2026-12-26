using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    // The spreader crosses the hounds. Leave the outer stays and the
    // throat next to the mast free when choosing a foothold.
    public static class Spreader
    {
        internal const float Reach = .95f, Width = .109f;
        internal static V Hounds(V foot, float height) => foot + Pennants.Rake(.77f * height);

        public static V Seat(Harbor harbor, bool aft, int side)
        {
            var hull = new V(harbor.Ship.X, Harbor.Deck, harbor.Ship.Z);
            var foot = hull + (aft ? Pennants.Main : Pennants.Fore);
            var arm = Hounds(foot, aft ? Pennants.MainHeight : Pennants.ForeHeight);
            return arm + new V(side * .6f * Reach, Width * .5f, 0);
        }
    }

    internal sealed partial class Workshop
    {
        // At anchor the gaff comes down onto the bundled sail. The lift
        // holds the boom clear of the deckhouse even with the peak lowered.
        void HarbourRig(V o)
        {
            V fore = Stick(Pennants.Fore, Pennants.ForeHeight, false);
            V main = Stick(Pennants.Main, Pennants.MainHeight, true);
            Cord(fore,main,.087f,.021f,Tar,4);

            V Stick(V step, float height, bool aft)
            {
                V AtHeight(float h) => o+step+Pennants.Rake(h);
                V foot = AtHeight(0), hounds = Spreader.Hounds(o + step, height);
                V truck = AtHeight(height), stay = AtHeight(height-.74f);
                Spar(foot,AtHeight(1.9f),.215f,.194f,Oak,Wood,12,false);
                Spar(AtHeight(1.9f),hounds,.194f,.129f,0xaf7944,Wood,12,false);
                Spar(hounds,truck,.131f,.055f,0xd1a064,Wood,10);
                Turn(foot,Metal,12,(0,.247f,Tar),(.19f,.24f,Iron),(.24f,.232f,Brass));
                for (int i = 0; i < 4; i++)
                    Hoop(AtHeight(.88f+.045f*i),X,Z,.208f,.024f,Hemp,Rope,12);
                int dye = aft ? Jade : Red;
                Spar(hounds-Y*.15f,hounds+Y*.15f,.158f,.154f,Iron,Metal);
                Spar(truck-Y*.09f,truck+Y*.046f,.096f,.083f,Brass,Metal);
                Pennant(truck,1,dye);
                Beam(hounds-X*Spreader.Reach,hounds+X*Spreader.Reach,Spreader.Width,Oak);
                foreach (int s in Sides)
                {
                    V arm = hounds+X*(s*.91f);
                    Beam(hounds-Y*.51f,arm,.072f,Teak);
                    Cord(stay,arm,0,.021f,Tar,1);
                    // Chainplates land abaft the step. Keep the ladder
                    // wholly abaft the port gate, including its lower eyes.
                    V Plate(int i)
                    {
                        float z = aft ? step.Z-1.41f+i*.7f :
                            Tender.Station-Tender.Gap-.26f-(2-i)*.43f;
                        return o+Z*z+X*(s*(Harbor.Beam(z)-.042f))+Y*.89f;
                    }
                    Cord(arm,Plate(0),0,.019f,Tar,1);
                    for (int i = 0; i < 3; i++)
                    {
                        V p = Plate(i), q = V.Lerp(p,hounds,.054f);
                        V axis = V.Normalize(q-p);
                        Beam(p-Y*.55f,p+axis*.1f,.065f,Iron,Metal);
                        foreach (V eye in new[] { p+axis*.12f,q })
                            Spar(eye-X*.05f,eye+X*.05f,.092f,.092f,Umber,Wood,7);
                        foreach (int k in Sides)
                            Cord(p+axis*.12f+Z*(k*.043f),q+Z*(k*.043f),0,.017f,Hemp,1);
                        Cord(q,hounds,0,.024f,Tar,1);
                    }
                    for (float t = .093f; t < .68f; t += .36f/(hounds.Y-o.Y-.89f))
                        Cord(V.Lerp(Plate(0),hounds,t),V.Lerp(Plate(2),hounds,t),.023f,.012f,Hemp,2);
                }

                float high = aft ? 3.26f : 2.83f;
                V throat = AtHeight(high)-Z*.145f;
                V end = throat-Z*(aft ? 7.55f : 4.62f)+Y*.25f;
                V run = V.Normalize(end-throat), up = V.Cross(X,run);
                Spar(throat+Z*.11f,end,.116f,.079f,Teak,Wood,10);
                Spar(AtHeight(high-.12f),AtHeight(high+.13f),.219f,.21f,Iron,Metal);
                V peak = V.Lerp(throat,end,.84f)+up*.48f;
                Spar(throat+up*.42f,peak,.09f,.057f,Oak,Wood,8);
                Furl(throat+run*.25f,end-run*.34f,up,.108f,.235f,aft ? 6 : 4,dye,14,4);
                Cord(stay,end+Z*.15f,.037f,.021f,Tar,3);
                Cord(hounds,peak,.053f,.017f,Hemp,4);
                Cord(hounds,throat+up*.42f,.015f,.016f,Hemp,2);
                Cord(hounds+X*.114f,foot+X*.2f+Y*.93f,.021f,.016f,Hemp,3);
                return stay;
            }

            const float bow = Harbor.ShipHalfLength;
            V heel = o+Z*(bow-.21f)+Y*.92f, tip = o+Z*(bow+5)+Y*1.85f;
            V along = V.Normalize(tip-heel), normal = V.Cross(along,X);
            Spar(heel,tip,.164f,.076f,Oak,Wood,12);
            foreach (float t in new[] { .15f,.59f,.96f })
            {
                V p = V.Lerp(heel,tip,t);
                float r = .181f-.088f*t;
                Spar(p-along*.071f,p+along*.071f,r,r,Iron,Metal,10);
            }
            V outer = V.Lerp(heel,tip,.96f), inner = V.Lerp(heel,tip,.59f);
            Cord(fore,outer,.024f,.022f,Tar,3);
            Cord(o+Pennants.Fore+Pennants.Rake(.77f*Pennants.ForeHeight),inner,.021f,.024f,Tar,3);
            Cord(outer,o+Z*(bow+StemRun-.506f)-Y*.61f,0,.031f,Tar,1);
            foreach (int s in Sides)
            {
                float z = bow-1.55f;
                V eye = o+X*(s*Harbor.Beam(z))+Z*z+Y*.14f;
                Beam(eye-Y*.18f,eye+Y*.095f,.088f,Iron,Metal);
                Hoop(eye+X*(s*.048f),Y,Z,.071f,.018f,Iron,Metal,10);
                Cord(outer,eye,.032f,.022f,Tar,3);
            }
            // Gammon the heel to the bitts. A second binding bears on
            // the stemhead directly under the inner stay.
            for (int i = -2; i <= 2; i++)
            {
                V eye = heel+along*(.156f+i*.032f);
                Hoop(eye,X,normal,.178f,.019f,Hemp,Rope,12);
                Hoop(inner+along*(i*.034f),X,normal,.146f,.019f,Hemp,Rope,12);
            }
            Furl(heel+along*1.45f,inner-along*.18f,normal,.14f,.17f,2,Jade,12,4);
            Furl(inner+along*.17f,outer-along*.18f,normal,.1f,.147f,2,Red,12,4);
        }
    }
}
