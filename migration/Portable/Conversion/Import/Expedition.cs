using System;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Migration.Import;
using Labyrinth.Session;
using Saved = Labyrinth.Migration.Checkpoints;
using static Labyrinth.Migration.Import.CheckpointImport;

namespace Labyrinth.Simulation
{
    // Compiled into the offline tool only. Populate a fresh, detached instance
    // without stepping, joining seats, rolling a chart, or resolving a reward.
    public sealed partial class Expedition
    {
        internal void ImportState(Saved.CheckpointTransfer state, VillageLife village, AwardLedger awards)
        {
            var r = state.Reconstruction;
            Require(At(r.LandingShift).Squared == 0 &&
                    state.Mechanisms.Constraints.Count(g => g.Role.StartsWith("perimeter/", StringComparison.Ordinal)) == 1,
                    "incompatible landfall or perimeter drives");
            Require(state.Parameters.GrazerKg == tuning.GrazerKg && state.Parameters.WeightKg == tuning.BarrelKg,
                    "different body masses");
            Run = state.Run;
            if ((Run & 1) != 0) Begin(crew);
            var m = state.Mechanisms;
            var d = state.District;
            var c = state.Cargo;
            int phase = state.Crossing.Phase;
            if (r.RebindSites)
            {
                // Before the directed phase was written, the reader supplies
                // an outward station. An actual launch moored alongside the
                // home ship is stronger evidence than that inferred station.
                var boat = m.Bodies.SingleOrDefault(b => b.Role == "launch");
                if (boat != null)
                {
                    var center = At(boat.Pose.Position);
                    if (center.Distance(Harbor.Boat(0)) < 0.002f && boat.Velocity.Linear.Z == 0) phase = 0;
                    Require(center.Distance(Harbor.Boat(phase)) < 0.002f, "ambiguous early launch station");
                }
            }
            crew.Restore(state.Tick, checked((int)state.Clock), phase);
            Lid = state.Crossing.Lid;
            Grip = c.Grip;
            Found = c.Found;
            Carrier = c.Owner is byte owner ? owner : -1;
            Holder = d.BarrelHolder is byte holder ? holder : -1;
            Wipe = d.Wipe;
            Feeding = d.Feeding;
            Latched = d.Latched;
            fear = d.FearTicks;
            Fruit = d.Fruit == null ? null : At(d.Fruit);
            foreach (ulong seed in state.Hold.Recent) hold.Bank(seed);
            hold.RestoreCount(state.Hold.Count);
            PaidMask = awards.PaidMask;
            foreach (var source in state.Crew)
            {
                int i = source.Id;
                ref Sailor p = ref crew.Mutable(i);
                p.Occupied = source.Participated;
                p.Online = source.Online;
                p.Life = source.Fate;
                p.Moving = source.Actor.Moving;
                p.Position = At(source.Actor.Position);
                p.Y = source.Actor.Y;
                p.Yaw = source.Actor.Yaw;
                p.Ack = source.Ack;
                p.Pitch = source.Pitch;
                p.Selected = source.Selected;
                p.Voice = source.Voice;
                p.Purse = source.Purse;
                p.Provisions = source.Provisions;
                p.WorkTicks = source.Spent;
                for (int slot = 0; slot < source.Slots.Length; slot++)
                    if (source.Slots[slot]) p.Items |= (byte)(1 << slot);
                p.Trophies = awards.Trophies[i];
                bleed[i] = source.Bleed;
                if (p.Occupied) ImportBody(state, (BodyId)i, "seat/" + i, source.Actor);
            }
            ImportBody(state, BodyId.Barrel, "barrel", d.Barrel);
            ImportBody(state, BodyId.Grazer, "grazer", d.Grazer);
            ImportBody(state, BodyId.Hunter, "hunter", d.Hunter);
            if (m.Pan != null) ImportBody(state, BodyId.Ballast, "ballast", null);
            if (!r.InitializePrize) ImportBody(state, BodyId.Tideglass, "tideglass", null);
            ImportGuide(state, DoorId.Entrance, "perimeter/0", Mechanics.EntranceTravel);
            if (m.Pan != null)
            {
                ImportGuide(state, DoorId.Lock, "shutter", Mechanics.LockTravel, m.Pan.LoadKg);
                ImportGuide(state, DoorId.Shortcut, "shortcut", Caught ? Mechanics.LockTravel : 0);
            }
            ImportGuide(state, DoorId.Sluice, "sluice", Mechanics.SluiceTravel, m.Plate.LoadKg);
            village.Village.ImportState(state);
        }

        void ImportGuide(Saved.CheckpointTransfer s, DoorId id, string role, float maximum, float load = 0)
        {
            if (id == DoorId.Sluice && s.Reconstruction.InitializeGateFromFraction)
            {
                float lift = maximum * s.District.GateFraction;
                float stop = Latched ? MathF.Floor(lift / Mechanics.Tooth) * Mechanics.Tooth : 0;
                doors[(int)id] = new Shutter(lift, 0, stop, load);
                return;
            }
            var joint = s.Mechanisms.Constraints.SingleOrDefault(c => c.Role == role);
            Require(joint?.Stop != null && joint.Kind == Saved.GuideKind.Vertical &&
                    joint.Travel >= -Mechanics.Bevel && joint.Travel <= maximum + Mechanics.Bevel,
                    "missing or overrun guide " + role);
            // The source solver can rest just through a hard stop. Preserve
            // speed and the actual ratchet stop, never infer a new catch.
            doors[(int)id] = new Shutter(Math.Clamp(joint.Travel, 0, maximum), joint.Speed, joint.Stop.Minimum, load);
        }

        void ImportBody(Saved.CheckpointTransfer s, BodyId id, string role, Saved.Actor actor)
        {
            var m = s.Mechanisms;
            var body = m.Bodies.SingleOrDefault(b => b.Role == role);
            Require(body != null, "missing body " + role);
            var place = s.Reconstruction.Placements.SingleOrDefault(p => p.Role == role);
            var support = Support.None;
            if (m.Pan?.Supported.Contains(role) == true) support |= Support.Pan;
            if (m.Plate.Supported.Contains(role)) support |= Support.Plate;
            if (m.Contacts.Any(c => c.First == "cradle" && c.Second == role || c.Second == "cradle" && c.First == role))
                support |= Support.Cradle;

            // An offline reservation travels with the launch while its old
            // disabled body can still be at the berth. Use the seat record.
            var pose = body.Pose;
            Point at = actor == null ? At(pose.Position) : At(actor.Position);
            float feet = actor?.Y ?? pose.Position.Y -
                (id == BodyId.Tideglass ? Harbor.CargoHalfHeight : Mechanics.BallastHalf);
            var v = body.Velocity.Linear;
            if (id == BodyId.Tideglass && Won)
            {
                // Securing makes the body fixed. Its transient contact can
                // expire on later ticks. The attachment survives, and the
                // original seated pose must still fit the actual socket.
                Require(Phase == 0 && body.Kind == Saved.MotionKind.Fixed && body.Enabled &&
                        place?.Origin == Saved.Origin.Cradle && v.X == 0 && v.Y == 0 && v.Z == 0 &&
                        at.Distance(Harbor.Cradle) < Mechanics.SeatTolerance &&
                        MathF.Abs(feet - Harbor.Deck - Harbor.Lip) < 0.025f &&
                        hold.Visible > 0 && hold[hold.Visible - 1] == Island.Seed, "invalid secured attachment");
                support |= Support.Cradle;
            }
            if (MathF.Abs(feet - Harbor.Deck) < 0.025f && (int)id < Rules.Crew)
            {
                if (place?.Origin == Saved.Origin.Launch && Harbor.OnBoat(at, Phase)) support |= Support.Boat;
                else if (Harbor.OnShip(at)) support |= Support.Ship;
                else if (Harbor.OnPier(at)) support |= Support.Pier;
            }
            bool active = (int)id >= Rules.Crew || crew[(int)id].Online && crew[(int)id].Life != Condition.Dead;
            if (!active) support &= Support.Boat;
            var q = pose.Rotation;
            float yaw = actor?.Yaw ?? MathF.Atan2(2 * (q.X * q.Z + q.W * q.Y), 1 - 2 * (q.X * q.X + q.Y * q.Y));
            bodies[(int)id] = new Body(at, feet, yaw, At(v), v.Y, support, active);
        }
    }
}
