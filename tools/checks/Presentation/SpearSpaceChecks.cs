using System;
using System.Collections.Generic;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using Labyrinth.Player;
using Labyrinth.Rendering;
using V = System.Numerics.Vector3;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        sealed class GuardCourt : IIsland
        {
            public bool Davits;
            public ulong Seed => 4;
            public Geography Frame => new Geography(default, new Point(0, 1));
            public Port Port => new Port(default, new Point(-32, -24), default, default, default,
                default, default, default, default, default, Supplier.Shop, 1, 1, true, davits: Davits);
            public IReadOnlyList<Block> Walls { get; } = new[] { new Block(new Point(12, 12), new Point(.1f, 3), 4) };
            public IReadOnlyList<Plot> Plots => Array.Empty<Plot>();
            public IReadOnlyList<Stem> Trees => Array.Empty<Stem>();
            public IReadOnlyList<Point> Road => Array.Empty<Point>();
            public Farm Farm => default;
            public Climate Climate => default;
            public Surface Sample(Point p) => new Surface(2, 0, .3f, .2f, 0, .5f, .1f, default);
            public Works Works { get; }

            public GuardCourt(Point forward)
            {
                var sluice = new Portal(new Point(-10, 14), forward, 2);
                Works = new Works(default, default, default, default, default, sluice, default, default,
                                  default, default, default, default, new Point(4, 15));
            }
        }

        // Independent of the guard's solid queries. Follow the indexed edges
        // of the actual gear in the right palm and both sides of the lid.
        static bool SpearCuts(Fittings gear, BodyPose pose, Fittings part, V origin, float yaw, float pitch)
        {
            var palm = new Forearm(pose, true);
            var right = V.Cross(palm.PalmUp, palm.PalmForward);
            var points = new V[gear.Vertices.Count];
            for (int i = 0; i < points.Length; i++)
            {
                var v = gear.Vertices[i].Position;
                points[i] = pose.RightArm.Hand + right * v.X + palm.PalmUp * v.Y + palm.PalmForward * v.Z;
            }
            var panel = new V[part.Vertices.Count];
            var rotation = System.Numerics.Quaternion.CreateFromYawPitchRoll(yaw, pitch, 0);
            for (int i = 0; i < panel.Length; i++) panel[i] = origin + V.Transform(part.Vertices[i].Position, rotation);
            static bool Cuts(V a, V b, V x, V y, V z)
            {
                V axis = V.Cross(y - x, z - x);
                float start = V.Dot(a - x, axis), end = V.Dot(b - x, axis);
                if (start * end >= 0) return false;
                V p = a + (b - a) * (start / (start - end));
                return V.Dot(V.Cross(y - x, p - x), axis) >= 0 && V.Dot(V.Cross(z - y, p - y), axis) >= 0 &&
                       V.Dot(V.Cross(x - z, p - z), axis) >= 0;
            }
            for (int i = 0; i < gear.Indices.Count; i += 3)
            {
                V a = points[gear.Indices[i]], b = points[gear.Indices[i + 1]], c = points[gear.Indices[i + 2]];
                V lo = V.Min(a, V.Min(b, c)), hi = V.Max(a, V.Max(b, c));
                for (int j = 0; j < part.Indices.Count; j += 3)
                {
                    V x = panel[part.Indices[j]], y = panel[part.Indices[j + 1]], z = panel[part.Indices[j + 2]];
                    V d = V.Max(lo - V.Max(x, V.Max(y, z)), V.Min(x, V.Min(y, z)) - hi);
                    if (d.X > 0 || d.Y > 0 || d.Z > 0) continue;
                    if (Cuts(a, b, x, y, z) || Cuts(b, c, x, y, z) || Cuts(c, a, x, y, z) ||
                        Cuts(x, y, a, b, c) || Cuts(y, z, a, b, c) || Cuts(z, x, a, b, c)) return true;
                }
            }
            return false;
        }

        static void CheckShipGuard(bool davits)
        {
            var island = new GuardCourt(new Point(0,1)) { Davits = davits };
            var harbor = island.Port.Harbor;
            var view = OnDeck(island, 21);
            view.Seat = 0;
            var space = new SpearSpace(island);
            bool At(Point origin, float x, float y, float z)
            {
                Point p = origin + new Point(x,z);
                var frame = new ViewFrame(view,view,1,new Controls(),new Preferences());
                return space.Around(frame,0,p).AtElbow(BodyMotion.XYZ(p,Harbor.Deck+y),.026f);
            }
            var ship = harbor.Ship;
            Require(!At(ship,-.68f,1.25f,-6.33f) && At(ship,.68f,1.25f,-6.33f),
                "guard confused the cabin doorway and jamb");
            Require(!At(ship,1.845f,-.05f,-1.02f) && At(ship,.54f,-.05f,-1.02f) &&
                At(ship,1.845f,-1.15f,-1.02f), "guard missed stair pitch or aperture");
            Require(At(ship,-1.68f,-1.40f,3.2f) && !At(ship,-.75f,-1.40f,3.2f),
                "guard crossed a berth or rejected a clear aisle");
            var home = harbor.Boat(0);
            if (davits)
            {
                Require(!At(home,Tender.Hinge,.32f,0) && At(home,0,Tender.Ring,Tender.BowEye),"guard lost the port gate or yoke");
                view.Phase = harbor.Crossing;
                var pier = harbor.Boat(view.Phase);
                Require(At(pier,Tender.Hinge,.32f-Tender.Drop,0) && At(pier,0,-.20f,2.46f) &&
                    !At(home,0,Tender.Ring,Tender.BowEye) && At(home,0,2.53f,Tender.BowEye),
                    "guard missed the closed shutter, sloping brow or retracted forward bridle");
                return;
            }
            Require(At(home,-1.12f,1.30f,-3.15f) && !At(home,0,1.30f,-3.15f), "launch mast missing from guard");
            view.Phase = harbor.Crossing/2;
            var stage = harbor.Boat(view.Phase);
            Require(!At(home,-1.12f,1.30f,-3.15f) && At(stage,-1.12f,1.30f,-3.15f) &&
                At(stage,1.59f,.30f,-.61f) && !At(stage,1.59f,.72f,-.61f), "guard lost the moving bench or mast");
            Require(At(ship,.68f,1.25f,-6.33f), "launch took the cabin jamb with it");
        }

        // Hold the building, point of view and sailor fixed and change
        // only the tool in the hand. The fit belongs to the current seat.
        static void CheckHutGuard(IIsland island, RunPlan plan, SpearSpace walls)
        {
            var h = plan.Hut;
            var view = OnDeck(island, 21);
            view.HuntPlan = plan;
            view.Hunt = new RunState(plan);
            ref var p = ref ((Sailor[])view.Crew)[0];
            p.Position = h.At(1.55f, 1);
            p.Y = h.Deck;
            p.Yaw = h.Front.Yaw;
            p.Pitch = 0;
            var look = new Controls();
            var prefs = new Preferences();
            var axis = BodyMotion.XYZ(h.Front);
            var caller = view.Hunt.Crew[0];
            foreach (var weapon in new[] { Ware.Knife, Ware.Axe, Ware.Spear })
            {
                var welcome = new HuntHands();
                caller.Weapon = weapon;
                caller.Hint = RunHint.Talk;
                var rest = welcome.Observe(view, 0, 1, walls);
                Require(rest.Drawn && rest.AtSide, $"{weapon} still raised at a conversation");
                caller.Swing = caller.Ready = 1;
                Require(!welcome.Observe(view, 0, 1, walls).AtSide, $"Greeting interrupted a {weapon} swing");
                caller.Ready = caller.Swing = 0;
                caller.Speaker = (short)h.Index;
                Require(!welcome.Observe(view, 0, 1, walls).Drawn, $"{weapon} stayed drawn during trade");
                caller.Speaker = -1;
                caller.Hint = RunHint.None;
                Require(!welcome.Observe(view, 0, 1, walls).AtSide, $"{weapon} did not come back to guard");
            }

            bool Occupied(Point at, float y)
            {
                var frame = new ViewFrame(view, view, 1, look, prefs);
                return walls.Around(frame, 0, at).AtElbow(BodyMotion.XYZ(at, y), .021f);
            }
            var host = view.Hunt.Host.At(h);
            Require(Occupied(host, h.Deck + 1.3f), "Missed the keeper on duty");
            view.Hunt.Spots[h.Index] = HutLife.Encode(HutLife.Asleep, false);
            Require(!Occupied(host, h.Deck + 1.3f) && !Occupied(h.Bed, h.Deck + 1.4f) &&
                    Occupied(h.Bed, BedSupport.AtHut(h).MatY + .30f), "Keeper left a standing body at night");
            view.Hunt.Spots[h.Index] = 0;
            int keepers = 0;
            foreach (var cart in plan.Carts)
            {
                if (cart.Fire < 0 || !view.Hunt.Present(cart.Index)) continue;
                Point counter = cart.At(0), hearth = cart.At(Peddler.Steps);
                Require(Occupied(counter, cart.Floor(counter) + 1.25f) &&
                        !Occupied(hearth, cart.Floor(hearth) + 1.05f), "Mistook an idle hearth for a visitor");
                view.Hunt.Spots[cart.Index] = Peddler.Steps;
                Require(!Occupied(counter, cart.Floor(counter) + 1.25f) &&
                        Occupied(hearth, cart.Floor(hearth) + 1.05f) &&
                        !Occupied(hearth, cart.Floor(hearth) + 1.55f), "Kneeling seller left a standing body");
                view.Hunt.Spots[cart.Index] = 0;
                keepers++;
            }
            Require(keepers > 0, "No moving keeper in the guard check");
            bool Blocked(Ware ware, float back, float x = 1.55f)
            {
                view.Hunt.Crew[0].Weapon = ware;
                var frame = new ViewFrame(view, view, 1, look, prefs);
                var space = walls.Around(frame, 0, view.Crew[0].Position);
                var hand = BodyMotion.XYZ(h.At(x, WoodlandHut.Depth - back), h.Deck + 1.35f);
                return space.Blocked(hand, axis, 0);
            }
            Require(Blocked(Ware.Spear, 1.05f) && !Blocked(Ware.Axe, 1.05f) &&
                    Blocked(Ware.Axe, .68f) && !Blocked(Ware.Knife, .68f) &&
                    !Blocked(Ware.Axe, .68f, 0), "guard confused a tool's length, solid wall and open door");

            var actor = new BodyMotion(Outfit.Crew(People, 0, Ware.None));
            var hands = new HuntHands();
            float first = 0, last = 0;
            for (int i = 0; i < 180; ++i)
            {
                p.Position = h.At(1.55f, .68f + Min(i, 90) * .014f);
                var frame = new ViewFrame(view, view, 1, look, prefs);
                var space = walls.Around(frame, 0, p.Position);
                var floor = new FootSupport(p.Position, p.Y);
                var input = BodyInput.Crew(p, default, floor, floor);
                input.Spear = hands.Observe(view, 0, 1, space);
                var pose = actor.Step(input, 1f / 60);
                last = pose.SpearAxis.Y;
                if (i == 0) first = last;
                Require(!space.Blocked(pose.RightArm.Hand, pose.SpearAxis, 0),
                        $"boarding axe crossed the fitted front wall on step {i}");
            }
            Require(first < .75f && last > .9f, $"no change of guard at the jamb {first:F2} to {last:F2}");
        }

        static void CheckSpearSpace()
        {
            CheckShipGuard(false);
            CheckShipGuard(true);
            var gear = Fittings.Spear();
            var weight = Fittings.Ballast(.3f);
            var hood = Fittings.Coffer(true);
            bool cancelled = false;
            var token = new CancellationToken(true);
            try { _ = new SpearSpace(new GuardCourt(new Point(0, 1)), token); }
            catch (OperationCanceledException e) { cancelled = e.CancellationToken == token; }
            Require(cancelled, "cancelled mount built a spear index");
            int witnesses = 0;
            for (int seat = 0; seat < Rules.Crew; ++seat)
            {
                var shape = BodyShape.For((ulong)seat);
                var ahead = Point.Forward(.33f + seat * PI / 2);
                var island = new GuardCourt(ahead);
                var space = new SpearSpace(island);
                var motion = new BodyMotion(shape);
                var observed = new SpearObservation();
                var view = OnDeck(island, 100);
                view.Seat = seat;
                var crew = (Sailor[])view.Crew;
                crew[0] = default;
                ref var p = ref crew[seat];
                p = new Sailor { Online = true, Occupied = true, Y = 2, Yaw = ahead.Yaw, Pitch = -.5f,
                                 Gear = Gear.Spear, Selected = Outfitter.SpearSlot };
                var look = new Controls();
                var prefs = new Preferences();
                BodyPose Pose(bool guard = true, PlaySnapshot from = null, float alpha = 1)
                {
                    var player = crew[seat];
                    var floor = new FootSupport(player.Position, player.Y);
                    var input = BodyInput.Crew(player, default, floor, floor);
                    var frame = new ViewFrame(from ?? view, view, alpha, look, prefs);
                    input.Spear = guard ? observed.Observe(frame, seat, player.Position, view.Contacts, space) :
                                          observed.Observe(view, view, seat, 1, view.Contacts);
                    var pose = motion.Step(input, 1f / 60);
                    var arm = pose.RightArm;
                    var palm = new Forearm(pose, true);
                    Require(Abs(pose.SpearAxis.Length() - 1) < .0001f && palm.PalmForward == pose.SpearAxis &&
                            Abs(V.Dot(palm.PalmForward, palm.PalmUp)) < .0001f &&
                            Abs(V.Distance(arm.Shoulder, arm.Elbow) - shape.Arm) < .0001f &&
                            Abs(V.Distance(arm.Elbow, arm.Hand) - shape.Forearm) < .0001f,
                            $"rig {seat} lost the shaft or stretched an arm");
                    return pose;
                }
                p.Position = new Point(16, -10);
                var open = Pose(false);
                motion.Reset();
                var clear = Pose();
                Require(clear.SpearAxis == open.SpearAxis && clear.RightArm.Hand == open.RightArm.Hand &&
                        clear.RightArm.Elbow == open.RightArm.Elbow, "free swing changed");
                var at = p.Position + ahead * 1.48f;
                var block = BodyMotion.XYZ(at, p.Y);
                Require(SpearCuts(gear, open, weight, block, p.Yaw, 0), "missed positive control on the weight");
                var before = OnDeck(island, 99);
                before.Ballast = new PropPose(at - ahead.Right * .5f, p.Y, p.Yaw);
                view.Ballast = new PropPose(at + ahead.Right * .5f, p.Y, p.Yaw);
                var tucked = Pose(true, before, .5f);
                Require(!SpearCuts(gear, tucked, weight, block, p.Yaw, 0) &&
                        tucked.RightArm.Hand != clear.RightArm.Hand && tucked.LeftFoot.Sole == clear.LeftFoot.Sole,
                        "interpolated weight pierced the guard or moved a foot");
                view.Ballast = default;
                BodyPose back = tucked;
                for (int i = 0; i < 75; ++i)
                {
                    var next = Pose();
                    Require(V.Distance(back.RightArm.Hand, next.RightArm.Hand) < .09f, "jump on withdrawal");
                    back = next;
                }
                Require(V.Dot(open.SpearAxis, back.SpearAxis) > .999f, "guard did not relax in open space");

                p.Position = island.Works.Chest - ahead * 1.48f;
                var hinge = BodyMotion.XYZ(Chest.Hinge(island.Works), p.Y + Chest.Rim);
                motion.Reset();
                if (SpearCuts(gear, Pose(false), hood, hinge, p.Yaw, 0)) ++witnesses;
                motion.Reset();
                for (int i = 0; i <= Harbor.Open; ++i)
                {
                    view.LidTicks = i;
                    var arm = Pose();
                    Require(!space.Blocked(arm.RightArm.Hand, arm.SpearAxis, 0), "contact during lid rotation");
                    if (i == 0 || i == Harbor.Open / 2 || i == Harbor.Open)
                        Require(!SpearCuts(gear, arm, hood, hinge, p.Yaw, Chest.LidAngle(i)), "lid crossed the shaft");
                }

                var leaf = island.Works.Sluice;
                p.Position = leaf.Center - ahead * 1.4f;
                motion.Reset();
                var shut = Pose();
                Require(shut.SpearAxis.Y > .5f, "guard missed the closed leaf");
                view.Sluice = 3;
                motion.Reset();
                var pass = Pose();
                Require(pass.SpearAxis.Y < 0 && !space.Blocked(pass.RightArm.Hand, pass.SpearAxis, 0),
                        "raised leaf blocked the opening");

                p.Position = new Point(11.5f, 12);
                p.Pitch = 0;
                p.Yaw = PI / 2;
                motion.Reset();
                var wall = Pose();
                Require(wall.RightArm.Hand.X < 11.81f && wall.RightArm.Hand.X +
                    wall.SpearAxis.X * Outfitter.SpearLength < 11.9f, "drawn point or fist inside a wall");
                p.Yaw = -PI / 2;
                motion.Reset();
                var away = Pose();
                Require(away.SpearAxis.X < -.95f, "wall behind sailor blocked the real facing");

                p.Position = new Point(14, -8);
                p.Yaw = ahead.Yaw;
                var target = p.Position + ahead * 1.4f;
                int other = (seat + 1) % Rules.Crew;
                crew[other] = new Sailor { Online = true, Occupied = true, Position = target, Y = p.Y };
                motion.Reset();
                Require(Pose().SpearAxis.Y > .3f, "crew member did not displace the shaft");
                // Pass the standing sailor at 4 m/s. The hand should be in
                // motion before the crossing, even on a near-side approach.
                motion.Reset();
                var last = default(BodyPose);
                float lift = 0;
                var past = (Sailor[])before.Crew;
                past[seat] = p;
                for (int i = -30; i <= 30; ++i)
                {
                    crew[other].Position = target + ahead.Right * (i * 4f / 60);
                    past[other] = crew[other];
                    past[other].Position -= ahead.Right * (4f / Rules.Hz);
                    var cross = Pose(true, before);
                    var fist = cross.RightArm.Hand;
                    Require(!space.Blocked(fist, cross.SpearAxis, 0), "side crossing reached the shaft or fist");
                    if (i > -30)
                        Require(V.Dot(cross.SpearAxis, last.SpearAxis) > Cos(12 * PI / 180) &&
                                V.Distance(fist, last.RightArm.Hand) < .09f, "guard snapped during a crossing");
                    lift = Max(lift, cross.SpearAxis.Y);
                    last = cross;
                }
                crew[other] = default;
                for (int i = 0; i < 30; ++i) last = Pose();
                Require(lift > .3f && last.SpearAxis.Y < .15f, "guard failed to rise and return");
                view.Actors = new[] { new ActorPose(1, ActorKind.Resident, new PropPose(target, p.Y), default, default) };
                motion.Reset();
                Require(Pose().SpearAxis.Y > .3f, "resident did not displace the shaft");
                var shoulder = shape.Crew.StandingShoulder(p.Position, p.Y, ahead, 1, out float height);
                var hit = BodyMotion.XYZ(shoulder, height) + BodyMotion.XYZ(ahead) *
                          (Outfitter.SpearLength + shape.Crew.ArmReach);
                var hunter = new PropPose(new Point(hit.X, hit.Z), hit.Y - Outfitter.HunterShoulder);
                view.Actors = new[] { new ActorPose(2, ActorKind.Hunter, hunter, default, default) };
                p.StrikeTicks = Rules.StrikeDuration;
                view.Contacts = new[] { new PlayContact(view.Tick, 1, ContactKind.Thrust, seat, hunter.At, hit.Y, .5f) };
                var thrust = Pose();
                Require(V.Distance(thrust.RightArm.Hand + thrust.SpearAxis * Outfitter.SpearLength, hit) < .0005f,
                        "guard shortened a confirmed thrust");
            }
            Require(witnesses > 0, "no positive control pierced the lid");
            CheckHunterReach();
            Console.WriteLine($"Guard cleared weight and moving lid on all rigs, {witnesses} bare lid crossings.");
        }

        // The guard cannot give a pounce room the authority does not. Measure
        // how far the drawn muzzle reaches past the resolved body against the
        // separation at which the 0.38 m contact disc of Simulation/Motion.cs
        // meets a sailor. The result is reported, not tuned: the owner of
        // the hunter's reach and collider decides what to change.
        static void CheckHunterReach()
        {
            float muzzle = 0, ears = 0;
            for (ulong id = 1; id <= 24; ++id)
            foreach (float speed in new[] { 0f, 2.6f })
            {
                var skin = Labyrinth.Art.Wildlife.Hunter(Rules.Stream(77, id));
                float yaw0 = 1.1f * id, yaw = yaw0;
                var at = new Point(3, 4);
                for (int frame = 0; frame < 240; ++frame)
                {
                    float t = frame / 60f;
                    if (id % 3 == 0) yaw = yaw0 + 1.5f * t;
                    var heading = Point.Forward(yaw);
                    if (frame > 0) at += heading * (speed / 60);
                    skin.PoseHunter(at, 0, yaw, heading * speed, 0, at + heading * 3 + heading.Right * (2.5f * Sin(t * 1.3f)), t);
                    if (frame < 30) continue;
                    foreach (var vertex in skin.Pose)
                    {
                        var p = vertex.At;
                        if (p.Y < .25f) continue;
                        muzzle = Max(muzzle, new Point(p.X - at.X, p.Z - at.Z).Dot(heading));
                        ears = Max(ears, p.Y);
                    }
                }
            }
            const float disc = .38f; // BodyDrive radius of the hunter in Simulation/Motion.cs
            float contact = Simulation.Mechanics.SailorRadius + disc;
            Require(muzzle > .5f && muzzle < 1.5f && ears > 1 && ears < 1.5f, "hunter skin outside its measured envelope");
            Console.WriteLine($"Hunter reach: muzzle {muzzle:F3} m and ears {ears:F3} m from the resolved body; contact begins at " +
                              $"{contact:F2} m between centres, so the muzzle passes {muzzle - contact:F2} m beyond the sailor's centre.");
        }
    }
}
