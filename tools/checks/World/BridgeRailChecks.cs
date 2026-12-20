using System;
using System.Linq;
using Labyrinth.Audio;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Player;
using Labyrinth.Simulation;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static void CheckBridgeRails(SurveyedIsland island)
        {
            var deck = island.Port.Bridge;
            int id = Array.FindIndex(island.Atlas.Town.Sites.ToArray(), s => s.Kind == Feature.Bridge);
            Require(id >= 0, $"Missing port bridge on {island.Seed}");
            var site = island.Atlas.Town.Sites[id];
            var note = AtlasInspector.Read(island.Atlas, new AtlasAddress(AtlasPage.Town, site.Cell, id + 1));
            float gap = 2 * deck.Half.Z - .352f;
            Require(site.Y == deck.Top && site.Radius == deck.Half.X && gap >= 2 * Travel.Load &&
                    note.Text.Contains(FormattableString.Invariant($"Between caps {gap:F3} m")),
                    $"Lost the port bridge section on {island.Seed}");

            // Check new traffic at compilation. An issued road may instead
            // need to be walked around a corner of the original structure.
            var rails = new BridgeRails(deck);
            for (int i = 1; i < island.Road.Count; ++i)
            {
                Point a = island.Road[i - 1], b = island.Road[i];
                Require(!rails.Crosses(a, b, Travel.Load) && !rails.Crosses(b, a, Travel.Load),
                        $"No loaded turn on {island.Seed} from {a} to {b}");
            }
            CheckBridgeContacts(island);
        }

        internal static void CheckBridgeContacts(IIsland island)
        {
            Block deck = island.Port.Bridge;
            var rails = new BridgeRails(deck);
            Point along = rails.Along, across = rails.Across;
            float y = deck.Top, side = rails.Width - .084f;
            Point post = deck.Center + across * side, bay = post + along * (rails.Span / 6);
            var ground = new Ground(island, !island.Port.Abandoned);
            var boat = new Harbor(island.Port.Landing).Boat(Harbor.Journey);
            var frame = new MotionFrame { Boat = boat, BoatTo = boat };
            for (int i = 0; i < (int)DoorId.Count; ++i)
                frame.Guides[i] = Mechanics.Drive((DoorId)i, island.Works, default, true, false, false);
            using var contacts = new SurveyContacts();
            contacts.Bind(island, frame);
            var report = new ContactReport();

            void Ray(Point p, float rise, bool open)
            {
                Point a = p - across * .6f, b = p + across * .6f;
                float level = y + rise;
                var sound = new SoundContact(Cue.Foot, b, level).Screened(island, new AcousticScene(a, level, 0));
                Require(contacts.Clear(a, level, b, level) == open && ground.Visible(a, level, b, level) == open &&
                        (open ? sound.Obstruction == 0 : sound.Obstruction >= .16f),
                        $"Bridge sight, reach or sound on {island.Seed} at {p} +{rise} m");
            }
            Ray(post, .4f, false);
            Ray(post, 1.1f, false);
            Ray(post, 1.16f, true);
            Ray(bay, .5215f, false);
            Ray(bay, .75f, true);
            Ray(bay, .986f, false);

            const float pad = Mechanics.SailorRadius;
            var near = post - across * .39f;
            Require(!ground.Clear(deck.Center, post, pad) && !ground.Clear(near, post, pad) &&
                    ground.Clear(near, deck.Center, pad), "Resident blocked on leaving old timber");
            Point corner = post + along * (rails.Span + .27f) - across * .30f;
            Require(rails.Crosses(corner, corner + across * .10f + along * .01f, pad, leaving: true) &&
                    !rails.Crosses(corner, corner - across * .10f, pad, leaving: true),
                    "A step deeper into the cap counted as egress");

            // The rounded physics shapes can touch a face without occupying
            // it. Rebinding at a toe or rim must not open that piece.
            void Touch(BodyId id, Point at, float bottom)
            {
                bool crew = id == BodyId.Seat0;
                Array.Clear(frame.Bodies, 0, frame.Bodies.Length);
                frame.Bodies[(int)id] = new BodyDrive(new Body(at, bottom), crew ? Mechanics.SailorKg : Harbor.CargoKg,
                    crew ? pad : Harbor.CargoRadius, crew ? Mechanics.SailorHeight : 2 * Harbor.CargoHalfHeight, default, 0);
                int installed = 0;
                BridgeContacts.Bind(island, frame, new DeferredSolids(), _ => installed++);
                Require(installed == 2 * BridgeRails.Pieces, "Resting contact deferred a timber");
            }
            Touch(BodyId.Seat0, post - across * .38f, y + 1.08f);
            Touch(BodyId.Tideglass, bay - across * .35f, y + .269f);
            Array.Clear(frame.Bodies, 0, frame.Bodies.Length);

            Body Drive(BodyId id, Body body, Point velocity)
            {
                bool crew = id == BodyId.Seat0;
                var drive = new BodyDrive(body, crew ? Mechanics.SailorKg : Harbor.CargoKg,
                    crew ? pad : Harbor.CargoRadius, crew ? Mechanics.SailorHeight : 2 * Harbor.CargoHalfHeight,
                    velocity, body.Vertical);
                frame.Bodies[(int)id] = drive;
                report.Begin();
                contacts.Solve(frame, report);
                return report.Read(id, drive);
            }

            // Same press, changed heading. Preserve the outermost usable
            // lane and keep support on the boards throughout the step.
            foreach (int sign in new[] { -1, 1 })
            {
                Body walker = new Body(deck.Center, y);
                for (int n = 0; n < 32; ++n)
                    walker = Drive(BodyId.Seat0, walker, across * (sign * side * Rules.Hz / 32));
                float left = side - sign * (walker.Position - deck.Center).Dot(across) - .092f - pad;
                Require(left >= -.001f && left < .065f && walker.On(Support.Bridge),
                        $"Sailor crossed the rail on {island.Seed}");
                Point start = deck.Center + across * (sign * (side - .092f - pad - .003f));
                walker = new Body(start, y);
                for (int n = 0; n < 32; ++n) walker = Drive(BodyId.Seat0, walker, along * 1.7025f);
                Require(walker.On(Support.Bridge) && walker.Position.Distance(start) > 1.81f, "Lost clear deck width");

                // The load rounds the outer corner. Both endpoints fit,
                // but the chord between them cuts the cap by 10 mm.
                Point tip = post + along * (sign * rails.Span);
                Point outwards = (across + along * sign).Unit;
                Point center = tip + outwards * (.092f * MathF.Sqrt(2) + Harbor.CargoRadius - .01f);
                Point a = center - outwards.Right * .11f, b = center + outwards.Right * .11f;
                float level = y + Harbor.GripHeight;
                Require(!rails.Crosses(a, a, .30f) && !rails.Crosses(b, b, .30f) &&
                        Drive(BodyId.Tideglass, new Body(a, level), (b - a) * Rules.Hz).Position.Equals(a),
                        $"Loaded turn through the end cap on {island.Seed}");
                Point outside = a + outwards * .02f;
                var passed = Drive(BodyId.Tideglass, new Body(outside, level), (b - a) * Rules.Hz);
                Require(passed.Position.Distance(outside) > .21f, "Lost the clear side of a loaded turn");
            }

            foreach (var id in new[] { BodyId.Seat0, BodyId.Tideglass })
            foreach (float rise in new[] { 0, Harbor.GripHeight })
            {
                Array.Clear(frame.Bodies, 0, frame.Bodies.Length);
                Point other = deck.Center - across * side;
                bool Open(Point p) => contacts.Clear(p - across * .18f, y + .8f, p + across * .18f, y + .8f);
                var body = new Body(post, y + rise);
                bool crew = id == BodyId.Seat0;
                void Bind()
                {
                    frame.Bodies[(int)id] = new BodyDrive(body, crew ? Mechanics.SailorKg : Harbor.CargoKg,
                        crew ? pad : Harbor.CargoRadius, crew ? Mechanics.SailorHeight : 2 * Harbor.CargoHalfHeight, default, 0);
                    contacts.Bind(island, frame);
                }
                Bind();
                Require(Open(post) && !Open(other), "Saved overlap opened the wrong bay");
                for (int i = 0; i < 10; ++i)
                {
                    // Pick up a loose vessel while backing out. The live
                    // handrail above it limits lift but allows withdrawal.
                    bool lift = !crew && rise == 0 && i < 3;
                    if (lift) body = new Body(body.Position, body.Y, vertical: 3.2f);
                    body = Drive(id, body, -across * 3);
                    if (i == 0) Bind();
                    if (lift) Require(body.Position.Distance(post) > .099f * (i + 1) &&
                                      body.Y + 2 * Harbor.CargoHalfHeight <= y + .9211f, "Pinned below a rail");
                }
                Require(!Open(post) && body.Position.Distance(post) > .98f, "Timber failed to return after egress");
                for (int i = 0; i < 12; ++i) body = Drive(id, body, across * 3);
                Require(body.Position.Distance(post) > .37f, "Entered old timber twice");
            }
        }
    }
}
