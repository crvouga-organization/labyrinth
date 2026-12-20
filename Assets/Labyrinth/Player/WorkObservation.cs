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

        public static BedSupport Rest(IIsland island, in ActorPose actor)
        {
            // A missed sample, idle pose or early arrival at the threshold
            // cannot put somebody to bed. Use the same 7 cm as Resident.InBed,
            // allowing the actor stream's 1/1024 m quantisation per axis.
            if (actor.Pose != Sleeping || !Still(actor) || !(island is ISettlement town) ||
                (uint)actor.Id >= town.Homes.Count) return default;
            var home = town.Homes[actor.Id];
            if (actor.Body.At.Distance(home.Bed) > 0.072f ||
                System.MathF.Abs(actor.Body.Bottom - home.Floor) > 0.002f) return default;
            if (Interior.TryGet(island, actor.Id, out var room))
                return new BedSupport(room.Bed, room.Headward, room.MatY, room.Pillow, room.PillowY);
            return new BedSupport(home.Bed, -home.Outward, home.Floor + 0.054f,
                                  home.Bed - home.Outward * 0.738f, home.Floor + 0.153f);
        }

        public static HandWork Observe(IIsland island, in ActorPose actor, in ActorPose previous, float alpha)
        {
            if (actor.Pose != Tending || !Still(actor) || !(island is ISettlement town) ||
                (uint)actor.Id >= town.Homes.Count) return default;
            MarketRole role = Market.For(island).Role(actor.Id);
            if (role == MarketRole.None) return default;
            Point at = actor.Body.At;
            Point station = town.Homes[actor.Id].Workplace;
            float reach = actor.Id == town.Attendant ? 0.17f : actor.Id == town.Farm.Farmer ? 0.39f : 0.82f;
            // Distant actor positions may be rounded by 1/1024 m per axis.
            if (at.Distance(station) > reach + 0.002f &&
                !(role == MarketRole.Sailor && new Harbor(town.Port.Landing).OnPier(at))) return default;

            float cycle = previous.Id == actor.Id && previous.Kind == actor.Kind && previous.Pose == Tending &&
                          previous.LoadKg == 0 && previous.Velocity.Squared == 0
                ? Walking.Blend(previous.Phase, actor.Phase, alpha) : actor.Phase % 1;
            return new HandWork(role, cycle, actor.Attention.Distance(at) < 1);
        }
    }
}
