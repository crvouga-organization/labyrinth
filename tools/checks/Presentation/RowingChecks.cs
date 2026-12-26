using System;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Motion;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckRowing()
        {
            var harbor = new Harbor(new Point(2,73),davits:true);
            var cut = Boatman.Dress(People);
            var rig = new FigureRig(People,cut.Body);
            var motion = new BodyMotion(cut);
            float lift = 0;
            float gap = 0, step = 0, eye = float.MaxValue, chest = 0, blade = 0;
            var lastGrip = new Vector3[2]; var lastBlade = new Vector3[2];
            int misses = 0, travel = 0, sweep = 0, strokes = 0;
            bool immersed = false;
            for (int tick = 0; tick <= 2*harbor.Crossing; tick++)
            {
                var pose = harbor.Passage(tick);
                var ride = new Ride(.053f*MathF.Sin(tick*.103f),.014f*MathF.Cos(tick*.082f),.023f*MathF.Sin(tick*.06f));
                var input = Boatman.Pose(pose,ride);
                var body = motion.Step(input,Rules.Seconds);
                if (tick%13 == 0) lift = MathF.Max(lift,MathF.Abs(BootDistance(cut,rig,body,input.Left)));
                Require(body.Seated == 1,"keeper left the rowing thwart at "+tick);
                var ribs = pose.Local(new Point(body.Chest.X,body.Chest.Z));
                chest = MathF.Max(chest,MathF.Abs(ribs.Z-Tender.Oarsman));
                for (int side = -1; side <= 1; side += 2)
                {
                    int k = (side+1)/2;
                    var arm = side < 0 ? body.RightArm : body.LeftArm;
                    var oar = Tender.Oar(pose,side);
                    var grip = BodyMotion.XYZ(pose.World(oar.Grip),pose.Sole+oar.GripY+ride.Lift(oar.Grip));
                    float error = Vector3.Distance(arm.Hand,grip);
                    if (error > gap) { misses = tick; gap = error; }
                    var local = BodyMotion.XYZ(oar.Grip,oar.GripY);
                    var tip = BodyMotion.XYZ(oar.Blade,oar.BladeY);
                    var dr = Vector3.Distance(local,lastGrip[k]);
                    var br = Vector3.Distance(tip,lastBlade[k]);
                    if (tick > 0 && dr > step) { travel = tick; step = dr; }
                    if (tick > 0 && br > blade) { sweep = tick; blade = br; }
                    lastGrip[k] = local; lastBlade[k] = tip;
                    if (side < 0)
                    {
                        if (oar.Wet > 0 && !immersed) strokes++;
                        immersed = oar.Wet > 0;
                    }
                    if (oar.Drive > .7f) Require(oar.Feather < .03f && oar.Wet > .8f,"dry drive at "+tick);
                    eye = MathF.Min(eye,Vector3.Distance(arm.Elbow,body.Chest));
                }
            }
            Console.WriteLine($"Keeper grip error {gap*1000:F1} mm at {misses}, peak travel {step*1000:F1} mm/tick at {travel}, blade {blade*1000:F1} mm/tick at {sweep}, elbow to chest {eye*1000:F1} mm, rock {chest*1000:F1} mm, {strokes} catches");
            Require(strokes == Tender.Strokes*2 && gap < .004f && step < .085f && eye > .15f && chest > .125f && blade < .19f,
                "lost the grip, balance or rowing rhythm");
            Console.WriteLine($"Oarsman boot separation at most {lift*1000:F1} mm in a moving cutter.");
            Require(lift < .02f,"boatman's boots lost the sole");
            CheckShipWatch(harbor);
        }
    }
}
