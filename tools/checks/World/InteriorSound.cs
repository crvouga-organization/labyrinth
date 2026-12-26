using System;
using Labyrinth.Audio;
using Labyrinth.Contracts;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static void CheckRoomSound(ISettlement town, RoomSound steps, Interior room, int id)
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
            SoundContact Board(Point at, float h)
            {
                Require(steps.Step(at, h, 1, 41, out var hit) && hit.Surface == Footing.Timber &&
                        hit.At.Equals(at) && hit.Y == h && hit.Id == 41 && hit.Moisture == 0,
                        $"Lost the timber contact at {at}, {tag}");
                return hit;
            }
            Require(!steps.Step(outside, room.Floor, 1, 41, out _) &&
                    !steps.Step(inside, room.Floor + 1.40f, 1, 41, out _) &&
                    steps.Step(door, room.Sill, 1, 41, out var stone) && stone.Surface == Footing.Stone &&
                    Board(inside, room.Floor).Energy == 1, $"Changed sill or dry floor at {tag}");
            if (room.Furnished)
            {
                Require(Board(room.Bed, room.MatY).Energy < 1, $"Hard pallet at {tag}");
                if (room.Table.Length > 0)
                {
                    Point woven = room.Table.Center + room.Table.Face * .65f;
                    Require(Board(woven, room.Floor).Energy < 1, $"Bare rushes at {tag}");
                }
            }
            if (room.Service.Forge.Length > 0)
            {
                var bay = room.Service;
                var pave = bay.Paving;
                Point edge = pave.Center + bay.Forge.Face * (pave.Length * .5f);
                Require(steps.Step(bay.Host, room.Floor, 1, 41, out var smith) && smith.Surface == Footing.Stone &&
                        steps.Step(edge - bay.Forge.Face * .02f, room.Floor, .83f, 42, out var last) &&
                        last.Surface == Footing.Stone && last.Id == 42 && last.Energy == .83f &&
                        Board(edge + bay.Forge.Face * .02f, room.Floor).Energy == 1 &&
                        Board(bay.Caller, room.Floor).Energy == 1, $"Misplaced forge paving at {tag}");
            }
            if (room.Loft.Built) CheckGallerySound(town, room.Loft, Board, tag);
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
                return StepPower(town, scene, foot, tag);
            }
            double direct = Strike(default), muffled = Strike(jamb);
            Require(direct > 0 && muffled > 0 && muffled < .45 * direct, $"Inaudible change at {tag}");
            Console.WriteLine($"Door sound {town.Seed} {10 * Math.Log10(muffled / direct):F2} dB at jamb");
        }

        static double StepPower(ISettlement town, AcousticScene scene, SoundContact foot, string tag)
        {
            var mixer = new SoundMix(48000, 31);
            mixer.SetScene(scene);
            Require(mixer.Schedule(foot.Screened(town, scene), 0), $"Lost footfall at {tag}");
            var block = new float[24000];
            mixer.Render(block, 2, 0);
            double power = 0;
            foreach (float x in block) power += x * x;
            return power / block.Length;
        }

        static void CheckGallerySound(ISettlement town, InnLoft loft, Func<Point, float, SoundContact> strike, string tag)
        {
            for (int i = 0; i < InnLoft.Steps; ++i)
            {
                Block tread = loft.Step(i);
                Require(strike(tread.Center, tread.Top).Energy == 1 &&
                        strike(tread.Center, loft.Bearing(tread.Center, loft.Floor)).Energy == 1,
                        $"Stair contact {i} changed at {tag}");
            }
            Point runner = loft.Runner.Center, bare = runner + loft.Across * .83f;
            var hard = strike(bare, loft.Level);
            var soft = strike(runner, loft.Level);
            Require(hard.Energy == 1 && soft.Energy < hard.Energy && hard.Id == soft.Id &&
                    strike(runner, loft.Floor).Energy == 1, $"Runner leaking onto other boards at {tag}");
            for (int i = 0; i < loft.Berths; i++)
            {
                Block bed = loft.Berth(i);
                Require(strike(bed.Center, bed.Top).Energy < soft.Energy, $"Hard guest mat at {tag}");
            }

            // Strike both surfaces with the same pressure, timbre,
            // listener distance, sample stream and stereo balance.
            double Power(SoundContact hit) =>
                StepPower(town, new AcousticScene(hit.At, hit.Y + 1.56f, 0), hit, tag);
            double change = 10 * Math.Log10(Power(soft) / Power(hard));
            Require(change < -2 && change > -9, $"Runner gives {change:F2} dB at {tag}");
            Console.WriteLine($"Gallery runner {tag}, {change:F2} dB at matched pressure");
        }
    }
}
