using Labyrinth.Contracts;
using Labyrinth.Motion;

namespace Labyrinth.Player
{
    // Only the player reads actor poses. The offline body solver takes
    // dressed proportions, supports and local gestures in metres.
    internal static class WorkObservation
    {
        const byte Sleeping = 0, Tending = 3; // resident pose in ActorPose, checked against Life.Job

        static bool Still(in ActorPose actor) => actor.Kind == ActorKind.Resident && actor.Body.Visible &&
            actor.LoadKg == 0 && actor.Velocity.Squared == 0;

        // Earlier charts report the floor. Fitted rooms support the
        // resident on the mat even during the pause before sleep.
        // Roll over the edge across roughly one boot length.
        internal static void OnMat(in BedSupport bed, ref BodyInput input)
        {
            var offset = input.Position - bed.Bed;
            float inset = System.MathF.Min(
                bed.HalfLength - System.MathF.Abs(offset.Dot(bed.Headward)),
                bed.HalfWidth - System.MathF.Abs(offset.Dot(bed.Headward.Right)));
            float t = Rules.Clamp(0.5f + inset / 0.28f, 0, 1);
            input.Bottom += (bed.MatY - input.Bottom) * (t * t * (3 - 2 * t));
            input.Left = input.Right = new FootSupport(input.Position, input.Bottom);
        }

        public static void Bedroom(IIsland island, in ActorPose actor, ref BodyInput input)
        {
            if (actor.Kind != ActorKind.Resident || !actor.Body.Visible || !(island is ISettlement town) ||
                (uint)actor.Id >= town.Homes.Count) return;
            var home = town.Homes[actor.Id];
            var walls = town.Plots[home.Plot].Walls;
            if (!walls.Contains(input.Position)) return;
            bool fitted = Interior.TryGet(island, actor.Id, out var room);
            if (System.MathF.Abs(actor.Body.Bottom - home.Floor) > 0.002f &&
                (!fitted || System.MathF.Abs(actor.Body.Bottom - room.MatY) > 0.002f ||
                 !room.Bedding.Contains(actor.Body.At, 0.001f))) return;
            var bed = fitted
                ? new BedSupport(room.Bed, room.Headward, room.MatY, room.Pillow, room.PillowY)
                : BedSupport.Centred(home.Bed, -home.Outward, home.Floor,
                                     System.MathF.Abs(walls.Half.Dot(home.Outward)));
            OnMat(bed, ref input);
            // A long stop can settle on the mat while still awake.
            // Allow the actor stream's 1/1024 m quantisation per axis.
            if ((actor.Pose == Sleeping || fitted && actor.Pose == DayLife.Sitting) &&
                Still(actor) && actor.Body.At.Distance(home.Bed) <= .072f)
            {
                input.Bed = bed;
                input.SittingUp = actor.Pose == DayLife.Sitting;
            }
        }

        // A keeper can turn to a guest without stepping away from
        // the counter. The work clock resumes a few steps of the
        // solver before the body finishes turning back.
        static HandWork AtCounter(IIsland island, in ActorPose actor, float phase)
        {
            bool tending = actor.Pose == Tending;
            if (!Interior.TryGet(island, actor.Id, out var bar) || !bar.Loft.Built ||
                actor.Body.At.Distance(bar.Host) >= .045f || System.MathF.Abs(actor.Body.Bottom - bar.Floor) >= .01f ||
                tending && actor.Attention.Distance(bar.Caller) >= .01f) return default;
            float front = Point.Forward(actor.Body.Yaw).Dot(bar.Counter.Face);
            return front > -.12f ? new HandWork(bar, phase, tending && front > .97f) : default;
        }

        public static HandWork Observe(IIsland island, in ActorPose actor, in ActorPose previous, float alpha)
        {
            if (actor.Pose is not (Tending or DayLife.Greeting) || !Still(actor)) return default;
            if (actor.Pose == DayLife.Greeting)
                return island is ISettlement inns && (uint)actor.Id < inns.Homes.Count && inns.Homes[actor.Id].Work == Trade.Inn
                    ? AtCounter(island, actor, actor.Phase) : default;
            bool continuing = previous.Id == actor.Id && previous.Kind == actor.Kind &&
                              previous.Pose == Tending && previous.LoadKg == 0 && previous.Velocity.Squared == 0;

            // Anyone may draw here, even on charts without a job ledger.
            // Match the actual grip, gaze and footing in the actor stream.
            // Both endpoints can be rounded by 1/1024 m on each axis.
            Point center = island.Port.Well;
            Point handle = actor.Attention - center;
            if (System.MathF.Abs(handle.Length - Wellhead.GripOffset) < .002f &&
                actor.Body.At.Distance(center + handle.Unit * Wellhead.StandOff) < Wellhead.Tolerance + .005f)
            {
                Point toGrip = actor.Attention - actor.Body.At;
                float height = island.Sample(center).Y + Wellhead.GripHeight - actor.Body.Bottom;
                const float limit = Wellhead.Reach + .005f;
                if (toGrip.Unit.Dot(Point.Forward(actor.Body.Yaw)) > .965f &&
                    toGrip.Squared + (height - 1.2f) * (height - 1.2f) <= limit * limit)
                {
                    // Unlike a walking cycle, the windlass reverses.
                    float turn = actor.Phase;
                    if (continuing && previous.Attention.Distance(actor.Attention) < .004f)
                        turn = previous.Phase + System.MathF.IEEERemainder(turn - previous.Phase, 1) * alpha;
                    return HandWork.Draw(turn - System.MathF.Floor(turn), toGrip.Length, height);
                }
            }
            if (!(island is ISettlement town) || (uint)actor.Id >= town.Homes.Count) return default;
            MarketRole role = Market.For(island).Role(actor.Id);
            if (role == MarketRole.None) return default;
            Point at = actor.Body.At;
            float cycle = continuing ? Walking.Blend(previous.Phase, actor.Phase, alpha) : actor.Phase % 1;
            if (role == MarketRole.Innkeeper)
            {
                var bar = AtCounter(island, actor, cycle);
                if (bar.Active) return bar;
            }
            Point station = town.Homes[actor.Id].Workplace;
            float reach = actor.Id == town.Attendant ? 0.17f : actor.Id == town.Farm.Farmer ? 0.39f : 0.82f;
            // Distant actor positions may be rounded by 1/1024 m per axis.
            if (at.Distance(station) > reach + 0.002f &&
                !(role == MarketRole.Sailor && town.Port.Harbor.OnPier(at)))
            {
                // Off duty, anyone can portion goods at the market.
                // Require both the gaze on the shelf and physical reach.
                if (actor.Attention.Distance(town.Port.Market) > .002f ||
                    at.Distance(actor.Attention) > .822f) return default;
                role = MarketRole.Innkeeper;
            }

            return new HandWork(role, cycle, actor.Attention.Distance(at) < 1);
        }
    }
}
