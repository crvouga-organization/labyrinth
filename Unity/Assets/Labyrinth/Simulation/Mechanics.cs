using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // Shared geometry and drive law, in metres, kilograms and seconds. The opposing
    // weights add for inertia and subtract for gravity on a taut, massless line.
    public static class Mechanics
    {
        public const float Gravity = 9.81f, PanHalf = 1.70f, PlateHalf = 1.18f, PanLip = 0.012f;
        public const float BallastHalf = 0.56f, RailStop = 0.55f, BallastKg = 42;
        public const float SailorKg = 72, SailorHeight = 1.76f, SailorRadius = 0.31f;
        public const float EntranceTravel = 5, LockTravel = 4, SluiceTravel = 3.5f;
        public const float Tooth = 0.125f, Bevel = 0.005f, Jamb = 0.01f;
        public const float ChestRest = 0.16f, ChestRim = 0.46f, ChestWall = 0.055f;
        public const float ChestCrown = ChestRest + 2 * Harbor.CargoHalfHeight + 0.10f;
        public static readonly Point ChestHalf = new Point(0.63f, 0.49f);
        public const float CradleRadius = 0.47f, SeatTolerance = 0.14f;
        public const float SwimDraft = 1.12f, CargoDraft = 0.26f;
        public const float FruitDrop = 1.22f;
        public static float LidAngle(int lid) => Rules.Ease(lid / (float)Harbor.Open) * 1.73f;

        const float Slab = 90, Weight = 18, Inertia = Slab + Weight, Imbalance = Slab - Weight;
        const float Preload = 60, Spring = 12, Balance = 36;
        const float Rate = Spring * Gravity * Imbalance / Preload;
        const float SluiceNominal = SluiceTravel * Rules.Hz / 46;

        // Compute the free motor velocity. Joints, the opposing stops and solver
        // reactions determine the displacement. Only the *previous* solve can drive it.
        internal static Guide Drive(DoorId id, Works w, Shutter state, bool daylight, bool caught, bool pump)
        {
            float v = state.Speed, dt = Rules.Seconds;
            switch (id)
            {
                case DoorId.Entrance:
                    float target = daylight ? 0.72f : -0.72f;
                    v += Rules.Clamp((target - v) * 8, -360f / 240, 360f / 240) * dt;
                    return new Guide(w.Entrance, state, EntranceTravel, 6, 1.6f, 240, v);
                case DoorId.Lock:
                    float effort = state.Load - state.Lift * Spring;
                    v = Driven(v, effort, Preload, 2 * MathF.Sqrt(Rate / Inertia));
                    return new Guide(w.Lock, state, LockTravel, 4.4f, 0.38f, Inertia, v);
                case DoorId.Shortcut:
                    v = caught ? (v + Gravity / 3 * dt) / (1 + 1.2f * dt) : 0;
                    return new Guide(w.Shortcut, state, caught ? LockTravel : 0, 4.4f, 0.38f, 3 * Slab, v);
                case DoorId.Sluice:
                    if (pump) v += Rules.Clamp(3.35f - v, 0, 365f / Inertia);
                    v = Driven(v, state.Load, Balance, 2 / SluiceNominal);
                    return new Guide(w.Sluice, state, SluiceTravel, 3.6f, 0.38f, Inertia, v);
                default: throw new ArgumentOutOfRangeException(nameof(id));
            }
        }

        static float Driven(float speed, float effort, float balance, float damping) =>
            (speed + Gravity * (effort / balance - 1) * Imbalance / Inertia * Rules.Seconds) /
            (1 + damping * Rules.Seconds);
    }

    public sealed partial class Expedition
    {
        void CommitGuides()
        {
            for (int i = 0; i < doors.Length; i++)
            {
                var id = (DoorId)i;
                Guide guide = frame[id];
                Shutter before = doors[i], after = report.Read(id, guide);
                float stop = after.Stop;
                Point at = guide.Opening.Center;
                if (id == DoorId.Lock && stop == 0 && after.Lift >= Mechanics.LockTravel - Mechanics.Bevel)
                {
                    stop = Mechanics.LockTravel;
                    Notify(VoyageEventKind.Caught, at, target: i, value: after.Lift);
                }
                if (id == DoorId.Sluice && Latched)
                {
                    float tooth = MathF.Floor((after.Lift + Mechanics.Bevel) / Mechanics.Tooth) * Mechanics.Tooth;
                    if (tooth > stop)
                    {
                        stop = tooth;
                        Notify(VoyageEventKind.Pawl, at, target: i, value: stop);
                    }
                }
                bool moving = MathF.Abs(after.Speed) > 0.025f;
                if (moving != (MathF.Abs(before.Speed) > 0.025f))
                    Notify(moving ? VoyageEventKind.Moving : VoyageEventKind.Stopped, at, target: i, value: after.Lift);
                doors[i] = new Shutter(after.Lift, after.Speed, stop, before.Load);
            }
            RefreshLoads();
        }

        void RefreshLoads()
        {
            float pan = 0, plate = 0;
            for (int i = 0; i < bodies.Length; i++)
            {
                var id = (BodyId)i;
                Body b = this[id];
                if (!b.Active) continue;
                if (b.On(Support.Pan)) pan += Mass(id);
                if (b.On(Support.Plate)) plate += Mass(id);
            }
            SetLoad(DoorId.Lock, pan, Island.Works.Pan, VoyageEventKind.PanChanged);
            SetLoad(DoorId.Sluice, plate, Island.Works.Plate, VoyageEventKind.PlateChanged);
        }

        void SetLoad(DoorId id, float kg, Point at, VoyageEventKind cause)
        {
            Shutter previous = this[id];
            if (kg == previous.Load) return;
            doors[(int)id] = new Shutter(previous.Lift, previous.Speed, previous.Stop, kg);
            Notify(cause, at, target: (int)id, value: kg);
        }

        float Mass(BodyId id) => id switch
        {
            BodyId.Tideglass => Harbor.CargoKg, BodyId.Ballast => Mechanics.BallastKg,
            BodyId.Barrel => tuning.BarrelKg, BodyId.Grazer => tuning.GrazerKg, BodyId.Hunter => 85,
            _ => Mechanics.SailorKg
        };
    }
}
