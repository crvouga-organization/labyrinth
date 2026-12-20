using static System.MathF;

namespace Labyrinth.Contracts
{
    public readonly partial struct Cavern
    {
        public bool Bedded => cut != null;
        public float LayerDepth => cut?.Thickness ?? 0;
        public float Dissolution => cut?.Scour ?? 0;
        public float LayerHeight(Point p, float y) =>
            Bedded ? y - Floor - cut.Dip*Across(p) - cut.Pitch*Along(p) : y - Floor;

        // The same eight fractures bound the roof in the mesh, centre
        // sweeps and sight tests. Store the planes once per opening.
        readonly struct Plane
        {
            readonly float height, across, along, incline;
            internal Plane(float h, float x, float z)
            {
                height = h;
                across = x;
                along = z;
                incline = Sqrt(x*x + z*z);
            }

            internal float At(float x, float z, float clearance = 0) =>
                height + x*across + z*along - clearance*incline;
        }

        sealed class Conduit
        {
            readonly Plane[] roof = new Plane[8];
            internal readonly Plane[] Side = new Plane[6];
            readonly Plane[] floor = new Plane[2];
            readonly float[] haunch = new float[2], brow = new float[2];
            readonly float lean, skew;
            internal readonly float Dip, Pitch, Thickness, Scour;

            internal Conduit(float radius, float depth, float apron, float headroom,
                             float bank, float slope, float head, SiteRecord site, LayerMap<LandCell> land)
            {
                LandCell stone = land[site.Source];
                float Turn(float grade) => grade / Sqrt(1 + grade*grade);
                float cross = Turn(2.6f*bank + 1.8f*slope);
                float bend = Turn(3.2f*(bank-slope));
                float hard = Rules.Clamp((stone.Resistance-103)/85f,0,1);
                Scour = Rules.Clamp(.41f*(Sqrt(stone.Catchment)-1.5f)+.47f*(head-.49f),0,1);
                float joint = Rules.Clamp(.73f*hard+.61f*Abs(bend)+.85f*(head-.65f)-.43f*Scour,0,1);
                // A change in cross slope moves the seam from one
                // bank to the other. The sill follows the same grade.
                lean = radius*(.18f*cross+.096f*bend);
                skew = (radius*(.12f*cross-.16f*bend)-lean)/depth;
                Dip = .16f*cross;
                Pitch = .22f*(head-.34f);
                Thickness = .28f+.38f*hard+.11f*Abs(bend);
                // Leave a continuous core through the chamber. Widening
                // and loss of cover consume the remaining vertical relief.
                float spare = Max(0,headroom-1.86f);
                float drop = spare*(.43f+.26f*joint-.24f*Scour);
                float fall = drop/depth;
                for (int wing = 0; wing < 2; wing++)
                {
                    int sign = 2*wing-1;
                    float grade = cross*sign, deflection = bend*sign;
                    // Look one sounding across the wall at both ends.
                    // A hard shoulder continuing uphill retains more
                    // of the crown. An exposed or undercut flank sheds
                    // scree and leaves a longer, inclined fracture.
                    Point across = site.Direction.Right*(-sign*SurveyGrid.Step);
                    int Adjacent(int i) => SurveyGrid.Index(SurveyGrid.At(i)+across);
                    LandCell cap = land[Adjacent(site.Source)], toe = land[Adjacent(site.Cell)];
                    float upper = cap.Height-stone.Height, lower = toe.Height-land[site.Cell].Height;
                    float support = Turn(.58f*upper+.81f*lower+(cap.Resistance-stone.Resistance)*.022f);
                    float borne = .5f+.5f*support;
                    float load = Rules.Clamp(.47f+.18f*grade+.23f*deflection+.32f*support,0,1);
                    // A steeper unsupported lip retreats upstream.
                    // Its maximum width and the last surviving rear
                    // fracture need not coincide with the opposite wall.
                    float span = depth+apron;
                    float widest = span*(.21f+.36f*load-.11f*deflection+.13f*Scour);
                    float width = radius*(1-(.30f-.12f*Scour)*load);
                    float entrance = width*(.54f+.28f*(1-load)+.15f*Scour);
                    float rear = width*(.55f+.20f*Scour+.13f*borne-.075f*deflection);
                    float expand = (width-entrance)/widest;
                    float narrow = (width-rear)/(span-widest);
                    float angle = .59f+.37f*(1-load)+.22f*joint;
                    float mouth = entrance + apron*expand;
                    Side[2*wing] = new Plane(mouth,1,expand);
                    Side[2*wing+1] = new Plane(width+(widest-apron)*narrow,1,-narrow);
                    Side[4+wing] = new Plane(radius*(.18f+.26f*load)+depth*angle,1,-angle);

                    // Scree accumulates against the high shoulder and
                    // recedes from the open side of the former stream.
                    float berm = radius*(.31f+.08f*Scour+.14f*borne);
                    float rise = .48f+.54f*load-.28f*Scour+.21f*(1-borne);
                    float taper = radius*(.32f+.22f*load);
                    float climb = taper*rise/depth;
                    floor[wing] = new Plane(-(berm+taper)*rise,sign*rise,climb);

                    // A splayed joint intersects the bedding at the lip.
                    // Its lower edge follows the open wall and clears
                    // even the highest possible scree at each station.
                    // Leave room for a loaded shoulder both at the sill
                    // and when the leading edge first reaches the lintel.
                    float knee = Max(0,rise*(width-berm-taper)) + .11f + .72f*borne*borne + .16f*joint;
                    const float core = .34f;
                    float gap = mouth-core*(Sqrt(1+expand*expand)+expand);
                    float bevel = Max(1,(headroom-knee+2*core*climb)/gap);
                    roof[6+wing] = new Plane(knee+bevel*mouth,-sign*bevel,climb+bevel*expand);

                    // The arch steepens at each of two bedding contacts.
                    // Measure the available rise out to the farthest wall.
                    float offset = Max(lean*sign,(lean+skew*depth)*sign);
                    float throat = Max(.082f,.34f*Sqrt(1+skew*skew)+offset);
                    float outer = width+offset;
                    float a = throat+(outer-throat)*(.06f+.51f*borne+.10f*Scour);
                    float b = a+(outer-a)*(.31f+.14f*Scour+.11f*deflection);
                    haunch[wing] = a;
                    brow[wing] = b;
                    float exposed = headroom-drop-.09f-rise*(width-berm);
                    float loss = exposed*(.82f+.11f*joint+.06f*grade);
                    // Reserve the swept core before assigning any pitch.
                    float free = Max(0,spare-drop-core*fall);
                    float first = Min(free/throat,.72f*loss/outer)*(.25f+.45f*joint+.27f*(1-borne));
                    float rest = loss-first*outer;
                    float fraction = .72f+.20f*joint-.29f*borne;
                    float middle = first + fraction*rest/(outer-a);
                    float last = middle + (1-fraction)*rest/(outer-b);
                    float atA = (middle-first)*a;
                    float atB = atA + (last-middle)*b;
                    Plane Ceiling(float pitch, float h) =>
                        new Plane(headroom+h-sign*pitch*lean,-sign*pitch,-fall-sign*pitch*skew);
                    roof[3*wing] = Ceiling(first,0);
                    roof[3*wing+1] = Ceiling(middle,atA);
                    roof[3*wing+2] = Ceiling(last,atB);
                }
            }

            internal float Cap(float x, float z, float clearance, int end = 8)
            {
                float h = float.PositiveInfinity;
                for (int k = 0; k < end; k++) h = Min(h,roof[k].At(x,z,clearance));
                return h;
            }

            internal float Ground(float x, float z, float radius = 0) =>
                Max(0,Max(floor[0].At(x,z,-radius),floor[1].At(x,z,-radius)));

            internal float Hinge(float x, float z, float y, int plane)
            {
                float u = x + lean + skew*z;
                return plane switch
                {
                    9 => u + haunch[0],
                    10 => u + brow[0],
                    11 => haunch[1] - u,
                    12 => brow[1] - u,
                    13 => u,
                    14 => -floor[0].At(x,z),
                    15 => -floor[1].At(x,z),
                    16 => y - Ground(x,z),
                    17 => roof[6].At(x,z) - Cap(x,z,0,6),
                    18 => roof[7].At(x,z) - Cap(x,z,0,7),
                    _ => y - Cap(x,z,0)
                };
            }

            internal bool Sight(float ax, float az, float ay, float bx, float bz, float by,
                                ref float enter, ref float exit)
            {
                foreach (var f in floor)
                    if (!Trim(ay-f.At(ax,az),by-f.At(bx,bz),ref enter,ref exit)) return false;
                foreach (var f in roof)
                    if (!Trim(f.At(ax,az)-ay,f.At(bx,bz)-by,ref enter,ref exit)) return false;
                return true;
            }
        }
    }
}
