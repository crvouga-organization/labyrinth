using System;
using System.Linq;
using Labyrinth.Contracts;

namespace Labyrinth.Migration.Checkpoints
{
    internal sealed partial class Reader
    {
        private static bool Near(Xyz a, float x, float z, float tolerance) =>
            MathF.Sqrt((a.X - x) * (a.X - x) + (a.Z - z) * (a.Z - z)) <= tolerance;

        private void Validate(CheckpointTransfer state, CheckpointChart chart)
        {
            var d = state.District;
            var cargo = state.Cargo;
            var crossing = state.Crossing;
            var rig = state.Mechanisms;
            var layout = state.Layout;
            var plate = rig.Plate;
            Check(rig.Pier == null || rig.Pier.Shape.Kind == ShapeKind.Box, "pier footprint");
            Check(Finite(state.Reconstruction.LandingShift) && Finite(state.Reconstruction.TownShift),
                "survey displacement");
            Check(Near(plate.Pose.Position, layout.Plate.X, layout.Plate.Z, 0.001f) &&
                  Math.Abs(plate.Shape.Parameters[0] - layout.HalfPlate) < 0.001f &&
                  Math.Abs(plate.Shape.Parameters[2] - layout.HalfPlate) < 0.001f, "scale footprint");
            Check(rig.Rocks.Select(r => (r.TileX, r.TileZ, r.Instance)).Distinct().Count() == rig.Rocks.Length,
                "repeated rock placement");
            foreach (Rock rock in rig.Rocks)
                Check(chart.MatchesRock != null && chart.MatchesRock(rock), "rock chart binding");
            Body BodyFor(string role) => rig.Bodies.FirstOrDefault(b => b.Role == role)
                ?? throw Error("missing " + role);
            bool Active(byte id) => id < Rules.Crew && state.Crew[id].Participated &&
                state.Crew[id].Online && state.Crew[id].Fate == Condition.Awake;
            int fruit = d.Fruit == null ? 0 : 1;
            foreach (Seat s in state.Crew)
            {
                Check(!s.Online || s.Participated, "unknown online seat");
                Check(s.Provisions <= 120 && s.Purse <= 5 && s.Spent < Rules.Hz, "seat provisions");
                fruit += s.Slots.Count(x => x);
                var b = BodyFor(ActorRoles[s.Id]);
                // Offline positions are reservations that drift with the boat,
                // independently of the disabled physical body left behind.
                if (s.Online && s.Fate != Condition.Dead)
                    Check(b.Enabled && s.Actor.Alive &&
                        Near(b.Pose.Position, s.Actor.Position.X, s.Actor.Position.Z, 0.001f) &&
                        Math.Abs(b.Pose.Position.Y - 0.88f - s.Actor.Y) < 0.001f,
                        "online body position");
            }
            Check(fruit <= 1, "duplicate fruit");
            Check(d.BarrelHolder is not byte holder || Active(holder), "barrel holder");
            Check(crossing.Phase < Harbor.Journey * 2 && crossing.Lid <= Harbor.Open &&
                  crossing.Stores <= chart.InitialStores, "ship manifest");
            Check((cargo.Grip == Grip.Secured) == cargo.Won &&
                  (!cargo.Won || (!d.Wipe && cargo.Found && state.Hold.Recent.Length > 0 &&
                    state.Hold.Recent[^1] == state.Seed)), "payout or display");
            if (cargo.Grip is Grip.Player or Grip.Stowing)
                Check(cargo.Owner is byte player && Active(player) && player != d.BarrelHolder && cargo.Found,
                    "Tideglass carrier");
            if (cargo.Grip == Grip.Resident)
                Check(cargo.Owner is byte id && id < state.Village.Residents.Length &&
                      state.Village.Residents[id].Body.Alive, "resident owner");

            if (!state.Reconstruction.InitializePrize)
            {
                Body prize = BodyFor("tideglass");
                Check(prize.Enabled && prize.Kind == (cargo.Won ? MotionKind.Fixed : MotionKind.Dynamic) &&
                      prize.Shapes.Length == 1 && prize.Shapes[0].Kind == ShapeKind.RoundedCylinder &&
                      prize.Shapes[0].MassKg == Harbor.CargoKg, "Tideglass mass and mobility");
                float[] dimensions = prize.Shapes[0].Parameters;
                Check(Math.Abs(dimensions[0] + dimensions[2] - Harbor.CargoHalfHeight) < 0.0001f &&
                      Math.Abs(dimensions[1] + dimensions[2] - Harbor.CargoRadius) < 0.0001f &&
                      rig.Cradle.Shape.Kind == ShapeKind.Cylinder &&
                      Math.Abs(rig.Cradle.Shape.Parameters[0] * 2 - Harbor.Lip) < 0.0001f, "cargo dimensions");
                if (cargo.Won)
                {
                    Xyz socket = rig.Cradle.Pose.Position, at = prize.Pose.Position;
                    Check(Near(at, socket.X, socket.Z, 0.14f) &&
                          Math.Abs(at.Y - socket.Y - Harbor.CargoHalfHeight - Harbor.Lip / 2) <= 0.025f,
                        "secured cargo outside the cradle");
                }
            }
            if (!state.Reconstruction.RebindSites)
            {
                Check(chart.Landing == state.Layout.Refuge, "landing binding");
                var harbor = new Harbor(new Point(chart.Landing.X, chart.Landing.Z));
                Point launch = harbor.Boat(crossing.Phase);
                var boat = BodyFor("launch");
                Check(boat.Enabled && boat.Kind == MotionKind.KinematicPosition &&
                      Near(boat.Pose.Position, launch.X, launch.Z, 0.002f) &&
                      Math.Abs(boat.Pose.Position.Y - Harbor.Deck) < 0.001f &&
                      Near(rig.Cradle.Pose.Position, harbor.Cradle.X, harbor.Cradle.Z, 0.002f), "hull station");
                var lid = BodyFor("lid");
                var rotation = lid.Pose.Rotation;
                float angle = 1.73f * Rules.Ease(crossing.Lid / (float)Harbor.Open);
                Check(lid.Enabled && lid.Kind == MotionKind.KinematicPosition &&
                      Near(lid.Pose.Position, layout.Prize.X, layout.Prize.Z + 0.49f, 0.001f) &&
                      Math.Abs(rotation.X * MathF.Sin(angle / 2) + rotation.W * MathF.Cos(angle / 2)) > 0.999999f,
                    "coffer angle or hinge");
            }

            if (!state.Reconstruction.InitializeGateFromFraction)
            {
                var gate = rig.Constraints.First(c => c.Role == "sluice");
                Check(gate.Stop.Maximum == 3.5f && gate.Stop.Minimum >= 0 &&
                      Math.Abs(Math.Clamp(gate.Travel / 3.5f, 0, 1) - d.GateFraction) < 0.001f, "sluice clearance");
                ValidateLift(gate);
            }
            if (rig.Pan != null)
            {
                Constraint shutter = rig.Constraints.First(c => c.Role == "shutter");
                Constraint back = rig.Constraints.First(c => c.Role == "shortcut");
                Limit catchStop = shutter.Stop, pin = back.Stop;
                Check(catchStop.Maximum == 4 && catchStop.Minimum is 0 or 4 && pin.Minimum == 0 &&
                      pin.Maximum == catchStop.Minimum, "lock catch and shortcut pin");
                var rail = rig.Constraints.First(c => c.Role == "ballast");
                Check(rig.Runner.Shape.Kind == ShapeKind.Box && Near(rig.Pan.Pose.Position, rail.Anchor.Position.X,
                    rail.Anchor.Position.Z, 0.001f), "ballast rail");
                ValidateLift(shutter);
                ValidateLift(back);
            }

            void ValidateLift(Constraint c)
            {
                // The pawl bevel can engage slightly before the nominal stop.
                Check(c.Travel >= c.Stop.Minimum - 0.025f && c.Travel <= c.Stop.Maximum + 0.025f,
                    "shutter outside guide travel");
            }
        }
    }
}
