using System;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Reconstruct a bilinear sample of the two widths at the water
        // fragment, independently of the triangle scan used at mount.
        static float Plank(byte[] rows, float z, float y, int side)
        {
            const int count = TenderWaterline.Stations;
            float u = (z / 6 + .5f) * count - .5f;
            float v = (y + .22f) / .64f * TenderWaterline.Rows - .5f;
            int i = (int)Floor(u), j = (int)Floor(v);
            float Along(int row)
            {
                int k = (row * count + i) * 2 + side;
                return rows[k] + (rows[k+2] - rows[k]) * (u-i);
            }
            return (Along(j) + (Along(j+1)-Along(j)) * (v-j)) / 240;
        }

        static void CheckBilge(IIsland island)
        {
            var art = new Workshop(island);
            art.ShipTender();
            var mesh = art.Take(1);
            var map = TenderWaterline.Fit(mesh);
            // Check the independently measured inner and outer faces
            // under the fore thwart, either side of the guide, and abaft.
            float low = Plank(map,1.60f,.128f,0), high = Plank(map,1.60f,.230f,0);
            Require(low > .808f && low < .835f && high > .849f && high < .879f &&
                Plank(map,1.60f,.230f,1) == high && Plank(map,2.45f,.230f,0) > Tender.Landing-.022f && Plank(map,2.915f,.230f,0) == 0,
                $"sea at the stem, low {low:F3} m high {high:F3} m");
            Require(Plank(map,-2.342f,.230f,0) > .383f && Plank(map,-2.342f,.230f,0) < .413f &&
                Plank(map,-2.85f,.230f,0) == 0, "sea did not follow the transom");
            Require(Abs(Plank(map,0,.052f,1) - Tender.Hinge) < .003f &&
                Plank(map,0,.052f,0) < Tender.Hinge - .063f, "the gate grew on the port side");

            var h = island.Port.Harbor;
            var water = Waters.For(island);
            var frame = new FrameFacts();
            frame.Moor(h);
            var hold = frame.Values[FrameFacts.Hold];
            float worst = 0;
            var checks = new[] { new Vector3(.30f,.23f,2.45f),new Vector3(-.38f,.12f,-2.32f) };
            for (int half = 0; half <= 4*h.Crossing; half++)
            {
                var p = h.Passage(half * .5f);
                var ride = water.Aboard(h,p,half * (.5f/Rules.Hz),.72f);
                var hull = TenderRig.Frame(TenderPart.Cutter,h,p,ride);
                frame.ShelterLaunch(p,hull);
                var a = frame.Values[FrameFacts.Awning];
                var r = frame.Values[FrameFacts.Keel];
                var q = new Vector3(r.X,r.Y,r.Z);
                Require(a.Z < 0, "cutter grew an awning");
                foreach (var at in checks)
                {
                    var d = hull.Position(at) - new Vector3(a.X,a.W,a.Y);
                    var local = d + 2*Vector3.Cross(q, Vector3.Cross(q,d) + r.W*d);
                    worst = Max(worst, Vector3.Distance(at,local));
                }
            }
            Require(worst < .00012f && hold == frame.Values[FrameFacts.Hold],
                "bilge cut left its boards or moved the anchored ship");
            var earlier = new Harbor(h.Landing,h.Bays);
            frame.ShelterLaunch(earlier.Passage(1),default);
            Require(frame.Values[FrameFacts.Awning].Z == LaunchLayout.Eaves && frame.Values[FrameFacts.Keel] == default,
                "an issued launch lost its weather cloth");
            Console.WriteLine($"Cutter · bow cut {1000*low:F1} to {1000*high:F1} mm, " +
                $"{4*h.Crossing+1} half-tick poses, {1000*worst:F3} mm drift fore and aft");
        }
    }
}
