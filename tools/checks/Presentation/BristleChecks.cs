using Labyrinth.Art;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Art
{
    public sealed partial class WildBody
    {
        // Measure the finished skin. Keep the same snout vertex through
        // a sweep so the measurement cannot jump between the two tusks.
        internal (float Withers, float Rump, float Ear, int Snout) Bristle(AnimalSkin.Frame[] skin)
        {
            float withers = 0, rump = 0, ear = 0;
            int snout = -1;
            for (int i = 0; i < bind.Length; i++)
            {
                var b = bind[i];
                var p = skin[i].At;
                if (i < torso && (b.Joint == Body || b.Joint == Neck))
                {
                    if (b.At.Z < -.22f) rump = Max(rump, p.Y);
                    else withers = Max(withers, p.Y);
                }
                if (b.Joint == Ear || b.Joint == Ear + 1) ear = Max(ear, Abs(p.X));
                if (b.Joint == Head && (snout < 0 || b.At.Z > bind[snout].At.Z)) snout = i;
            }
            return (withers, rump, ear, snout);
        }
    }
}

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckBristle(WildBody body)
        {
            var skin = new AnimalSkin.Frame[body.Coat.Length];
            WildPose At(WildAction action, float effort = 1) =>
                new WildPose(default, 0, new Point(0, 1), 0, 0, 0, action, WildSupport.Ground, effort);

            body.Pose(At(WildAction.Rest, 0), 0, 0, skin);
            var up = body.Bristle(skin);
            float length = body.Species.Length;
            Require(up.Withers > up.Rump + .05f * length && up.Snout >= 0, "the boar lost its shoulders or snout");
            var asleep = At(WildAction.Rest);
            body.Pose(asleep, 1, 0, skin);
            var down = body.Bristle(skin);
            float nose = skin[up.Snout].At.Y;
            body.Pose(asleep.WithAttention(1, 0, 0), 1, 0, skin);
            Require(down.Withers < up.Withers - .07f * length &&
                    down.Ear > body.Bristle(skin).Ear && skin[up.Snout].At.Y > nose + .05f * length,
                    "the boar slept standing or ignored a sound");
            body.Pose(asleep, 1, 0, skin);
            Require(down.Equals(body.Bristle(skin)) && skin[up.Snout].At.Y == nose,
                    "replaying the same rest retained the alert");

            // Keep the bed and all four feet under the same animal.
            // A held bearing is a target. The neck can only turn as it
            // rises, even if the sound itself lasted one tick.
            foreach (float slope in new[] { -.21f, 0, .23f })
            {
                var bed = new WildPose(default, 0, new Point(0, 1), slope, 0, 0,
                    WildAction.Rest, WildSupport.Ground, 1, crossSlope: -.6f * slope);
                body.Pose(bed, 1, 0, skin);
                var floor = new System.Numerics.Vector3[4];
                for (int i = 0; i < 4; ++i) floor[i] = skin[body.PadTip(i)].At;
                var baseNose = skin[up.Snout].At;
                float chest = body.Bristle(skin).Withers;
                foreach (int side in new[] { -1, 1 })
                {
                    var last = baseNose;
                    float max = 0;
                    for (int i = 1; i <= 8; ++i)
                    {
                        var head = bed.WithAttention(Min(1, 4 * i / 31f), side * WildPose.LookLimit, 0);
                        body.Pose(head, 1, 0, skin);
                        var current = skin[up.Snout].At;
                        max = Max(max, (last - current).Length());
                        last = current;
                        for (int j = 0; j < 4; ++j)
                            Require((floor[j] - skin[body.PadTip(j)].At).Length() < .0005f,
                                    "alert hooves slipped on the sleeping slope");
                    }
                    float rise = body.Bristle(skin).Withers - chest;
                    float sweep = side * (last.X - baseNose.X);
                    Require(rise > .012f * length && sweep > .1f * length && max < .09f * length,
                            "a sleeper stayed flat or snapped its snout toward a brief call");
                }
            }

            float Sweep(WildAction action)
            {
                float lo = 1, hi = -1;
                var p = At(action);
                for (int tick = 0; tick <= 3 * Rules.Hz; ++tick)
                {
                    body.Pose(p, tick * Rules.Seconds, 0, skin);
                    float x = skin[up.Snout].At.X;
                    lo = Min(lo, x);
                    hi = Max(hi, x);
                    for (int leg = 0; leg < 4; ++leg)
                        Require(Abs(skin[body.PadTip(leg)].At.Y) < .0005f, "a boar rooted off its feet");
                }
                return hi - lo;
            }
            Require(Sweep(WildAction.Feed) > .08f * length && Sweep(WildAction.Drink) < .005f * length,
                    "the snout lost its sweep or dug in the water");
        }
    }
}
