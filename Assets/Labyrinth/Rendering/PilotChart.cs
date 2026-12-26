using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Art;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // Local pilotage only. North and the shore keep their physical bearing
    // on the table. There are no queries for a route or anything inland.
    // The paper, grid, dividers and box compass are already in ShipQuarters.
    internal sealed class PilotChart
    {
        internal const int Columns = 60, Rows = 32;
        const float Scale = PilotSheet.Scale, Step = .015f;
        const float Left = -.45f, Top = -.24f;
        const byte Linen = 3;
        const uint Ink = 0x132633, Blue = 0x244756, Lake = 0x8dbed1, Bank = 0xb5e1d7,
                   Sand = 0xffedc4, Land = 0xe3b472, Parchment = 0xfff2c6, Red = 0x9e3d2d;

        internal readonly Fittings Sheet = new Fittings();
        readonly PilotSheet page;
        internal readonly Point North;
        internal Point At => page.At;
        internal float Y => page.Y;
        internal Point Focus => page.Focus;
        internal readonly float[] Depths = new float[(Columns+1)*(Rows+1)];
        internal readonly List<(int Station,int Decimetres)> Soundings = new List<(int,int)>();
        internal Point Plot(Point world) => page.Plot(world);
        internal static Point Grid(int x, int z) => new Point(Left+x*Step,Top+z*Step);

        public PilotChart(IIsland island)
        {
            var harbor = island.Port.Harbor;
            North = island.Frame.North;
            page = new PilotSheet(harbor);

            // Mean sea level and occupied seabed, like the sounding party.
            // A freshwater pool inland is not an inlet.
            var levels = island as IIslandLevels;
            for (int z = 0; z <= Rows; z++)
            for (int x = 0; x <= Columns; x++)
            {
                var p = Focus+Grid(x,z)*Scale;
                float bed = levels != null ? levels.Elevation(p,out _) : island.Sample(p).Y;
                Depths[z*(Columns+1)+x] = Harbor.Sea-bed;
            }
            // Typical profiles fit in one allocation per buffer.
            Sheet.Vertices.Capacity = 8192;
            Sheet.Indices.Capacity = 12288;
            Brush(.015f,Parchment);
            Box(default,.464f,.257f);
            Brush(.0152f,Blue);
            Box(default,.454f,.244f);
            Brush(.0154f,Lake);
            Box(default,-Left,-Top);
            Contour(.0158f,harbor.ShipClearance,Bank,Blue,.0018f);
            Contour(.0163f,harbor.LaunchClearance,Sand,0x806f4e,.0021f);
            Contour(.0168f,0,Land,Ink,.0036f);
            Quay(harbor);
            Labels();
            Rose();
            Rule();
        }

        float height;
        uint colour;
        void Brush(float y, uint c) { height = y; colour = c; }
        void Add(Point p) => Sheet.Vertices.Add(new Fittings.Vertex(new Vector3(p.X,height,p.Z),Vector3.UnitY,colour,Linen));

        void Area(Point a, Point b, Point c, Point? d = null)
        {
            float signed = (b-a).Right.Dot(c-a);
            if (Abs(signed) < 1e-10f)
            {
                if (d.HasValue) Area(a,c,d.Value);
                return;
            }
            if (d.HasValue && Abs((c-a).Right.Dot(d.Value-a)) < 1e-10f) d = null;
            int n = Sheet.Vertices.Count;
            Add(a); Add(b); Add(c);
            var t = Sheet.Indices;
            t.Add(n); t.Add(n+(signed > 0 ? 1 : 2)); t.Add(n+(signed > 0 ? 2 : 1));
            if (d.HasValue)
            {
                Add(d.Value);
                t.Add(n); t.Add(n+(signed > 0 ? 2 : 3)); t.Add(n+(signed > 0 ? 3 : 2));
            }
        }

        void Box(Point p, float x, float z)
        {
            var a = new Point(x,z); var b = new Point(x,-z);
            Area(p-a,p-b,p+a,p+b);
        }

        void Line(Point a, Point b, float width)
        {
            var d = (b-a).Unit.Right*(width*.5f);
            Area(a+d,b+d,b-d,a-d);
        }

        // Merge runs of flat colour. Only mixed triangles need a cut
        // and a stroke. A diagonal through a saddle has a fixed owner.
        void Contour(float y, float limit, uint wash, uint edge, float weight)
        {
            void Cut(Point a, float da, Point b, float db, Point c, float dc)
            {
                bool ia = da <= limit, ib = db <= limit, ic = dc <= limit;
                if (ia == ib && ia == ic)
                {
                    if (ia) { Brush(y,wash); Area(a,b,c); }
                    return;
                }
                // Turn the single high or low point to the front.
                if (ia == ib) { (a,c) = (c,a); (da,dc) = (dc,da); }
                else if (ia == ic) { (a,b) = (b,a); (da,db) = (db,da); }
                var p = a+(b-a)*((limit-da)/(db-da));
                var q = a+(c-a)*((limit-da)/(dc-da));
                Brush(y,wash);
                if (da <= limit) Area(a,p,q); else Area(p,b,c,q);
                Brush(y+.00022f,edge);
                Line(p,q,weight);
            }
            for (int z = 0; z < Rows; z++)
            {
                int run = -1;
                for (int x = 0; x <= Columns; x++)
                {
                    int a = z*(Columns+1)+x, c = a+Columns+1;
                    float da = Depths[a], dc = Depths[c];
                    float db = x < Columns ? Depths[a+1] : da;
                    float dd = x < Columns ? Depths[c+1] : dc;
                    if (x < Columns && Max(Max(da,db),Max(dc,dd)) <= limit)
                    {
                        if (run < 0) run = x;
                        continue;
                    }
                    if (run >= 0)
                    {
                        Brush(y,wash);
                        Box((Grid(run,z)+Grid(x,z+1))*.5f,(x-run)*Step*.5f,Step*.5f);
                        run = -1;
                    }
                    if (x == Columns || Min(Min(da,db),Min(dc,dd)) > limit) continue;
                    Cut(Grid(x,z),da,Grid(x+1,z),db,Grid(x+1,z+1),dd);
                    Cut(Grid(x,z),da,Grid(x,z+1),dc,Grid(x+1,z+1),dd);
                }
            }
        }

        void Quay(Harbor h)
        {
            var toe = Plot(h.Toe); var heel = Plot(h.Landing);
            Brush(.0174f,Ink);
            Line(toe,heel,2*Harbor.PierHalfWidth/Scale);
            for (int i = 0; i < h.Wharf.Count; i++)
            {
                var house = h.Wharf.House(h,i);
                Box(Plot(house.At(PierHouse.Depth*.5f)),PierHouse.Depth/(2*Scale),PierHouse.Half/Scale);
            }
            Brush(.0176f,Red);
            Line(toe,heel,.004f);
        }

        // Each nib path runs left to right as seen standing at the table.
        // Small trailing numbers are decimetres, rounded towards danger.
        static readonly string[] Figures = {
            "103041453616050110", "022026", "0110304142240646", "0110304142233445361605",
            "36300444", "400003133344453606", "4011020516364544231304",
            "0100402416", "103041421304051636454433120110", "16354441100002133342"
        };
        void Figure(Point p, int digit, float unit)
        {
            var glyph = Figures[digit];
            Point Read(int i) => p+new Point(2-(glyph[i]-'0'),glyph[i+1]-'0'-3)*unit;
            for (int i = 2; i < glyph.Length; i += 2) Line(Read(i-2),Read(i),unit*.89f);
        }

        // Reserve paper for the bearings, quay, rule and the spread of
        // the brass dividers. Use a different measured station if a nib
        // would touch the shore. Never slide an old value to a new spot.
        bool Space(int x, int z)
        {
            var p = Grid(x,z)-new Point(.01f,0);
            if (p.Distance(RoseCentre) < .12f || p.Z < -.176f && p.X > .14f ||
                Abs(p.X)<.06f && p.Z>0 || Abs(p.X)>.42f || Abs(p.Z)>.216f) return false;
            if (p.Z >= -.19f && p.Z < .19f)
            {
                float dx = Abs(p.X-.214f);
                float spread = Max(0,.139f-p.Z)*(.142f/.31f);
                if (Abs(dx-spread) < .043f) return false;
            }
            for (int row = -1; row <= 1; ++row)
            for (int col = -2; col <= 1; ++col)
                if (Depths[(z+row)*(Columns+1)+x+col] <= 0) return false;
            return true;
        }

        void Labels()
        {
            Brush(.0179f,Ink);
            for (int z = 3; z < Rows-2; z += 5)
            for (int x = 4+(z%2)*3; x < Columns-3; x += 7)
            {
                float depth = Depths[z*(Columns+1)+x];
                if (depth < .32f || depth >= 100 || depth > 2 && (x/7+z/5)%3 != 0) continue;
                // Try the exact centre, then its immediate neighbours.
                for (int k = 0; k < 15; ++k)
                {
                    int row = z+(k < 5 ? 0 : k < 10 ? -1 : 1);
                    int side = k%5;
                    int col = x+(side%2 == 0 ? side/2 : -(side+1)/2);
                    int i = row*(Columns+1)+col;
                    if (Depths[i] < .32f || Depths[i] >= 100 || !Space(col,row)) continue;
                    var point = Grid(col,row);
                    bool deep = Depths[i] >= 10;
                    int d = (int)Floor(Depths[i]*(deep ? 1 : 10));
                    Soundings.Add((i,deep ? d*10 : d));
                    Figure(point,d/10,.004f);
                    Figure(point+new Point(-.021f,deep ? 0 : .009f),d%10,deep ? .004f : .0027f);
                    break;
                }
            }
        }

        // Five ten-metre divisions on a 1:250 sheet.
        void Rule()
        {
            Point beginning = new Point(.411f,-.213f);
            var ten = new Point(-10/Scale,0);
            Brush(.0183f,Parchment);
            Box(beginning+ten*2.5f,.132f,.021f);
            Brush(.0186f,Ink);
            Line(beginning,beginning+ten*5,.0022f);
            for (int i = 0; i < 5; ++i)
                Box(beginning+ten*(i+.5f),.02f,i%2 == 0 ? .0047f : .0008f);
            Figure(beginning+new Point(.012f,0),0,.0028f);
            Figure(beginning+ten*5-new Point(.01f,0),5,.0028f);
            Figure(beginning+ten*5-new Point(.026f,0),0,.0028f);
        }

        static readonly Point RoseCentre = new Point(-.351f,-.145f);

        void Compass(Point p, float y, float radius, bool card)
        {
            for (int i = 0; i < 32; i++)
            {
                Point d = Point.Forward(i*PI/16), e = Point.Forward((i+1)*PI/16);
                Brush(y,Parchment);
                Area(p,p+d*radius,p+e*radius);
                Brush(y+.0002f,i%2 == 0 ? Ink : Red);
                Area(p+d*radius,p+e*radius,p+e*(radius*.94f),p+d*(radius*.94f));
            }
            int points = card ? 16 : 2;
            for (int i = 0; i < points; i++)
            {
                var d = North*Cos(i*(2*PI/points))+North.Right*Sin(i*(2*PI/points));
                var edge = p+d*(radius*(i%4 == 0 || !card ? .923f : i%2 == 0 ? .683f : .49f));
                var wing = d.Right*(radius*(card ? .098f : .14f));
                float level = y+.0005f+(i%4 == 0 ? .0005f : i%2 == 0 ? .00025f : 0);
                Brush(level,i == 0 ? Red : Ink);
                Area(p-wing,p+d*.001f,edge);
                Brush(level,i == 0 ? 0xda7140U : 0x818981U);
                Area(p+d*.001f,p+wing,edge);
            }
        }

        void Rose()
        {
            Compass(RoseCentre,.0182f,.08f,true);
            var n = RoseCentre+North*.092f;
            var a = new Point(.007f,.01f);
            var b = new Point(.007f,-.01f);
            Brush(.0194f,Red);
            Line(n+a,n+b,.0035f);
            Line(n+b,n-b,.0035f);
            Line(n-b,n-a,.0035f);
            // The compass box lives beside the rolled sheet. Point the
            // physical needle and the inked rose at the very same north.
            Compass(new Point(.964f,.027f),.1645f,.157f,false);
        }
    }
}
