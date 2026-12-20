using System;
using Labyrinth.Checks.Voyage;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // One command, even if subsequent inputs arrive before contact. Compare
        // the old owner's motion (or free drift) all the way through the take.
        static void CheckReach(Walk source, UseAction action, int sender = 0)
        {
            using var w = source.Fork();
            using var idle = source.Fork();
            var before = w.Game.Snapshot();
            Interaction offer = w.Game.Hint(sender);
            Require(offer.Action == action, "missing reach offer");
            bool pass = action == UseAction.Pass;
            int receiver = pass ? offer.Target : sender;
            bool coffer = before.Cargo.On(Support.Chest) && !before.Found;
            var kind = pass ? VoyageEventKind.Passed : VoyageEventKind.Lifted;
            Command use = w.Press(Verb.Use, sender), neutral = idle.Press(Verb.None, sender);
            for (int tick = 1; tick < Harbor.ReachDuration; tick++)
            {
                var s = w.Game.Snapshot();
                Require(s.ReachingSeat == receiver && s.ReachTicks == tick && s.Grip == before.Grip &&
                        s.Carrier == before.Carrier && s.Found == before.Found && s.PaidMask == 0 &&
                        s.Cargo.Equals(idle.Game[BodyId.Tideglass]) && !HasEvent(w.Game, kind) &&
                        w.Game.Hint(sender).Action == UseAction.None && w.Game.CanDrop(receiver),
                        $"early {action} or lost approach on tick {tick}");
                if (tick == 1 || tick == Harbor.ReachDuration - 1) w.Reload();
                if (tick == Harbor.ReachDuration / 2 && coffer)
                {
                    PendingCheckpoint(w, idle);
                    InterruptLift(w);
                }
                if (tick == Harbor.ReachDuration - 1) InterruptContact(w, receiver, pass);
                if (tick == 1) { w.Step(use, sender); idle.Step(neutral, sender); }
                else if (tick == 2) { w.Press(Verb.Use, sender); idle.Press(Verb.None, sender); }
                else { w.Wait(1); idle.Wait(1); }
            }
            int contacts = 0;
            foreach (var e in w.Game.Events)
            {
                if (e.Kind != kind) continue;
                var load = idle.Game[BodyId.Tideglass];
                Require(e.At.Equals(load.Position) && e.Y == load.Y, $"{action} sound left the vessel");
                Require(e.CommandSequence == use.Sequence && e.Seat == sender &&
                        e.Target == (pass ? receiver : before.Carrier) && e.Tick == before.Tick + Harbor.ReachDuration,
                        $"lost {action} command across restore");
                contacts++;
            }
            Require(contacts == 1 && w.Game.HeldBy(receiver) && w.Game.ReachingSeat == -1 && w.Game.ReachTicks == 0 &&
                    w.Game[BodyId.Tideglass].Equals(idle.Game[BodyId.Tideglass]) && w.Game.PaidMask == 0,
                    $"wrong {action} contact, premature drive or payout");
        }

        static void InterruptLift(Walk pending)
        {
            using var leaving = pending.Fork();
            Point back = -Point.Forward(leaving.Game[0].Yaw);
            for (int i = 0; i < 2; i++) leaving.Step(leaving.Input(walk: back));
            Require(leaving.Game.ReachingSeat == -1 && !leaving.Game.Found &&
                    leaving.Game[BodyId.Tideglass].Equals(pending.Game[BodyId.Tideglass]),
                    "stepping out of reach dragged the supported load");
            using var resident = pending.Fork();
            resident.Village.WantsGlass = true;
            resident.Village.Resident = new Body(resident.Game[BodyId.Tideglass].Position + new Point(1, 0), 0);
            resident.Wait(1);
            Require(resident.Game.ReachingSeat == -1 && resident.Game.Grip == Grip.Resident && !resident.Game.Found,
                    "pending lift reserved the load against a local resident");
            resident.Village.Resident = default;
            resident.Wait(Harbor.ReachDuration);
            Require(resident.Game.Grip == Grip.Free && !resident.Game.Found, "cancelled reach resumed after a drop");
        }

        static void InterruptContact(Walk pending, int receiver, bool pass)
        {
            Point facing = Point.Forward(pending.Game[receiver].Yaw);
            Grip original = pending.Game.Grip;
            void Cancel(Action<Walk> interrupt, Grip expected, string reason)
            {
                using var branch = pending.Fork();
                interrupt(branch);
                Require(branch.Game.Grip == expected && branch.Game.ReachingSeat == -1 && branch.Game.ReachTicks == 0 &&
                        !HasEvent(branch.Game, VoyageEventKind.Lifted) && !HasEvent(branch.Game, VoyageEventKind.Passed),
                        reason);
                branch.Contacts.Obstruction = null;
                branch.Reload();
                branch.Wait(Harbor.ReachDuration);
                Require(!branch.Game.HeldBy(receiver) && branch.Game.PaidMask == 0, "cancelled transfer restarted");
            }
            Cancel(w => w.Press(Verb.Drop, receiver), original, "receiver could not withdraw");
            Cancel(w => w.Press(Verb.None, receiver, -facing), original, "received behind the back");
            Cancel(w => { w.Game.Leave(receiver); w.Game.Join(receiver); }, original, "receiver rejoined pending");
            if (pass)
            {
                int sender = pending.Game.Carrier;
                Cancel(w => w.Press(Verb.Drop, sender), Grip.Free, "sender could not drop");
                Cancel(w => w.Game.Leave(sender), Grip.Free, "absent sender passed cargo");
            }
            if (original == Grip.Resident)
                Cancel(w => { w.Village.Resident = default; w.Wait(1); }, Grip.Free, "reclaimed from absent resident");
            if (pending.Game[BodyId.Tideglass].On(Support.Chest))
                Cancel(w =>
                {
                    Point palm = w.Game[BodyId.Tideglass].Position + Harbor.RailOffset(facing, 1);
                    w.Contacts.Obstruction = new Block(palm, new Point(0.02f, 0.02f), 2);
                    w.Wait(1);
                }, original, "grasp through a last-tick obstruction");
        }
    }
}
