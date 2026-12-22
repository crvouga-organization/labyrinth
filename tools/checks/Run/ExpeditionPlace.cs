using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // Only the checks are built with this. It stands somebody in a far court
    // so that one thing can be tried without a quarter of an hour's walk.
    public sealed partial class Expedition
    {
        internal void Place(int seat, Point at, float y)
        {
            bodies[seat] = new Body(at, y + .02f, bodies[seat].Yaw, support: Support.Ground);
            ref Sailor p = ref crew.Mutable(seat);
            p.Position = at;
            p.Y = y + .02f;
            for (int i = 0; i < run.FoeCount; i++) run.Foes[i].State = FoeState.Dead;
            run.Crew[seat].Health = run.Crew[seat].Most;
            run.Crew[seat].Fever = 0;
        }

        // Puts the treasure into somebody's hands, or back into its chest.
        internal void Give(int seat)
        {
            bool held = seat >= 0;
            Lid = held ? Harbor.Open : 0;
            Found = held;
            Grip = held ? Grip.Player : Grip.Free;
            Carrier = seat;
            Body by = held ? bodies[seat] : default;
            bodies[(int)BodyId.Tideglass] = held
                ? new Body(by.Position + CarryOffset(Point.Forward(by.Yaw)), by.Y + Harbor.GripHeight, by.Yaw)
                : new Body(Island.Works.Chest, Floor(Island.Works.Chest) + Chest.Rest + .015f);
        }
    }
}
