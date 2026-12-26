using static System.MathF;

namespace Labyrinth.Contracts
{
    public sealed partial class WildRange
    {
        // Lateral sweep in adult lengths. Foot pressure only affects a
        // narrower strip inside this envelope, without the moving brush.
        public static float HalfBreadth(Creature form) => form switch
        {
            Creature.Turtle => .94f,
            Creature.Snake => .14f,
            Creature.Wolf => .39f,
            Creature.Deer or Creature.Goat => .31f,
            _ => .36f
        };

        // Radius of the strip underfoot, in metres, inside the moving body.
        public float Tread => Species.Length * Min(WildTrail.HalfStance, HalfBreadth(Species.Form));

        // Historical pressure along the fitted trail. Consult one stop per
        // departure in an undisturbed day, including delays at the entrance.
        // A search that turns back early retraces the outward line and never
        // reaches the separately fitted return. Distances are in metres.
        public (int Visits, float Reach, bool Retraces) DailyPassages(bool water)
        {
            var trail = water ? Water : Food;
            if (!Walking || cycle <= 0 || trail.Length <= 0 || streams <= 0) return default;
            float duration = water ? drink : forage;
            float visit = water ? sip : meal;
            bool partial = duration + (water ? fromWater : fromFood) + visit > span;
            float time = partial ? Min(duration, (span - visit) * .5f) : duration;
            int count = 0;
            float reach = 0;
            int rounds = (int)Ceiling(span / cycle);
            for (int round = 0; round < rounds; round++)
            for (int slot = 0; slot < streams; slot++)
            {
                int k = (round * streams + slot) * 2 + (water ? 1 : 0);
                float start = starts == null ? slot * spacing + round * cycle + (water ? first : 0) : starts[k];
                float centre = start + lead + time + .5f * visit;
                if (centre >= span || partial && start > 0) continue;
                int visitor = Visitor(slot,round);
                float clock = (wake + centre) % Day * Rules.Hz;
                if (!ObserveSlot(clock,beds == null ? slot : visitor,out int member,out var pose) ||
                    member != visitor || pose.Travel <= 0 ||
                    pose.Action is not (WildAction.Feed or WildAction.Drink or WildAction.Search)) continue;
                count++;
                reach = pose.Travel;
            }
            return (count,reach,partial);
        }
    }
}
