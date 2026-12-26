using System;
using System.Collections.Generic;
using Labyrinth.Contracts;

namespace Labyrinth.Life
{
    // The rest of each household. The chart counts the mouths, the room says
    // whether another bed can be unrolled on its floor, and age, trade, hour
    // and weather decide what somebody does between waking and dusk. Guests
    // at an operating inn can share the kitchen's surplus drinking water.
    public sealed partial class Village
    {
        internal enum Pastime : byte { Mend, Sweep, Doorstep, Tavern, Angle, Talk, Play, Fetch }

        internal readonly struct Haunt
        {
            public readonly Pastime Kind;
            public readonly Point At, Facing; // where they stand or sit, and what they turn to
            public readonly int Family;       // only this household, or anybody
            public Haunt(Pastime kind, Point at, Point facing, int family)
            {
                Kind = kind; At = at; Facing = facing; Family = family;
            }
        }

        const int Linger = 100 * Hz; // after dusk, for whoever sits by the tavern lanterns
        const float Romp = 3.3f;   // children keep about this far around their ground
        readonly int households;
        readonly List<Haunt> haunts = new List<Haunt>();
        internal IReadOnlyList<Haunt> Haunts => haunts;
        internal int Households => households;

        readonly struct Relative
        {
            public readonly int Family, Age;
            public readonly Home Home;
            public readonly Point Headward;
            public Relative(int family, int age, Home home, Point headward)
            {
                Family = family; Age = age; Home = home; Headward = headward;
            }
        }

        // Partners, their children and the odd grandparent.
        static int AgeOf(ulong seed, int family, int place)
        {
            ulong born = Rules.Stream(Rules.Stream(seed, 0x4b494e), (ulong)(family * 4 + place));
            int head = new Identity(seed, family).Age;
            if (place == 1) return Math.Clamp(head - 6 + (int)(Rules.Stream(born, 1) % 13), 19, 78);
            return head < 62 && Rules.Unit(born, 2) < .72f
                ? 6 + (int)(Rules.Stream(born, 3) % 10) : Math.Clamp(head + 24 + (int)(Rules.Stream(born, 4) % 9), 62, 81);
        }

        List<Relative> Kin(ISettlement town, int most)
        {
            var kin = new List<Relative>();
            var shaft = MillShaft.For(town);
            for (int i = 0; i < town.Homes.Count; i++)
            {
                var lease = town.Homes[i];
                if (Interior.Issued(lease)) continue;
                var home = new Home(lease, island);
                // What stands outside against a wall can still shut a corner of the
                // room, so ask the ground the same thing a walker will ask it.
                // Out and in, for it lets anybody out of a tight spot but not into one.
                bool Open(Point at)
                {
                    var own = new Home(home, at);
                    return ground.Clear(at, home.Turn, Shoulder, home.Plot, own) && ground.Clear(home.Turn, at, Shoulder, home.Plot, own);
                }
                foreach (var (bed, headward) in Beds(lease, home, new Interior(lease, home.Walls, Market.For(island).ForgePlot), Open, shaft))
                    if (kin.Count < most)
                        kin.Add(new Relative(i, AgeOf(island.Seed, i, 1 + Place(kin, i)), new Home(home, bed), headward));
            }
            return kin;
        }

        static int Place(List<Relative> kin, int family)
        {
            int n = 0;
            foreach (var k in kin) if (k.Family == family) n++;
            return n;
        }

        // Unroll a mat clear of the walls, the furniture and the other mats,
        // with nobody asleep in the way from the door to another bed.
        internal static List<(Point Bed, Point Headward)> Beds(in Residence lease, in Home home, in Interior room,
                                                                    Func<Point, bool> open, MillShaft shaft = default)
        {
            var found = new List<(Point, Point)>();
            Point n = home.Outward, u = n.Right, door = home.Door;
            float half = MathF.Abs(home.Walls.Half.Dot(u)), depth = 2 * MathF.Abs(home.Walls.Half.Dot(n));
            float middle = (home.Walls.Center - door).Dot(u);
            const float wall = .30f, gap = .05f, pass = .64f;
            var taken = new List<(float X, float Z, float Hx, float Hz)>();
            void Take(Block b)
            {
                Point at = b.Center - door;
                taken.Add((at.Dot(u), -at.Dot(n), MathF.Abs(b.Half.Dot(u)), MathF.Abs(b.Half.Dot(n))));
            }
            Take(home.Bedding); Take(room.Bench.On(home.Floor)); Take(room.Seat.On(home.Floor)); Take(room.Cupboard.On(home.Floor));
            foreach (var piece in room.PublicFittings()) Take(piece.On(home.Floor));
            if (room.Loft.Built) Take(room.Loft.Flight);
            if (lease.Work == Trade.Mill && shaft.Grist.Fitted)
            {
                Take(shaft.Pedestal.Box);
                Take(shaft.Grist.Pit.Box);
                Take(shaft.Grist.Frame.Box);
            }
            var ways = new List<(Point From, Point To)> { (door, home.Turn), (home.Turn, home.Bed) };
            if (room.Counter.Length > 0)
            {
                ways.Add((home.Turn, room.Caller));
                ways.Add((home.Turn, room.ServiceTurn));
                ways.Add((room.ServiceTurn, room.Host));
            }
            var shop = room.Service;
            if (shop.Fitted)
            {
                Take(shop.Standing);
                ways.Add((shop.Turn, shop.Aisle));
                ways.Add((shop.Aisle, shop.Caller));
                ways.Add((shop.Turn, shop.StaffTurn));
                ways.Add((shop.StaffTurn, shop.Host));
            }
            for (int mouth = 1; mouth < lease.Residents; mouth++)
            {
                float best = float.NegativeInfinity;
                Point bed = default, headward = default;
                for (int turn = 0; turn < 4; turn++)
                {
                    Point axis = turn == 0 ? -n : turn == 1 ? u : turn == 2 ? -u : n;
                    bool across = MathF.Abs(axis.Dot(u)) > .5f;
                    float hx = .5f * (across ? Interior.MatLength : Interior.MatWidth), hz = .5f * (across ? Interior.MatWidth : Interior.MatLength);
                    for (float z = wall + hz; z <= depth - wall - hz + .001f; z += .08f)
                    for (float x = middle - half + wall + hx; x <= middle + half - wall - hx + .001f; x += .08f)
                    {
                        bool clear = true;
                        foreach (var t in taken)
                            clear &= MathF.Abs(x - t.X) >= hx + t.Hx + gap || MathF.Abs(z - t.Z) >= hz + t.Hz + gap;
                        if (!clear) continue;
                        Point at = door + u * x - n * z;
                        foreach (var (from, to) in ways) clear &= Beside(from, to, at) >= pass;
                        foreach (var (other, _) in found) clear &= Beside(home.Turn, at, other) >= pass;
                        clear &= Beside(home.Turn, at, home.Bed) >= pass;
                        if (shop.Fitted) clear &= Beside(home.Turn, at, shop.Host) >= .75f;
                        // Far from the draught of the door, along a wall.
                        float score = z + .5f * MathF.Abs(x - middle) - .01f * turn;
                        if (!clear || score <= best || !open(at)) continue;
                        best = score; bed = at; headward = axis;
                    }
                }
                if (best == float.NegativeInfinity) break;
                found.Add((bed, headward));
                ways.Add((home.Turn, bed));
                Take(Mat(bed, headward, home.Floor));
            }
            return found;
        }

        static Block Mat(Point bed, Point headward, float floor) =>
            new Block(bed, new Point(MathF.Abs(headward.X) * Interior.MatLength + MathF.Abs(headward.Z) * Interior.MatWidth,
                                     MathF.Abs(headward.Z) * Interior.MatLength + MathF.Abs(headward.X) * Interior.MatWidth) * .5f, floor);

        internal static float Beside(Point from, Point to, Point at)
        {
            Point way = to - from;
            float t = way.Squared < 1e-6f ? 0 : Rules.Clamp((at - from).Dot(way) / way.Squared, 0, 1);
            return at.Distance(from + way * t);
        }

        void Settle(List<Relative> kin)
        {
            // A trade says how somebody works. How they walk is up to their legs.
            for (int id = 0; id < households; id++)
            {
                ref Mind m = ref minds[id];
                float legs = people[id].Identity.Height / 1.70f;
                m.Stride *= legs * (.96f + .08f * Rules.Unit(m.Random, 9));
                m.Pace *= MathF.Sqrt(legs) * (.95f + .10f * Rules.Unit(m.Random, 10));
            }
            for (int k = 0; k < kin.Count; k++)
            {
                int id = households + k;
                var who = kin[k];
                ulong random = Rules.Stream(island.Seed, 0x6b000 + (ulong)id);
                var self = new Identity(island.Seed, id, who.Age);
                float legs = self.Height / 1.70f;
                ref Resident r = ref people[id];
                r = new Resident
                {
                    Id = id, Identity = self, Home = who.Home, Occupation = settlement.Homes[who.Family].Work, Role = MarketRole.None,
                    CapacityKg = who.Age < 16 ? 2 : who.Age > 62 ? 3 : 8, Job = Job.Sleep, Destination = who.Home.Bed,
                    Curiosity = who.Age < 16 ? 9 : 3 + (int)(Rules.Stream(random, 3) % 5), Patience = .65f + .7f * Rules.Unit(random, 79),
                    Motion = new Motion
                    {
                        Position = who.Home.Bed, Y = who.Home.Floor, Yaw = who.Headward.Yaw, Phase = Rules.Unit(random, 7),
                        Gaze = who.Home.Bed + who.Headward, Surface = Footing.Indoors, Pressure = 1
                    }
                };
                var head = minds[who.Family];
                minds[id] = new Mind
                {
                    Random = random, Stride = 1.18f * legs * (.96f + .08f * Rules.Unit(random, 9)), Family = who.Family, Headward = who.Headward,
                    Pace = (who.Age > 62 ? .82f : who.Age < 16 ? 1.22f : 1.02f + .22f * Rules.Unit(random, 5)) * MathF.Sqrt(legs),
                    Tempo = .92f + .16f * Rules.Unit(random, 6),
                    // The householder gets the door to themselves first.
                    Wake = head.Wake + (int)(Hz * (7 + 8 * Place(kin.GetRange(0, k), who.Family) + 9 * Rules.Unit(random, 8)))
                };
            }
        }

        // Where a day can be spent. All of it follows from the places the
        // chart already has: doors, the landing, the tavern, open ground.
        void FindHaunts(List<Relative> kin)
        {
            Port p = island.Port;
            // Issued checkpoints address the original gathering places by index.
            var street = p.Harbor.Bays == Harbor.IssuedBays ? null : new Conversation(settlement, ground);
            var kept = new List<(Point At, float Room)>
            {
                (p.Seller, 1.2f), (p.Counter, 1.5f), (p.Landing, 2.1f), (p.Market, .9f), (ground.Well.Stance, 1.4f), (p.Exit, 1.2f)
            };
            foreach (var h in settlement.Homes) { kept.Add((h.Approach, 1.05f)); kept.Add((h.Workplace, .9f)); }
            bool Free(Point at, float room)
            {
                if (!ground.Dry(at, Shoulder + .10f)) return false;
                foreach (var (other, space) in kept) if (at.Distance(other) < space) return false;
                foreach (var h in haunts) if (at.Distance(h.At) < room) return false;
                return true;
            }
            bool Within(Point at) => search.Metres(at, settlement.Homes[0].Approach, .5f, Shoulder) < 900;
            bool Offer(Pastime kind, Point at, Point facing, int family = -1, float room = .85f)
            {
                // Take a step aside for a post or a puddle, no more.
                for (int i = 0; i < 9; i++)
                {
                    Point spot = i == 0 ? at : at + Point.Forward(i * MathF.PI / 4) * .45f;
                    if (street != null && kind == Pastime.Tavern && !street.Stance(spot, out _)) continue;
                    if (!Free(spot, room) || !Within(spot)) continue;
                    haunts.Add(new Haunt(kind, spot, facing, family));
                    return true;
                }
                return false;
            }

            int fishers = 0, children = 0;
            foreach (var k in kin)
            {
                if (settlement.Homes[k.Family].Work == Trade.Fish) fishers++;
                if (k.Age < 16) children++;
            }
            int last = -1;
            foreach (var k in kin)
            {
                if (k.Family == last) continue;
                last = k.Family;
                var home = k.Home;
                Point n = home.Outward, u = n.Right;
                int side = Rules.Unit(island.Seed, 0x6b800 + (ulong)k.Family) < .5f ? -1 : 1;
                if (!Offer(Pastime.Doorstep, home.Approach + u * (1.35f * side) - n * .12f, home.Approach + u * (.9f * side) + n * 5, k.Family))
                    Offer(Pastime.Doorstep, home.Approach - u * (1.35f * side) - n * .12f, home.Approach - u * (.9f * side) + n * 5, k.Family);
                Offer(Pastime.Sweep, home.Approach + n * .75f - u * (.95f * side), home.Approach + n * .6f + u * (.6f * side), k.Family);
                var lease = settlement.Homes[k.Family];
                Point yard = ground.Stand(lease.Workplace, lease.Approach - lease.Workplace, Shoulder + Basket, 1.6f);
                if (lease.WorkMetres < 320 && ground.Dry(yard, Shoulder) && yard.Distance(home.Approach) > 6 &&
                    search.Metres(yard, home.Approach, .4f, Shoulder + Basket) < 500)
                    haunts.Add(new Haunt(Pastime.Fetch, yard, lease.Workplace, k.Family));
            }

            // Nets hang over knees where the boats come in.
            Point inland = (p.Center - p.Landing).Unit, beach = inland.Right;
            for (int i = 0, set = 0; i < 12 && set < Math.Min(4, fishers); i++)
            {
                int side = i % 2 == 0 ? 1 : -1;
                Point at = p.Landing + beach * (side * (3.1f + .85f * (i / 2))) + inland * (1.5f + 1.1f * (i / 2 % 2));
                if (Offer(Pastime.Mend, at, at - inland * 2 - beach * (side * 1.2f))) set++;
            }
            // Whoever fishes for supper wants a dry foot and deep water a cast away.
            for (int i = 0, set = 0; i < 26 && set < 3; i++)
            for (int side = -1; side <= 1 && set < 3; side += 2)
            {
                Point along = p.Landing + beach * (side * (7 + 1.6f * i));
                for (float back = 9; back > -7; back -= .7f)
                {
                    Point at = along + inland * back, water = at - inland * 2.4f;
                    if (island.Sample(water).Depth < .28f) continue;
                    if (!Offer(Pastime.Angle, at + inland * .35f, at - inland * 6, -1, 4.5f)) continue;
                    set++;
                    break;
                }
            }
            // Gather outside while someone is crossing the tavern threshold.
            int inn = Busiest(settlement, Trade.Inn);
            if (inn >= 0)
            {
                var tavern = new Home(settlement.Homes[inn], island);
                int beforeYard = haunts.Count;
                for (int ring = 0; ring < 4; ring++)
                {
                    int side = ring % 2 == 0 ? 1 : -1;
                    Point middle = tavern.Approach + tavern.Outward * (1.35f + 1.9f * (ring / 2)) + tavern.Outward.Right * (side * 2.35f);
                    float yaw = tavern.Outward.Yaw + side * .5f;
                    for (int seat = 0; seat < 3; seat++)
                        Offer(Pastime.Tavern, middle + Point.Forward(yaw + seat * 2.094f) * .92f, middle,
                              room: street == null ? .85f : 1.25f);
                }
                // On a steep street a guest may have to look farther along
                // the frontage for a place to wait in sight of the door.
                if (street != null && haunts.Count - beforeYard < 2)
                    for (int side = -1; side <= 1; side += 2)
                    for (int i = 0; i < 18; i++)
                    {
                        Point at = tavern.Approach + tavern.Outward * (.95f * (i % 6)) +
                                   tavern.Outward.Right * (side * (2.55f + 1.3f * (i / 6)));
                        if (Offer(Pastime.Tavern, at, tavern.Door, room: 1.25f)) break;
                    }
                // A doorway without a yard still serves the table indoors.
                // In that case offer the walk inside, never a stool in the lane.
                if (street != null && haunts.Count == beforeYard && hall != null)
                    haunts.Add(new Haunt(Pastime.Tavern, hall.Room.Turn, hall.Room.Table.Center, -1));
            }
            if (street != null) FindConversations(street, kin.Count, Free, Within);
            else for (int i = 0; i < 8; i++)
            {
                Point middle = p.Center + Point.Forward(i * .785f + 3 * Rules.Unit(island.Seed, 0x6b900)) * (2.6f + .7f * (i % 3));
                Point apart = Point.Forward(i * 2.4f) * .52f;
                if (!Free(middle + apart, 1.2f) || !Free(middle - apart, 1.2f) || !Within(middle + apart) || !Within(middle - apart)) continue;
                haunts.Add(new Haunt(Pastime.Talk, middle + apart, middle - apart, -1));
                haunts.Add(new Haunt(Pastime.Talk, middle - apart, middle + apart, -1));
            }
            if (children == 0) return;
            // Room to run, near home and off the trodden way.
            float most = float.NegativeInfinity;
            Point green = default;
            for (int i = 0; i < 240; i++)
            {
                Point at = p.Center + Point.Forward(i * 2.39996f) * (3 + 1.55f * MathF.Sqrt(i));
                float y = ground.Height(at), rough = 0;
                bool open = Free(at, 1.5f);
                for (int j = 0; j < 8 && open; j++)
                {
                    Point rim = at + Point.Forward(j * MathF.PI / 4) * Romp;
                    open = ground.Dry(rim, Shoulder) && ground.Clear(at, rim, Shoulder);
                    rough = MathF.Max(rough, MathF.Abs(ground.Height(rim) - y));
                }
                if (!open || rough > 1.1f) continue;
                float score = -at.Distance(p.Center) * .1f - 2 * rough - 2 * island.Sample(at).Wear;
                if (score <= most || !Within(at)) continue;
                most = score; green = at;
            }
            if (most > float.NegativeInfinity)
                for (int i = 0; i < Math.Min(5, children + 1); i++)
                    haunts.Add(new Haunt(Pastime.Play, green + Point.Forward(i * 1.257f) * 1.3f, green, -1));
        }

        static Job Pose(Pastime kind) => kind switch
        {
            Pastime.Mend => Job.Mend, Pastime.Sweep => Job.Sweep, Pastime.Doorstep => Job.Sit,
            Pastime.Tavern => Job.Drink, Pastime.Angle => Job.Angle, _ => Job.Rest
        };

        static bool Seated(Job job) => job is Job.Mend or Job.Sit or Job.Drink;

        // How much this person feels like it, now.
        float Fancy(in Resident r, Pastime kind)
        {
            int age = r.Identity.Age;
            bool child = age < 16, old = age > 62, fisher = r.Occupation == Trade.Fish;
            float evening = Rules.Clamp((Clock - (Rules.Dusk - 170 * Hz)) / (60f * Hz), 0, 1);
            float wet = Rules.Clamp((Weather.Rain - .35f) * 2.5f, 0, 1);
            float fancy = kind switch
            {
                Pastime.Mend => child || !fisher ? 0 : 2.1f,
                Pastime.Sweep => child ? .5f : r.Occupation == Trade.Inn ? 1.5f : 1,
                Pastime.Doorstep => child ? .3f : old ? 1.7f : .5f,
                Pastime.Tavern => child ? 0 : (old ? 1.1f : .45f) + 2.3f * evening,
                Pastime.Angle => child ? .8f : fisher ? 1.1f : old ? 1 : .45f,
                Pastime.Talk => child ? .2f : 1.15f,
                Pastime.Play => child ? 3 : 0,
                Pastime.Fetch => child ? .5f : old ? .3f : 1.6f,
                _ => 0
            };
            bool work = kind is Pastime.Mend or Pastime.Sweep or Pastime.Fetch;
            if (work) fancy *= 1 - .75f * evening;
            // Rain clears the square. A doorstep has eaves and the tavern a jug.
            return fancy * (1 - wet * (kind == Pastime.Doorstep ? 0 : kind == Pastime.Tavern ? .3f : kind is Pastime.Fetch or Pastime.Angle ? .4f : .9f));
        }

        int Curfew(in Resident r) => r.Identity.Age < 16 ? Rules.Dusk - 25 * Hz : Rules.Dusk + Linger;

        // Streets wind. Allow for that and for a queue at the gate.
        bool Homeward(in Resident r, Mind m, Point from, float spare) =>
            Clock + (from.Distance(r.Home.Approach) * 1.7f / (m.Pace * m.Tempo) + spare) * Hz >= Curfew(r);

        void Wander(ref Resident r, Mind m)
        {
            m.Random = Rules.Stream(m.Random, 0x6b2);
            int chosen = -1;
            float best = .05f, pace = m.Pace * m.Tempo;
            for (int i = 0; i < haunts.Count; i++)
            {
                var h = haunts[i];
                if (i == m.Haunt || h.Family >= 0 && h.Family != m.Family) continue;
                float fancy = Fancy(r, h.Kind);
                if (fancy <= 0) continue;
                bool taken = false, company = false;
                for (int j = households; j < people.Length && !taken; j++)
                {
                    int theirs = j == r.Id ? -1 : minds[j].Haunt;
                    taken = theirs == i;
                    company |= theirs >= 0 && haunts[theirs].Kind == h.Kind && haunts[theirs].At.Distance(h.At) < 2.4f;
                }
                float walk = r.Position.Distance(h.At) * 1.5f / pace;
                if (taken || Homeward(r, m, h.At, walk * (h.Kind == Pastime.Fetch ? 2 : 1) + 15)) continue;
                // Nobody talks to themselves for long, or drinks alone by choice.
                if (company && h.Kind is Pastime.Talk or Pastime.Tavern or Pastime.Play) fancy *= company ? 1.8f : 1;
                float score = fancy * (.55f + .9f * Rules.Unit(m.Random, (ulong)i)) - walk * .011f;
                if (score <= best) continue;
                best = score; chosen = i;
            }
            m.Haunt = chosen;
            if (chosen < 0) { Assign(ref r, m, Errand.Return); return; }
            Assign(ref r, m, Errand.Pastime, haunts[chosen].At);
        }

        int Spell(Pastime kind, Mind m)
        {
            var (least, more) = kind switch
            {
                Pastime.Mend => (60, 80), Pastime.Sweep => (22, 26), Pastime.Doorstep => (45, 70), Pastime.Tavern => (55, 80),
                Pastime.Angle => (70, 110), Pastime.Talk => (20, 26), Pastime.Play => (50, 70), _ => (4, 3)
            };
            return Hz * least + (int)(m.Random % (ulong)(Hz * more));
        }

        void Abide(ref Resident r, Mind m, bool dawn)
        {
            if (dawn) m.Up = false;
            m.Fatigue = r.Moving ? Math.Min(65535, m.Fatigue + 1 + r.LoadKg / 5) : Math.Max(0, m.Fatigue - 3);
            r.Fatigue = Rules.Clamp(m.Fatigue / 18000f, 0, 1);
            Pass(ref r, m);
            if (r.Job != Job.Greet || m.Glance > 0) m.LastSeen = 0;
            // The idle family's phase tracks a familiar neighbour's
            // question. A walking greeting keeps its own footfall phase.
            if (r.Job == Job.Greet && !r.Moving)
                r.Motion.Phase = m.LastSeen > 0 && m.Partner == m.Familiar && Tick >= m.LastSeen
                    ? MathF.Min(.999f, (Tick - m.LastSeen) / (float)AnswerDelay(r)) : 0;
            r.Metres += r.Position.Distance(before[r.Id].Position);
        }

        // One door, one narrow turn behind it. Whoever would meet somebody
        // of their own house there lets them through first.
        bool Doorway(in Resident r, Mind m, bool leaving)
        {
            int owner = r.Id < households ? r.Id : m.Family;
            if (hall != null && r.Home.Plot == hall.Home.Plot && Crossing(r)) return true;
            for (int i = 0; i < people.Length; i++)
            {
                if (i == r.Id || i != owner && minds[i].Family != owner) continue;
                ref readonly var mate = ref people[i];
                if (mate.Errand == Errand.Leave) return true;
                if (leaving && (mate.Errand == Errand.Bed && mate.Position.Distance(mate.Home.Bed) > .06f ||
                                mate.Errand == Errand.Return && mate.Position.Distance(mate.Home.Approach) < 2.2f)) return true;
            }
            return false;
        }

        // Whoever has started down the single indoor turn gets out
        // first. The returning householder has to yield here too.
        bool HomeAgain(ref Resident r, Mind m)
        {
            if (r.Position.Distance(r.Home.Approach) < 2.2f && Doorway(r, m, leaving: false))
            {
                WaitInYard(ref r, m);
                return false;
            }
            return Walk(ref r, m, r.Home.Approach, .045f);
        }

        void Pass(ref Resident r, Mind m)
        {
            if (r.Errand == Errand.Bed)
            {
                if (!Walk(ref r, m, r.Home.Bed, .05f, true)) return;
                bool rising = !m.Up && Clock >= m.Wake && Clock < Rules.Dusk / 2;
                if (m.Up && m.Work > 0) m.Work--;
                // Get back on both feet during the last part of a
                // break. If the turn was occupied and they sat down
                // again, allow the same rise after the way clears.
                const int stand = Hz + 4;
                bool outing = m.Up && Clock < Curfew(r) - 100 * Hz;
                bool clear = (rising || outing && m.Work == 0) && !Doorway(r, m, leaving: true);
                if (clear && r.Posture == Job.Sit) m.Work = stand;
                if (outing && m.Work is > 0 and <= stand)
                {
                    Pause(ref r, m, Job.Rest, r.Position + m.Headward);
                    r.Motion.Phase = 0;
                    return;
                }
                if (clear)
                {
                    m.Up = true;
                    Assign(ref r, m, Errand.Leave, r.Home.Approach);
                    if (rising) Cue(Source.Resident, r.Id, LifeCue.Wake, r.Motion);
                }
                else
                {
                    bool sleeping = (Clock >= Rules.Dusk || !m.Up) && Point.Forward(r.Yaw).Dot(m.Headward) > .9998f;
                    OnBedding(ref r, m, sleeping, m.Headward);
                    return;
                }
            }
            if (r.Errand == Errand.Leave)
            {
                if (Walk(ref r, m, r.Home.Approach, .046f, true)) { Wander(ref r, m); return; }
                // Whoever cannot get out of bed must not keep the others in.
                if (m.Path.Stalled < 20 * Hz || r.Position.Distance(r.Home.Bed) > .2f) return;
                Assign(ref r, m, Errand.Bed, r.Home.Bed);
                m.Work = 60 * Hz;
                return;
            }
            if (VisitHall(ref r, m)) return;
            // A greeting can be answered from a stool. When a shoulder
            // actually presses in, get up and look for a quieter spot.
            if (Seated(r.Job) && r.Errand == Errand.Pastime)
            {
                if (GiveWay(ref r, m)) { Wander(ref r, m); return; }
                if (m.Glance == 0 && Tick >= m.Cooldown && (Tick + (ulong)r.Id * 3) % 7 == 0) Notice(ref r, m);
                if (m.Glance > 0) m.Glance--;
            }
            else if (React(ref r, m)) return;
            if (r.Errand == Errand.Return)
            {
                if (!HomeAgain(ref r, m)) return;
                Assign(ref r, m, Errand.Bed, r.Home.Bed);
                m.Work = 30 * Hz; // a rest and a bite before going out again
                return;
            }
            if (r.LoadKg == 0 && (Tick + (ulong)r.Id) % Hz == 0 && Homeward(r, m, r.Position, 4))
            {
                m.Haunt = -1;
                Assign(ref r, m, Errand.Return);
                return;
            }
            var haunt = haunts[m.Haunt];
            if (haunt.Kind == Pastime.Play && m.Work > 0) { Chase(ref r, m, haunt); return; }
            bool laden = r.LoadKg > 0;
            if (!Walk(ref r, m, r.Destination, laden ? .55f : haunt.Kind == Pastime.Fetch ? .5f : .06f))
            {
                // A way that stays shut is not worth a whole morning.
                if (m.Path.Stalled < 8 * Hz) return;
                r.Misses++;
                if (laden)
                {
                    // Put it down, and come back for it another day.
                    Cue(Source.Resident, r.Id, LifeCue.Miss, r.Motion, 0, r.LoadKg, r.Load);
                    r.Load = Goods.None;
                    r.LoadKg = 0;
                }
                Wander(ref r, m);
                return;
            }
            if (laden)
            {
                Cue(Source.Resident, r.Id, LifeCue.Deliver, r.Motion, .5f, r.LoadKg, r.Load);
                r.Load = Goods.None;
                r.LoadKg = 0;
                r.Deliveries++;
                Wander(ref r, m);
                return;
            }
            if (m.Work == 0) m.Work = Spell(haunt.Kind, m);
            switch (haunt.Kind)
            {
                case Pastime.Talk:
                    Converse(ref r, m, haunt);
                    break;
                case Pastime.Fetch:
                    Pause(ref r, m, Job.Tend, haunt.Facing);
                    break;
                default:
                    // Wait outside a fitted kitchen with empty hands.
                    // Notice already handles a neighbour in sight here.
                    bool waiting = haunt.Kind == Pastime.Tavern && hall != null;
                    Pause(ref r, m, waiting ? Job.Sit : Pose(haunt.Kind), haunt.Facing);
                    if (m.Glance > 0) r.Motion.Gaze = m.Attention;
                    if (haunt.Kind == Pastime.Sweep && m.Work % (2 * Hz) == 0)
                        Cue(Source.Resident, r.Id, LifeCue.Work, r.Motion, .16f);
                    if (!waiting && haunt.Kind == Pastime.Tavern) Chatter(r, m, .22f);
                    break;
            }
            if (--m.Work > 0) return;
            if (haunt.Kind != Pastime.Fetch) { Wander(ref r, m); return; }
            r.Load = r.Occupation switch { Trade.Fish => Goods.Fish, Trade.Grain or Trade.Garden => Goods.Grain, _ => Goods.Meal };
            r.LoadKg = r.CapacityKg;
            Cue(Source.Resident, r.Id, LifeCue.Collect, r.Motion, .45f, r.LoadKg, r.Load);
            Assign(ref r, m, Errand.Pastime, r.Home.Approach);
        }

        // A conversation needs the other end of this particular meeting
        // place. Someone passing, carrying goods or already turning away
        // cannot take the other side of a question.
        static bool Waiting(in Resident r, Point at) =>
            r.Errand == Errand.Pastime && r.LoadKg == 0 && !r.Moving &&
            r.Job is Job.Greet or Job.Rest && r.Destination.Equals(at) && r.Position.Distance(at) < .12f;

        int Companion(in Resident r, in Haunt haunt)
        {
            for (int i = households; i < before.Length; ++i)
            {
                ref readonly var p = ref before[i];
                if (i == r.Id || !Waiting(p, haunt.Facing)) continue;
                if (ground.Visible(r.Position, r.Y + .86f * r.Identity.Height, p.Position,
                                   p.Y + .86f * p.Identity.Height)) return i;
            }
            return -1;
        }

        static bool Attends(in Resident a, in Resident b)
        {
            Point to = b.Position - a.Position;
            return a.Gaze.Distance(b.Position) < .34f && Point.Forward(a.Yaw).Dot(to) > .82f * to.Length;
        }

        static ulong AnswerDelay(in Resident r) => (ulong)MathF.Round(Hz * (.74f + .15f * r.Patience));

        static void Attend(Mind m, in Resident other, ulong until)
        {
            m.Partner = other.Id;
            m.Attention = other.Position;
            m.Cooldown = until;
        }

        void Converse(ref Resident r, Mind m, in Haunt haunt)
        {
            int id = Companion(r, haunt);
            if (id < 0)
            {
                m.LastSeen = 0;
                Pause(ref r, m, Job.Rest, haunt.Facing);
                return;
            }

            ref readonly var neighbour = ref before[id];
            Pause(ref r, m, Job.Greet, neighbour.Position);
            if (!Attends(r, neighbour) || !Attends(neighbour, r))
            {
                m.LastSeen = 0;
                return;
            }

            // For a family member LastSeen records when a neighbour spoke
            // to them here. Keep the tick across a save. The speaker's
            // 0.57–0.76 s phrase leaves a short gap before an answer.
            if (m.LastSeen > 0)
            {
                ulong delay = AnswerDelay(r);
                if (m.Partner != id || Tick < m.LastSeen || Tick - m.LastSeen > delay) m.LastSeen = 0;
                else if (Tick - m.LastSeen == delay)
                {
                    m.LastSeen = 0;
                    m.Familiar = id;
                    Sound(Source.Resident, r.Id, LifeCue.Greet, r.Position, r.Y + .86f * r.Identity.Height, .26f);
                }
                return;
            }

            // The other resident may already have turned to a new
            // stimulus since this tick's shared observation.
            Mind other = minds[id];
            if (other.Glance > 0 || other.LastSeen > 0 || m.Familiar == id && Tick < m.Cooldown ||
                Rules.Stream(m.Random, Tick) % (ulong)(6 * Hz) != 0) return;
            float breath = m.Familiar == id ? .34f : .42f;
            Sound(Source.Resident, r.Id, LifeCue.Greet, r.Position, r.Y + .86f * r.Identity.Height, breath);
            ulong pause = Tick + (ulong)MathF.Round(Hz * (2.3f + r.Patience));
            m.Familiar = id;
            Attend(m, neighbour, pause);
            Attend(other, r, pause);
            other.LastSeen = Tick;
        }

        void Chatter(in Resident r, Mind m, float strength)
        {
            if (Rules.Stream(m.Random, Tick) % (ulong)(6 * Hz) == 0) Cue(Source.Resident, r.Id, LifeCue.Greet, r.Motion, strength);
        }

        // Run at whoever is nearest, or off across the green when they get close.
        void Chase(ref Resident r, Mind m, in Haunt haunt)
        {
            m.Work--;
            float pace = MathF.Min(2.5f, 1.75f * m.Pace);
            if (m.Unload > 0) { m.Unload--; Pause(ref r, m, Job.Rest, r.Destination); }
            else if (Travel(Source.Resident, r.Id, ref r.Motion, m.Path, r.Destination, .3f, pace, 1.35f * m.Stride) || m.Path.Stalled > Hz)
            {
                m.Random = Rules.Stream(m.Random, 0x6b3);
                m.Unload = m.Random % 3 == 0 ? (int)(m.Random % (2 * Hz)) : 0;
                Point run = haunt.Facing + Point.Forward(6.283f * Rules.Unit(m.Random, 1)) * (Romp * MathF.Sqrt(Rules.Unit(m.Random, 2)));
                for (int i = households; i < before.Length; i++)
                    if (i != r.Id && minds[i].Haunt >= 0 && haunts[minds[i].Haunt].Kind == Pastime.Play && minds[i].Work > 0 && Rules.Unit(m.Random, (ulong)i) < .5f)
                    {
                        Point back = before[i].Position + (r.Position - before[i].Position).Unit * .8f;
                        if (back.Distance(haunt.Facing) < Romp) run = back;
                        break;
                    }
                if (ground.Dry(run, Shoulder)) r.Destination = run;
                m.Path.Reset();
                Chatter(r, m, .5f);
            }
            else r.Job = Job.Walk;
            if (m.Work <= 0) { m.Unload = 0; Wander(ref r, m); }
        }
    }
}
