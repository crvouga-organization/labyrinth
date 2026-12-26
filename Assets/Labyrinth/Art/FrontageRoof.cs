using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        const float RoofVerge = .376f;

        void Roof(V heel, float rise, V across, V run, float w, float d, Trade trade,
                  Frontage face, int roof, ulong key, Interior room)
        {
            // Keep an open end over the loading bay. A broad shop or
            // net shed can put its long eave over the shade instead.
            bool crosswise = face.Crosswise(w,d);
            if (crosswise) { (across,run) = (-run,across); (w,d) = (d,w); }
            bool loading = trade == Trade.Mill || trade == Trade.Grain;
            float full = d+RoofVerge;
            float Length(int s)
            {
                if (loading && s > 0) return full;
                if (trade != Trade.Garden && !(face.Weather(run*s) && face.Exposure > .19f)) return full;
                return Max(.31f*d,full-Min(.76f*d,rise*(1.17f+.31f*face.Exposure)));
            }
            float back = Length(-1), front = Length(1);
            V summit = heel+Y*rise;
            foreach (int s in Sides)
            {
                V n = run*s;
                float length = s < 0 ? back : front;
                V peak = summit+n*length;
                V left = RoofEdge(summit,heel-across*w)+n*full;
                V right = RoofEdge(summit,heel+across*w)+n*full;
                if (length < full)
                {
                    // At the wall plate the hip cuts a shallow trapezoid.
                    // Fill right out to both rake cuts under the soffit.
                    V foot = heel+n*d;
                    float lift = (left.Y-foot.Y+.153f*rise)/1.153f;
                    V west = foot-across*w, east = foot+across*w;
                    V a = west+Y*lift, b = east+Y*lift;
                    float cut = RoofVerge/(full-length);
                    V high = V.Lerp(left,peak,cut), low = V.Lerp(right,peak,cut);
                    Panel(west,east,b,a,n,face.Frame,Wood);
                    if (high.Y > a.Y) Panel(a,b,low,high,n,face.Frame,Wood);
                    Batten(foot+Y*(lift*.5f)+n*.057f,across*(2*w),Y*(lift+.056f),n*.079f,face.Frame);
                    Tri(left-Y*.073f,right-Y*.073f,peak-Y*.073f,-n,Umber,Wood);
                    Covering(peak,peak,left,right,n,face.Cover,roof,Rules.Stream(key,(ulong)(s+51)));
                    Beam(left-Y*.056f,right-Y*.056f,.166f,face.Frame);
                    Beam(peak-Y*.031f,left-Y*.031f,.163f,face.Frame);
                    Beam(peak-Y*.031f,right-Y*.031f,.163f,face.Frame);
                    if (face.Cover != RoofCover.Thatch)
                    {
                        RollCap(peak,left,roof,face);
                        RollCap(peak,right,roof,face);
                    }
                }
                else
                {
                    Loft(heel+n*d,n,w,rise,face,loading && s > 0);
                    Barge(peak,left,n,face,roof);
                    Barge(peak,right,n,face,roof);
                }
                bool collect = trade != Trade.Fish && face.Cover != RoofCover.Thatch && !(crosswise && s < 0 && trade == Trade.Market);
                RoofSide(summit,heel+across*(s*w),run,d,back,front,face,roof,Rules.Stream(key,(ulong)(s+15)),collect);
            }
            V end = summit-run*back, start = summit+run*front;
            Beam(end,start,.152f,face.Frame);
            V eaves = RoofEdge(summit,heel+across*w);
            float slope = (summit.Y-eaves.Y)/V.Dot(across,eaves-summit);
            if (face.Cover == RoofCover.Thatch) StrawRidge(end,start,across,slope,roof);
            else RollCap(end-run*.048f,start+run*.048f,roof,face);
            if (trade == Trade.Grain && room.Furnished && face.Job == MarketRole.Farmer)
                GrainVent(end,start,across,slope,face,roof);
            if (trade != Trade.Grain)
            {
                // Penetrate the long slope clear of both hip cuts. Flash
                // the base to that slope and darken only the hot courses.
                // A public kitchen takes its pots straight up from the
                // centre of the hearth hood, clear of the walk behind the bar.
                var stove = room.Hearth.Length > 0 ? room.Hearth : room.Service.Forge;
                bool fixedFlue = stove.Length > 0;
                V outlet = fixedFlue ? At(stove.Center,summit.Y) : default;
                float hand = V.Dot(across,fixedFlue ? outlet-summit : face.Wind) > 0 ? 1 : -1;
                V side = across*hand;
                V edge = RoofEdge(summit,heel+side*w);
                float pitch = (summit.Y-edge.Y)/V.Dot(side,edge-summit);
                float offset = fixedFlue ? V.Dot(side,outlet-summit) : Min(w*.51f,1.38f);
                V flue = fixedFlue ? outlet : summit+side*offset+run*((front-back)*.5f-.17f*d);
                if (face.Cover == RoofCover.Thatch) flue += Y*StrawDepth;
                Chimney(flue,side,run,offset*pitch,pitch,trade == Trade.Inn,heel.Y,face);
            }
        }

        // Keep the pan rolls parallel to the fall, cutting each one to
        // length where a hip interrupts it. One continuous bed joint per
        // course replaces the black vertical faces between all the tiles.
        void TilePlane(V a, V b, V l, V r, V down, int tile, ulong key)
        {
            V along = V.Normalize(r-l);
            V delta = (l+r-a-b)*.5f;
            float width = V.Dot(r-l,along);
            int rows = (int)Rules.Clamp(Ceiling(delta.Length()/.418f),3,16);
            int pans = (int)Rules.Clamp(Ceiling(width/.357f),6,24);
            // Round off the course with a small bevel to catch light
            // even on the weathered leading edge of a shallow roof.
            V lip = Y*.011f-down*.012f;
            V nose = down*.073f;
            l += nose;
            r += nose;
            for (int i = 0; i < rows; ++i)
            {
                float start = (float)i/rows, finish = (i+1f)/rows;
                V left = V.Lerp(a,l,start), right = V.Lerp(b,r,start);
                V toe = V.Lerp(a,l,finish), far = V.Lerp(b,r,finish);
                V drop = i+1 == rows ? Y*.028f-down*.009f : lip;
                int count = (int)Max(1,Round((far-toe).Length()*pans/(width*2)));
                if (i == 0 && a == b) Tri(toe+drop,far+drop,a,Y,tile,Fired);
                else for (int j = 0; j < count; ++j)
                {
                    float x = j/(float)count, y = (j+1f)/count;
                    int clay = Tint(tile,.934f+.131f*Rules.Unit(key,(ulong)(32*i+j)));
                    Panel(V.Lerp(left,right,x),V.Lerp(left,right,y),
                          V.Lerp(toe,far,y)+drop,V.Lerp(toe,far,x)+drop,Y,Tint(clay,.87f),Matte,clay);
                }
                Panel(toe,far,far+drop,toe+drop,down,Tint(tile,.93f),Fired);
            }

            // Raise the long seam instead of drawing a stripe on a flat
            // tile. The open mouth of each roll projects over the fascia.
            float x0 = V.Dot(a-l,along), x1 = V.Dot(b-l,along);
            V run = l-a+along*x0;
            V slope = V.Normalize(run);
            V up = Y-V.Dot(slope,Y)*slope;
            up = V.Normalize(up);
            V side = along*.082f;
            bool reverse = V.Dot(V.Cross(side,slope),up) < 0;
            for (int j = 1; j < pans; j++)
            {
                float x = width*j/pans;
                float t = x < x0 ? 1-x/x0 : x > x1 ? (x-x1)/(width-x1) : 0;
                if (t > .965f) continue;
                V toe = l+along*x-Y*.004f, top = toe-run*(1-t);
                int clay = Tint(tile,.954f+.126f*Rules.Unit(key,(ulong)(648+j)));
                V roll = Y*.053f;
                // The sides disappear into the bed. Share the crown
                // normal to round off the narrow clay rim in grazing sun.
                int first = vertices.Count;
                for (int k = -1; k <= 1; k++)
                {
                    V offset = k == 0 ? roll : side*k;
                    V normal = V.Normalize(up+along*(k*.813f));
                    Add(top+offset,normal,Tint(clay,.88f),Fired);
                    Add(toe+offset,normal,clay,Fired);
                }
                for (int k = 0; k < 2; k++)
                {
                    int i = first+k*2;
                    if (reverse) { Face(i,i+1,i+2); Face(i+2,i+1,i+3); }
                    else { Face(i,i+2,i+1); Face(i+2,i+3,i+1); }
                }
                Tri(toe-side,toe+side,toe+roll,down,Tint(clay,.52f),Fired);
            }
        }

        void RollCap(V a, V b, int roof, in Frontage face)
        {
            // Slate has no ridge piece of its own and borrows one from the kiln.
            int clad = face.Cover == RoofCover.Shake ? Wood : Fired;
            if (face.Cover == RoofCover.Slate) roof = Mix(roof,0x7d5646,.45f);
            V along = V.Normalize(b-a), u = V.Normalize(V.Cross(Y,along)), up = V.Cross(along,u);
            V Bend(int i) => u*Cos(PI*i/4)+up*Sin(PI*i/4);
            int count = (int)Ceiling((b-a).Length()/.56f);
            for (int j = 0; j < count; j++)
            {
                V left = V.Lerp(a,b,(float)j/count);
                V right = V.Lerp(a,b,(j+1f)/count)+along*.011f;
                int tile = Tint(roof,1.067f+.037f*((j*3)%4));
                for (int k = 0; k < 4; ++k)
                {
                    V l = Bend(k), r = Bend(k+1);
                    Panel(left+l*.145f,right+l*.15f,right+r*.15f,left+r*.145f,l+r,
                          Tint(tile,.91f),clad,tile);
                    if (j == 0) Tri(left,left+l*.145f,left+r*.145f,-along,Tint(roof,.69f),clad);
                    if (j == count-1) Tri(right,right+l*.15f,right+r*.15f,along,Tint(roof,.69f),clad);
                }
            }
        }

        void Barge(V peak, V toe, V n, Frontage face, int roof)
        {
            V run = toe-peak;
            V up = V.Normalize(Y-V.Normalize(run)*V.Dot(V.Normalize(run),Y));
            V middle = (peak+toe)*.5f;
            Slab(middle-up*.079f,run*1.017f,up*.197f,n*.152f,face.Frame);
            Batten(middle+n*.078f-up*.046f,run*1.019f,up*.119f,n*.039f,face.Paint);
            Batten(middle+n*.031f+up*.037f,run*1.022f,up*.068f,n*.187f,Tint(roof,1.14f),-1,face.Cover == RoofCover.Clay || face.Cover == RoofCover.Slate ? Matte : Wood);
            Slab(toe-up*.074f+n*.024f,run*.047f,up*.212f,n*.198f,face.Frame);
        }

        void Loft(V p, V n, float half, float rise, Frontage face, bool loading)
        {
            V u = V.Cross(Y,n);
            V ridge = p+Y*rise;
            V a = p-u*half, b = p+u*half;
            // Close the seam above the plate, under the actual overhang.
            float lift = (RoofEdge(ridge,a).Y-p.Y+.153f*rise)/1.153f;
            a += Y*lift;
            b += Y*lift;
            int wood = Tint(face.Boards,1.14f);
            Tri(a,b,ridge,n,wood,Wood,Tint(wood,.69f));
            Panel(p-u*half,p+u*half,b,a,n,face.Frame,Wood);
            int count = (int)Rules.Clamp(Ceiling((rise-lift)/.202f),2,14);
            for (int i = 0; i < count-1; i++)
            {
                float t = i/(float)count, end = (i+1f)/count;
                Lap(V.Lerp(a,ridge,t),V.Lerp(b,ridge,t),V.Lerp(b,ridge,end),
                    V.Lerp(a,ridge,end),n,Tint(wood,.96f+.077f*(i%2)-.19f*t));
            }
            Batten(p+Y*(lift*.5f)+n*.053f,u*(2*half),Y*(lift+.056f),n*.071f,face.Frame);
            bool hoist = loading && (face.Job == MarketRole.Miller || face.Job == MarketRole.Farmer && face.Stores);
            float jamb = hoist ? Min(.923f,half*.309f) : Min(.62f,half*.255f);
            foreach (int s in Sides)
            {
                V heel = p+u*(s*jamb)+n*.041f;
                V shoulder = V.Lerp(ridge,s < 0 ? a : b,jamb/half)+n*.041f;
                Beam(heel,shoulder,.114f,face.Frame);
                if (shoulder.Y-heel.Y > .484f)
                {
                    V knee = p+u*(s*(half+jamb)*.51f)+n*.041f;
                    Beam(knee,V.Lerp(heel,shoulder,.73f),.108f,face.Frame);
                }
            }
            if (hoist && rise >= 1.21f && half > 1.68f)
            {
                LoadingBay(p,n,half,rise,face);
                return;
            }
            if (face.Shell == Trade.Market)
            {
                Beam(p+n*.034f,ridge+n*.034f,.114f,face.Frame);
                return;
            }
            if (rise < .86f) return;
            float height = Min(loading ? .861f : .655f,(rise-lift)*.43f);
            float width = Min(loading ? 1.058f : .89f,height*1.67f);
            V light = p+n*.071f+Y*(lift+.54f*height+.036f);
            Batten(light,u*width,Y*height,n*.091f,0x36271e);
            foreach (int s in Sides)
                Batten(light+u*(s*width*.5f),Y*(height+.066f),u*.069f,n*.15f,face.Frame);
            int slats = (int)Ceiling(height/.144f);
            for (int j = 0; j < slats; ++j)
            {
                V at = light+Y*(height*((j+.5f)/slats-.5f));
                Batten(at+n*.064f,u*(width-.034f),Y*.048f,n*.136f-Y*.072f,
                       Mix(Teak,face.Paint,.29f));
            }
        }

        void Chimney(V cap, V u, V n, float fall, float pitch, bool kitchen, float ceiling, in Frontage face)
        {
            int fired = face.Stone ? face.Quarry : kitchen ? 0x8d5a45 : 0x84695a;
            V board = u*(kitchen ? .843f : .54f);
            V root = cap-Y*fall;
            float top = cap.Y+.434f;
            Slab(cap+Y*((top+ceiling)*.5f-cap.Y),board,Y*(top-ceiling),n*.497f,fired,Matte);
            // Seat flashing over the high cuts, tight to the brickwork.
            float width = board.Length()+.273f;
            Slab(root+Y*.057f,(u-Y*pitch)*width,Y*.143f,n*.696f,0x56564c,Metal);
            Slab(root+Y*.157f,(u-Y*pitch)*(width-.123f),Y*.121f,n*.59f,0x6e675a,Metal);
            int rows = (int)Rules.Clamp(Ceiling((fall+.431f)/.135f),4,12);
            float h = (top-root.Y)/rows;
            for (int i = 0; i < rows; i++)
            {
                int clay = Mix(fired,0x443426,.54f*Pow((i+1f)/rows,3));
                V mid = root+Y*((i+.5f)*h);
                float span = board.Length();
                foreach (int s in Sides)
                {
                    V baseCourse = mid-Y*(h*.467f);
                    V brick = baseCourse+n*(s*.254f)-board*.5f;
                    V end = brick+board;
                    V course = Y*(h*.932f);
                    Panel(brick,end,end+course,brick+course,n*s,Tint(clay,.88f),Matte,clay);
                    brick = baseCourse+u*(s*(span*.5f+.004f))-n*.252f;
                    end = brick+n*.504f;
                    Panel(brick,end,end+course,brick+course,u*s,Tint(clay,.85f),Matte,clay);
                }
            }
            Slab(cap+Y*.394f,board+u*.097f,Y*.09f,n*.562f,0x786251,Matte);
            Slab(cap+Y*.481f,board+u*.173f,Y*.118f,n*.64f,0xb09673,Matte);
            foreach (int s in Sides)
            {
                if (!kitchen && s < 0) continue;
                V rootPot = cap+Y*.523f+u*(kitchen ? s*.194f : 0);
                Turn(rootPot,Matte,8,(0,.18f,Pitch),(.226f,.132f,0x8a4d36),(.241f,.157f,0x67382a),
                     (.297f,.154f,0xb77453),(.306f,.122f,0x503326),(.309f,.101f,0x241b1a));
            }
        }
    }
}
