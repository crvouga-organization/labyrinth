using System;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Tests.Journey
{
    internal sealed partial class JourneyDriver
    {
        void Visit(GuardianHome home, Passages port)
        {
            bool gallery = home.Kind == GuardianKind.Vey;
            stage = $"Visit {home.Kind}";
            if (gallery) Step(Input(0, slot: Outfitter.SpearSlot));
            Use(gallery ? UseAction.BuySpear : UseAction.Buy);
            Route(Site.Port.Exit, map: port);
            if (gallery)
            {
                // A free stride can clear more of a bridge end than a
                // loaded return. Walk back to the same counter unladen.
                using var back = Fork();
                back.stage = "Unladen return to counter";
                back.Route(Site.Port.Counter, map: port);
                back.Face(Site.Port.Seller);
                back.game.Hint(0, out var status);
                back.Check(status == OfferStatus.Equipped, "could not address the outfitter again");
            }
            Road(true);
            if (gallery)
            {
                foot = Passages.District(Site, .5f, Mechanics.SailorRadius + .35f);
                Cross(DoorId.Entrance, Works.Entrance, true);
            }
            else
            {
                Point low = Here, high = Here;
                void Include(Point p)
                {
                    low = new Point(MathF.Min(p.X, low.X), MathF.Min(p.Z, low.Z));
                    high = new Point(MathF.Max(p.X, high.X), MathF.Max(p.Z, high.Z));
                }
                foreach (var wall in Site.FittedWalls()) Include(wall.Center);
                Include(home.Visitor);
                Point margin = new Point(45, 45);
                foot = new Passages(Site, low - margin, high + margin, .5f, Mechanics.SailorRadius + .35f, true);
            }
            Route(home.Visitor);
            Face(Here + (Here - home.At));
            Check(game.Hint(0).Action != UseAction.Guardian, "offer facing away");
            Face(home.At);
            Check(game.Hint(0).Action == UseAction.Guardian && game.Hint(1).Action != UseAction.Guardian,
                "wrong speaker or distant offer");
            Reload();
        }

        // Fork at the ordinary prompt. Press from the real approach, reload
        // against the body, speak there and back out under player control.
        void CheckApproach(GuardianHome home)
        {
            using var walk = Fork();
            Point start = Here, axis = (home.At - start).Unit;
            for (int tick = 0; tick < Rules.Hz; ++tick)
            {
                walk.Step(walk.Input(0, axis, axis));
                walk.Check((home.At - walk.Here).Dot(axis) > .80f, "entered the guardian");
                if (tick == Rules.Hz / 2) walk.Reload();
            }
            walk.Check(walk.Here.Distance(home.At) < 1 && !walk.game[0].Moving &&
                walk.game.Seat(0).Body.On(Support.Ground), "stopped short, climbed or walked in place");
            walk.Check(walk.game.Hint(0).Action == UseAction.Guardian, "lost the close offer");
            walk.Use(UseAction.Guardian);
            float stopped = walk.Here.Distance(home.At);
            walk.Step(walk.Input(0, -axis, axis));
            walk.Check(walk.Here.Distance(home.At) > stopped + .08f, "pinned on withdrawal");
            walk.Go(start, face: axis);
            walk.Check(walk.game.Hint(0).Action == UseAction.Guardian, "lost the visitor on retreat");
        }

        // At the gallery, confront the same body on the paid return
        // with the actual chest load. Leave the timed passage untouched.
        void CheckLoadedApproach(GuardianHome home)
        {
            using var walk = Fork();
            walk.stage = "Carrying to the gallery";
            walk.Cross(DoorId.Sluice, Works.Sluice, false);
            walk.Cross(DoorId.Shortcut, Works.Shortcut, false);
            Point outwards = (home.Visitor - home.At).Unit;
            walk.Route(home.At + outwards * 2.4f);
            walk.Face(home.At, -.4f);
            walk.Wait(12);

            Point axis = (home.At - walk.Here).Unit;
            float closest = float.MaxValue;
            void Carry(Command command)
            {
                walk.Step(command);
                closest = MathF.Min(closest, walk.Cargo.Position.Distance(home.At));
                walk.Check(closest > .77f && walk.Here.Distance(home.At) > .8f && walk.game.HeldBy(0),
                    "carried through the guardian or lost the load");
            }
            for (int i = 0; i < 18; ++i)
            {
                Carry(walk.Input(0, axis, axis));
                if (i == 10) walk.Reload();
            }
            walk.Check(closest < .83f, "stopped short of the shell");
            for (int i = 0; i < 15; ++i) Carry(walk.Approach(0, default, axis.Right, -.4f));
            for (int i = 0; i < 15; ++i) Carry(walk.Approach(0, default, home.At - walk.Here, -.4f));
            outwards = (walk.Here - home.At).Unit;
            for (int i = 0; i < 15; ++i) Carry(walk.Input(0, outwards));
            walk.Check(walk.Cargo.Position.Distance(home.At) > 1.5f && walk.game.HeldBy(0) &&
                walk.game.Caught && walk.game.Latched && !walk.game.Won, "pinned or lost the loaded return");
        }
    }
}
