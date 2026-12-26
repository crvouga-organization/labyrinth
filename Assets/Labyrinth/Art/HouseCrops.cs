using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // A narrow ridge lantern carries damp air out of the grain loft.
        // Stand the end posts clear of the hip cuts. Bed both side plates
        // on the actual pitch, through the thicker coat of reed if present.
        internal void GrainVent(V a, V b, V across, float pitch, Frontage face, int roof)
        {
            float width = Min(face.Stores ? 1.256f : .844f,(b-a).Length()*.31f);
            if (width < .49f) return;
            V run = V.Normalize(b-a);
            V centre = (a+b)*.5f+Y*(face.Cover == RoofCover.Thatch ? StrawDepth : .049f);
            const float half = .392f;
            V along = run*width, through = across*half;
            V ridge = centre+Y*.973f;
            V top = centre+Y*.647f;
            float bed = pitch*half+.088f;
            int frame = Mix(face.Frame,0x7b3929,.55f);
            int slat = Mix(0xd79c49,face.Paint,.27f+face.Wear*.28f);
            Slab(V.Lerp(centre-Y*bed,top,.5f),along*2,Y*(bed+.647f),through*2,Pitch);
            foreach (int s in Sides)
            {
                V wall = centre+through*s;
                V strip = across*s-Y*pitch;
                Slab(wall+Y*(.108f-pitch*half),run*(width*2+.242f),Y*.069f,strip*.278f,Teak);
                V end = top+along*s;
                Tri(end-through,end+through,ridge+along*s,run*s,slat,Wood,face.Frame);
                foreach (int r in Sides)
                {
                    V foot = wall+along*r-Y*bed;
                    Slab(foot+Y*((bed+.673f)*.5f),run*.111f,Y*(bed+.673f),across*.125f,frame);
                }
                Laths(wall,across*s,along);
                Laths(centre+along*s,run*s,through);
                V drop = through*s*1.47f-Y*(.326f*1.47f);
                V rake = ridge+run*(s*(width+.201f));
                V span = run*(width+.191f);
                Slab(ridge+drop*.5f,span*2,Y*.091f,drop,frame);
                Panel(ridge-span+Y*.047f,ridge+span+Y*.047f,ridge+span+drop+Y*.061f,
                      ridge-span+drop+Y*.061f,Y,roof,Wood,Tint(roof,1.36f));
                Beam(rake-through*1.47f-Y*.479f,rake,.096f,frame);
                Beam(rake+through*1.47f-Y*.479f,rake,.096f,frame);
            }
            Beam(ridge-run*(width+.281f)+Y*.057f,ridge+run*(width+.281f)+Y*.057f,.106f,Teak);

            void Laths(V at, V n, V side)
            {
                bool wet = face.Weather(n);
                V fall = n*.128f-Y*(wet ? .13f : .077f);
                for (int i = 0; i < 3; i++)
                {
                    V p = at+Y*(.29f+.143f*i);
                    V lip = p+fall;
                    Panel(p-side,p+side,lip+side,lip-side,n,frame,Wood,slat);
                    Panel(p-side,lip-side,lip+side,p+side,-n,frame,Wood,Teak);
                    Panel(lip-side-Y*.035f,lip+side-Y*.035f,lip+side,lip-side,n,Teak,Wood,slat);
                }
                Batten(at+Y*.622f+n*.026f,side*2,Y*.091f,n*.143f,frame);
            }
        }
    }
}
