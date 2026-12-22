using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // Roots, shock waves, falling stone, fever clouds and whatever else is
    // left lying about. Each warns before it can hurt.
    public sealed partial class Expedition
    {
        int Leave(HazardKind kind, FoeKind by, Point at, float y, float yaw = 0, float size = 0, int delay = 0)
        {
            int slot = -1, oldest = 0;
            for (int i = 0; i < run.Hazards.Length && slot < 0; i++)
            {
                if (run.Hazards[i].Kind == HazardKind.None) slot = i;
                else if (run.Hazards[i].Age > run.Hazards[oldest].Age) oldest = i;
            }
            if (slot < 0) slot = oldest;
            // A delay is only a longer warning.
            run.Hazards[slot] = new Hazard { Kind = kind, By = by, At = at, Y = y, Yaw = yaw, Size = size > 0 ? size : Hazards.Card(kind).Size, Age = (short)-delay };
            return slot;
        }

        void StepHazards()
        {
            for (int i = 0; i < run.Hazards.Length; i++)
            {
                ref Hazard h = ref run.Hazards[i];
                if (h.Kind == HazardKind.None) continue;
                var card = Hazards.Card(h.Kind);
                if (++h.Age >= card.Span || h.Kind == HazardKind.Wave && Hazards.Front(h, h.Age) > h.Size) { h = default; continue; }
                if (h.Age == card.Warn && h.Kind is HazardKind.Lane or HazardKind.Drop) Tell(VoyageEventKind.Impact, h.At, h.Y, value: 80);
                if (h.Age == card.Warn && h.Kind == HazardKind.Drop && h.By == FoeKind.PaleMother) Leave(HazardKind.Slime, h.By, h.At, h.Y);
                if (!h.Live) continue;
                bool beat = h.Kind != HazardKind.Cloud || (h.Age - card.Warn) % 36 == 6;
                if (card.Harm == 0 || !beat) continue;
                if (h.Kind == HazardKind.Cloud) h.Hits = 0;
                for (int seat = 0; seat < Rules.Crew; seat++)
                {
                    Sailor p = crew[seat];
                    if (!p.Active || (h.Hits & 1 << seat) != 0 || MathF.Abs(p.Y - h.Y) > (h.Kind == HazardKind.Wave ? 1.2f : 2.4f) ||
                        !Hazards.Covers(h, p.Position) || !contacts.Clear(h.At, h.Y + .6f, p.Position, p.Y + .6f)) continue;
                    if (!Hurt(seat, card.Harm, (byte)h.By, h.At)) { if (h.Kind == HazardKind.Wave && Of(seat).Dodge > 0) h.Hits |= (byte)(1 << seat); continue; }
                    h.Hits |= (byte)(1 << seat);
                    if (h.Kind == HazardKind.Cloud) Of(seat).Fever = (byte)Math.Max(1, (int)Of(seat).Fever);
                    if (h.Kind == HazardKind.Wave && h.By == FoeKind.BlindKing) Of(seat).Lit = false;
                }
                if (h.Kind != HazardKind.Cloud) continue;
                // It is no kinder to anything else that breathes.
                for (int k = 2; k < run.FoeCount; k++)
                {
                    ref Foe f = ref run.Foes[k];
                    if (f.Alive && f.Kind is not (FoeKind.FeverSac or FoeKind.Sentinel or FoeKind.Porter or FoeKind.FalseCoffer or FoeKind.Lurker) &&
                        f.State > FoeState.Prowl && MathF.Abs(f.Y - h.Y) < 2 && Hazards.Covers(h, f.At)) Wound(k, 1, -1);
                }
            }
        }

        // Webs and slime hold the feet, never altogether.
        float Mired(Point at, float y)
        {
            float pace = 1;
            for (int i = 0; i < run.Hazards.Length; i++)
            {
                ref Hazard h = ref run.Hazards[i];
                if (h.Kind is HazardKind.Web or HazardKind.Slime && h.Live && MathF.Abs(y - h.Y) < 1.5f && Hazards.Covers(h, at))
                    pace = MathF.Min(pace, h.Kind == HazardKind.Web ? .45f : .62f);
            }
            return pace;
        }
    }
}
