using System;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using Labyrinth.Rendering;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckContactShade()
        {
            const int n = ContactShade.Size;
            const float cell = ContactShade.Cell;
            var map = new ContactShade();
            Vector3 eye = new Vector3(-127.5f, 12.8f, 9);
            Vector3 p = new Vector3(eye.X + cell / 2, 11.1f, eye.Z + .5f + cell / 2);
            int At(Vector3 point)
            {
                int x = (int)((point.X - map.Origin.X) / cell), z = (int)((point.Z - map.Origin.Z) / cell);
                return 4 * (z * n + x);
            }
            float Read(Vector3 point)
            {
                int i = At(point);
                float y = (point.Y - map.Origin.Y) / ContactShade.Span;
                float alpha = map.Rgba[i + 3];
                float error = MathF.Abs(map.Rgba[i] + map.Rgba[i + 1] / 256f - y * alpha);
                return MathF.Max(0, alpha - 31 * error) / 255;
            }
            Vector3 f = Vector3.UnitZ, up = Vector3.UnitY;
            Vector3 heel = p - .054f * f;
            map.Begin(eye);
            Require(!map.Occupied && map.Rgba.Length == 65536, "contact texture extent");
            map.Foot(heel, f, up, 1);
            var cross = p + Vector3.UnitX * (cell * 3);
            float dark = Read(p);
            Require(dark > .90f && Read(cross) < Read(p + f * (cell * 3)) && Read(p + up * .32f) == 0,
                    "contact extends through a deck, or disregards boot yaw");
            map.Begin(eye + Vector3.UnitX * (cell * 3));
            Require(Read(p) == 0, "stale footprint");
            map.Foot(heel, f, up, 1);
            Require(dark == Read(p), "plant changed with the view");
            map.Begin(eye);
            map.Foot(heel, f, up, .5f);
            Require(Read(p - f*(cell*2)) > .85f && Read(p + f*(cell*2)) > .85f,
                    "a standing boot has a gap below the heel or toe");
            map.Begin(eye);
            map.Foot(heel, f, up, 0);
            Require(Read(p) < dark * .6f, "load did not affect the contact");
            map.Begin(eye);
            map.Foot(heel + up * .36f, f, up, 1);
            Require(Read(p) == 0, "raised foot shadows the ground");
            map.Begin(eye);
            map.Foot(heel, f, Vector3.Normalize(up - Vector3.UnitX * .7f), 1);
            Require(Read(cross + up * (cell * 3 * .7f)) > Read(cross), "contact ignored the incline");
            map.Begin(eye);
            var pin = new Point(p.X, p.Z);
            var animal = new PropPose(pin, p.Y);
            map.Animal(ActorKind.Bird, animal, 0);
            map.Load(pin + new Point(8, 0), p.Y, 0, .6f, .6f, true);
            Require(!map.Occupied, "distant or flying creature painted a shadow");
            map.Animal(p, 0, .1f, .15f, .52f);
            float grazer = Read(p);
            map.Load(pin, p.Y, 0, .5f, .5f, true);
            Require(grazer > .33f && Read(p) > grazer && Read(p + f * .5f) > .8f,
                    "weights or grazer did not occlude their bearing");
            map.Begin(eye);
            map.Foot(heel + f * 3.4f, f, up, 1);
            for (int j = 0; j < n; ++j)
                Require(map.Rgba[(n * (n - 1) + j) * 4 + 3] == 0, "stretched shadow outside the field");
        }

        // Issued charts still implement ILayeredIsland when no atlas was baked.
        sealed class IssuedArch : TrailIsland, ILayeredIsland
        {
            public IssuedArch() : base(GuideForm(Creature.Ant)) { }
            IslandAtlas ILayeredIsland.Atlas => null;
        }

        static void CheckScale(Fittings bed, Fittings irons)
        {
            const float travel = Simulation.Mechanics.SluiceTravel;
            float run = Fittings.PlateDraw(travel);
            foreach (float lift in new[] { 0, .125f, 2.4736576f, travel, travel, 1.75f, 0 })
                Require(MathF.Abs(Fittings.PlateDraw(lift)*4-lift) < .00001f, "scale reduction or lost return");

            foreach (int side in new[] { -1, 1 })
            {
                var lo = new Vector3(float.MaxValue);
                var hi = new Vector3(float.MinValue);
                foreach (var v in irons.Vertices)
                {
                    if (side*v.Position.X <= 0) continue;
                    lo = Vector3.Min(lo, v.Position);
                    hi = Vector3.Max(hi, v.Position);
                }
                Require(hi.X-lo.X > .16f && lo.Y >= -Foundations.Lip && hi.Y < 0 &&
                        lo.Z > -Foundations.PlateHalf && hi.Z+run < Foundations.PlateHalf &&
                        MathF.Abs(hi.Z+run+lo.Z) < .0001f, "unbalanced scale slide");

                // Intersect the complete swept box with every fixed triangle.
                // Allow bearing contact below and require free play overhead.
                bool land = false;
                var keepers = new System.Collections.Generic.List<(float, float)>();
                Vector3 Corner(int i) => bed.Vertices[bed.Indices[i]].Position;
                for (int i = 0; i < bed.Indices.Count; i += 3)
                {
                    var a = Corner(i);
                    var b = Corner(i+1);
                    var c = Corner(i+2);
                    var min = Vector3.Min(a, Vector3.Min(b,c));
                    var max = Vector3.Max(a, Vector3.Max(b,c));
                    if (max.X < lo.X || min.X > hi.X || max.Z < lo.Z || min.Z > hi.Z+run) continue;
                    Require(max.Y <= lo.Y + .00001f || min.Y >= hi.Y + .0004f, "scale slide fouls bed or keeper");
                    if (min.Z <= lo.Z && max.Z >= hi.Z+run && MathF.Abs(min.Y-lo.Y) < .00001f) land = true;
                    if (min.X <= lo.X && max.X >= hi.X && max.Z-min.Z > .05f && min.Y == max.Y &&
                        min.Y > hi.Y && Vector3.Cross(b-a, c-a).Y < 0 && !keepers.Contains((min.Z,max.Z)))
                        keepers.Add((min.Z,max.Z));
                }
                Require(land, "scale slide missing its running surface");
                for (int i = 0; i <= 100; i++)
                {
                    float z = Fittings.PlateDraw(travel*i/100);
                    int count = 0;
                    foreach (var (start, end) in keepers)
                        if (lo.Z+z <= start && hi.Z+z >= end) ++count;
                    Require(count >= 2, "scale slide escapes its keepers");
                }
            }
        }


        static void CheckFittings()
        {
            CheckContactShade();
            CheckPilotChart();
            CheckTrim();
            int total = 0;
            void Mesh(Fittings part)
            {
                Require(part.Indices.Count > 0 && part.Indices.Count % 3 == 0, "triangle list");
                total += part.Indices.Count / 3;
                for (int i = 0; i < part.Indices.Count; i += 3)
                {
                    var a = part.Vertices[part.Indices[i]];
                    var b = part.Vertices[part.Indices[i + 1]];
                    var c = part.Vertices[part.Indices[i + 2]];
                    var normal = Vector3.Cross(b.Position - a.Position, c.Position - a.Position);
                    var direction = Vector3.Normalize(normal);
                    // The corners of a round thing face its true way, up to half a
                    // side off. Five sides are the fewest that count as round.
                    bool Faces(Fittings.Vertex v) =>
                        Vector3.Dot(direction, v.Normal) > (v.Material == 5 ? .96f : .80f) &&
                        MathF.Abs(v.Normal.Length() - 1) < .0001f;
                    Require(normal.LengthSquared() > 1e-18f && Faces(a) && Faces(b) && Faces(c) &&
                            a.Material == b.Material && a.Material == c.Material &&
                            a.Material <= 6 && a.Color <= 0xffffff, "fitting orientation or material");
                }
            }
            var glass = Fittings.Tideglass();
            Mesh(glass);
            float radius = 0, lowest = float.MaxValue, highest = float.MinValue;
            int bowls = 0, necks = 0;
            foreach (var v in glass.Vertices)
            {
                var p = v.Position;
                radius = MathF.Max(radius, new Point(p.X, p.Z).Length);
                if (v.Material == 5)
                {
                    var radial = new Vector3(p.X, 0, p.Z);
                    Require(Vector3.Dot(radial, v.Normal) > 0 && radial.Length() < Harbor.RailRadius - Harbor.RailThickness,
                        "hollow glass turned inward or touched the grip");
                    float height = MathF.Abs(p.Y - Harbor.CargoHalfHeight);
                    if (radial.Length() > .15f && height > .12f) ++bowls;
                    if (radial.Length() < .045f && height < .025f) ++necks;
                }
                lowest = MathF.Min(lowest, p.Y);
                highest = MathF.Max(highest, p.Y);
            }
            Require(bowls >= 128 && necks >= 64, "missing blown bulbs or pinched throat");
            Require(radius <= Harbor.CargoRadius && radius > Harbor.CargoRadius - 0.005f &&
                    MathF.Abs(lowest) < 0.0001f && MathF.Abs(highest - 2 * Harbor.CargoHalfHeight) < 0.0001f,
                    "Tideglass escaped its contact bounds");
            for (int i = 0; i < 6; ++i)
            {
                // A long point over each stay. Only the impact rim may
                // touch the top plane when the vessel is laid upside down.
                Point ray = Point.Forward(i * MathF.PI / 3);
                bool point = false, rim = false;
                foreach (var v in glass.Vertices)
                {
                    Vector3 p = v.Position;
                    Point flat = new Point(p.X, p.Z);
                    float depth = highest - p.Y;
                    if (flat.Length < .19f) Require(depth >= .0009f, "Exposed enamel");
                    if (MathF.Abs(flat.Dot(ray.Right)) > .001f) continue;
                    float along = flat.Dot(ray);
                    if (depth < .001f && along > .21f) rim = true;
                    if (depth > .005f && depth < .015f && along > .13f && along < .15f) point = true;
                }
                Require(point && rim, "Tideglass point or protective rim missing over stay");
            }
            for (int i = 0; i < 64; ++i)
            {
                var grip = Handholds.Tideglass(default, 0, i * MathF.PI / 32);
                foreach (var hand in new[] { grip.Left, grip.Right })
                {
                    float radial = new Point(hand.X, hand.Z).Length;
                    Require(MathF.Abs(hand.Y - Harbor.CargoHalfHeight) < 0.0001f &&
                            MathF.Abs(radial - Harbor.CargoRadius * 0.9f) < 0.0001f,
                            "hand missed the grip rail");
                }
            }
            Mesh(Fittings.Coffer(false));
            var lid = Fittings.Coffer(true);
            Mesh(lid);
            float minimum = float.MaxValue;
            int open = -1;
            foreach (var forward in new[] { new Point(0, 1), new Point(1, 0), new Point(0, -1),
                                            new Point(-1, 0), new Point(0.6f, 0.8f) })
            {
                Point at = new Point(-47, 19);
                var chamber = new Portal(at - forward * 8, forward, 3);
                var works = new Works(default, default, default, default, default, chamber, default,
                                      default, default, default, default, default, at);
                Point pin = Chest.Hinge(works);
                const float floor = 3.2f;
                var hinge = new Vector3(pin.X, floor + Chest.Rim, pin.Z);
                var yaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, forward.Yaw);
                int clear = 0;
                for (int tick = 0; tick <= Harbor.Open; ++tick)
                {
                    float angle = Chest.LidAngle(tick);
                    Require(angle >= Chest.LidAngle(tick - 1), "reversed lid");
                    var rotation = yaw * Quaternion.CreateFromAxisAngle(Vector3.UnitX, angle);
                    float minZ = float.MaxValue;
                    foreach (var v in lid.Vertices)
                    {
                        var p = Vector3.Transform(v.Position, rotation) + hinge;
                        Point relative = new Point(p.X, p.Z) - at;
                        float z = relative.Dot(forward);
                        float expected = Chest.Half.Z + v.Position.Y * MathF.Sin(angle) +
                                         v.Position.Z * MathF.Cos(angle);
                        Require(MathF.Abs(z - expected) < 0.00001f &&
                                MathF.Abs(relative.Dot(forward.Right) - v.Position.X) < 0.00001f,
                                "lid moved off its local hinge");
                        minZ = MathF.Min(minZ, z);
                        if (relative.Squared <= radius * radius)
                            minimum = MathF.Min(minimum, p.Y - floor - highest - Chest.Rest);
                    }
                    if (minZ > radius) ++clear;
                }
                if (open < 0) open = clear;
                Require(open == clear, "approach changed clearance time");
            }
            Require(minimum > 0.015f && open >= 2, "lid motion clips the relic or blocks retrieval");
            var outer = Fittings.Pan(true, .3f);
            var inner = Fittings.Pan(false, .3f);
            var irons = Fittings.DrawIrons();
            Mesh(irons);
            CheckScale(inner, irons);
            var ballast = Fittings.Ballast(.3f);
            var barrel = Fittings.Barrel();
            var lever = Fittings.Lever();
            var rack = Fittings.Drawbar();
            Mesh(rack);
            Mesh(outer); Mesh(inner); Mesh(ballast); Mesh(barrel); Mesh(lever); Mesh(Fittings.Apple());
            float belly = 0, foot = 1, chime = 0, recess = 0;
            int hoops = 0, staves = 0;
            foreach (var v in barrel.Vertices)
            {
                var p = v.Position;
                float span = new Point(p.X, p.Z).Length;
                belly = MathF.Max(belly, span);
                foot = MathF.Min(foot, p.Y);
                chime = MathF.Max(chime, p.Y);
                if (span < .20f) recess = MathF.Max(recess, p.Y);
                if (v.Material == 2 && span > .33f) ++hoops;
                if (v.Material == 1 && span > .35f &&
                    (v.Detail & 60) == DistrictPanels.CrossGrain) ++staves;
            }
            Require(belly <= Foundations.CaskRadius && belly > Foundations.CaskRadius - .005f &&
                    foot == 0 && chime == Foundations.CaskHeight && chime - recess > .012f &&
                    chime - recess < .045f && hoops > 48 && staves > 120, "cask bearing, hoops or recessed head");
            foreach (var pan in new[] { outer, inner })
                foreach (var v in pan.Vertices)
                    Require(v.Position.Y <= .0031f, "plate relief above the walking surface");
            foreach (var v in ballast.Vertices)
                Require(MathF.Max(MathF.Abs(v.Position.X), MathF.Abs(v.Position.Z)) <= Foundations.BallastHalf &&
                        v.Position.Y >= 0 && v.Position.Y <= 2 * Foundations.BallastHalf, "ballast skin outside contact");
            var latch = new Point(7, 5);
            var pump = new PlayContact(101, 1, ContactKind.Mechanism, 0, latch, 0, .7f);
            var knock = new PlayContact(102, 2, ContactKind.Impact, 0, latch, 0, .7f);
            var gate = new PlayContact(103, 3, ContactKind.Mechanism, -1, new Point(6, 3), 0, .7f);
            var contacts = new[] { pump, knock, gate };
            float Angle(ulong tick) => new LeverMotion().Degrees(tick, latch, contacts);
            float rest = new LeverMotion().Degrees(105, latch, new[] { knock, gate });
            Require(Angle(100) == rest && Angle(101) == rest && Angle(105) < Angle(104) &&
                    Angle(105) < Angle(106) && Angle(114) == rest &&
                    Angle(105) == new LeverMotion().Degrees(105, latch, new[] { pump }),
                    "pump motion missed, repeated or followed another contact");
            var stroke = new LeverMotion();
            var empty = Array.Empty<PlayContact>();
            for (ulong i = 101; i <= 114; i++)
            {
                Require(stroke.Degrees(i, latch, i == 101 ? new[] { pump } : empty) == Angle(i),
                        "lever snapped back when a guest received no new contact");
                var q = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -Angle(i) * MathF.PI / 180);
                var drivePin = Vector3.Transform(-Vector3.UnitY * Fittings.Crank, q);
                float slide = Fittings.Throw(Angle(i));
                Require(MathF.Abs(drivePin.Z - slide) < .00001f && drivePin.Y >= -.081f && drivePin.Y <= -.067f,
                        "drive pin missed the yoke");
                foreach (var v in rack.Vertices)
                    Require(v.Position.Y + Art.District.LeverPivot > .011f &&
                            v.Position.Z + slide >= -.183f && v.Position.Z + slide <= .268f,
                            "drawbar broke out of the foot");
                foreach (var v in lever.Vertices)
                    Require(Vector3.Transform(v.Position, q).Y + Art.District.LeverPivot > .03f, "lever strikes socket");
            }
            CheckLogbook(Mesh);
            var marks = new bool[Fittings.Marks];
            for (ulong i = 0; i < 128; ++i) marks[Fittings.Mark(ulong.MaxValue - i)] = true;
            Require(Array.TrueForAll(marks, used => used), "high island IDs lost their seals");
            for (int i = 0; i < marks.Length; ++i)
            {
                var seal = Fittings.Seal(i);
                Mesh(seal);
                for (int slot = 0; slot < Fittings.Mounts; slot++)
                {
                    var baseAt = Fittings.Escutcheon(slot)-Fittings.Mount(slot);
                    int raised = 0;
                    foreach (var corner in seal.Vertices)
                    {
                        var p = corner.Position;
                        // Against the independently measured outer face
                        // of the blackened 469 mm plate on the rack.
                        var front = baseAt.X+p.X;
                        Require(front >= .379f && front < .402f && MathF.Abs(baseAt.Z+p.Z) < .2345f &&
                            MathF.Abs(Fittings.SealHeight+p.Y-.403f) <= .068f, "maker's seal buried outside its plate");
                        if (front > .392f) raised++;
                    }
                    Require(raised > 15,"maker's relief lies under the plate");
                }
            }
            Require(GateSize.Outer.HalfDepth == .80f && GateSize.Outer.Height == 6 &&
                    GateSize.Grille.HalfDepth == .19f && GateSize.Grille.Height == 4.4f &&
                    GateSize.Sluice.HalfDepth == .19f && GateSize.Sluice.Height == 3.6f,
                    "existing portal section changed");
            Require(Fittings.RailStop == Simulation.Mechanics.RailStop && Fittings.Tooth == Simulation.Mechanics.Tooth &&
                    Hoist.Gap == Simulation.Mechanics.Jamb, "runner stop or jamb clearance");
            var drive = Fittings.TransferWheel();
            var roller = Fittings.Follower();
            Mesh(drive); Mesh(roller);
            int ends = 0;
            foreach (var v in drive.Vertices)
            {
                float r = new Point(v.Position.X, v.Position.Y).Length;
                float z = v.Position.Z + Art.District.TransferBack;
                float depth = MathF.Abs(z) - Art.District.TransferBack;
                Require(r <= Art.District.TransferRadius + .00001f && depth >= -.00001f &&
                        (r <= Art.District.TransferAxle + .00001f ||
                            depth >= .01399f && depth <= .08201f) &&
                        MathF.Abs(z) <= Stonework.Thickness * .5f,
                        "release shaft struck the socket or overhung the jamb");
                if (r >= Art.District.TransferRadius - .00001f && MathF.Abs(v.Position.Y) < .001f)
                    ends |= 1 << ((z > 0 ? 2 : 0) + (v.Position.X > 0 ? 1 : 0));
            }
            Require(ends == 15, "opposed transfer keys missing at a shaft end");
            foreach (float turn in new[] { 0f, 1.172f, -1.172f, MathF.PI })
            {
                var forward = new Point(MathF.Sin(turn), MathF.Cos(turn));
                var near = new Portal(forward * 20, forward, 4);
                var far = new Portal(near.Center + forward * 83 + forward.Right * 31, forward.Right, 10);
                var pair = new Works(default, near, far, near.Along(-4) - forward.Right * 2,
                    default, default, default, default, default, default, default, default, default);
                foreach (var opening in new[] { near, far })
                {
                    int expected = opening.Center.Equals(near.Center) ? -1 : 1;
                    Require(Art.District.TransferSeat(pair, opening, out int bankSide, out int face) &&
                            face == expected && bankSide == expected, "release on the wrong bank");
                    Point offset = Art.District.TransferPin(opening, bankSide, face) - opening.Center;
                    float x = offset.Dot(opening.Outward.Right) * bankSide - opening.HalfWidth;
                    float z = offset.Dot(opening.Outward) * face;
                    Require(MathF.Abs(x - .65f) < .00002f && MathF.Abs(z - .55f) < .00002f &&
                            MathF.Abs(Art.District.TransferAngle(3.28f, bankSide) * Art.District.TransferDrum *
                                face * bankSide - (-face * 3.28f)) < .00001f, "lost a turn between banks");
                }
                Require(!Art.District.TransferSeat(pair, new Portal(default, forward, 7), out _, out _),
                        "a third wheel followed the return");
            }
            var socketed = new TrailIsland(GuideForm(Creature.Ant));
            Require(Art.District.HasGuideSockets(socketed), "layered guide lost its wheel sockets");
            var solid = new IssuedArch();
            Require(!Art.District.HasGuideSockets(solid) &&
                    !new Hoist(solid, new Portal(default, new Point(0, 1), 0, 2), GateSize.Sluice).Follower,
                    "a chart with no atlas recessed a wheel into a solid arch");
            foreach (var (size, halfWidth, travel) in new[] {
                (GateSize.Outer, 2f, Simulation.Mechanics.EntranceTravel),
                (GateSize.Grille, 2f, Simulation.Mechanics.LockTravel),
                (GateSize.Sluice, 2f, Simulation.Mechanics.SluiceTravel) })
            {
                var portal = new Portal(default, new Point(0, 1), 0, halfWidth);
                var island = new AcousticRoute { Walls = new[] {
                    new Block(new Point(-halfWidth - .5f, 0), new Point(.5f, .65f), 6),
                    new Block(new Point(halfWidth + .5f, 0), new Point(.5f, .65f), 18) } };
                var issued = new Hoist(island, portal, size);
                Require(issued.Left == 6 && issued.Right == 18, "hoist ignored a surviving bank");
                Require(!Art.District.HasGuideSockets(island) && !issued.Follower,
                        "external wheels buried in an issued arch");
                var h = size.Equals(GateSize.Sluice) ? new Hoist(socketed, portal, size) : issued;
                Require(h.Follower == size.Equals(GateSize.Sluice), "missing follower on the open guide");
                var leaf = Fittings.Leaf(h);
                var crowns = Fittings.Bearings(h);
                var shaft = Fittings.Windlass(h);
                var wheel = Fittings.Sheave(h);
                var lines = Fittings.Lines(h);
                Mesh(leaf); Mesh(crowns); Mesh(shaft); Mesh(wheel); Mesh(lines);
                Vector3 lo = new Vector3(float.MaxValue), hi = -lo;
                foreach (var v in leaf.Vertices)
                {
                    lo = Vector3.Min(lo, v.Position);
                    hi = Vector3.Max(hi, v.Position);
                }
                var extent = new Vector3(halfWidth - .01f, size.Height, size.HalfDepth);
                Require(Vector3.Distance(hi, extent) < .0001f &&
                        Vector3.Distance(lo, new Vector3(-extent.X, 0, -extent.Z)) < .0001f,
                        "shutter does not fill its guide or overhangs the sill");
                // At the guide face both lands must see a continuous
                // flat from foot to head, including the racked stile.
                float land = h.Outer ? .353f : .080f;
                foreach (int side in new[] { -1, 1 })
                foreach (int face in new[] { -1, 1 })
                {
                    bool Flat(Fittings.Vertex v) => MathF.Abs(v.Position.X - side*h.Half) < .0001f &&
                        v.Normal.X * side > .999f && v.Position.Z * face >= land + .051f;
                    Require(leaf.Vertices.Exists(v => Flat(v) && v.Position.Y == 0) &&
                            leaf.Vertices.Exists(v => Flat(v) && v.Position.Y == size.Height),
                            "lost a rubbing land");
                }
                foreach (var v in crowns.Vertices)
                    Require((MathF.Abs(v.Position.X) > halfWidth || v.Position.Y > size.Height + travel ||
                            h.Follower && v.Position.Y >= travel && v.Position.Z > size.HalfDepth) &&
                            MathF.Abs(v.Position.X) <= halfWidth + 1.2f && MathF.Abs(v.Position.Z) <= .65f,
                            "fixed tackle entered the swept opening or overran its jamb");
                if (h.Follower)
                {
                    var pin = h.Spindle;
                    Require(MathF.Abs(Hoist.Roller * 2 * MathF.PI - 4 * Fittings.Tooth) < .00001f &&
                            pin.Y <= size.Height && pin.Y >= travel + Hoist.Roller &&
                            MathF.Abs(pin.Z - Hoist.Roller - size.HalfDepth) < .00001f &&
                            crowns.Vertices.Exists(v => MathF.Abs(v.Position.X * h.ReturnSide -
                                halfWidth - .084f) < .00001f && v.Position.Z >= .220f && v.Position.Z <= .502f &&
                                v.Position.Y >= travel && v.Position.Y < travel+.50f),
                            "return follower missed the track or the stepped jamb");
                    foreach (var v in roller.Vertices)
                        Require(new Point(v.Position.Y, v.Position.Z).Length <= Hoist.Roller + .00001f,
                                "spinning follower struck the rack");
                }
                foreach (var v in shaft.Vertices)
                    Require(v.Position.Y * v.Position.Y + v.Position.Z * v.Position.Z <
                            MathF.Pow(h.Axle - (size.Height + travel), 2), "axle below upper stop");
                float fullTurns = h.Turn(travel) / (2 * MathF.PI);
                Require(fullTurns * (2 * Hoist.Cord) <= Hoist.SpoolWidth,
                        "insufficient room for the wound line between flanges");
                foreach (float lift in new[] { 0, travel*.5f, travel, travel-.10f })
                {
                    float free = h.Free(lift);
                    Require(free > 0 && MathF.Abs(free + lift + h.Pin - h.Axle) < .00001f &&
                            MathF.Abs(2*free + h.Turn(lift)*Hoist.Drum - 2*h.Free(0)) < .00001f,
                            "line went slack at the travel limit");
                    foreach (int side in new[] { -1, 1 })
                        Require(MathF.Abs(h.Roll(lift,side)*side*h.Radius + lift) < .00001f,
                                "stationary side paid out rope");
                }
            }
            var bank = new AcousticRoute();
            var lowSill = new Portal(new Point(0, -70), new Point(0, 1), -7);
            var wet = new Hoist(bank, lowSill, GateSize.Sluice);
            bank.Ridge = true;
            var dry = new Hoist(bank, lowSill, GateSize.Sluice);
            Require(MathF.Abs(wet.Depth - .6f) < .0001f && dry.Depth == 0 &&
                    wet.Moisture == dry.Moisture && wet.Free(2) == dry.Free(2) &&
                    Fittings.Leaf(wet).Vertices.Exists(v => v.Material == 1 && v.Position.Y == wet.Depth) &&
                    !Fittings.Leaf(dry).Vertices.Exists(v => v.Material == 1 && v.Position.Y == wet.Depth),
                    "immersion confused with damp or buried water, or changed the travel");
            Console.WriteLine($"Complete fitting library {total} triangles");
            Require(total < 25000, "fitting triangle budget");
            Require(Fittings.FirstTrophy(6, true) == 1 &&
                    Fittings.FirstTrophy(6, false) == 2 && Fittings.FirstTrophy(0, false) == 0, "gallery order");
            for (int i = 0; i < Fittings.Mounts; ++i)
            {
                Point mount = Fittings.Mount(i);
                Require(MathF.Abs(mount.X + 2.46f) + radius <= 0.37f &&
                        MathF.Abs(mount.Z - 3.35f) + radius <= 1.94f &&
                        highest + Fittings.Shelf < 1.45f, "trophy left mount");
            }
            Require(!MeshPolicy.Wide(65535) && MeshPolicy.Wide(65536) && MeshPolicy.Wide(200000) &&
                    MeshPolicy.Channel(0.5f) == 128 && MeshPolicy.Channel(1) == 255, "mesh packing");
            CheckResolution();
            CheckSurfaceNoise();
            Require(SceneResolution.Scale(1280, 720) == 1 && SceneResolution.Scale(2880, 1864) == 1 &&
                    SceneResolution.Scale(0, 900) == 1 && SceneResolution.Scale(3200, 1800) == 1,
                    "a native window was resized");
            foreach (var (w, h) in new[] { (3201, 1800), (5120, 2880), (2880, 5120), (4096, 2160) })
            {
                float scale = SceneResolution.Scale(w, h);
                Require(scale > 0 && scale <= .95f && scale == SceneResolution.Scale(h, w) &&
                        (long)(w * scale) * (int)(h * scale) <= SceneResolution.PixelBudget &&
                        (w != 5120 || scale == .625f), "dense scene resolution");
            }
            var usual = SceneQuality.At(SceneQuality.Default);
            Require(usual.Pixels == SceneResolution.PixelBudget && usual.ShadowMetres == 170 && usual.ShadowMap == 2048 &&
                    usual.Samples == 2 && usual.Scan == 1024 && usual.Sky == 2048,
                    "the default quality changed the picture");
            for (int i = 1; i < SceneQuality.Names.Length; ++i)
                Require(SceneQuality.At(i).Pixels > SceneQuality.At(i - 1).Pixels &&
                        SceneQuality.At(i).ShadowMetres > SceneQuality.At(i - 1).ShadowMetres &&
                        SceneQuality.At(i).Samples >= SceneQuality.At(i - 1).Samples && SceneQuality.At(i).Scan >= SceneQuality.At(i - 1).Scan &&
                        SceneQuality.At(i).Sky >= SceneQuality.At(i - 1).Sky, "quality order");
            Lantern small = default, beacon = default;
            small.Extend(new Vector3(-0.14f, 0.82f, -0.17f));
            small.Extend(new Vector3(0.14f, 1.18f, 0.17f));
            beacon.Extend(new Vector3(-1.19f, 15.57f, 0));
            beacon.Extend(new Vector3(1.19f, 18.03f, 0));
            Require(Vector3.Distance(small.Center, Vector3.UnitY) < 0.0001f &&
                    !small.Accepts(beacon.Center) && beacon.Range > small.Range &&
                    beacon.Strength > small.Strength, "lantern origin or power");
            // Camera on -Z sees this screen-space clockwise face. No handedness conversion.
            var cross = Vector3.Cross(new Vector3(1, 1, 0), new Vector3(2, 0, 0));
            Require(cross.Z < 0, "clockwise front face");
            var climate = new Climate(47, 0.47f, 12.5f, 0.69f, 21);
            var north = new Point(0, 1);
            var noon = new Daylight(Rules.Dusk / 2, north, climate, 0);
            var night = new Daylight((Rules.Night + Rules.Day) / 2, north, climate, 0);
            var squall = new Daylight(Rules.Dusk / 2, north, climate, 1);
            Require(noon.Day == 1 && night.Day == 0 && noon.Strength > night.Strength &&
                    noon.Strength > squall.Strength && noon.Haze < squall.Haze && noon.Sun == squall.Sun &&
                    noon.Clouds < squall.Clouds, "weather changed astronomy or failed to change light");
            for (int i = 0; i <= Rules.Day; i += 2)
            {
                var light = new Daylight(i, north, climate, 0);
                var before = new Daylight(i - 1, north, climate, 0);
                Require(MathF.Abs(light.Sun.Length() - 1) < 0.0001f && light.Key.Y >= 0 &&
                        Vector3.Distance(light.Sun, before.Sun) < 0.001f, "solar wrap");
            }
            // At both horizon crossings the driver still has a light.
            // The ground receives exactly the direct irradiance it did
            // before, including a black direct term at the handover.
            for (int rain = 0; rain <= 1; rain++)
            {
                int crossings = 0;
                var prior = noon;
                for (int tick = 0; tick <= Rules.Day * 2; tick++)
                {
                    var light = new Daylight(tick * .5f, north, climate, rain);
                    Require(light.KeyIntensity >= .01f && light.HorizonFade >= 0 && light.HorizonFade <= 1 &&
                            MathF.Abs(light.KeyIntensity * (1 - light.HorizonFade) - light.Strength) < 1e-7f,
                            "shadow carrier changed the strength of the sun or moon");
                    if (prior.Sun.Y * light.Sun.Y < 0)
                    {
                        Require(light.HorizonFade > .999f && prior.HorizonFade > .999f,
                                "cast shade flipped direction in view");
                        crossings++;
                    }
                    prior = light;
                }
                Require(crossings == 2 && prior.HorizonFade == 0, "missing sunset or dawn");
            }
            Console.WriteLine($"Fittings {total} triangles, cargo r={radius:F4} m height={highest:F3} m, " +
                              $"lid vertex clearance {minimum * 1000:F1} mm, {open} clear ticks");
        }
    }
}
