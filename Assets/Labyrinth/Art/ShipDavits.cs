using System;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Fixed timber knees carry the weight back into the port waterway.
        // The drum and falls are separate moving meshes even in the study.
        internal void DavitPair()
        {
            V deck = At(harbor.Ship,Harbor.Deck);
            foreach (int end in Sides)
            {
                V step = deck+new V(Tender.Foot,0,Tender.Station+end*Tender.Span);
                V head = deck+At(Tender.Block(end),Tender.Strand);
                V drum = deck+TenderRig.Drum+Z*(Tender.Station+end*Tender.Span);
                Box(step+Y*.117f,.359f,.234f,.467f,Pitch);
                Box(step+Y*.215f,.387f,.042f,.485f,Brass,Metal);
                V heel = step+Y*2.715f-X*.086f;
                V elbow = heel+Y*.603f-X*.301f;
                V horn = head+Y*.389f-X*.26f;
                Beam(step,heel,.194f,Teak,Wood,.222f);
                Beam(heel-Y*.093f,elbow,.218f,Teak);
                Beam(elbow,elbow+Y*.343f-X*.46f,.224f,Ash);
                Beam(elbow+Y*.343f-X*.46f,horn,.203f,Teak,Wood,.24f);
                Spar(horn-X*.006f,horn+X*.099f,.114f,.129f,Brass,Metal);
                foreach (int s in Sides)
                {
                    V side = Z*s;
                    V knee = step+Y*.194f+side*.313f;
                    Beam(knee,step+Y*.875f+side*.061f,.109f,Teak);
                    Box(knee-Y*.095f,.197f,.19f,.156f,Pine);
                    Beam(heel+side*.114f-Y*.156f,elbow+side*.114f+Y*.184f-X*.27f,.023f,Iron,Metal,.131f);
                    foreach (V p in new[] {heel,elbow,elbow+Y*.124f-X*.189f})
                        Spar(p+side*.11f,p+side*.144f,.03f,.03f,Brass,Metal,8);
                    Box(drum+side*.219f+X*.109f,.33f,.109f,.055f,Iron,Metal);
                    Spar(drum+side*.207f,drum+side*.279f,.059f,.041f,Brass,Metal);
                }
                foreach (float y in new[] {.87f,1.471f,2.435f})
                    Box(step+Y*y-X*(.031f*y),.267f,.094f,.237f,Iron,Metal);
                V throat = head+Y*.189f;
                Box(throat+Y*.2f,.144f,.29f,.156f,Iron,Metal);
                Hoop(throat+Y*.159f,X,Y,.085f,.022f,Brass,Metal,12);
                DoubleBlock(head+Y*.071f);
                V guide = step+Y*3.266f-X*.175f;
                Spar(guide-Z*.051f,guide+Z*.051f,.117f,.117f,Brass,Metal,14);
                Cord(head+X*.129f+Y*.107f,guide+Y*.111f,.026f,.017f,Hemp,5);
                Cord(guide-X*.097f,drum-X*Tender.DrumRadius,.006f,.017f,Hemp,4);
                V strap = step+Y*2.31f-X*.084f;
                Cord(strap,step+Z*end*.895f+Y*.842f,.027f,.019f,Pitch);
                Box(step+Z*end*.895f+Y*.851f,.169f,.204f,.118f,Iron,Metal);
                Coil(step+Z*end*.521f+X*.328f+Y*.012f,.185f);
            }
            Bell(deck+At(Tender.Bell,0),X,.6f,.981f);
            // The shelf ends outside the cap rail, just short of the
            // suspended boat. The last inch clears the rising shutter.
            Box(deck+new V(-3.318f,-.045f,Tender.Station),.238f,.09f,2*Tender.Gap,Teak);
            foreach (int s in Sides)
                Box(deck+new V(-3.32f,-.018f,Tender.Station+s*.671f),.24f,.036f,.046f,Brass,Metal);
        }

        void DoubleBlock(V c)
        {
            // Parallel spar axes leave four fair vertical runs per head.
            foreach (int s in Sides)
            {
                V cheek = c+X*s*.084f;
                Spar(cheek-Z*.059f,cheek+Z*.059f,.077f,.077f,Brass,Metal,10);
                foreach (int z in Sides)
                {
                    V board = cheek+Z*z*.077f;
                    Spar(board-Z*.022f,board+Z*.022f,.124f,.124f,Teak,Wood,10);
                    Spar(board+Z*z*.019f,board+Z*z*.037f,.041f,.041f,Gold,Metal,8);
                }
                Hoop(cheek+Z*.027f,X,Y,.075f,.015f,Hemp,Rope,12);
            }
            Box(c+Y*.116f,.315f,.049f,.167f,Iron,Metal);
            Box(c-Y*.116f,.315f,.049f,.167f,Iron,Metal);
        }

        internal void RiggingPiece(TenderPart part)
        {
            switch (part)
            {
                case TenderPart.Cutter: ShipTender(); break;
                case TenderPart.Shutter: Washboard(); break;
                case TenderPart.Brow: LandingBrow(); break;
                case TenderPart.Helm: HelmStock(); break;
                case TenderPart.Screw: Propeller(); break;
                case TenderPart.Drums:
                    foreach (int end in Sides) FallDrum(Z*(end*Tender.Span));
                    break;
                case TenderPart.Falls:
                    foreach (int end in Sides)
                    foreach (float x in new[] {-.154f,-.014f,.014f,.154f})
                    {
                        V foot = new V(x,0,end*Tender.Span+.027f);
                        Spar(foot,foot+Y,.014f,.014f,Hemp,Rope,6,false);
                    }
                    break;
                case TenderPart.Yokes:
                    foreach (int end in Sides) Bridle(Z*(end*Tender.Span));
                    break;
                case TenderPart.Port:
                case TenderPart.Starboard:
                    foreach (int end in Sides) Jaw(Z*(end*Tender.Span),part == TenderPart.Port ? -1 : 1);
                    break;
                default: throw new ArgumentOutOfRangeException(nameof(part));
            }
        }

        void Bridle(V center)
        {
            DoubleBlock(center+Y*TenderRig.Bottom);
            Hoop(center+Y*.231f,X,Y,.085f,.021f,Brass,Metal,12);
            Hoop(center+Y*.121f,Z,Y,.085f,.019f,Iron,Metal,12);
            Spar(center-Y*.02f,center+Y*.106f,.072f,.049f,Iron,Metal);
            foreach (int s in Sides)
            {
                V tip = center+new V(s*TenderRig.EyeX,TenderRig.Hinge-Tender.Ring,0);
                Beam(center,tip,.067f,Teak,Wood,.092f);
                Beam(center+Y*.011f+Z*.033f,tip+Y*.011f+Z*.033f,.012f,Brass,Metal,.032f);
                Spar(tip-Z*.071f,tip+Z*.071f,.045f,.045f,Iron,Metal,10);
                Spar(tip-Z*.074f,tip+Z*.074f,.023f,.023f,Gold,Metal);
                Cord(center+Y*.132f,tip-X*s*.154f,.015f,.012f,Hemp,5);
            }
        }

        void Jaw(V pivot, int side)
        {
            // The toe pulls out of the eye as the lever turns outboard.
            V n = X*side, a = pivot, b = pivot+n*.065f-Y*.096f;
            Spar(a,b,.033f,.026f,Brass,Metal);
            for (int k = 1; k <= 9; k++)
            {
                float phi = k*(PI*1.04f/9);
                V next = pivot+n*(.065f*Cos(phi))-Y*(.096f+.056f*Sin(phi));
                Spar(b,next,.024f,k == 9 ? .015f : .024f,Gold,Metal,7,false);
                b = next;
            }
            Beam(pivot,pivot+n*.067f+Y*.104f,.028f,Iron,Metal);
        }

        void FallDrum(V center)
        {
            Spar(center-Z*.166f,center+Z*.166f,Tender.DrumRadius,Tender.DrumRadius,Hemp,Rope,14);
            for (int i = -3; i <= 3; i++) Hoop(center+Z*(i*.04f),X,Y,.133f,.014f,0x998364,Rope,12);
            foreach (int s in Sides)
            {
                V face = center+Z*(s*.18f);
                Spar(face-Z*.014f,face+Z*.014f,.19f,.19f,Iron,Metal,14);
                Hoop(face+Z*(s*.016f),X,Y,.153f,.014f,Brass,Metal,14);
                for (int k = 0; k < 4; k++)
                {
                    float angle = k*Tau/4;
                    V slot = face+Z*(s*.018f);
                    Beam(slot,slot+(X*Sin(angle)+Y*Cos(angle))*.142f,.033f,Brass,Metal);
                }
            }
        }

        void Washboard()
        {
            for (int i = 0; i < 5; i++)
                Box(-X*(Tender.Gate/5*(i+.5f)),Tender.Gate/5-.002f,Tender.GateThickness,Tender.Gap*2-.014f,i == 4 ? Blue : Fleck);
            foreach (int s in Sides)
            {
                V lockBar = Z*(s*.64f);
                Box(lockBar-X*.289f+Y*.029f,.567f,.017f,.055f,Iron,Metal);
                Spar(lockBar-Z*.086f,lockBar+Z*.086f,.031f,.031f,Brass,Metal);
                Spar(lockBar-X*.523f,lockBar-X*.523f+Y*.047f,.028f,.022f,Brass,Metal);
            }
            Box(-X*(Tender.Gate-.01f),.022f,.069f,Tender.Gap*2-.009f,Teak);
        }

        void Propeller()
        {
            Spar(-Z*.062f,Z*.053f,.041f,.057f,Brass,Metal);
            for (int i = 0; i < 3; i++)
            {
                float a = Tau*i/3;
                V u = X*Cos(a)+Y*Sin(a), v = X*Sin(a)-Y*Cos(a);
                Slab(u*.089f,u*.118f,v*.064f+Z*.036f,Z*.013f,Gold,Metal);
            }
        }

        void HelmStock()
        {
            Spar(-Y*.221f,Y*.774f,.031f,.031f,Iron,Metal);
            Box(-Y*.047f-Z*.044f,.041f,.318f,.125f,Teak);
            foreach (float y in new[] {-.154f,.015f,.685f,.747f})
                Spar(Y*y,Y*(y+.051f),.05f,.05f,Brass,Metal,9);
            V end = Y*Tender.GripY+Z*Tender.Tiller;
            Spar(Y*.764f,end-Z*.195f,.048f,.029f,Teak);
            Spar(end-Z*.225f,end-Z*.168f,.032f,.032f,Brass,Metal);
            Spar(end-Z*.17f,end,.031f,.028f,Ash);
            Spar(end-Z*.021f,end+Z*.013f,.031f,.031f,Brass,Metal);
            Hoop(Y*.717f,X,Z,.172f,.014f,Brass,Metal);
            foreach (int s in Sides)
                Beam(Y*.717f,Y*.717f+X*(s*.17f),.029f,Brass,Metal);
        }
    }
}
