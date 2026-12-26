using Labyrinth.Art;
using Labyrinth.Audio;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using static System.MathF;

namespace Labyrinth.Player
{
    // Only a confirmed step consults the floor. A shoe can press through
    // a worn turf edge, but cannot carry the sound of a sill into the yard.
    internal sealed class OutdoorSteps
    {
        readonly IIsland island;
        readonly RunPlan plan;
        readonly RoomSound rooms;
        readonly Footing?[] sole = new Footing?[Rules.Crew];

        public OutdoorSteps(IIsland island, RunPlan plan)
        {
            this.island = island;
            this.plan = plan;
            rooms = new RoomSound(island);
        }

        public SoundContact Strike(PlaySnapshot view, in PlayContact hit, float rain, in BearingSound bearings)
        {
            bool splash = hit.Kind == ContactKind.Splash;
            float pressure = splash ? hit.Loudness : Min(hit.Loudness, .72f);
            return Strike(hit.At, hit.Y, view.Phase, pressure, hit.Sequence, splash,
                ContactSource.Seat(view, hit), rain, bearings);
        }

        public SoundContact Strike(PlaySnapshot view, in HoundStep paw, float rain, in BearingSound bearings) =>
            Strike(paw.At, paw.Y, view.Phase, paw.Pressure, (view.Tick << 12) | (uint)paw.Paw,
                false, -1, rain, bearings);

        internal SoundContact Strike(Point at, float y, int phase, float pressure, ulong id,
                                   bool splash, int source, float rain, in BearingSound bearings)
        {
            bool crew = (uint)source < (uint)sole.Length;
            if (!splash && rooms.Step(at, y, pressure, id, out var indoor))
            {
                if (crew) sole[source] = null;
                return indoor;
            }

            if (!splash && plan?.Hut is WoodlandHut hut)
            {
                float level = hut.Under(at);
                if (Abs(y - level) < .09f)
                {
                    if (crew) sole[source] = null;
                    bool boards = level == hut.Deck;
                    return SoundContact.Step(at, y, boards ? Footing.Timber : Footing.Stone, pressure, boards ? 0 : rain, id);
                }
            }
            var ground = island.Sample(at);
            var harbor = island.Port.Harbor;
            bool deck = harbor.OnShip(at)
                ? Abs(y - ShipLayout.Bearing(at - harbor.Ship, y)) < .32f
                : harbor.OnBoat(at,phase) && Abs(y - harbor.BoatStanding(at,phase)) < .32f ||
                  harbor.OnPier(at) && Abs(y-Harbor.Deck) < .32f;
            bool wood = IslandRelief.For(island).OnTimber(at, out float top) && top > ground.Y && Abs(y - top) < .08f;
            bool planks = !splash && (plan?.Lookout?.OnTimber(at, y) == true ||
                ground.Water <= y + .025f && bearings.Timber(at, y));

            Footing sound;
            if (deck || wood || planks || island.Port.Bridge.Contains(at)) sound = Footing.Timber;
            else if (splash || ground.Water > y + .025f) sound = Footing.Water;
            else if (Abs(y - ground.Y) < .08f && island.EntranceLanding().Paved(at)) sound = Footing.Stone;
            else
            {
                var court = MazeDrawing.Paved(plan, at);
                if (court != AreaKind.None) sound = court == AreaKind.Library ? Footing.Timber : Footing.Stone;
                else
                {
                    float rock = GroundFacts.Underfoot(island, at, ground.Y);
                    Footing? prior = crew ? sole[source] : null;
                    float? road = RoadCover.Underfoot(island, plan, at, ground, rock);
                    sound = Natural(ground, rock, prior, road);
                    if (crew) sole[source] = sound;
                    return SoundContact.Step(at, y, sound, pressure, ground.Moisture, id);
                }
            }
            if (crew) sole[source] = null;
            return SoundContact.Step(at, y, sound, pressure, deck ? rain : ground.Moisture, id);
        }

        // The low edge of a snout can catch loose litter above the
        // surveyed soil. A gap, stone or water gives no digging sound.
        internal bool Root(Point at, float y, ulong id, out SoundContact hit)
        {
            hit = default;
            var ground = island.Sample(at);
            float gap = y - ground.Y;
            if (gap > .012f || gap < -.06f || ground.Depth > 0 || island.EntranceLanding().Paved(at)) return false;
            float rock = GroundFacts.Underfoot(island, at, ground.Y);
            float? road = RoadCover.Underfoot(island, plan, at, ground, rock);
            var surface = Natural(ground, rock, null, road);
            if (surface == Footing.Stone || surface == Footing.Earth && gap > .003f) return false;
            float force = .93f + .34f * Rules.Ease(-gap / .02f);
            hit = new SoundContact(Cue.Rooting, at, ground.Y, force, id, surface, ground.Moisture);
            return true;
        }

        // At an uncertain edge retain the last nearby material, with
        // independent margins on bare rock and soft grass. Traffic wears
        // through grass but cannot turn a deep earth road into paving.
        static float GrassEdge(Footing? prior) => prior == Footing.Grass ? RoadCover.KeepGrass : .57f;

        internal static Footing Natural(in Surface ground, float rock, Footing? prior, float? road = null)
        {
            if (rock > (prior == Footing.Stone ? GroundFacts.KeepStone : GroundFacts.StrikeStone)) return Footing.Stone;
            if (road.HasValue)
                return road.Value > GrassEdge(prior) ? Footing.Grass : Footing.Earth;
            float turf = ground.Cover * (1 - Rules.Ease(ground.Wear * 2.5f));
            if (turf > (prior == Footing.Grass ? .18f : .28f)) return Footing.Grass;
            return Footing.Earth;
        }
    }
}
