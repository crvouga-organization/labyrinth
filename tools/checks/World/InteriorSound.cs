using System;
using Labyrinth.Audio;
using Labyrinth.Contracts;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static void CheckRoomSound(ISettlement town, Interior room, int id)
        {
            const float prior = .15f;
            float eye = room.Floor + 1.56f;
            string tag = $"acoustic crossing at {town.Seed} #{id}";
            void Through(Point a, Point b, float first, float last, bool open)
            {
                float Measure(Point p, Point q, float y, float h)
                {
                    var source = new SoundContact(Cue.Bird, q, h, obstruction: prior);
                    return source.Screened(town, new AcousticScene(p, y, 0)).Obstruction;
                }
                float expected = open ? prior : prior + (1 - prior) * .63f;
                float forward = Measure(a, b, first, last);
                float reverse = Measure(b, a, last, first);
                Require(forward == expected && reverse == expected,
                        $"Different {tag} {a} {b} {first}/{last}, {forward}/{reverse}, expected {expected}");
            }
            Point door = room.Door, normal = room.Outward, jamb = normal.Right * .68f;
            Point outside = door + normal * .67f, inside = door - normal * .67f;
            Through(outside, inside, eye, eye, true);
            Through(door + normal * 1.08f, door, eye, eye, true);
            Through(outside + jamb, inside + jamb, eye, eye, false);
            Through(outside, inside, room.Lintel + .06f, room.Lintel + .06f, false);
            // The centre clears, but the outside of the jamb intercepts it.
            Through(outside + normal.Right * .95f, inside - normal.Right * .04f, eye, eye, false);
            if (!room.Furnished)
            {
                Through(outside, door - normal * (room.Depth + .46f), eye, eye, false);
                return;
            }
            Point window = room.Window, n = room.Bench.Face;
            Point wall = n.Right * .58f;
            Point hear = window + n * .65f, call = window - n * .57f;
            Through(call, hear, eye, eye, true);
            Through(call + wall, hear + wall, eye, eye, false);
            Through(call, hear, room.WindowFoot - .06f, room.WindowFoot - .06f, false);
            Through(call, hear, room.WindowHead + .06f, room.WindowHead + .06f, false);
            Through(call, hear, room.WindowFoot - .08f, eye, true);
            Through(outside, door - normal * (room.Depth + .46f), eye, eye, n.Equals(normal));
            if (id != 0) return;

            // Slide a timber footfall and listener sideways together. The
            // emitter, distance, arrival and stereo balance stay fixed.
            double Strike(Point offset)
            {
                var scene = new AcousticScene(outside + offset, eye, (-normal).Yaw);
                var foot = SoundContact.Step(inside + offset, room.Floor + .06f, Footing.Timber, 1, 0, 41);
                var mixer = new SoundMix(48000, 31);
                mixer.SetScene(scene);
                Require(mixer.Schedule(foot.Screened(town, scene), 0), $"Lost footfall at {tag}");
                var block = new float[24000];
                mixer.Render(block, 2, 0);
                double power = 0;
                foreach (float x in block) power += x * x;
                return power / block.Length;
            }
            double direct = Strike(default), muffled = Strike(jamb);
            Require(direct > 0 && muffled > 0 && muffled < .45 * direct, $"Inaudible change at {tag}");
            Console.WriteLine($"Door sound {town.Seed} {10 * Math.Log10(muffled / direct):F2} dB at jamb");
        }
    }
}
