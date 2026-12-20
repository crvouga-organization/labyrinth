using System;
using static System.MathF;

namespace Labyrinth.Contracts
{
    // The same surveyed void cuts the walking surface, the bank seen from
    // daylight and the sight volume. Units are world metres. The lip faces
    // away from its roof cell. A short open approach meets uncut ground at
    // both shoulders, even on a bank that falls steeply across the entrance.
    public readonly partial struct Cavern
    {
        public readonly Point Mouth, Inward;
        public readonly float Radius, Depth, Height, Floor;
        public Point Rear => Mouth + Inward * Depth;
        public float Apron => Min(Depth * .5f, Radius * 1.3f);
        // Fracture dip and the bearing of the eroded channel set the
        // two bends, offset shoulders and joint across the roof.
        readonly float left, right, dip, throwLeft, throwRight, span;
        readonly float shear, scour;
        public readonly bool Jointed;
        readonly Conduit cut;

        public Cavern(SiteRecord site, Geography frame)
        {
            if (site.Kind != Feature.Cavern || (uint)site.Source >= SurveyGrid.Count ||
                !site.At.Finite || !site.Direction.Finite || site.Direction.Squared < .0001f ||
                !Rules.Finite(site.Y) || !Rules.Finite(site.Height) || !Rules.Finite(site.Radius) ||
                site.Radius <= 0 || site.Height <= 0)
                throw new ArgumentException("Invalid cavern section.", nameof(site));
            cut = null;
            Jointed = false;
            shear = scour = 0;
            Mouth = frame.ToWorld(site.At);
            Inward = -(frame.North.Right * site.Direction.X + frame.North * site.Direction.Z).Unit;
            Depth = site.At.Distance(SurveyGrid.At(site.Source));
            if (Depth < .001f || Inward.Dot((frame.ToWorld(SurveyGrid.At(site.Source)) - Mouth).Unit) < .99f)
                throw new ArgumentException("Cavern faces away from the measured roof.", nameof(site));
            Radius = site.Radius;
            Height = site.Height;
            Floor = site.Y;
            float strike = site.Direction.Unit.Dot(new Point(.8f,.6f));
            span = Depth + Min(Depth * .5f, Radius * 1.3f);
            left = .57f + .11f * strike;
            right = .38f - .13f * strike;
            dip = Radius * (.16f * strike - .04f) / Depth;
            throwLeft = Radius * .39f + Max(0, -dip * Depth);
            throwRight = Radius * .365f + Max(0, dip * Depth);
        }

        public Cavern(SiteRecord site, Geography frame, LayerMap<LandCell> land,
                      bool jointed = true, bool bedded = false)
            : this(site, frame)
        {
            if (!jointed) return;
            Jointed = true;
            LandCell bed = land[site.Source];
            Point normal = site.Direction.Right;
            float bank = JointBlock.Descent(land, site.Cell).Dot(normal);
            float slope = JointBlock.Descent(land, site.Source).Dot(normal);
            shear = Rules.Clamp(3 * slope + 1.7f * bank, -1, 1);
            float head = (bed.Height - Floor) / Depth;
            if (bedded)
            {
                cut = new Conduit(Radius,Depth,Apron,Height,bank,slope,head,site,land);
                return;
            }
            scour = Rules.Clamp(.17f * Sqrt(bed.Catchment) + .39f * head - .25f * bed.Resistance / 255, 0, 1);
            float bend = Rules.Clamp(5 * (bank - slope), -1, 1);
            left = .54f + .17f * bend - .09f * scour;
            right = .48f - .14f * bend + .16f * shear;
            dip = Radius * (.21f * shear - .13f * bend) / Depth;
            throwLeft = Radius * (.32f + .12f * scour + .06f * shear) + Max(0, -dip * Depth);
            throwRight = Radius * (.39f + .1f * scour - .07f * shear) + Max(0, dip * Depth);
        }

        public float Along(Point p) => (p - Mouth).Dot(Inward);
        public float Across(Point p) => (p - Mouth).Dot(Inward.Right);
        // The joint opens to its measured span where two cuts meet.
        // A narrower fracture closes each cheek of the rear wall. Offset
        // the entire inclined plane by the passing body's horizontal radius.
        float Side(float z, int i, float margin = 0)
        {
            if (Bedded) return cut.Side[i].At(0,z,margin);
            float tilt = i switch { 0 => .31f, 1 => -.63f, 2 => .67f, _ => -.27f };
            float gradient, distance;
            if (i >= 4)
            {
                if (!Jointed) return Radius * 2;
                float turn = i == 4 ? shear : -shear;
                gradient = -.74f - .29f * turn;
                distance = Radius * (.31f + .14f * turn) + gradient * (z - Depth);
            }
            else
            {
                if (Jointed)
                {
                    float turn = i < 2 ? shear : -shear;
                    tilt *= 1 + .31f * turn - .22f * scour;
                }
                gradient = Radius * tilt / span;
                float along = z + Apron - span * (i < 2 ? left : right);
                distance = Radius + gradient * along;
            }
            return margin == 0 ? distance : distance - margin * Sqrt(1 + gradient * gradient);
        }

        public float Reach(float z, bool positive, float margin = 0)
        {
            int first = positive ? 2 : 0;
            float width = Min(Side(z,first,margin),Side(z,first+1,margin));
            return Jointed ? Min(width, Side(z,positive ? 5 : 4,margin)) : width;
        }

        public bool Contains(Point p, float margin = 0)
        {
            float z = Along(p), x = Across(p);
            return z >= -Apron && z <= Depth - margin && x <= Reach(z,true,margin) && -x <= Reach(z,false,margin);
        }

        // Two inclined layers on either flank. The inner width leaves an
        // unobstructed centre for a laden sailor. A foot or sight ray uses
        // exactly the same support planes as each triangle of the cut.
        float Joint(float z, float x) => x + dip * z;
        float Crest(float x, bool rightHand)
        {
            float pitch = rightHand ? .097f : -.061f;
            if (Jointed) pitch += .047f * shear;
            return Floor + Height - pitch * x * (Height / Radius);
        }
        float Limit(float x, float u, int i)
        {
            float w = i < 2 ? -u - throwLeft : u - throwRight;
            float cut = i switch
            {
                0 => .31f * w, 1 => 1.66f * w - Radius * .36f,
                2 => .64f * w, _ => 1.20f * w - Radius * .18f
            };
            if (Jointed) cut *= .83f + .17f * scour + (i < 2 ? -.14f : .14f) * shear;
            return Crest(x,i >= 2) - cut * (Height / Radius);
        }

        // The central sill stays level. At either shoulder the highest
        // point under a horizontal footprint comes from the same two
        // scree planes as the mesh, offset by the load radius.
        public float FloorAt(Point p) => Bedded ? Floor + cut.Ground(Across(p),Along(p)) : Floor;
        public float FloorAt(Point p, float terrainY, float radius = 0)
        {
            float z = Along(p);
            float blend = Max(0, Min(1, -z / Apron));
            if (Jointed && z < 0 && blend < 1)
            {
                float x = Across(p), width = Reach(z, x > 0);
                float shoulder = Rules.Ease((Abs(x) / width - .41f) * 1.7f);
                blend += (1 - blend) * shoulder * Rules.Ease(6.5f * blend);
            }
            float baseY = Bedded ? Floor + cut.Ground(Across(p),z,radius) : Floor;
            // A cut into the bank cannot raise a free-standing lip
            // where the shoulder daylights on a falling slope.
            if (Bedded && terrainY < baseY) return terrainY;
            return blend == 0 ? baseY : baseY + (terrainY - baseY) * blend;
        }

        public float Roof(Point p, float radius = 0) =>
            Along(p) < -radius ? float.PositiveInfinity : Cap(p,radius);

        // Without a known bank, only the swept void itself is clear.
        // On a falling bank, a lower foothold may still be in daylight.
        public bool Open(Point p, float y, float radius = 0, float height = 0, float bank = float.PositiveInfinity) =>
            Contains(p, radius) && (Along(p) < 0 || y >= FloorAt(p,bank,radius)) &&
            y + height <= Roof(p, radius);

        // Parameter interval of a sight segment passing through the void
        // under the bank. Test the daylight approach separately against its
        // fitted ground. Never continue through a side or the rear stop.
        public bool Clip(Point a, float ay, Point b, float by, out float enter, out float exit)
        {
            enter = 0;
            exit = 1;
            float az = Along(a), bz = Along(b), ax = Across(a), bx = Across(b);
            if (!Trim(az, bz, ref enter, ref exit) ||
                !Trim(Depth-az, Depth-bz, ref enter, ref exit) ||
                !Trim(ay-Floor, by-Floor, ref enter, ref exit)) return false;
            if (Bedded)
            {
                for (int i = 0; i < 6; i++)
                {
                    int sign = i < 2 || i == 4 ? 1 : -1;
                    if (!Trim(Side(az,i)+sign*ax,Side(bz,i)+sign*bx,ref enter,ref exit)) return false;
                }
                return cut.Sight(ax,az,ay-Floor,bx,bz,by-Floor,ref enter,ref exit);
            }
            if (!Trim(Crest(ax,true)-ay, Crest(bx,true)-by, ref enter,ref exit) ||
                !Trim(Crest(ax,false)-ay, Crest(bx,false)-by, ref enter,ref exit)) return false;
            if (Jointed && (!Trim(Side(az,4)+ax, Side(bz,4)+bx, ref enter,ref exit) ||
                            !Trim(Side(az,5)-ax, Side(bz,5)-bx, ref enter,ref exit))) return false;
            float au = Joint(az,ax), bu = Joint(bz,bx);
            for (int i = 0; i < 4; i++)
            {
                if (!Trim(Side(az,i)+(i < 2 ? ax : -ax), Side(bz,i)+(i < 2 ? bx : -bx),
                          ref enter,ref exit) ||
                    !Trim(Limit(ax,au,i)-ay, Limit(bx,bu,i)-by, ref enter,ref exit)) return false;
            }
            return true;
        }

        static bool Trim(float a, float b, ref float enter, ref float exit)
        {
            if (a < 0 && b < 0) return false;
            if (a < 0) enter = Max(enter, a / (a - b));
            if (b < 0) exit = Min(exit, a / (a - b));
            return enter <= exit;
        }
    }
}
