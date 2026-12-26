using Labyrinth.Audio;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Simulation;
using static Labyrinth.Checks.Program;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static void CheckLoft(ISettlement island, Residence home, Interior room, Ground ground,
                              Journey.SurveyContacts contacts, MotionFrame frame, ContactReport report)
        {
            var loft = room.Loft;
            string tag = $"sleeping gallery on {island.Seed} at {room.Door}";
            var shell = island.Plots[home.Plot].Walls;
            // Hold every floor dimension fixed. The low roof loses the
            // landing and the second row of beds, keeping the same doors.
            var low = new Interior(home, new Block(shell.Center, shell.Half, room.Sill + 4.6f));
            Require(loft.Built && !low.Loft.Built && low.Threshold.Equals(room.Threshold) &&
                    low.Bedding.Equals(room.Bedding) && low.Window.Equals(room.Window) &&
                    low.Counter.Length > room.Counter.Length, $"Low eaves failed to reclaim the stair bay at {tag}");
            // Hold the fabric of the building fixed and change only
            // what the household earns to provide for a third guest.
            var alternate = new Residence(home.Plot, home.Approach, home.Door, home.Outward, home.Bed,
                home.Sill, home.Floor, home.Work, home.Workplace, home.Founded, home.Residents,
                home.WorkMetres, loft.Berths == 2 ? (ushort)(home.Residents + 1) : home.Residents,
                home.Shortfall, home.Stores, home.Trips);
            var other = new Interior(alternate, shell);
            Require(other.Loft.Berths + loft.Berths == 5 && other.Loft.Flight.Equals(loft.Flight) &&
                    other.Counter.Equals(room.Counter) && other.Loft.Divider(1).Equals(loft.Divider(1)) &&
                    !other.Loft.Headboard.Equals(loft.Headboard),
                    $"A change of income moved the stair or missed the last partition at {tag}");
            var pair = loft.Berths == 2 ? loft : other.Loft;
            var three = loft.Berths == 3 ? loft : other.Loft;
            Require(three.LinenChest.Equals(default(Block)) &&
                    three.Berth(2).Contains(pair.LinenChest.Center) &&
                    pair.LinenChest.Contains(pair.Ewer.Center) && pair.LinenChest.Contains(pair.Basin.Center),
                    $"Wash stand missed the last bay at {tag}");
            float eye = room.Floor + 1.56f, high = loft.Level + 1.56f;
            Point overRail = loft.At(-.48f, loft.Overlook - .71f);
            Require(!ground.Visible(loft.View, eye, loft.View, high) &&
                    !contacts.Clear(loft.View, eye, loft.View, high) &&
                    contacts.Clear(overRail, high, loft.View, high), $"Solid landing or missing ceiling at {tag}");
            var voice = new SoundContact(Cue.Bird, loft.View, high);
            var below = new AcousticScene(loft.View, eye, 0);
            var above = new AcousticScene(overRail, high, 0);
            Require(voice.Screened(island, below).Obstruction > .41f &&
                    voice.Screened(island, above).Obstruction == 0, $"No change through planks at {tag}");
            bool Through(Point p, float height)
            {
                Point offset = loft.Inward * .29f;
                float y = loft.Level + height;
                bool clear = contacts.Clear(p - offset, y, p + offset, y);
                Require(clear == ground.Visible(p - offset, y, p + offset, y),
                        $"Sight and contact disagree at {p}, {height:F2} m on {tag}");
                return clear;
            }
            using var rails = loft.Rails().GetEnumerator();
            Require(rails.MoveNext(), $"No guard at {tag}");
            Block rail = rails.Current;
            Point post = loft.Upright(rail, 2).Center;
            Point gap = (post + loft.Upright(rail, 3).Center) * .5f;
            Require(!Through(post, .71f) && Through(gap, .71f) && !Through(gap, .06f) &&
                    !Through(gap, InnLoft.Guard - .05f) && Through(gap, 1.16f),
                    $"Interrupted rail or blocked spindle gap at {tag}");
            Point pillow = loft.Divider(1).Center;
            Require(!Through(pillow, .43f) && Through(pillow, 1.21f), $"Missing bed partition at {tag}");

            if (loft.Berths == 2)
            {
                var chest = loft.LinenChest;
                float height = chest.Top - loft.Level;
                Require(!Through(chest.Center, height - .04f) &&
                        Through(chest.Center + loft.Across * .417f, height + .071f) &&
                        !Through(loft.Basin.Center, height + .076f) &&
                        !Through(loft.Ewer.Center, height + .218f) &&
                        Through(loft.Ewer.Center, height + .406f), $"Wash set disconnected at {tag}");
            }

            // Drive a loaded shoulder through both corners, across the
            // landing and back without vertical input or changing decks.
            var body = new Body(room.Caller, room.Floor, support: Support.Other);
            void To(Point to, float level)
            {
                Point from = body.Position;
                int steps = (int)Ceiling(from.Distance(to) * Rules.Hz);
                for (int i = 1; i <= steps + 9; i++)
                {
                    Point p = i >= steps ? to : from + (to - from) * (i / (float)steps);
                    frame.Bodies[0] = new BodyDrive(body, Mechanics.SailorKg, .315f,
                        Mechanics.SailorHeight, (p - body.Position) * Rules.Hz, body.Vertical);
                    report.Begin();
                    contacts.Solve(frame, report);
                    body = report.Read(BodyId.Seat0, frame.Bodies[0]);
                    float support = Max(room.Floor, loft.Bearing(p, body.Y));
                    Require(body.Position.Distance(p) < .001f && Abs(body.Y - support) < .22f,
                            $"Blocked at {p} to {to}, {body.Position} at {body.Y:F3}/{support:F3} on {tag}");
                }
                Require(body.On(Support.Other) && Abs(body.Y - level) < .001f,
                        $"Lost the landing at {to}, {body.Y:F3}/{level:F3} on {tag}");
            }
            To(loft.Turn, room.Floor);
            To(loft.Apron, room.Floor);
            To(loft.Landing, loft.Level);
            To(loft.Bend, loft.Level);
            To(loft.Aisle, loft.Level);
            To(loft.View, loft.Level);
            for (int i = 0; i < loft.Berths; i++)
            {
                var berth = loft.Berth(i);
                Point end = berth.Center + loft.Across * 2.08f;
                To(end, loft.Level);
                To(berth.Center, berth.Top);
                To(end, loft.Level);
            }
            To(loft.Aisle, loft.Level);
            To(loft.Bend, loft.Level);
            To(loft.Landing, loft.Level);
            To(loft.Apron, room.Floor);
            To(loft.Turn, room.Floor);
            To(room.Caller, room.Floor);
        }
    }
}
