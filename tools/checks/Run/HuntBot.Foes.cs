using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Checks.Run
{
    // What somebody who has met them before does about each kind. It uses only
    // what can be seen and heard: a swelling, a ripple, a shield, a breath.
    internal sealed partial class HuntBot
    {
        // Step out of whatever is about to burst from the ground, or roll
        // through what cannot be stepped out of.
        bool Clear()
        {
            for (int i = 0; i < Run.Perils.Length; i++)
            {
                Peril h = Run.Perils[i];
                if (h.Kind is PerilKind.None or PerilKind.Web or PerilKind.Slime || h.Age < 0 || MathF.Abs(h.Y - Self.Y) > 2) continue;
                Point d = Here - h.At;
                if (d.Length > 14) continue;
                if (h.Kind == PerilKind.Wave)
                {
                    float gap = d.Length - Perils.Front(h, h.Age);
                    if (gap is < .2f or > 1.5f || (h.Hits & 1) != 0) continue;
                    if (!Answers(1000 + i, h.Age)) continue;
                    if (Me.Dodge > 0 || Me.DodgeWait > 0 || Loaded) { Tick(Free(d.Unit) * Walking.Sprint, -d); return true; }
                    if (gap > 1.0f) continue;
                    report.Dodges++;
                    Tick(-d.Unit, -d, Verb.Dodge);
                    return true;
                }
                if (!Perils.Covers(h, Here, .45f)) continue;
                if (h.Kind == PerilKind.Lane && !h.Warning) continue;
                if (!Answers(1000 + i, 0)) continue;
                Point away = d.Length < .2f ? Point.Forward(Self.Yaw).Right : d.Unit;
                if (h.Kind == PerilKind.Lane) { Point way = Point.Forward(h.Yaw); away = way.Right * (d.Dot(way.Right) >= 0 ? 1 : -1); }
                Tick(Free(away) * Walking.Sprint, -d);
                return true;
            }
            return false;
        }

        readonly Dictionary<int, (int Age, bool Yes)> answers = new Dictionary<int, (int, bool)>();
        bool Answers(int key, int age)
        {
            if (!answers.TryGetValue(key, out var was) || Run.Ticks - was.Age > 40) was = (Run.Ticks, Lucky(habit.Nerve));
            else was = (was.Age, was.Yes);
            answers[key] = was;
            return was.Yes;
        }

        // Whether it is worth turning round for. Some are best left alone.
        bool Worth(in Foe f, float gap) => f.Kind switch
        {
            FoeKind.Lurker => f.State is FoeState.Recover or FoeState.Stunned && gap < 2.6f,
            FoeKind.Crawler => f.State != FoeState.Cling && !(f.State == FoeState.Windup && f.Y > Self.Y + 1),
            FoeKind.Doorward => gap < 3.6f,
            FoeKind.FalseCoffer => gap < 4,
            FoeKind.Pilferer => gap < 5,
            FoeKind.Listener => gap < 6,
            _ => true
        };

        // Keep off the eel's water, and out of reach of a coffer that breathes.
        void Shunned(List<(Point, float)> seen)
        {
            if (habit.Nerve < .5f) return;
            Rooted(seen);
            for (int i = 2; i < Run.FoeCount; i++)
            {
                Foe f = Run.Foes[i];
                if (!f.Alive || f.Anchor.Distance(Here) > 26 || f.Anchor.Distance(Here) < 1) continue;
                float wide = f.Kind == FoeKind.Lurker ? 4.2f : f.Kind == FoeKind.FalseCoffer && f.State == FoeState.Rest ? 2.3f : 0;
                if (wide > 0) seen.Add((f.Anchor, MathF.Min(wide, f.Anchor.Distance(Here) - .4f)));
            }
        }

        // It is blind. Nobody who knows that runs past it.
        bool Hush()
        {
            if (habit.Nerve < .5f || Run.Awake) return false;
            for (int i = 2; i < Run.FoeCount; i++)
            {
                ref Foe f = ref Run.Foes[i];
                if (f.Kind == FoeKind.Listener && f.State is FoeState.Rest or FoeState.Prowl && f.At.Distance(Here) < 17) return true;
            }
            return false;
        }

        // What to do instead of the usual. Returns whether it did it.
        bool Manage(in Foe f, float gap, float strike, bool facing)
        {
            Point d = f.At - Here;
            switch (f.Kind)
            {
                case FoeKind.Crier when f.State is FoeState.Notice or FoeState.Windup:
                    // Close on it at once. One blow is enough.
                    if (gap < strike && facing && Me.Ready == 0 && Me.Swing == 0) { Tick(d.Unit * .3f, d, Verb.Attack); return true; }
                    Tick((gap > 4 ? Steer(f.At).Unit : d.Unit) * Walking.Sprint, d);
                    return true;
                case FoeKind.FeverSac:
                    if (f.State == FoeState.Windup) { Tick(Free(-d.Unit) * Walking.Sprint, -d); return true; }
                    if (gap < strike && facing && Me.Ready == 0 && Me.Swing == 0) { Tick(-d.Unit * .4f, d, Verb.Attack); return true; }
                    if (Me.Ready > 0 || Me.Swing > 0) { Tick(Free(-d.Unit), d); return true; }
                    return false;
                case FoeKind.Doorward:
                    bool open = f.State is FoeState.Strike or FoeState.Recover or FoeState.Stunned ||
                                (-d).Dot(Point.Forward(f.Yaw)) < FoeRules.Shield * gap;
                    if (Attacking(f)) return false;
                    if (open && f.Timer > 8) return false;
                    // Stand at the edge of its reach, and let it swing.
                    int pot = Me.Find(Ware.Firepot);
                    if (pot >= 0 && plan.Bane != Ware.Firepot && gap > 2.6f && facing && Me.Ready == 0)
                    {
                        Tick(look: d, verb: Self.Selected == pot ? Verb.Consume : Verb.None, slot: pot, pitch: -.2f);
                        return true;
                    }
                    Tick(gap > 2.5f ? d.Unit * .7f : gap < 2 ? Free(-d.Unit) : default, d);
                    return true;
                case FoeKind.Lurker:
                    if (gap < strike && facing && Me.Ready == 0 && Me.Swing == 0) { Tick(default, d, Verb.Attack); return true; }
                    Tick(gap > strike ? d.Unit : default, d);
                    return true;
                default: return false;
            }
        }
    }
}
