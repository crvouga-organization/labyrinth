using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // The ends of the floor joists reach 204 mm beyond the old wall.
        // Carry the light upper frame on them, with its windows set in
        // the same bays as the occupied gallery. The rear has no lights.
        const float GalleryFace = .112f;

        internal void GuestEaves(Interior room, V front, V n, float half, float depth,
                                 float shift, float eave, Frontage face)
        {
            if (!room.Loft.Built) return;
            V u = V.Cross(Y,n);
            V centre = front-n*depth;
            Wall(front,n,half,shift,true,true);
            Wall(centre-n*depth,-n,half,0,false,false);
            foreach (int s in Sides) Wall(centre+u*(s*half),u*s,depth,0,true,false);

            void Wall(V foot, V outward, float width, float split, bool lights, bool street)
            {
                V along = V.Cross(Y,outward);
                float end = width-.391f;
                const float bottom = 2.438f;
                float rail = room.UpperLight-.732f;
                float height = eave-bottom;
                int frame = Mix(face.Frame,Pitch,.287f);
                bool wet = face.Weather(outward);
                int lime = Mix(face.Lime,0xffe4be,.52f);
                int shade = Mix(lime,face.Quarry,wet ? .63f : .31f);
                int trim = Mix(0x943f29,face.Paint,.31f+face.Wear*.27f);
                V plane = foot+outward*(GalleryFace-.048f);
                V p = foot+outward*GalleryFace;
                V FaceAt(float x, float y) => p+along*x+Y*y;
                void Strut(V a, V b, float breadth, int timber)
                {
                    V d = b-a;
                    Batten((a+b)*.5f,d,V.Normalize(V.Cross(d,outward))*breadth,
                           outward*.097f,timber);
                }

                // Lime faces recede into the frame. Sloping courses on
                // the weather side throw rain over the ends of the ties.
                V lower = plane+Y*bottom;
                V edge = along*end;
                Panel(lower-edge,lower+edge,lower+edge+Y*height,lower-edge+Y*height,outward,
                      shade,Matte,lime);
                if (wet)
                    Boarding(lower-Y*.012f,outward,end*2,rail-bottom,.188f,Mix(face.Paint,Oak,.64f));
                Batten(FaceAt(0,rail),along*(2*end),Y*.122f,outward*.118f,frame);
                Batten(FaceAt(0,eave-.095f),along*(2*end),Y*.135f,outward*.156f,frame);
                if (!street) Strut(FaceAt(0,bottom),FaceAt(0,eave-.063f),.162f,frame);
                foreach (int s in Sides)
                {
                    V corner = FaceAt(end*s,bottom);
                    Slab(corner+Y*(height*.5f)-outward*.037f,along*.157f,Y*height,outward*.194f,frame);
                    float inner = street ? split+s*Interior.HalfOpening : 0;
                    float at = (s*width+inner)*.5f;
                    if (street)
                        Strut(FaceAt(inner,bottom),FaceAt(inner,eave-.04f),.143f,frame);
                    if (!lights)
                    {
                        V a = FaceAt(at,rail), b = FaceAt(at,eave-.099f);
                        Strut(a,b,.127f,trim);
                        Strut(a,FaceAt(s*end,eave-.113f),.151f,frame);
                        Strut(a,FaceAt(0,eave-.113f),.151f,frame);
                        continue;
                    }

                    // The glazed opening is held by a close pair of
                    // posts. A V under the sill carries their load down
                    // to the nearest tenon on the projecting plate.
                    V head = FaceAt(at,room.UpperLight+.628f);
                    V sill = FaceAt(at,rail);
                    foreach (int hand in Sides)
                    {
                        float jamb = at+hand*.533f;
                        Strut(FaceAt(jamb,rail),FaceAt(jamb,eave-.088f),.105f,frame);
                        float from = hand == s ? s*end : inner;
                        Strut(FaceAt(from,rail),FaceAt(jamb,eave-.104f),.144f,frame);
                        if (!wet) Strut(FaceAt(at,bottom),FaceAt(jamb,rail),.091f,trim);
                    }
                    Batten(head,along*1.183f,Y*.116f,outward*.151f,frame);
                    Batten(sill+Y*.052f,along*1.04f,Y*.075f,outward*.151f,trim);
                    V brow = head+Y*.087f+outward*.078f;
                    Slab(brow,along*1.29f,Y*.052f,outward*(wet ? .411f : .275f)-Y*.073f,trim);
                }
            }
        }

        // On a high inn the principal rafters sit on the door posts.
        // Project over the lamp and keep the bearing ends on either side
        // of the service board. A short or steep approach keeps the
        // ordinary pentice instead.
        internal void InnPorch(V head, V n, float half, float drop, Frontage face, int roof, bool pendant)
        {
            V u = V.Cross(Y,n);
            V ridge = head+Y*.749f;
            V tie = head+n*.934f-Y*.166f;
            V peak = ridge+n*.934f;
            int wood = face.Frame;
            int trim = Mix(0x943e26,face.Paint,.34f);
            int cladding = face.Cover switch
            {
                RoofCover.Slate => Slate,
                RoofCover.Shake => Shake,
                RoofCover.Thatch => Reed,
                _ => Fired
            };
            Beam(tie-u*half,tie+u*half,.148f,wood);
            Housed(peak,tie,.117f,trim);
            foreach (int side in Sides)
            {
                V end = u*side;
                V post = head+end*.705f;
                V nose = tie+end*.705f;
                V start = post-Y*drop;
                Beam(post,nose,.117f,wood);
                Beam(start,post+Y*.057f,.157f,wood);
                Housed(start,V.Lerp(post,nose,.88f),.119f,wood);
                V wing = tie+end*half;
                V rake = wing-peak;
                V crown = ridge+n*1.037f;
                V back = ridge-n*.034f;
                Slab(V.Lerp(crown,back,.5f)+rake*.5f,rake,Y*.083f,crown-back,wood);
                for (int row = 0; row < 4; row++)
                {
                    V top = rake*(row*.25f)+Y*.041f;
                    V edge = top+rake*.25f+Y*.027f;
                    Panel(back+top,crown+top,crown+edge,back+edge,Y,roof,cladding,Tint(roof,1.27f));
                    Panel(crown+edge,back+edge,back+edge-Y*.029f,crown+edge-Y*.029f,
                          end,Tint(roof,.71f),cladding);
                }
                Beam(peak+n*.096f,wing+n*.096f,.134f,trim);
                Housed(tie,V.Lerp(peak,wing,.537f),.091f,wood);
                V stud = wing-end*.165f;
                Slab(stud, u*.084f,Y*.187f,n*.18f,Brass,Metal);
            }
            Beam(ridge-n*.048f+Y*.066f,ridge+n*1.09f+Y*.066f,.106f,trim);
            if (!pendant) return;
            Spar(tie-Y*.063f,tie-Y*.148f,.026f,.021f,Iron,Metal,6,false);
            Lantern(tie-Y*.567f,.734f);
        }
    }
}
