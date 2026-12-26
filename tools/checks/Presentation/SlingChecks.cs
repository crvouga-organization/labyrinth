using System;
using System.Numerics;
using Labyrinth.Audio;
using Labyrinth.Contracts;
using Labyrinth.Motion;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // The belt, the bag and the free arm all move differently. Keep
        // the loop in the top fold and the sleeve out of the loaded case
        // through a greeting, interruption, departure, seat and release.
        static bool CheckSling(Outfit cut, Look look)
        {
            if (!look.Wears.Contains("satchel")) return false;
            var d = cut.Body;
            var rig = new FigureRig(People, d);
            var motion = new BodyMotion(cut);
            int start = 0, loop = -1, bag = -1;
            foreach (var name in look.Wears)
            {
                if (name == "strap") loop = start;
                if (name == "satchel") bag = start;
                start += People[name].Count;
            }
            Require(loop >= 0 && bag >= 0, "satchel without a sling");
            int last = loop + People["strap"].Count;
            Vector3 lo = d.Corners[bag].At, hi = lo;
            for (int i = bag; i < bag + People["satchel"].Count; ++i)
            {
                lo = Vector3.Min(lo, d.Corners[i].At);
                hi = Vector3.Max(hi, d.Corners[i].At);
            }
            var greeting = new HumanCall(1, .45f, 1);
            var reply = new HumanCall(1, .45f, 2, .4f, greeting);
            var at = default(Point);
            var arm = new bool[d.Corners.Length];
            for (int i = 0; i < arm.Length; ++i) arm[i] = Dressed.Limb(d.Corners[i].Bones & 255);
            float nearest = 1, loose = 0;
            int count = 0;
            for (int tick = 0; tick < 6 * Rules.Hz; ++tick)
            {
                var speed = tick >= 50 && tick < 96 ? new Point(0, 1.45f) : default;
                at += speed * Rules.Seconds;
                var foot = new FootSupport(at, 0);
                var input = new BodyInput(at, 0, 0, speed, foot, foot);
                if (tick >= 12 && tick < 47)
                {
                    input.Speaking = tick < 24 ? greeting.Mouth((tick - 12) * Rules.Seconds) : reply.Mouth((tick - 24) * Rules.Seconds);
                    input.Cheer = .7f;
                    input.Gaze = new Point(.2f, 1.6f);
                }
                if (tick >= 106 && tick < 148) input.Stint = Stint.Sit;
                var pose = motion.Step(input, Rules.Seconds);
                if (tick == 0) CheckLowerLip(d, rig, pose);
                rig.Solve(pose);
                // Project into the pelvis frame of the rigid case.
                const int hip = (int)Joint.Pelvis;
                var origin = rig.Carry(hip, default);
                var x = rig.Carry(hip, Vector3.UnitX) - origin;
                var y = rig.Carry(hip, Vector3.UnitY) - origin;
                var z = rig.Carry(hip, Vector3.UnitZ) - origin;
                float touch = 1;
                for (int i = 0; i < arm.Length; ++i)
                {
                    bool band = i >= loop && i < last;
                    if (!arm[i] && !band) continue;
                    Dressed.Skin(rig, d.Corners[i], out var point, out _);
                    point += rig.Origin - origin;
                    var p = new Vector3(Vector3.Dot(point,x), Vector3.Dot(point,y), Vector3.Dot(point,z));
                    float distance = Vector3.DistanceSquared(p, Vector3.Clamp(p, lo, hi));
                    if (band) touch = MathF.Min(touch, distance);
                    else { nearest = MathF.Min(nearest, distance); count++; }
                }
                loose = MathF.Max(loose, touch);
            }
            Require(count > 0 && nearest > .002f * .002f && loose < .002f * .002f,
                $"Satchel on {cut.Shape.Identity} arm {1000*MathF.Sqrt(nearest):F2} mm, loop {1000*MathF.Sqrt(loose):F2} mm");
            return true;
        }

        // Verify the moving lower lip, including its blended skin weights.
        // The quiet twin retains the same head pose and expression.
        static void CheckLowerLip(Dressed d, FigureRig rig, BodyPose pose)
        {
            var mouth = (d.Marks[(int)Joint.LipL] + d.Marks[(int)Joint.LipR]) * .5f;
            float nearest = 1;
            int lower = -1;
            for (int i = 0; i < d.Corners.Length; i++)
            {
                ref readonly var v = ref d.Corners[i];
                if ((v.Bones & 255) != (int)Joint.Jaw || v.At.Y > mouth.Y) continue;
                float gap = Vector3.DistanceSquared(v.At, mouth);
                if (gap < nearest) { lower = i; nearest = gap; }
            }
            Require(lower >= 0 && nearest < .03f * .03f, "missing lower lip");
            rig.Solve(pose);
            Dressed.Skin(rig, d.Corners[lower], out var closed, out _);
            pose.Mouth = .4f;
            rig.Solve(pose);
            Dressed.Skin(rig, d.Corners[lower], out var open, out _);
            float drop = (closed.Y - open.Y) / d.Height;
            Require(drop > .002f && drop < .006f, $"Lower lip moved {drop*d.Height*1000:F2} mm");
        }
    }
}
