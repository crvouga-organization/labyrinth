using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // The nose of the tile turns up at the corners. Bring the underside
        // of the roof back down to the wall plate at the actual pitch.
        void Eaves(V ridge, V heel, V end, V run, float depth, float catchment)
        {
            V n = end-heel;
            n.Y = 0;
            n = V.Normalize(n);
            float heelT = V.Dot(heel-ridge,n)/V.Dot(end-ridge,n);
            V crown = V.Lerp(ridge,end,heelT)-Y*.051f;
            V plate = heel-Y*.054f;
            float height = Max(.073f,crown.Y-plate.Y+.069f);
            Slab(plate+Y*(height*.5f),run*(depth*2+.046f),Y*height,n*.154f,0x563627);
            V edge = end-Y*.062f;
            float span = depth+.398f;
            Slab(edge,run*(span*2),Y*.189f,n*.128f,Umber);
            V lip = edge+n*.066f+Y*.051f;
            Panel(lip-run*span,lip+run*span,lip+run*span+Y*.048f,lip-run*span+Y*.048f,n,
                  0x583322,Wood,0x855438);
            int count = (int)Rules.Clamp(Ceiling(span*2/.831f),4,12);
            for (int i = 0; i <= count; i++)
            {
                float t = 2f*i/count-1;
                V at = run*(t*(span-.131f));
                V support = crown+at+Y*(.044f*t*t*t*t-.074f);
                // Tail of a sawn rafter, housed into the wall plate.
                Beam(support-n*.063f,edge+at-Y*.053f,.092f,Teak,Wood,.127f);
            }
            if (catchment > 0 && Gutter(heel,end,n,run,depth) is V mouth)
                RainShoe(mouth,n,catchment);
        }

        // Fall one in 120 toward whichever end can shed the water lower.
        // A shoe at that corner discharges onto the existing ground. All
        // fixings and pipework stay against the corner post.
        internal V? Gutter(V heel, V end, V n, V run, float depth)
        {
            V outer = heel+n*.138f;
            float reach = depth-.213f;
            float low = HouseBed(outer-run*reach), high = HouseBed(outer+run*reach);
            if (high < low)
            {
                low = high;
                run = -run;
            }
            V bottom = outer-run*reach;
            V centre = end+n*.129f-Y*.038f;
            float span = depth+.37f;
            V pull = (run+Y/120)*span;
            V a = centre-pull, b = centre+pull;
            V bed = centre-(run+Y/120)*reach-Y*.083f;
            if (bed.Y < low+.912f) return null;
            const int zinc = 0x5b6056, tin = 0x908671;
            V last = -n*.082f;
            for (int i = 1; i <= 5; i++)
            {
                float angle = i*PI/5;
                V next = (-n*Cos(angle)-Y*Sin(angle))*.082f;
                Panel(a+last,b+last,b+next,a+next,last+next,zinc,Metal,tin);
                Panel(a+last,b+last,b+next,a+next,-last-next,0x443c2d,Metal);
                Tri(a,a+last,a+next,-run,zinc,Metal);
                Tri(b,b+last,b+next,run,zinc,Metal);
                last = next;
            }
            // The straps wrap the trough at three points along the fascia.
            for (int i = -1; i <= 1; ++i)
            {
                V knee = centre+pull*(i*.823f)-Y*.086f;
                Slab(knee-n*.038f,run*.042f,Y*.019f,n*.224f,Iron,Metal);
                Slab(knee+n*.073f+Y*.049f,run*.042f,Y*.116f,n*.022f,Iron,Metal);
            }
            V throat = bed-Y*.108f;
            // Let the round upright into a chase in the corner post.
            // Leave 4 mm proud of the wall line and 7 mm at the straps.
            // Discharge onto the same patch of measured ground.
            const float setback = .169f;
            V pipe = bottom-n*setback;
            V elbow = new V(pipe.X,throat.Y-.231f,pipe.Z);
            V toe = new V(pipe.X,low+.258f,pipe.Z);
            V mouth = toe+n*setback-Y*.116f;
            Spar(bed+Y*.042f,throat,.083f,.057f,zinc,Metal,7,false);
            Spar(throat+Y*.038f,elbow-Y*.026f,.058f,.036f,zinc,Metal,7);
            Spar(elbow+Y*.025f,toe,.035f,.035f,zinc,Metal,7,false);
            Spar(toe+Y*.025f,mouth,.037f,.051f,zinc,Metal,7);
            Spar(mouth,mouth+n*.005f-Y*.007f,.042f,.041f,0x272727,Matte,7);
            for (int i = 0; i < 2; ++i)
            {
                V band = V.Lerp(toe,elbow,.146f+.729f*i);
                Spar(band-Y*.024f,band+Y*.024f,.038f,.038f,0x765237,Metal,7,false);
                Slab(band-n*.056f,run*.045f,Y*.038f,n*.084f,Iron,Metal);
            }
            return mouth;
        }
    }
}
