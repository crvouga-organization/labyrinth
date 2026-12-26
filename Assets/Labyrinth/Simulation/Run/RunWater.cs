using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // The sea and the brooks push whatever is in them. Runs of the first
    // edition keep the still water they were planned with.
    public sealed partial class Expedition
    {
        // Up to here somebody still stands. Deeper water carries them.
        const float Waist = 1.1f;
        // The strongest a current moves anybody who still has a foot down.
        const float MostPush = 1.9f;
        Waters waters;

        bool Tidal => run != null && plan.Edition >= 2;
        // The clock every host draws the waves by.
        float WaterTime => (float)(Tick / (double)Rules.Hz);
        bool Freezing => Tidal && Theme.Cold;
        Water WaterAt(Point p) => (waters ??= Waters.For(Island)).At(p, WaterTime, Weather.Rain, Freezing);
        // Height of ice that bears somebody here, or far below where none does.
        float Ice(Point p)
        {
            if (!Freezing || Island.Sample(p).Depth <= 0) return float.NegativeInfinity;
            var water = WaterAt(p);
            return water.Frozen ? water.Level : float.NegativeInfinity;
        }

        // Legs are slow in deep water, and a current takes them along: up the
        // beach with a wave and back down with what runs off.
        bool Wade(Body body, ref Point velocity, ref float vertical, bool cargo)
        {
            if (body.On(Support.Boat | Support.Ship | Support.Pier | Support.Bridge)) return false;
            var water = WaterAt(body.Position);
            float stands = water.Level - body.Y;
            if (water.Dry || stands <= (water.Frozen ? -.03f : .03f)) return false;
            if (water.Frozen)
            {
                // Held up at the surface, and none too sure of each step.
                vertical = Rules.Clamp(stands * 5, -1.7f, 3) + .2f;
                if (!cargo) velocity = body.Velocity + (velocity - body.Velocity) * .16f;
                return true;
            }
            float draft = cargo ? Mechanics.CargoDraft : Mechanics.SwimDraft;
            if (water.Depth > draft && stands > (cargo ? .14f : .55f))
            {
                vertical = Rules.Clamp((water.Level - draft - body.Y) * 5, cargo ? -1 : -1.7f, 3) + .2f;
                velocity = water.Current + (velocity - water.Current) * (cargo ? .92f : .56f);
                return true;
            }
            float into = Rules.Clamp(stands / (cargo ? .3f : Waist), 0, 1);
            Point push = water.Current * (into * into * (cargo ? .8f : .6f));
            velocity = velocity * (1 - (cargo ? .2f : .46f) * into) + push.Unit * MathF.Min(push.Length, MostPush);
            return false;
        }

        // The share of its pace a foe keeps in water this deep.
        float Ford(Point at, float legs)
        {
            float depth = Freezing && Ice(at) > -1e3f ? 0 : Island.Sample(at).Depth;
            return !Tidal || depth <= .05f ? 1 : 1 - .5f * Rules.Clamp(depth / (.5f * legs), 0, 1);
        }

        // What was put down or lost drifts off on the water and is left where
        // the last wave that reached it ran dry.
        void StepWater()
        {
            for (int i = 0; i < run.Piles.Count; i++)
            {
                var pile = run.Piles[i];
                if (Harbor.OnBoat(pile.At, Phase) || Harbor.OnShip(pile.At) || Harbor.OnPier(pile.At)) continue;
                if (plan.Lookout is TimberLookout tower && pile.Y >= tower.Deck - .001f && tower.Over(pile.At))
                {
                    pile.Y = MathF.Max(tower.Deck, pile.Y - 1.2f * Rules.Seconds);
                    run.Piles[i] = pile;
                    continue;
                }
                var water = WaterAt(pile.At);
                float ground = Floor(pile.At);
                if (ground > water.Bed + .2f) continue;      // on a bridge
                if (water.Depth < .10f)
                {
                    if (pile.Y <= ground + .001f) continue;
                    pile.Y = MathF.Max(ground, pile.Y - 1.2f * Rules.Seconds);
                    run.Piles[i] = pile;
                    continue;
                }
                float rides = water.Level - (water.Frozen ? 0 : .07f);
                pile.Y += Rules.Clamp(rides - pile.Y, -2.4f * Rules.Seconds, 2.4f * Rules.Seconds);
                pile.Y = MathF.Max(pile.Y, ground);
                // A little wind catches what stands out of the water.
                Point step = (water.Current * .9f + waters.Swell.Heading * (Weather.Wind * .015f)) * Rules.Seconds, to = pile.At + step;
                if (step.Squared > 1e-8f && contacts.Clear(pile.At, pile.Y + .25f, to + step.Unit * .3f, pile.Y + .25f, .1f) &&
                    Floor(to) < pile.Y + .12f) pile.At = to;
                run.Piles[i] = pile;
            }
        }
    }
}
