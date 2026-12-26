using System;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Simulation;
using Labyrinth.World;
using static Labyrinth.Checks.Program;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static partial void CheckInteriors(SurveyedIsland island)
        {
            var town = (ISettlement)island;
            var sites = island.Atlas.Town.Sites;
            var records = sites.Where(s => s.Kind == Feature.Resident).ToArray();
            CheckIronTrade(island, records);
            var ground = new Ground(town, !town.Port.Abandoned);
            var steps = new Audio.RoomSound(town);
            var frame = new MotionFrame { Boat = town.Port.Harbor.Berth };
            for (int d = 0; d < (int)DoorId.Count; d++)
                frame.Guides[d] = Mechanics.Drive((DoorId)d, island.Works, default, false, false, false);
            using var contacts = new Journey.SurveyContacts();
            contacts.Bind(town, frame);
            var report = new ContactReport();
            int cross = 0, front = 0, damp = 0, occupied = 0, vacant = 0, changedWall = 0, served = 0;
            float walk = 0;
            // Change only the prevailing wind. Keep geology, the actual
            // lots, work, water, people and the dated charter in place.
            var land = island.Land;
            var reversed = new Terrain(land.Seed, land.Scale, land.Climate, -land.Wind);
            Array.Copy(land.Cells, reversed.Cells, land.Cells.Length);
            foreach (var plot in town.Plots)
            {
                Require(Interior.Shell(town, plot, out var room), $"Lost threshold at {plot.Door} on {town.Seed}");
                if (!room.Furnished)
                {
                    Require(!Interior.AtPlot(town, plot.Walls, out _) && !room.PublicFittings().Any() && room.RangeSide == 0,
                            $"Unoccupied lease furnished at {plot.Door} on {town.Seed}");
                    CheckRoomSound(town, steps, room, -1);
                    WalkVacancy(town, plot, room, ground, contacts, frame, report);
                    vacant++;
                    continue;
                }
                int id = Array.FindIndex(records, r => island.Frame.ToWorld(r.At).Distance(room.Bed) < .001f);
                string tag = $"island {town.Seed} resident {id}";
                Require(id >= 0 && Interior.TryGet(town, id, out var same) && same.Bed.Equals(room.Bed),
                        $"Wrong owner for {tag}");
                var h = town.Homes[id];
                var home = new Home(h, town);
                var source = records[id];
                Require(h.Bed.Equals(room.Bed) && home.Turn.Equals(room.Turn) && source.Y == room.Floor &&
                        source.Source == SurveyGrid.Index(island.Frame.ToGeographic(h.Workplace)) &&
                        sites[source.Parent - 1].Subtype == (byte)Market.For(town).Role(id) &&
                        Households.ValidBed(island, town, h, plot), $"Mismatched lease or bearing on {tag}");
                // A single old record in an otherwise fitted bank must
                // fail even when its centre is safe in the previous plan.
                var central = new Residence(h.Plot, h.Approach, h.Door, h.Outward, h.Door - h.Outward * 2,
                    h.Sill, h.Floor, h.Work, h.Workplace, h.Founded, h.Residents, h.WorkMetres,
                    h.Income, h.Shortfall, h.Stores, h.Trips);
                Require(Interior.Issued(central) && !Households.ValidBed(island, town, central, plot),
                        $"Accepted a mixed sleeping plan at {tag}");
                var altered = new RoomSurvey(reversed, island.Frame, town.Plots, plot, h.Door, h.Outward, town.Drive.Center);
                Point otherBed = altered.Bed(h.Residents, h.Trips);
                if (!otherBed.Equals(h.Bed)) damp++;
                if (otherBed.Distance(h.Bed) > .5f)
                {
                    var moved = new Residence(h.Plot, h.Approach, h.Door, h.Outward, otherBed, h.Sill, h.Floor,
                        h.Work, h.Workplace, h.Founded, h.Residents, h.WorkMetres, h.Income, h.Shortfall, h.Stores, h.Trips);
                    Require(Interior.Clear(moved, town.Plots, town.Drive) && !Households.ValidBed(island, town, moved, plot) &&
                            moved.Approach.Equals(home.Approach) && moved.Workplace.Equals(h.Workplace) &&
                            new Interior(moved, plot.Walls).Threshold.Equals(room.Threshold),
                            $"Wind failed to move only the interior of {tag}");
                    changedWall++;
                }
                if (room.Headward.Equals(h.Outward)) front++;
                if (room.Headward.Dot(h.Outward) == 0) cross++;
                var u = h.Outward.Right;
                float off = Abs((h.Bed - h.Door).Dot(u)) - Abs(room.Bedding.Half.Dot(u));
                Require(off > Home.HalfOpening && room.Bedding.Contains(room.Pillow) &&
                        Abs(room.Pillow.Distance(h.Bed) - .78f) < .0002f &&
                        room.MatY > room.Floor && room.PillowY > room.MatY,
                        $"Mat or pillow in the door aisle at {tag}");
                var parts = room.Solids(plot.Walls).ToArray();
                static bool Overlap(Block a, Block b) =>
                    Abs(a.Center.X - b.Center.X) < a.Half.X + b.Half.X &&
                    Abs(a.Center.Z - b.Center.Z) < a.Half.Z + b.Half.Z;
                foreach (var part in parts)
                    Require(!Overlap(room.Bedding, part), $"Sleeping through solid at {part.Center} on {tag}");
                var furniture = new[] { room.Bench, room.Seat, room.Cupboard };
                foreach (var item in furniture.Concat(room.PublicFittings()))
                {
                    var block = item.On(h.Floor);
                    Require(parts.Count(part => Overlap(block, part)) == 1 &&
                            !ground.Clear(item.Center, item.Center, .01f, h.Plot, home) &&
                            !contacts.Clear(item.Center, block.Top - .05f, item.Center, block.Top - .05f),
                            $"Unfounded or overlapping furniture at {item.Center} on {tag}");
                }
                Point jamb = h.Door + u * .68f;
                float eye = room.Floor + 1.56f;
                if (room.Service.Grindstone.Length > 0)
                {
                    Point stone = room.Service.Spindle, n = room.Service.Grindstone.Face;
                    float axis = room.Floor + ServiceBay.SpindleHeight;
                    Require(!contacts.Clear(stone - n * .32f, axis, stone + n * .32f, axis) &&
                            contacts.Clear(stone - n * .32f, eye, stone + n * .32f, eye),
                            $"Wrong grindstone section at {tag}");
                }
                if (room.RangeSide != 0)
                {
                    Point pipe = room.Flue, axis = room.Cupboard.Face, clear = axis.Right * (room.RangeSide * .145f);
                    Point a = pipe + axis * .18f, b = pipe - axis * .13f;
                    var cupboard = room.Cupboard.On(room.Floor);
                    Require(cupboard.Contains(pipe, -.077f) &&
                            Abs(room.Cupboard.Length - room.Dresser.Length - Interior.RangeWidth) < .001f &&
                            !ground.Visible(a, eye, b, eye) && !contacts.Clear(a, eye, b, eye) &&
                            ground.Visible(a - clear, eye, b - clear, eye) && contacts.Clear(a - clear, eye, b - clear, eye),
                            $"Fitted flue or clear sight beside it lost at {tag}");
                }
                Require(ground.Visible(h.Approach, eye, room.Turn, eye) &&
                        contacts.Clear(h.Approach, eye, room.Turn, eye) &&
                        !contacts.Clear(jamb + h.Outward, eye, jamb - h.Outward, eye) &&
                        !ground.Visible(jamb + h.Outward, eye, jamb - h.Outward, eye) &&
                        !ground.Clear(h.Approach, room.Turn, .26f),
                        $"Private door or jamb lost on {tag}");
                float high = room.Lintel + .04f;
                Require(!ground.Visible(h.Approach, high, room.Turn, high) &&
                        !contacts.Clear(h.Approach, high, room.Turn, high), $"No door lintel on {tag}");
                if (plot.Use == Trade.Mill)
                {
                    var shaft = MillShaft.For(town);
                    var bearing = shaft.Pedestal.Box;
                    Require(shaft.Bearing && !parts.Contains(bearing) &&
                            MillShaft.Find(town.Drive, town.Plots, sill: h.Sill).Pedestal.Box.Equals(bearing) &&
                            room.Bench.Face.Equals(h.Outward) && h.Outward.X == 0 &&
                            (room.Bed.X - h.Door.X) * (bearing.Center.X - h.Door.X) < 0 &&
                            !ground.Clear(bearing.Center, bearing.Center, .01f, h.Plot, home) &&
                            !contacts.Clear(bearing.Center, shaft.Axle, bearing.Center, shaft.Axle),
                            $"Shaft or sleeping place on the wrong wall of {tag}");
                }
                Point inside = room.Window + room.Bench.Face * .33f;
                Point outside = room.Window - room.Bench.Face * .26f;
                void Light(float from, float to, bool open)
                {
                    Require(ground.Visible(inside, from, outside, to) == open &&
                            contacts.Clear(inside, from, outside, to) == open,
                            $"Different sight from {from} to {to} at the open casement on {tag}");
                }
                Light(eye, eye, true);
                Light(room.WindowFoot - .04f, room.WindowFoot - .04f, false);
                Light(room.WindowHead + .04f, room.WindowHead + .04f, false);
                Light(eye, room.WindowFoot - .04f, true);
                Require(!ground.Clear(inside, outside, .27f, h.Plot, home),
                        $"Walked through a window on {tag}");
                CheckRoomSound(town, steps, room, id);
                // Check the entire sweep, then move a sailor through the
                // portable fixture in real drives in both directions.
                Body sailor = new Body(h.Approach, town.Sample(h.Approach).Y, support: Support.Ground);
                void To(Point goal)
                {
                    Point a = sailor.Position, b = goal;
                    Require(ground.Clear(a, b, .315f, h.Plot, home) &&
                            contacts.Clear(a, h.Floor + .6f, b, h.Floor + .6f, .31f),
                            $"A loaded body cannot pass {a} to {b} on {tag}");
                    // One metre per second. Give no vertical assistance.
                    // The sailor drops off the pallet and sill under
                    // gravity and must regain support before the next leg.
                    int n = (int)Ceiling(a.Distance(b) * Rules.Hz);
                    for (int i = 1; i <= n + 8; i++)
                    {
                        Point p = i >= n ? b : a + (b - a) * (i / (float)n);
                        float y = ground.Floor(p, town.Sample(p), home, out var foot);
                        frame.Bodies[0] = new BodyDrive(sailor, Mechanics.SailorKg, Mechanics.SailorRadius,
                            Mechanics.SailorHeight, (p - sailor.Position) * Rules.Hz, sailor.Vertical);
                        report.Begin();
                        contacts.Solve(frame, report);
                        sailor = report.Read(BodyId.Seat0, frame.Bodies[0]);
                        bool bearing = sailor.Support != Support.None;
                        bool level = Abs(sailor.Y - y) < .001f &&
                            (foot != Footing.Indoors && foot != Footing.Threshold || sailor.On(Support.Other));
                        bool falling = sailor.Vertical < 0 && sailor.Y > y && sailor.Y - y <= .22f;
                        Require(sailor.Position.Distance(p) < .001f && (bearing ? level : falling),
                                $"Different floor at {p}, {sailor.Position} {sailor.Y:F3}/{y:F3} on {tag}");
                        if (i >= n && bearing) return;
                    }
                    throw new InvalidOperationException($"Sailor still falling at {b} on {tag}");
                }
                To(room.Turn);
                if (ServiceBay.TryGet(island, id, out var bay))
                {
                    served++;
                    Require(bay.Work == h.Work && bay.Approach.Equals(h.Approach) &&
                            bay.Turn.Equals(room.Turn) && bay.Floor == h.Floor &&
                            bay.Counter.On(h.Floor).Contains((bay.Host + bay.Caller) * .5f) &&
                            bay.Facing.Dot((bay.Caller - bay.Host).Unit) > .999f &&
                            bay.Host.Distance(bay.Caller) <= Harbor.Reach &&
                            ground.Visible(bay.Host, eye, bay.Caller, eye) &&
                            contacts.Clear(bay.Host, eye, bay.Caller, eye) &&
                            ground.Visible(bay.Turn, eye, bay.Host, eye) &&
                            contacts.Clear(bay.Turn, eye, bay.Host, eye) &&
                            !contacts.Clear(bay.Host, room.Floor + .60f, bay.Caller, room.Floor + .60f) &&
                            ground.Clear(bay.Host, bay.Host, ServiceBay.HostClearance, h.Plot, home) &&
                            (h.Work == Trade.Mill) == (bay.Grindstone.Length > 0) &&
                            (Market.For(island).ForgePlot == h.Plot) == (bay.Forge.Length > 0),
                            $"Shop closed or misplaced at {tag}");
                    To(bay.Aisle);
                    To(bay.Caller);
                    To(bay.Aisle);
                    To(bay.Turn);
                    To(bay.StaffTurn);
                    To(bay.Host);
                    To(bay.StaffTurn);
                    To(bay.Turn);
                }
                if (h.Work == Trade.Mill)
                {
                    var mill = MillShaft.For(town).Grist;
                    if (mill.Fitted)
                    {
                        Point turn = mill.Turn(room), stance = mill.Stance(room);
                        To(turn);
                        To(stance);
                        Require(stance.Distance(mill.Outlet) < Harbor.Reach &&
                                contacts.Clear(stance, eye, mill.Outlet + mill.Axis * .015f, room.Floor + .67f) &&
                                !contacts.Clear(stance, eye, mill.Center, room.Floor + .67f),
                                $"Missing working stance at the meal spout on {tag}");
                        To(turn);
                        To(room.Turn);
                    }
                }
                bool hall = h.Work == Trade.Inn && room.HalfWidth >= 5 && room.Depth >= 8;
                bool shop = h.Work == Trade.Market && room.HalfWidth >= 4.5f && room.Depth >= 7;
                Require((room.Counter.Length > 0) == (hall || shop),
                        $"Serving space disagrees with the measured bays on {tag}");
                if (hall || shop)
                {
                    Require(room.Counter.Length > 2 &&
                            (room.Hearth.Length > 0) == (h.Work == Trade.Inn) &&
                            room.Host.Distance(room.Caller) <= Harbor.Reach &&
                            room.Counter.On(h.Floor).Contains((room.Host + room.Caller) * .5f) &&
                            ground.Visible(room.Host, eye, room.Caller, eye) &&
                            contacts.Clear(room.Host, eye, room.Caller, eye) &&
                            !ground.Clear(room.Host, room.Caller, .26f, h.Plot, home),
                            $"Missing serving aisle or obstructed conversation at {tag}");
                    // A different lease removes trade fittings alone.
                    var privateLease = new Residence(h.Plot, h.Approach, h.Door, h.Outward, h.Bed,
                        h.Sill, h.Floor, Trade.Grain, h.Workplace, h.Founded, h.Residents, h.WorkMetres,
                        h.Income, h.Shortfall, h.Stores, h.Trips);
                    var privateRoom = new Interior(privateLease, plot.Walls);
                    Require(privateRoom.Counter.Length == 0 && !privateRoom.PublicFittings().Any() &&
                            privateRoom.Bedding.Equals(room.Bedding) &&
                            privateRoom.Threshold.Equals(room.Threshold) && privateRoom.Window.Equals(room.Window),
                            $"Lease moved the working light or the floor at {tag}");
                    To(room.Caller);
                    if (hall) CheckLoft(town, h, room, ground, contacts, frame, report);
                    To(room.Turn);
                    To(room.ServiceTurn);
                    To(room.Host);
                    To(room.ServiceTurn);
                    To(room.Turn);
                    if (room.Loft.Built)
                        for (int seat = 0; seat < DiningPlace.Count; ++seat)
                        {
                            var place = new DiningPlace(room, seat);
                            CheckDining(island, place, room.Floor);
                            To(place.DoorTurn);
                            To(place.Aisle);
                            To(place.End);
                            To(place.At);
                            Require(DiningPlace.AtTable(island, place.At, room.Floor, out var found) &&
                                    found.Seat.Equals(place.Seat) &&
                                    room.DiningBench(-1).On(room.Floor).Contains(place.Seat),
                                    $"No bench at {place.At} on {tag}");
                            To(place.End);
                            To(place.Aisle);
                            To(place.DoorTurn);
                            To(room.Turn);
                        }
                }
                To(h.Bed);
                Require(sailor.Y == room.MatY, $"Sailor missed pallet on {tag}");
                To(room.Turn);
                To(h.Approach);
                walk += 2 * (h.Approach.Distance(room.Turn) + room.Turn.Distance(h.Bed));
                occupied++;
            }
            Require(occupied == town.Homes.Count && occupied + vacant == town.Plots.Count &&
                    !Interior.TryGet(town, occupied, out _),
                    $"Missing or vacant room on {island.Seed}");
            int peak = DistrictChecks.Fittings(town);
            if (occupied > 0) BlockDoor(town);
            Console.WriteLine($"Interiors {island.Seed} {occupied} homes, {served} counters, {vacant} vacant, {cross} crosswise, {front} behind door, " +
                              $"{damp} moved with reversed wind, {changedWall} over .5 m, {walk:F1} m both ways, {peak} tris peak");
        }

        static void WalkVacancy(ISettlement town, Plot plot, Interior room, Ground ground,
                                Journey.SurveyContacts contacts, MotionFrame frame, ContactReport report)
        {
            var doorside = plot.Door;
            var inside = plot.Walls.Center;
            float eye = room.Floor + 1.56f;
            string tag = $"empty {plot.Use} at {doorside} on {town.Seed}";
            Require(ground.Visible(doorside, eye, inside, eye) &&
                    contacts.Clear(doorside, eye, inside, eye) &&
                    contacts.Clear(doorside, room.Floor + .6f, inside, room.Floor + .6f, .31f) &&
                    !contacts.Clear(doorside, room.Lintel + .05f, inside, room.Lintel + .05f),
                    $"Lost the open way into {tag}");
            var body = new Body(doorside, town.Sample(doorside).Y, support: Support.Ground);
            foreach (Point goal in new[] { inside, doorside })
            {
                Point start = body.Position;
                int steps = (int)Ceiling(start.Distance(goal) * Rules.Hz);
                for (int i = 1; i <= steps + 8; i++)
                {
                    Point p = i >= steps ? goal : start + (goal - start) * (i / (float)steps);
                    frame.Bodies[0] = new BodyDrive(body, Mechanics.SailorKg, Mechanics.SailorRadius,
                        Mechanics.SailorHeight, (p - body.Position) * Rules.Hz, body.Vertical);
                    report.Begin();
                    contacts.Solve(frame, report);
                    body = report.Read(BodyId.Seat0, frame.Bodies[0]);
                    Require(body.Position.Distance(p) < .001f, $"Blocked at {p} through {tag}");
                }
                float y = goal.Equals(inside) ? room.Floor : town.Sample(goal).Y;
                Require(body.Support != Support.None && Abs(body.Y - y) < .001f,
                        $"Lost the floor at {goal} in {tag}, {body.Y:F3}/{y:F3}");
            }
        }
    }
}
