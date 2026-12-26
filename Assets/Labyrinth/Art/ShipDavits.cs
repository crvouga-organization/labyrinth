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
            GroundTackle(deck);
            foreach (int end in Sides)
            {
                V step = deck+new V(Tender.Foot,0,Tender.Station+Tender.Eye(end));
                V head = deck+At(Tender.Block(end),Tender.Strand);
                V drum = deck+TenderRig.Drum+Z*(Tender.Station+Tender.Eye(end));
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
                if (end < 0) Coil(step-Z*.521f+X*.328f+Y*.012f,.185f);
            }
            V brake = deck+At(Tender.Brake,Tender.BrakePivot);
            Box(brake-X*.071f,.204f,.113f,.473f,Iron,Metal);
            Spar(brake-Z*.284f,brake+Z*.284f,.059f,.059f,Brass,Metal,9);
            Beam(brake-Z*.197f,brake-Z*.197f-Y*.166f-X*.09f,.046f,Brass,Metal);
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
                case TenderPart.Shutter: Washboard(false); break;
                case TenderPart.Upper: Washboard(true); break;
                case TenderPart.Brow: LandingBrow(); break;
                case TenderPart.PortOar:
                case TenderPart.StarboardOar: AshOar(); break;
                case TenderPart.Brake:
                    var grip = Y*Tender.HandleRise;
                    Spar(grip-Z*Tender.HandleHalf,grip+Z*Tender.HandleHalf,.029f,.029f,Teak,Wood,10);
                    foreach (int s in Sides)
                    {
                        V cheek = Z*(.109f*s);
                        Beam(cheek,cheek+grip,.043f,Iron,Metal,.059f);
                        Spar(cheek-Z*.021f,cheek+Z*.021f,.064f,.064f,Brass,Metal);
                        V end = grip+Z*(s*Tender.HandleHalf);
                        Spar(end-Z*.015f,end+Z*.015f,.034f,.034f,Brass,Metal);
                        Spar(cheek+grip-Z*.021f,cheek+grip+Z*.021f,.045f,.045f,Brass,Metal);
                    }
                    break;
                case TenderPart.Drums:
                    foreach (int end in Sides) FallDrum(Z*(Tender.Eye(end)));
                    break;
                case TenderPart.Falls:
                    foreach (int end in Sides)
                    foreach (float x in new[] {-.154f,-.014f,.014f,.154f})
                    {
                        V foot = new V(x,0,Tender.Eye(end)+.027f);
                        Spar(foot,foot+Y,.014f,.014f,Hemp,Rope,6,false);
                    }
                    break;
                case TenderPart.Yokes:
                    foreach (int end in Sides) Bridle(Z*(Tender.Eye(end)));
                    break;
                case TenderPart.Port:
                case TenderPart.Starboard:
                    foreach (int end in Sides) Jaw(Z*(Tender.Eye(end)),part == TenderPart.Port ? -1 : 1);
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

        void Washboard(bool upper)
        {
            const float width = Tender.Gate*.5f;
            for (int i = 0; i < 2; i++)
                Box(-X*(width*.5f*(i+.5f)),width*.5f-.002f,Tender.GateThickness,Tender.Gap*2-.014f,
                    i == 1 && upper ? Blue : 0x344241);
            foreach (int s in Sides)
            {
                V lockBar = Z*(s*.64f);
                Box(lockBar-X*.11f+Y*.022f,.211f,.012f,.047f,Iron,Metal);
                Spar(lockBar-Z*.072f,lockBar+Z*.072f,.022f,.022f,Brass,Metal);
                Spar(lockBar-X*.165f,lockBar-X*.165f+Y*.035f,.019f,.015f,Brass,Metal);
            }
            Box(-X*(width-.01f),.022f,.044f,Tender.Gap*2-.009f,upper ? Ash : Teak);
            if (upper) Box(-X*(width-.039f)+Y*.019f,.025f,.007f,Tender.Gap*2-.009f,Gold);
        }

        // Carved spoon, tapered loom, leather button and rounded grip.
        // Its pivot is the throat of the rowlock, local +Z toward the blade.
        void AshOar()
        {
            const float hand = -Tender.Inboard-Tender.GripEnd, neck = Tender.Outboard-Tender.BladeLength;
            Spar(Z*hand,Z*(hand+.178f),.023f,.022f,Ash,Wood,10);
            Spar(Z*(hand+.178f),-Z*.107f,.024f,.041f,0xc89e66,Wood,9);
            Spar(-Z*.117f,Z*.099f,Tender.SleeveRadius,Tender.SleeveRadius,Pitch,Cloth,10);
            Spar(-Z*.077f,-Z*.049f,.061f,.061f,Copper,Metal,11);
            Spar(Z*.089f,Z*neck,.04f,.023f,0xb58c56,Wood,9);
            Spar(Z*(neck-.212f),Z*(neck-.158f),.029f,.028f,Blue,Wood,9);
            Spar(Z*(neck-.154f),Z*(neck-.128f),.028f,.028f,Ash,Wood,9);
            float[] spans = { .028f,.061f,.086f,.093f,Tender.SpoonWidth*.5f,.074f };
            for (int i = 1; i < spans.Length; ++i)
            {
                float a = (i-1)/5f, b = i/5f;
                V p = Z*(neck+a*Tender.BladeLength) + X*(.026f*a*a);
                V q = Z*(neck+b*Tender.BladeLength) + X*(.026f*b*b);
                int paint = i == 5 ? Blue : i == 4 ? 0xd5ad64 : Oak;
                foreach (int s in Sides)
                {
                    V edge = Y*s;
                    V x = p+edge*spans[i-1], y = q+edge*spans[i];
                    Panel(p+X*.021f,x+X*.006f,y+X*.006f,q+X*.018f,X,paint,Wood);
                    Panel(p-X*.016f,x-X*.006f,y-X*.006f,q-X*.013f,-X,paint,Wood);
                    Panel(x-X*.006f,x+X*.006f,y+X*.006f,y-X*.006f,edge,Pitch,Wood);
                    if (i == 5) Panel(q-X*.013f,q+X*.018f,y+X*.006f,y-X*.006f,Z,Copper,Metal);
                }
            }
        }
    }
}
