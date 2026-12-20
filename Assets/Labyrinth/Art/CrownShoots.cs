using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        readonly List<Sprig> crownLeaves = new List<Sprig>();

        // Pin the midrib to a woody branch. Give each spray a slight
        // twist and bend its normals out of the surrounding leaf volume.
        // Only the far edge bends in the live gust. Both triangles share it.
        readonly struct Sprig
        {
            readonly V root, tip, edge, growth;
            readonly float flex;
            readonly int inside, rim;
            readonly byte mask;

            public Sprig(V root, V tip, V edge, V growth, float flex, int inside, int rim, byte mask)
            {
                this.root = root; this.tip = tip; this.edge = edge; this.growth = growth;
                this.flex = flex; this.inside = inside; this.rim = rim; this.mask = mask;
            }

            public void Open(Workshop bed)
            {
                V stem = V.Normalize(tip-root);
                V side = V.Normalize(edge), face = V.Cross(side,stem);
                if (V.Dot(face,growth) < 0) { face = -face; side = -side; }
                float width = edge.Length();
                V heel = side*(width*BaseWidth(mask));
                V crest = (side+face*Curl)*width;
                V outward = face*.57f+growth;
                V low = outward*.7f, high = outward+stem*.49f;
                int a = bed.Add(root-heel,V.Normalize(low-side*.34f),inside,Leaf);
                bed.Add(root+heel,V.Normalize(low+side*.34f),inside,Leaf);
                bed.Add(tip+crest,V.Normalize(high+side*.68f),rim,Leaf);
                bed.Add(tip-crest,V.Normalize(high-side*.68f),Tint(rim,.93f),Leaf);
                bed.Face(a,a+1,a+2); bed.Face(a,a+2,a+3);
                bed.WeightCards(a,mask,flex);
            }
        }

        const float Curl = .145f;
        static float BaseWidth(byte mask) => mask == 13 ? .61f : .5f;

        static float Furthest(V center, V edge) =>
            center.X*center.X+center.Z*center.Z+edge.X*edge.X+edge.Z*edge.Z+
            2*Abs(center.X*edge.X+center.Z*edge.Z);

        // Shorten a whole growing shoot about its attachment. Testing
        // the four actual corners leaves the twist intact on the boundary.
        static float ShootSpace(in Habit g, V pin, V stem, V edge, V rise, byte mask)
        {
            V start = pin-g.Stem.Foot, end = start+rise;
            V heel = edge*BaseWidth(mask), crest = edge+V.Cross(edge,stem)*Curl;
            float top = Max(Abs(heel.Y),rise.Y+Abs(crest.Y));
            float fit = top > 0 ? Min(1,(g.Top-pin.Y)/top) : 1;
            float far = Max(Furthest(start,heel),Furthest(end,crest));
            if (far <= g.Radius*g.Radius) return fit;
            float distance = Sqrt(start.X*start.X+start.Z*start.Z);
            if (distance >= g.Radius) return 0;
            return Min(fit,(g.Radius-distance)/(Sqrt(far)-distance));
        }

        // The last turn around the midrib changes the pitch of the
        // individual planes inside one crown. All dimensions are metres.
        void Sprout(in Habit g, V from, V tip, V lateral, float width, float roll,
                    float light, float response, byte mask = 1, bool spent = false)
        {
            V axis = tip-from;
            if (axis.LengthSquared() < .0004f || width < .01f) return;
            V stem = V.Normalize(axis);
            V plane = V.Cross(stem,lateral);
            if (plane.LengthSquared() < .0001f) return;
            plane = V.Normalize(plane);
            V across = V.Cross(plane,stem);
            width = Min(width,axis.Length()*.86f);
            V edge = (across*Cos(roll)+plane*Sin(roll))*width;
            float fit = ShootSpace(g,from,stem,edge,axis,mask);
            // Occupied trees invest in a shorter shoot wherever its
            // flexible end would otherwise enter a resident's flight.
            response = Min(response,axis.Length());
            while (fit >= .08f && g.Stem.Crowded(from,from+axis*fit,
                        1.02f*fit*width+WindReach(response*fit))) fit *= .72f;
            if (fit < .08f) return;
            tip = from+axis*fit;
            edge *= fit;
            V radial = tip-g.Stem.Foot;
            radial.Y = 0;
            V growth = radial/Max(g.Radius*.44f,radial.Length())+Y*(.45f+.4f*light);
            response *= fit;
            int rim = Tint(Mix(g.Leaf,0xd5cd7c,.18f*light),.84f+.42f*light);
            int low = Tint(Mix(g.Leaf,0x2a4948,.29f),.89f+.29f*light);
            if (spent)
            {
                low = Tint(g.Leaf,.62f);
                rim = Tint(g.Bark,1.23f);
            }
            crownLeaves.Add(new Sprig(from,tip,edge,growth,response,low,rim,mask));
        }

        // A tuft has one climbing shoot, lateral successors and a heavier
        // lower leaf. They meet the same twig and enclose space between them.
        void Tuft(in Habit g, V pin, V outwards, float size, float light, float twist, bool top)
        {
            V side = V.Cross(Y,outwards);
            float r = g.Radius*size, h = g.Height;
            float height = Min(g.Top-pin.Y,h*(.156f+.066f*light)*size);
            float flex = Min(.97f,.33f+.19f*r+.18f*g.Wind);
            V drift = g.Stem.Lee*(.067f*r);
            V high = pin+outwards*(r*.13f)+drift+Y*(top ? g.Top-pin.Y : height);
            Sprout(g,pin,high,side,.344f*r,top ? 0 : .56f*Sin(twist),light,flex);
            int count = top ? 5 : 3;
            for (int j = 0; j < count; ++j)
            {
                float a = top ? j*Divergence : (j-1)*1.42f;
                V ray = Turn(outwards,a+.27f*Sin(twist+j));
                float lift = (j == 1 && !top) ? -.073f*h*size : height*(.61f+.24f*Cos(twist+j));
                V tip = pin+drift+ray*(r*(.37f+.084f*Cos(a)))+Y*lift;
                float tone = light*(lift > 0 ? .89f : .57f);
                Sprout(g,pin,tip,V.Cross(Y,ray),r*.346f,.95f*Sin(twist+j*Divergence),tone,flex);
            }
        }

        void Spreading(in Habit g)
        {
            var tree = g.Stem;
            float h = g.Height, r = g.Radius;
            float broad = g.Species switch
            {
                2 or 6 or 16 or 17 => 1, 4 => .91f, 3 or 5 or 8 => .59f, 1 => .39f, _ => .22f
            };
            float lift = .89f+.12f*g.Vigour;
            V high = tree.Leader(tree.Fork+(tree.Lee*.11f-tree.Reach*.09f)*r+Y*(h*.158f));
            V crook = Elbow(tree.Fork,high,V.Cross(Y,tree.Reach)*(.064f*r));
            Bough(tree.Fork,crook,high,1.21f*tree.Throat,g.Bark);
            Tuft(g,high,Turn(tree.Reach,g.Turn),1.18f,1,g.Turn,true);

            int arms = 3+(int)(1.66f*g.Vigour+.39f*r+.49f*broad);
            for (int i = 0; i < arms; i++)
            {
                float age = i/(arms-1f);
                bool bearing = i == 0 && tree.Seat == 0;
                V ray = bearing ? tree.Reach : Turn(tree.Reach,i*Divergence+g.Turn+.39f*Sin(g.Turn+i));
                float room = ClearLight(g,ray);
                float angle = g.Turn+Divergence*i;
                V side = V.Cross(Y,ray);
                V crotch = bearing ? tree.Perch :
                    V.Lerp(tree.Fork,tree.Waist,age*(.57f+.37f*broad));
                float spread = Max(.14f,(.41f+.27f*age+.06f*broad)*room-(bearing ? .21f : 0));
                float climb = .12f+.059f*Sin(angle)+.054f*(1-broad)+.074f*age;
                V bud = crotch+ray*(r*spread)+tree.Lee*(r*.072f)+
                    side*(r*.085f*Cos(angle))+Y*(h*climb);
                bud = g.Bud(bud);
                V half = Elbow(crotch,bud,side*(r*spread*.23f*Sin(angle))-Y*(h*.042f*room));
                float thickness = tree.Throat*(.93f+.18f*broad+.41f*age);
                if (tree.Crowded(crotch,half,thickness) ||
                    tree.Crowded(half,bud,thickness*.68f)) continue;
                bool old = tree.Seat == 0 && r > 3.1f && age > .58f;
                Bough(crotch,half,bud,thickness,g.Bark,old);
                V bend = old ? V.Lerp(half,bud,.23f) : half;
                V startBend = V.Lerp(crotch,half,.73f);
                if (old) half = V.Lerp(startBend,bend,.52f);
                float size = (.7f+.42f*room)*lift;
                float light = (.81f+.18f*g.Sun)*(.73f+.27f*room)*(1-.27f*age);
                Tuft(g,bud,ray,size,light,angle,false);

                // The side twig peels away from the inside of the elbow.
                // Its pin is also a vertex of the opaque branch.
                float spin = Sin(angle) < 0 ? 1 : -1;
                V branch = Turn(ray,spin*(.87f+.41f*age));
                V other = half+branch*(r*size*.345f)+Y*(h*(.063f+.072f*room));
                other = g.Bud(other);
                if (tree.Crowded(half,other,thickness*.56f)) continue;
                Spur(half,other,thickness*.56f,g.Bark);
                Tuft(g,other,branch,size*.88f,light*.94f,angle+1.74f,false);

                // A tuft of smaller leaves reaches up through the gap
                // between the elbow and the trunk of an old broadleaf.
                if (old && age >= .77f && room >= .44f && g.Species != 16 && g.Species != 17)
                {
                    V inner = V.Lerp(crotch,startBend,.72f);
                    V lateral = Turn(ray,-1.13f*spin);
                    V shoot = g.Bud(inner+lateral*(.18f*r)+Y*(.086f*h));
                    Spur(inner,shoot,thickness*.39f,g.Bark);
                    Tuft(g,shoot,lateral,size*.68f,light*.68f,angle-2.75f,false);
                }

                // Only older limbs with open light beyond the drip line
                // can support a further division near the outer tip.
                if (r < 4 || age < .35f || room < .87f) continue;
                V start = V.Lerp(bend,bud,.72f);
                V tip = start+ray*(r*.14f)-side*(spin*r*.27f)+Y*(h*.031f);
                tip = g.Bud(tip);
                if (tree.Crowded(start,tip,thickness*.35f)) continue;
                Spur(start,tip,thickness*.35f,g.Bark);
                Tuft(g,tip,Turn(ray,-spin),size*.68f,light*.89f,angle-1.46f,false);
            }
        }
    }
}
