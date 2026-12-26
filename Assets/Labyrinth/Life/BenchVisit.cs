using System;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Life
{
    public sealed partial class Village
    {
        sealed class BenchVisit
        {
            public readonly HouseBench Bench;
            public readonly Point[] Route;
            public readonly float There, Back;

            public BenchVisit(Home home, HouseBench bench, params Point[] route)
            {
                Bench = bench;
                Route = route;
                for (int i = 1; i < route.Length; ++i) There += route[i - 1].Distance(route[i]);
                Back = There + home.Turn.Distance(home.Bed);
                There += home.Approach.Distance(home.Turn);
            }
        }

        // Reserve each roll-out mat and its owner's path home. The cook
        // and publican already have a full room to look after at supper.
        BenchVisit SurveyBench(in Resident owner)
        {
            var home = owner.Home;
            if (owner.Role == MarketRole.None || owner.Role == MarketRole.Innkeeper ||
                !Interior.TryGet(island, owner.Id, out var room) || !room.Furnished || room.Loft.Built)
                return null;
            var place = new HouseBench(room, owner.Role);
            bool Reserved(Point a, Point b)
            {
                if (room.Service.Fitted && Beside(a, b, room.Service.Host) < .75f) return true;
                for (int i = households; i < people.Length; i++)
                {
                    var other = people[i].Home;
                    if (other.Plot != home.Plot) continue;
                    var roll = Mat(other.Bed, minds[i].Headward, room.MatY);
                    if (new MillPart(roll, room.Floor).Crosses(a, room.Floor, b, room.Floor, Shoulder, 1.8f)) return true;
                }
                return false;
            }
            bool Clear(Point a, Point b) => !Reserved(a, b) && ground.Clear(a, b, Shoulder, home.Plot, home) &&
                                            ground.Clear(b, a, Shoulder, home.Plot, home);
            if (Reserved(place.At, place.Seat)) return null;
            for (int i = households; i < people.Length; i++)
            {
                var other = people[i].Home;
                if (other.Plot != home.Plot) continue;
                if (Beside(place.Seat, place.At, other.Bed) < .98f ||
                    Beside(home.Turn, other.Bed, place.At) < 2 * Shoulder + .13f) return null;
            }
            if (Clear(home.Turn, place.At)) return new BenchVisit(home, place, home.Turn, place.At);
            if (!Clear(place.Turn, place.At)) return null;
            if (Clear(home.Turn, place.Turn)) return new BenchVisit(home, place, home.Turn, place.Turn, place.At);
            Point bend = home.Turn + home.Outward * (place.Turn - home.Turn).Dot(home.Outward);
            return Clear(home.Turn, bend) && Clear(bend, place.Turn)
                ? new BenchVisit(home, place, home.Turn, bend, place.Turn, place.At) : null;
        }

        // Use the walk that is already left before dark. This is personal
        // work. It cannot cut short a shift, consume a delivery or make stock.
        static float SecondsHome(in Resident r, Mind m, float distance)
        {
            float pace = Min(1.02f, m.Pace * m.Tempo * (1 - .13f * r.Fatigue)) * (1 - .12f * r.Wetness);
            return distance / pace + 1.45f;
        }

        void ComeInside(ref Resident r, Mind m)
        {
            var visit = m.Bench;
            float spare = (Rules.Dusk - Clock) * Dt;
            if (visit == null || !m.Up || r.LoadKg > 0 ||
                spare < SecondsHome(r, m, visit.There) + SecondsHome(r, m, visit.Back) + 4)
            {
                Assign(ref r, m, Errand.Bed, r.Home.Bed);
                return;
            }
            Assign(ref r, m, Errand.Bed, visit.Bench.At);
            m.Path.Goal = r.Destination;
            foreach (var p in visit.Route) m.Path.Points[m.Path.Count++] = p;
        }

        bool AtBench(ref Resident r, Mind m)
        {
            var visit = m.Bench;
            if (visit == null || !r.Destination.Equals(visit.Bench.At)) return false;
            var b = visit.Bench;
            bool leave = Clock >= Rules.Dusk - Hz * SecondsHome(r, m, visit.Back) ||
                         m.Path.Stalled > (1 + r.Patience) * Hz;
            if (!leave && !Walk(ref r, m, b.At, .028f, true)) return true;
            if (!leave)
            {
                foreach (var s in visitors)
                    if (s.Active && Math.Abs(s.Y - r.Y) < 1.6f && Beside(b.At, b.Seat, s.Position) < .67f)
                        leave = true;
            }
            if (!leave)
            {
                // Sit before reaching. Finish each inspection before looking
                // outside, then turn back when the hands have had a rest.
                int strokes = 2 + Math.Min(3, r.Deliveries);
                float rate = WorkRate(r) * m.Tempo;
                int work = (int)Ceiling(Hz * strokes / rate);
                int rest = (int)(Hz * (5 + 6 * r.Patience));
                int tick = m.Work++ - Hz;
                bool tending = b.Piece.Radius > 0 && tick >= 0 && tick % (work + rest) < work;
                Pause(ref r, m, tending ? Job.Tend : Job.Rest, b.At + b.Facing);
                r.Motion.Gaze = tending ? b.Surface(.5f, out _) : b.Window;
                return true;
            }
            // Retrace the actual bends already passed, even if a visitor
            // stopped us halfway. No squeeze past a blocked stool.
            var path = m.Path;
            int k = path.Waiting ? visit.Route.Length - 2 : Math.Max(0, path.Index - 1);
            Assign(ref r, m, Errand.Bed, r.Home.Bed);
            path.Goal = r.Destination;
            for (; k >= 0; --k) path.Points[path.Count++] = visit.Route[k];
            path.Points[path.Count++] = r.Home.Bed;
            return false;
        }
    }
}
