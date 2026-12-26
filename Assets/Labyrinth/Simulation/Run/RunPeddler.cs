using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    public sealed partial class Expedition
    {
        // Hearing belongs to the same footfall, steel or call as the rest
        // of the court. The caller can be behind the keeper. A quiet
        // sailor outside his field of view must be free to observe him.
        void StepCarts()
        {
            foreach (var cart in plan.Carts)
            {
                if (!run.Present(cart.Index)) continue;
                byte before = run.Spots[cart.Index];
                Point at = cart.At(before);
                float y = cart.Floor(at), eye = y + Peddler.Eye(before);
                Point front = cart.Facing(before, Clock, run.Surge);
                bool talking = false, alert = false;
                for (int i = 0; i < Rules.Crew; ++i)
                {
                    var p = crew[i];
                    if (!p.Active) continue;
                    if (run.Crew[i].Speaker == cart.Index) { talking = true; break; }
                    Point d = p.Position - at;
                    float rise = p.Y - y;
                    if (d.Squared + rise * rise < din[i] * din[i] ||
                        d.Squared < 25 && d.Dot(front) >= 0 &&
                        contacts.Clear(at, eye, p.Position, p.Y + 1.5f, .03f)) alert = true;
                }

                bool surge = cart.Flood && run.Surge != 0;
                bool chill = cart.Cold(run, Clock);
                if (chill && !alert && !talking)
                {
                    for (int i = 0; i < run.FoeCount; i++)
                    {
                        ref Foe f = ref run.Foes[i];
                        if (!f.Alive || f.Kind == FoeKind.Porter || f.State == FoeState.Rest) continue;
                        Point d = f.At - at;
                        if (d.Squared > 36 || d.Dot(front) < 0) continue;
                        if (!contacts.Clear(at, eye, f.At, f.Y + Foes.Card(f.Kind).AimHeight, .03f)) continue;
                        alert = true;
                        break;
                    }
                }

                byte next = cart.Next(before, chill, alert || talking);
                if (before == next) continue;
                Point to = cart.At(next);
                if (!at.Equals(to))
                {
                    if (talking && !surge) continue;
                    float ground = cart.Floor(to);
                    if (!CartStep(at, to, ground)) continue;
                    if (Peddler.Plants(before, next))
                        Tell(VoyageEventKind.Foot, to, ground, value: at.Distance(to) * Rules.Hz);
                }
                run.Spots[cart.Index] = next;
            }
        }

        // The surveyed walk already avoids static stone, the fire circle
        // and every set of wares. Check live traffic and built obstructions
        // before advancing. Allow anyone already in contact to part.
        bool CartStep(Point at, Point to, float y)
        {
            bool Crowded(Point other, float bottom, float radius)
            {
                if (MathF.Abs(bottom - y) > 1.55f) return false;
                float next = (to - other).Squared;
                return next < (Peddler.Radius + radius) * (Peddler.Radius + radius) && next < (at - other).Squared;
            }
            for (int i = 0; i < Rules.Crew; ++i)
            {
                var p = crew[i];
                if (p.Online && Crowded(p.Position, p.Y, Mechanics.SailorRadius)) return false;
            }
            var glass = this[BodyId.Tideglass];
            if (Crowded(glass.Position, glass.Y, Harbor.CargoRadius)) return false;
            for (int i = 0; i < run.FoeCount; i++)
            {
                ref Foe f = ref run.Foes[i];
                if (f.Alive && Crowded(f.At, f.Y, Foes.Card(f.Kind).Radius)) return false;
            }
            return !plan.Built.Crosses(to, y + .34f, to, y + 1.45f, run, run.Ticks, Peddler.Radius);
        }
    }
}
