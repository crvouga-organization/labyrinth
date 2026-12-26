using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // An east skerry and the submerged bed it replaced, against
        // a sloping shore. Ink must keep the same register on both.
        sealed class Roadstead : IIsland
        {
            internal bool Skerry, Davits = true;
            internal readonly Point Rock = new Point(46,-54);
            public ulong Seed => 7;
            public Geography Frame => new Geography(new Point(-31,78),new Point(.6f,.8f));
            public Port Port => new Port(default,new Point(381,-228),default,default,default,default,default,
                default,default,default,Supplier.Shop,1,1,true,Harbor.WorkingBays,new Wharf(-1,true),Davits);
            public IReadOnlyList<Block> Walls => Array.Empty<Block>();
            public IReadOnlyList<Plot> Plots => Array.Empty<Plot>();
            public IReadOnlyList<Stem> Trees => Array.Empty<Stem>();
            public IReadOnlyList<Point> Road => Array.Empty<Point>();
            public Farm Farm => default;
            public Climate Climate => default;
            public Works Works => default;
            public Surface Sample(Point p)
            {
                var q = p-Port.Landing;
                float y = Max(-5,q.Z*.092f+.17f);
                if (Skerry) y = Max(y,2.7f-q.Distance(Rock)*.45f);
                return new Surface(Harbor.Sea+y,Harbor.Sea,.3f,.2f,0,.5f,.1f,default);
            }
        }

        static uint PaintAt(PilotChart pilot, Point at)
        {
            var ink = pilot.Sheet;
            float y = 0;
            uint result = 0;
            for (int i = 0; i < ink.Indices.Count; i += 3)
            {
                var v = ink.Vertices[ink.Indices[i]];
                var a = v.Position;
                if (a.Y <= y) continue;
                var b = ink.Vertices[ink.Indices[i+1]].Position;
                var c = ink.Vertices[ink.Indices[i+2]].Position;
                var p = new Vector3(at.X,a.Y,at.Z);
                if (Vector3.Cross(b-a,p-a).Y < -1e-9f || Vector3.Cross(c-b,p-b).Y < -1e-9f ||
                    Vector3.Cross(a-c,p-c).Y < -1e-9f) continue;
                result = v.Color;
                y = a.Y;
            }
            return result;
        }

        static void CheckPilotChart()
        {
            var coast = new Roadstead();
            var old = new Harbor(default);
            var home = coast.Port.Harbor;
            Require(old.ShipClearance == 1.6f && old.LaunchClearance == .57f &&
                Abs(home.ShipClearance-1.96f)<.0001f && Abs(home.LaunchClearance-1)<.0001f &&
                Abs(Tender.MaxBed-(Harbor.Sea-1)) < .0001f,"changed pilotage depth");
            var free = new PilotChart(coast);
            var fore = new PilotChart(new Roadstead { Davits = false });
            // At 75 cm the old launch could pass. A pulling boat needs
            // another 25 cm, while the depth, pier and north stay fixed.
            Point edge = home.Landing+new Point(23,-10);
            Point pier = (home.Landing+home.Toe)*.5f;
            Require(PaintAt(free,free.Plot(edge)) == 0xffedc4 && PaintAt(fore,fore.Plot(edge)) == 0xb5e1d7 &&
                PaintAt(fore,fore.Plot(pier)) == 0x9e3d2d && PaintAt(free,free.Plot(pier)) == 0x9e3d2d &&
                fore.North.Equals(free.North) && fore.Focus.Equals(free.Focus), "changed boat moved the pier or missed the shoal");
            coast.Skerry = true;
            var reef = CheckPilotSurvey(coast);
            int changed = 0;
            for (int i = 0; i < free.Depths.Length; i++)
                if (free.Depths[i] != reef.Depths[i]) changed++;
            var at = reef.Plot(coast.Port.Landing+coast.Rock);
            var far = reef.Plot(coast.Port.Landing+new Point(-49,-54));
            Require(changed > 20 && changed < 90 && PaintAt(free,at) == 0x8dbed1 &&
                PaintAt(reef,at) == 0xe3b472 && PaintAt(free,far) == PaintAt(reef,far) &&
                free.North.Equals(reef.North) && free.At.Equals(reef.At),
                $"skerry failed to displace open sea on the same chart, {changed} stations, {PaintAt(free,at):x}/{PaintAt(reef,at):x}");
        }

        internal static PilotChart CheckPilotSurvey(IIsland island)
        {
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            var clock = Stopwatch.StartNew();
            var chart = new PilotChart(island);
            clock.Stop();
            allocated = GC.GetAllocatedBytesForCurrentThread()-allocated;
            var h = island.Port.Harbor;
            var ink = chart.Sheet;
            var v = ink.Vertices;
            Require(chart.At.Distance(h.Ship+new Point(.24f,-9.48f)) < .001f &&
                Abs(chart.Y-Harbor.Deck-.87f) < .001f && Abs(chart.Plot(h.Landing).Distance(chart.Plot(h.Toe))*250-h.PierLength)<.001f,
                "pilot chart moved off the desk or changed scale");
            float gap = 0;
            for (int i = 0; i < chart.Depths.Length; i++)
            {
                var spot = new Point((i%61-30)*3.75f,(i/61-16)*3.75f);
                Point world = h.Landing+(h.Ship-h.Landing)*.5f+spot-new Point(0,5);
                gap = Max(gap,Abs(chart.Depths[i]+island.Sample(world).Y-Harbor.Sea));
            }
            int land = 0, deep = 0;
            foreach (float d in chart.Depths)
            {
                if (d <= 0) land++;
                if (d > h.ShipClearance) deep++;
            }
            foreach (var mark in chart.Soundings)
            {
                float slack = chart.Depths[mark.Station] - mark.Decimetres*.1f;
                Require(slack >= -.0001f && slack <= (mark.Decimetres >= 100 ? 1 : .1f), "depth on the sheet exaggerated the clearance");
            }
            // Find and read the two red arrowheads from their vertices,
            // independent of stored bearings and in geographic coordinates.
            Point Direction(Point center, float radius, float minY, float maxY)
            {
                foreach (var corner in v)
                {
                    var p = corner.Position;
                    var d = new Point(p.X,p.Z)-center;
                    if (corner.Color == 0x9e3d2d && p.Y >= minY && p.Y <= maxY && Abs(d.Length-radius) < .0004f)
                        return d.Unit;
                }
                throw new InvalidOperationException("missing red north arrow");
            }
            var north = Direction(new Point(-.351f,-.145f),.07384f,.019f,.0195f);
            var needle = Direction(new Point(.964f,.027f),.144911f,.165f,.166f);
            Point geographic = island.Frame.ToGeographic(h.Ship+north*16)-island.Frame.ToGeographic(h.Ship);
            Require(Abs(geographic.X) < .004f && Abs(geographic.Z-16) < .004f && needle.Distance(north) < .0001f,
                $"pilot needle {needle}, ink {north}, bearing {geographic}");
            for (int i = 0; i < ink.Indices.Count; i += 3)
            {
                var a = v[ink.Indices[i]].Position;
                var b = v[ink.Indices[i+1]].Position;
                var c = v[ink.Indices[i+2]].Position;
                Require(Vector3.Cross(b-a,c-a).Y > 0 && v[ink.Indices[i]].Material == 3,"pilot paper grain or winding");
            }
            Require(gap < .01f && deep > 0 && land > 0 && chart.Soundings.Count > 0 &&
                ink.Indices.Count < 3*6800 && v.Count < 15000, "pilot chart bounds, depth or cost");
            Console.WriteLine($"Pilot {island.Seed}, {chart.Depths.Length} stations, land {land}, deep {deep}, {chart.Soundings.Count} soundings, maximum error {gap*1000:F1} mm, {ink.Indices.Count/3} tris / {v.Count} vertices, {clock.Elapsed.TotalMilliseconds:F2} ms, {allocated} bytes.");
            return chart;
        }
    }
}
