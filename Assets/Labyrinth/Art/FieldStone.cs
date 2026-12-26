using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Keep the actual outline of each seated stone. An abandoned
        // road can have intact flags, open grit and missing shoulders in
        // a single survey cell. A centreline cannot tell them apart.
        readonly struct FlagTop
        {
            public readonly Point A, B, C;
            readonly float height;
            public readonly Point Grade;
            public readonly bool Walked;
            public FlagTop(V first, V second, V third, bool walked)
            {
                Walked = walked;
                A = Horizontal(first); B = Horizontal(second); C = Horizontal(third);
                V normal = V.Cross(second-first,third-first);
                height = first.Y;
                Grade = Horizontal(normal)*(-1/normal.Y);
            }

            public float Level(Point at) => height+Grade.Dot(at-A);

            // Extremes of a plane over a clipped capsule are on a
            // triangle edge or on the uphill/downhill side of an end
            // disc. Clip the three edges to both discs and the strip
            // joining their centres. No polygon allocation or stepping.
            public bool Heights(Point from, Point to, float radius, Point tilt, float low, float high,
                                out float top)
            {
                top = float.NegativeInfinity;
                if (!Crosses(from,to,radius)) return false;
                var face = this;
                float bottom = float.PositiveInfinity, peak = top;
                void Include(Point p)
                {
                    float y = face.Level(p)-tilt.Dot(p-from);
                    bottom = Min(bottom,y);
                    peak = Max(peak,y);
                }
                Point run = to-from;
                float length = run.Length;
                Point along = length > 0 ? run*(1/length) : default;
                Point rise = Grade-tilt;
                if (rise.Squared > 0) rise *= radius/rise.Length;
                void Disc(Point centre)
                {
                    if (face.Crosses(centre+rise,centre+rise,0)) Include(centre+rise);
                    if (face.Crosses(centre-rise,centre-rise,0)) Include(centre-rise);
                }
                static bool Clip(float offset, float step, float a, float b, ref float lo, ref float hi)
                {
                    if (step == 0) return offset >= a && offset <= b;
                    float p = (a-offset)/step, q = (b-offset)/step;
                    lo = Max(lo,Min(p,q));
                    hi = Min(hi,Max(p,q));
                    return lo <= hi;
                }
                void Edge(Point a, Point b)
                {
                    Point side = b-a;
                    float squared = side.Squared;
                    if (squared == 0) return;
                    void Cap(Point centre)
                    {
                        Point d = centre-a;
                        float cross = d.Dot(side.Right);
                        float chord = radius*radius-cross*cross/squared;
                        if (chord < 0) return;
                        float mid = d.Dot(side)/squared, half = Sqrt(chord/squared);
                        if (mid+half < 0 || mid-half > 1) return;
                        Include(a+side*Max(0,mid-half));
                        Include(a+side*Min(1,mid+half));
                    }
                    Cap(from);
                    if (length == 0) return;
                    Cap(to);
                    Point rel = a-from;
                    float l = 0, h = 1;
                    if (!Clip(rel.Dot(along),side.Dot(along),0,length,ref l,ref h) ||
                        !Clip(rel.Dot(along.Right),side.Dot(along.Right),-radius,radius,ref l,ref h)) return;
                    Include(a+side*l);
                    Include(a+side*h);
                }
                Disc(from);
                if (length != 0) Disc(to);
                Edge(A,B); Edge(B,C); Edge(C,A);
                if (peak < low || bottom > high) return false;
                top = peak;
                return peak >= bottom;
            }

            // Separating axes of the projected basal line and triangle.
            // All fitted top faces wind clockwise in XZ.
            public bool Crosses(Point from, Point to, float pad)
            {
                bool Outside(Point start, Point end)
                {
                    Point n = (end-start).Right;
                    return Max(n.Dot(from-start),n.Dot(to-start)) < -pad*n.Length;
                }
                if (Outside(A,B) || Outside(B,C) || Outside(C,A)) return false;
                Point normal = (to-from).Right;
                float x = normal.Dot(A-from), y = normal.Dot(B-from), z = normal.Dot(C-from);
                float tolerance = pad*normal.Length;
                return Max(x,Max(y,z)) >= -tolerance && Min(x,Min(y,z)) <= tolerance;
            }
        }

        internal List<(Point A, Point B, Point C)> Flagstones { get; private set; }
        readonly Dictionary<(int,int),List<FlagTop>> flags = new Dictionary<(int,int),List<FlagTop>>();
        float westFlag = float.PositiveInfinity, eastFlag = float.NegativeInfinity;
        float southFlag = float.PositiveInfinity, northFlag = float.NegativeInfinity;

        // A half-metre stone may have been split along several
        // ground triangles. Read just the faces the cutter kept. A
        // vertical skirt has no area on the bed and cannot carry a root.
        void RegisterPaving(int first)
        {
            V AtIndex(int index)
            {
                ref readonly var p = ref vertices[indices[index]];
                return new V(p.X,p.Y,p.Z);
            }
            for (int i = first; i < indices.Count; i += 3)
            {
                V a = AtIndex(i), b = AtIndex(i+1), c = AtIndex(i+2);
                if (V.Cross(b-a,c-a).Y > .00000001f) RegisterFlag(a,b,c,false);
            }
        }

        void RegisterFlag(V a, V b, V c, bool walked = true)
        {
            Flagstones ??= new List<(Point, Point, Point)>();
            Flagstones.Add((Horizontal(a), Horizontal(b), Horizontal(c)));
            if (stand == null) return;
            if (V.Cross(b-a,c-a).Y < 0) (b,c) = (c,b);
            float west = Min(a.X,Min(b.X,c.X)), east = Max(a.X,Max(b.X,c.X));
            float south = Min(a.Z,Min(b.Z,c.Z)), north = Max(a.Z,Max(b.Z,c.Z));
            westFlag = Min(west,westFlag); eastFlag = Max(east,eastFlag);
            southFlag = Min(south,southFlag); northFlag = Max(north,northFlag);
            for (int j = Bin(south); j <= Bin(north); ++j)
            for (int i = Bin(west); i <= Bin(east); ++i)
            {
                if (!flags.TryGetValue((i,j),out var list)) flags[(i,j)] = list = new List<FlagTop>();
                list.Add(new FlagTop(a,b,c,walked));
            }
        }

        // Signed world heights. One lookup per support, from == to
        // for a disc. Share the resulting level across its occupants.
        // A face qualifies if its clipped part meets [low,high].
        bool PavingTop(Point from, Point to, float radius, float low, float high, out float top) =>
            PavingSeat(from,to,radius,default,low,high,out top);

        // For a tilted support, measure all heights relative to the
        // plane through 'from'. Only its intercept needs to change.
        bool PavingSeat(Point from, Point to, float radius, Point tilt, float low, float high, out float top)
        {
            top = float.NegativeInfinity;
            float west = Min(from.X,to.X)-radius, east = Max(from.X,to.X)+radius;
            float south = Min(from.Z,to.Z)-radius, north = Max(from.Z,to.Z)+radius;
            if (west > eastFlag || east < westFlag || south > northFlag || north < southFlag) return false;
            int x = Bin(west), z = Bin(south);
            for (int j = z; j <= Bin(north); ++j)
            for (int i = x; i <= Bin(east); ++i)
            {
                if (!flags.TryGetValue((i,j),out var list)) continue;
                foreach (var face in list)
                {
                    // The first common bin owns this triangle.
                    if (i > x && Bin(Min(face.A.X,Min(face.B.X,face.C.X))) < i ||
                        j > z && Bin(Min(face.A.Z,Min(face.B.Z,face.C.Z))) < j) continue;
                    if (face.Heights(from,to,radius,tilt,low,high,out float y)) top = Max(top,y);
                }
            }
            return !float.IsNegativeInfinity(top);
        }

        bool OnStone(Point a, Point b, float pad)
        {
            float west = Min(a.X,b.X)-pad, east = Max(a.X,b.X)+pad;
            float south = Min(a.Z,b.Z)-pad, north = Max(a.Z,b.Z)+pad;
            if (west > eastFlag || east < westFlag || south > northFlag || north < southFlag) return false;
            for (int j = Bin(south); j <= Bin(north); ++j)
            for (int i = Bin(west); i <= Bin(east); ++i)
            {
                if (!flags.TryGetValue((i,j),out var list)) continue;
                foreach (var slab in list)
                    if (slab.Crosses(a,b,pad)) return true;
            }
            return false;
        }

        // A worn way is also in the masonry batch. It cannot host
        // another shoot on its polished face. Preserve higher walls,
        // stone shoulders and the edges of a real crack.
        bool OnTread(V root, float reach, float pad)
        {
            Point at = Horizontal(root);
            if (!OnStone(at,at,pad)) return false;
            for (int j = Bin(at.Z-pad); j <= Bin(at.Z+pad); ++j)
            for (int i = Bin(at.X-pad); i <= Bin(at.X+pad); ++i)
            {
                if (!flags.TryGetValue((i,j),out var list)) continue;
                foreach (var slab in list)
                    if (slab.Walked && Abs(root.Y-slab.Level(at)) < reach && slab.Crosses(at,at,pad)) return true;
            }
            return false;
        }

        // A bridge can shade a bank without occupying it. Use the
        // same rotated timber volume as the crossing and its underpass.
        // Leave the full gap below the beams available to low runners.
        readonly List<HistoricalSlab> spans = new List<HistoricalSlab>();

        float Soffit(Point at, float radius, float low)
        {
            float ceiling = float.PositiveInfinity;
            foreach (var span in spans)
                if (span.Top >= low && span.Contains(at,radius)) ceiling = Min(ceiling,span.Bottom);
            return ceiling;
        }

        // Clearance normal to the nearest face, in the same local
        // axes as the crossing. A narrow shoulder can carry a culm
        // before it has room for the full circlet of leaves.
        float Shoulder(Point at, float low, float high)
        {
            float room = float.PositiveInfinity;
            foreach (var span in spans)
            {
                if (low > span.Top || high < span.Bottom) continue;
                Point d = at-span.Center;
                room = Min(room,Max(Abs(d.Dot(span.Along))-span.Half.X,
                                    Abs(d.Dot(span.Along.Right))-span.Half.Z));
            }
            return room;
        }

        bool ClearSpan(Point at, float radius, V a, V b, V c, V d, float response)
        {
            // A bent runner can penetrate a tread even when its
            // whole root is on the verge. Protect the lower sheath
            // through the sweep. The two ruled sides and their
            // interpolants stay inside this expanded root segment.
            float pad = WindReach(Max(.012f,response));
            if (at.X+radius >= westFlag && at.X-radius <= eastFlag &&
                at.Z+radius >= southFlag && at.Z-radius <= northFlag)
            {
                float run = Max(Horizontal(c-b).Length,Horizontal(d-a).Length);
                if (OnStone(Horizontal(a),Horizontal(b),.46f*(run+pad))) return false;
            }
            if (spans.Count == 0) return true;
            float low = Min(Min(a.Y,b.Y),Min(c.Y,d.Y))-pad;
            float high = Max(Max(a.Y,b.Y),Max(c.Y,d.Y))+pad;
            return high < Soffit(at,radius,low);
        }

        // Unlike a rooted line of grass, an arching frond can reach a
        // higher course on the opposite bank. Its heel is fixed. At
        // fraction t up either triangle the furthest the leaf can stray
        // from that line is t times its full travel, wind included.
        bool ClearSpray(V heel, V half, V tip, V wing, float response)
        {
            Point a = Horizontal(heel-half), b = Horizontal(heel+half);
            float travel = Max(a.Distance(Horizontal(tip-wing)),b.Distance(Horizontal(tip+wing)))+
                           WindReach(Max(.012f,response));
            float low = heel.Y-Abs(half.Y);
            float high = Max(tip.Y+Abs(wing.Y),heel.Y+Abs(half.Y));
            if (!PavingTop(a,b,travel,Min(low,tip.Y-Abs(wing.Y)),high,out float level)) return true;
            float rise = tip.Y-Abs(wing.Y)-low;
            return rise > 0 && !OnStone(a,b,travel*Min(1,(level-low)/rise));
        }

        readonly Dictionary<int,Foothold> rimSeats = new Dictionary<int,Foothold>();

        // A worn surface can be the only remaining stone in a quadrat.
        // Use its exposed lip where a shoot can grow out of the actual
        // joint. Internal diagonals and buried edges have no clearance.
        bool RimSeat(PlantObservation plant, V aim, out Foothold seat)
        {
            Point centre = World(SurveyGrid.At(plant.Sample));
            Point target = Horizontal(aim);
            float best = float.PositiveInfinity;
            Foothold winner = default;
            void TryEdge(FlagTop slab, Point a, Point b)
            {
                Point edge = b-a;
                Point normal = edge.Right.Unit*(-1);
                float t = Rules.Clamp((target-a).Dot(edge)/Max(edge.Squared,.000001f),.08f,.92f);
                Station(slab,a,edge,normal,t);
                if (!float.IsPositiveInfinity(best)) return;
                for (int k = 1; k < 12; ++k)
                    Station(slab,a,edge,normal,k/12f);
            }
            void Station(FlagTop slab, Point a, Point edge, Point normal, float t)
            {
                Point at = a+edge*t;
                Point outwards = at+normal*.018f;
                float height = slab.Level(at);
                if (SurveyGrid.Index(island.Frame.ToGeographic(at)) != plant.Sample ||
                    OnStone(outwards,outwards,.008f) || WorkDistance(outwards) < .88f) return;
                // Require an exposed lip above its own bed. A sound
                // edge downhill can be lower in world Y than a buried
                // corner on the uphill side of this same cell.
                float dh = height-aim.Y;
                float d = (at-target).Squared+dh*dh;
                if (d >= best || !roots.Bearing(at,out V soil,out _,out float water) ||
                    height < soil.Y+water+.002f) return;
                best = d;
                // A cushion spreads over the rim. Its disk inclines
                // with the dressed face. The bud itself sits on the lip.
                V n = V.Normalize(At(slab.Grade*(-1),1));
                V position = At(at,height)+n*.0017f;
                float room = Min(.045f,Min(t,1-t)*edge.Length);
                winner = new Foothold(position,n,room);
            }
            for (int j = Bin(centre.Z-3); j <= Bin(centre.Z+3); ++j)
            for (int i = Bin(centre.X-3); i <= Bin(centre.X+3); ++i)
            {
                if (!flags.TryGetValue((i,j),out var list)) continue;
                foreach (var slab in list)
                {
                    TryEdge(slab,slab.A,slab.B);
                    TryEdge(slab,slab.B,slab.C);
                    TryEdge(slab,slab.C,slab.A);
                }
            }
            seat = winner;
            return !float.IsPositiveInfinity(best);
        }

        // A narrow collar can sit between two bevels without piercing
        // either slab. Measure both shoulders and the whole footprint.
        // A horizontal face, internal diagonal or lone lip has no pocket.
        const float HerbCollar = .006f;
        bool Groove(Point at, Point across, float soil, out float bed)
        {
            bed = default;
            Point reach = across*(3.5f*HerbCollar);
            bool Height(Point p, float width, out float h) =>
                PavingTop(p,p,width,soil-.001f,soil+.035f,out h);
            return Height(at,.00025f,out float bottom) && bottom <= soil+.004f &&
                   Height(at,HerbCollar,out bed) &&
                   Height(at+reach,.00025f,out float left) &&
                   Height(at-reach,.00025f,out float right) &&
                   Min(left,right) >= Max(bottom+HerbCollar,bed+.002f) &&
                   !OnTread(At(at,bed),.04f,.024f);
        }

        // Only a fractured, untrafficked joint with soil against the
        // underside and enough damp earth for this species can support
        // a low herb. Preserve the exact surveyed head above the seam.
        bool Crevice(PlantObservation plant, PlantSpecies type, Point centre, V bloom, out V root)
        {
            root = default;
            if (type.Form != GrowthForm.Herb || plant.Support != Rooting.Soil ||
                habitat.Ruins[plant.Sample].Fracture == 0 || habitat.Ruins[plant.Sample].Road > 0 ||
                habitat.Town[plant.Sample].Traffic > 0 ||
                !type.Soil.Allows(habitat.Land[plant.Sample].SoilCm*.01f) ||
                !type.Moisture.Allows(plant.Moisture/255f)) return false;
            float reach = plant.Site.Radius;
            float best = reach*reach;
            V winner = default;
            void Check(Point a, Point b)
            {
                Point edge = b-a;
                float length = edge.Length;
                if (length < .048f) return;
                Point along = edge*(1/length);
                Point at = a+along*Rules.Clamp((centre-a).Dot(along),.024f,length-.024f);
                float d = (at-centre).Squared;
                if (d >= best || SurveyGrid.Index(island.Frame.ToGeographic(at)) != plant.Sample ||
                    !roots.Bearing(at,out V foot,out _,out float water) || !type.Depth.Allows(water) ||
                    !type.Depth.Allows(island.Sample(at).Depth) || !Groove(at,along.Right,foot.Y,out float bed)) return;
                V seat = At(at,bed+.0004f);
                if (seat.Y+.038f >= bloom.Y || !ClearStalk(seat,bloom) ||
                    !AmongRoots(at,.035f,bloom.Y) || !FreeBed(at,.035f,true)) return;
                best = d;
                winner = seat;
            }
            for (int j = Bin(centre.Z-reach); j <= Bin(centre.Z+reach); ++j)
            for (int i = Bin(centre.X-reach); i <= Bin(centre.X+reach); ++i)
            {
                if (!flags.TryGetValue((i,j),out var list)) continue;
                foreach (var face in list)
                {
                    if (face.Walked) continue;
                    Check(face.A,face.B);
                    Check(face.B,face.C);
                    Check(face.C,face.A);
                }
            }
            root = winner;
            return best < reach*reach;
        }

        // Choose a real joint to one side of the surveyed flowering head.
        // The two basal rings can lift the stalk through the opening before
        // it leans back over a stone. Keep the head and its height fixed.
        bool Joint(PlantSpecies type, V bloom, Point centre, float radius, out V root)
        {
            float limit = radius+PlantSupport.BedMargin;
            float reach = Max(.96f,limit);
            float best = reach*reach;
            V winner = default;
            void Consider(Point a, Point b, float step)
            {
                Point edge = b-a;
                float t = Rules.Clamp((centre-a).Dot(edge)/Max(edge.Squared,.000001f),.004f,.996f);
                Point at = a+edge*t-edge.Right.Unit*step;
                float d = (at-centre).Squared;
                if (d >= best || OnStone(at,at,.012f)) return;
                if (!roots.Bearing(at,out V seat,out _,out float depth) || !type.Depth.Allows(depth) ||
                    seat.Y+PlantSupport.BudClearance >= bloom.Y || !type.Depth.Allows(island.Sample(at).Depth)) return;
                if (d > (limit-.04f)*(limit-.04f) && !FreeBed((centre+at)*.5f,Sqrt(d)*.5f+.04f)) return;
                V knee = FlowerKnee(seat,bloom);
                if (!ClearStalk(seat,knee) || !ClearStalk(knee,bloom)) return;
                best = d;
                winner = seat;
            }
            for (int j = Bin(centre.Z-reach); j <= Bin(centre.Z+reach); ++j)
            for (int i = Bin(centre.X-reach); i <= Bin(centre.X+reach); ++i)
            {
                if (!flags.TryGetValue((i,j),out var list)) continue;
                foreach (var slab in list)
                {
                    for (float step = .015f; step < .08f; step *= 2)
                    {
                        Consider(slab.A,slab.B,step);
                        Consider(slab.B,slab.C,step);
                        Consider(slab.C,slab.A,step);
                    }
                }
            }
            root = winner;
            return best < reach*reach;
        }

        internal readonly partial struct GroundGrid
        {
            // The height error under a straight root line is linear on
            // each triangle. Its extrema are at the ends or at crossings
            // of fitted edges, including narrow faces at changes of grade.
            internal bool SeatLine(V from, V to, float tolerance, out float burial)
            {
                int west = Cell(x,Min(from.X,to.X)), east = Cell(x,Max(from.X,to.X));
                int south = Cell(z,Min(from.Z,to.Z)), north = Cell(z,Max(from.Z,to.Z));
                float dx = to.X-from.X, dz = to.Z-from.Z;
                float sink = 0;
                bool Meets(in Vertex a, in Vertex b)
                {
                    float ex = b.X-a.X, ez = b.Z-a.Z;
                    float cross = dx*ez-dz*ex;
                    if (cross == 0) return true;
                    float wx = a.X-from.X, wz = a.Z-from.Z;
                    float t = (wx*ez-wz*ex)/cross;
                    if (t <= 0 || t >= 1) return true;
                    float u = (wx*dz-wz*dx)/cross;
                    if (u < 0 || u > 1) return true;
                    float gap = from.Y-a.Y+(to.Y-from.Y)*t-(b.Y-a.Y)*u;
                    sink = Max(sink,gap);
                    return Abs(gap) <= tolerance;
                }
                burial = 0;
                for (int j = south; j <= north; ++j)
                for (int i = west; i <= east; ++i)
                {
                    int cell = j*x.Length+i;
                    // At the deep edge two fitted corners can sit across
                    // a cell whose lower surface is absent. Project the
                    // rectangle onto the normal of the root line to test
                    // whether the line actually enters that opening.
                    if (cells[cell] == cells[cell+1])
                    {
                        float u = dx*(z[j]-from.Z), v = dx*(z[j+1]-from.Z);
                        float s = dz*(x[i]-from.X), t = dz*(x[i+1]-from.X);
                        if (Max(u,v) >= Min(s,t) && Max(s,t) >= Min(u,v)) return false;
                        continue;
                    }
                    for (int k = cells[cell]; k < cells[cell+1]; k += 3)
                    {
                        ref readonly var a = ref ground.Vertices[ground.Indices[k]];
                        ref readonly var b = ref ground.Vertices[ground.Indices[k+1]];
                        ref readonly var c = ref ground.Vertices[ground.Indices[k+2]];
                        if (Min(a.X,Min(b.X,c.X)) > Max(from.X,to.X) ||
                            Max(a.X,Max(b.X,c.X)) < Min(from.X,to.X) ||
                            Min(a.Z,Min(b.Z,c.Z)) > Max(from.Z,to.Z) ||
                            Max(a.Z,Max(b.Z,c.Z)) < Min(from.Z,to.Z)) continue;
                        if (!Meets(a,b) || !Meets(b,c) || !Meets(c,a)) return false;
                    }
                }
                burial = sink;
                return true;
            }
        }

        // Follow the ground under the whole line of tillers. An edge can
        // touch at both ends yet float over a hollow between them. The
        // upper and lower water surfaces use different triangle diagonals.
        bool RootLine(in PlantSpecies type, Point from, Point to, float height, float margin,
                      out V a, out V b, out float depth)
        {
            a = b = default;
            depth = float.PositiveInfinity;
            if (OnStone(from,to,margin)) return false;
            bool wet = type.Form == GrowthForm.Aquatic;
            if (!roots.Bearing(from,out a,out _,out float left) || !type.Depth.Allows(left) ||
                !roots.Bearing(to,out b,out _,out float right) || !type.Depth.Allows(right)) return false;
            depth = Min(left,right);
            if (wet && (!type.Depth.Allows(island.Sample(from).Depth) ||
                        !type.Depth.Allows(island.Sample(to).Depth))) return false;
            if (!roots.SeatLine(a,b,Min(.042f,height*.19f),out float sink)) return false;
            int n = System.Math.Max(2,(int)Ceiling(from.Distance(to)*2));
            for (int j = 1; j < n; ++j)
            {
                V chord = V.Lerp(a,b,j/(float)n);
                Point at = Horizontal(chord);
                if (!roots.Bearing(at,out _,out _,out float level) || !type.Depth.Allows(level) ||
                    wet && !type.Depth.Allows(island.Sample(at).Depth)) return false;
                depth = Min(depth,level);
            }
            V bury = Y*(sink+Min(.023f,.14f*height));
            a -= bury;
            b -= bury;
            return true;
        }

        static bool ExposedRock(in LandCell land) =>
            (land.Form & (Landform.Talus | Landform.Cliff)) != 0 ||
            land.SoilCm <= 6 && land.Rock != Lithology.Sediment && land.Rock != Lithology.Alluvium;

        PlantObservation? FitShoot(PlantObservation plant)
        {
            var seated = Attach(plant);
            if (!seated.HasValue) return null;
            plant = seated.Value;
            if (plant.Tier == PlantTier.Litter || plant.Support == Rooting.Tree || HasFace(plant)) return plant;

            var type = FieldGuide.Plant(plant.Site.Subtype);
            // A species that can live on bark or bare rock cannot grow
            // in the earth left after the tree has been removed. A fitted
            // stone face above was also a valid host.
            if (type.Form == GrowthForm.Fern && plant.Support == Rooting.Rock &&
                !ExposedRock(habitat.Land[plant.Sample])) return null;

            if (type.Form == GrowthForm.Lily &&
                !OnTread(At(World(plant.Site.At),plant.Site.Y),.18f,.032f)) return plant;
            return type.Form is GrowthForm.Shrub or GrowthForm.Grass or GrowthForm.TallGrass or
                GrowthForm.Moss or GrowthForm.Lily or
                GrowthForm.Succulent or GrowthForm.Fern or GrowthForm.Reed or GrowthForm.Sedge
                ? SoilRoot(plant,type) : plant;
        }

        // An established root can send up a shoot in a nearby opening in
        // its own quadrat. Prefer a free shoulder over a hairline joint.
        // Keep the original donor, vigour and food value. The pole of a
        // pollinated flower is a separate, absolute contact.
        PlantObservation? SoilRoot(PlantObservation plant, PlantSpecies type)
        {
            var site = plant.Site;
            Point root = World(site.At);
            bool grass = type.Form is GrowthForm.Grass or GrowthForm.TallGrass;
            bool lily = type.Form == GrowthForm.Lily;
            float pad = grass ? .094f : lily ? .038f : type.Form == GrowthForm.Moss ? site.Radius : .19f;
            Point centre = SurveyGrid.At(plant.Sample);
            bool fern = type.Form == GrowthForm.Fern;
            bool woody = type.Form == GrowthForm.Shrub;
            float spread = fern ? Max(site.Radius,site.Height+.61f*site.Radius) : site.Radius;
            float reach = grass ? .152f : spread+PlantSupport.BedMargin;
            // Give the foot enough space to bear its own axes. If the
            // whole crown does not fit here, favour a wider gap over a
            // short move. Fronds can turn upright in remaining tight spots.
            float collar = grass ? .092f : fern ? .15f : woody ? .39f*site.Radius : site.Radius*.47f;
            float room = grass ? Min(.53f,site.Radius+.14f) :
                         fern ? Min(1.56f,spread*.69f) : site.Radius+.11f;
            float height = site.Height*(fern || woody ? 1 : .75f);
            // Seek light at the shoulder of a crossing before raising
            // a woody axis or a seed head. The sward can also grow short
            // at its old foot if the whole quadrat lies beneath a span.
            float crown = site.Height*1.26f+site.Radius*.32f+.12f;
            float roof = Soffit(root,room,site.Y-.13f);
            bool open = !OnStone(root,root,pad) && AmongRoots(root,room,site.Y+height);
            // The full arch of a fern also has to clear lanes and
            // masonry. A freshly exposed foot beside a broken tread
            // can be open while the mature fronds would block the way.
            if (open && roof > site.Y+crown && (!fern || FreeBed(root,reach)))
            {
                if (type.Form == GrowthForm.Reed || type.Form == GrowthForm.Sedge)
                    return Rhizome(plant,type,room,crown);
                return plant;
            }
            float best = float.PositiveInfinity;
            Point winner = default;
            for (int step = 8; step <= 32 && float.IsPositiveInfinity(best); step *= 2)
            for (int j = 1-step; j < step; ++j)
            for (int i = 1-step; i < step; ++i)
            {
                Point geo = centre+new Point(i,j)*(2f/step);
                Point at = World(geo);
                float score = (at-root).Squared;
                if (score >= best || OnStone(at,at,pad)) continue;
                if (OnStone(at,at,Min(.71f,reach+.24f))) score += 2.25f;
                if (score >= best || !roots.Bearing(at,out var bed,out _,out float depth) ||
                    !type.Depth.Allows(depth)) continue;
                if (spans.Count > 0)
                {
                    float space = Shoulder(at,bed.Y-.13f,bed.Y+crown);
                    float neck = grass ? .077f : woody ? .204f : type.Form == GrowthForm.Reed ? .127f : room;
                    if (space < neck) continue;
                    score += 7*Max(0,room-space);
                    if (score >= best) continue;
                }
                if (!AmongRoots(at,room,bed.Y+height))
                {
                    score += room*room;
                    if (score >= best || !AmongRoots(at,collar,bed.Y+height*.39f)) continue;
                    // A narrow but tall opening is more useful than a
                    // low one. This also keeps an arborescent fern out
                    // of the lean of the trunk above the buttress.
                    if (!AmongRoots(at,(room+collar)*.5f,bed.Y+height))
                        score += AmongRoots(at,collar,bed.Y+height) ? 2.63f*room : 5.24f*room;
                    if (score >= best) continue;
                }
                var grade = island.Sample(at);
                score += 5*grade.Wear;
                if (score >= best || grade.Wear > .32f || !type.Depth.Allows(grade.Depth) ||
                    lily && grade.Flow.Squared >= .0125f*.0125f || !FreeBed(at,reach)) continue;
                best = score;
                winner = geo;
            }
            if (float.IsPositiveInfinity(best))
            {
                if (grass && open && roof > site.Y+.06f) return plant;
                // Shallow, still water can cover every joint in a lined
                // pool. The rush can live in a pocket of silt there if
                // the remaining water column still suits the species.
                if (type.Form != GrowthForm.Reed || plant.Support is not (Rooting.Marsh or Rooting.StillWater) ||
                    !roots.Bearing(root,out V bed,out _,out float depth) || !type.Depth.Allows(depth) ||
                    !type.Depth.Allows(island.Sample(root).Depth) || !FreeBed(root,reach) ||
                    OnTread(bed,depth+.09f,room) ||
                    !PavingTop(root,root,.022f,bed.Y-.024f,bed.Y+depth,out float top)) return null;
                site.Y = Max(bed.Y,top+.009f);
                float wet = bed.Y+depth-site.Y;
                if (wet < .012f || !type.Depth.Allows(wet) || !AmongRoots(root,room,site.Y+crown) ||
                    Soffit(root,room,bed.Y-.13f) <= site.Y+crown) return null;
                winner = site.At;
            }
            site.At = winner;
            return new PlantObservation(site,plant.Tier,plant.Support,plant.Sample,plant.Donor,plant.Stem,
                                        plant.Cover,plant.Light,plant.Moisture);
        }
    }
}
