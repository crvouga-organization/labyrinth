using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Checks.Run
{
    // What somebody who has met them before does about each kind. It uses only
    // what can be seen and heard: a swelling, a ripple, a shield, a breath.
    internal sealed partial class HuntBot
    {
        // Straight to the heart with a fair kit, to learn how the fight itself goes.
        internal bool Duelling;
        void Equip()
        {
            for (int i = 0; i < input.Length; i++)
            {
                Vital v = Run.Crew[i];
                v.Weapon = Ware.Axe;
                v.Armour = Ware.Jerkin;
                v.Pocket[0] = Ware.Bandage; v.Count[0] = 3;
                v.Pocket[1] = Ware.Bread; v.Count[1] = 3;
                v.Pocket[2] = plan.Bane; v.Count[2] = (byte)(plan.Bane == Ware.Handbell ? 1 : 2);
            }
            Run.Learn(Mark.Weakness);
        }

        // The Hunter has to walk, and has to be heard before it bites.
        Point paw;
        int breath = -1, heardSince = -1;
        byte prowl;
        FoeState hunting;
// Everybody the client gets ready to draw while the island loads.
        HashSet<FoeKind> cast;
        HashSet<FoeKind> Cast => cast ??= new HashSet<FoeKind>(Labyrinth.Rendering.FoesForms.Cast(plan));

                void Trail()
        {
            for (int i = 0; i < Run.FoeCount; i++)
            {
                var kind = Run.Foes[i].Kind;
                if (Run.Foes[i].Health > 0 && kind < FoeKind.Count && !Foes.Folk(kind) && !Cast.Contains(kind))
                    throw new InvalidOperationException($"{kind} turned up in {stage}, and nobody had grown it a body");
            }
            Foe f = Run.Foes[0];
            byte step = Run.Minds[0].Step;
            if (paw.Squared > 0) report.Leap = MathF.Max(report.Leap, f.At.Distance(paw));
            paw = f.At;
            if (f.State != hunting)
            {
                if (f.State == FoeState.Notice) report.Chased++;
                if (f.State == FoeState.Flee) report.Driven++;
                hunting = f.State;
            }
            if (step != prowl) { if (step == 2) report.Stalked++; prowl = step; }
            foreach (var e in game.Events)
            {
                if (e.Kind is VoyageEventKind.Growl or VoyageEventKind.Tell && e.Target == 0)
                {
                    if (Run.Ticks - breath > 8 * Rules.Hz) heardSince = Run.Ticks;
                    breath = Run.Ticks;
                }
                if (e.Kind == VoyageEventKind.Struck && e.Seat == 0 && e.Target == (int)FoeKind.Hunter) report.Silent = Math.Min(report.Silent, heardSince < 0 ? 0 : Run.Ticks - heardSince);
            }
        }

        // Which of its blows it was, and whether a roll could have been under way.
        string Blamed(string by)
        {
            string from = Run.Foes[1].State.ToString();
            foreach (var h in Run.Perils) if (h.Kind is PerilKind.Lane or PerilKind.Drop or PerilKind.Wave && (h.Hits & 1) != 0 && h.Age < 60) from = h.Kind.ToString();
            return $"{from}{(Me.DodgeWait > 0 ? " tired" : "")}{(Me.Ready > 0 || Me.Swing > 0 ? " swinging" : "")}";
        }

        // Puts the crew down inside the heart. Only the fight is being asked about.
        void Enthrone()
        {
            Tick();
            for (int i = 0; i < input.Length; i++)
            {
                Point at = site.Works.Sluice.Along(4) + site.Works.Sluice.Outward.Right * (i * 1.1f);
                HuntTrials.Put(game, i, at, site.Sample(at).Y + .02f);
            }
            Heart();
        }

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
                    if (gap is < .2f or > 1.5f || (h.Hits & 1 << seat) != 0) continue;
                    if (!Answers(1000 + i, h.Age)) continue;
                    if (Me.Dodge > 0 || Me.DodgeWait > 0 || Loaded) { Tick(Free(d.Unit) * Walking.Sprint, -d); return true; }
                    if (gap > 1.0f) continue;
                    report.Dodges++;
                    Tick(-d.Unit, -d, Verb.Dodge);
                    return true;
                }
                if (!Perils.Covers(h, Here, .45f)) continue;
                if (!h.Warning && (h.Hits & 1 << seat) != 0) continue;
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
            _ => !Foes.Boss(f.Kind) || f.Home == plan.Maze.Heart || gap < 7 && habit.Nerve > .5f && Me.Health >= 6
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

        bool Parted(Point from)
        {
            Point d = from - Here, way = d.Unit;
            float gap = d.Length;
            if (gap < 1 || gap > 24) return false;
            nearby ??= site.Walls.Where(w => w.Center.Distance(plan.Arena) < 34).ToArray();
            foreach (var wall in nearby)
                if ((wall.Center - Here).Length < gap + 8)
                    for (float u = .4f; u < gap; u += .4f)
                        if (wall.Contains(Here + way * u, .05f)) return true;
            return false;
        }
        Block[] nearby;

        // Bosses. Their hands are busy, buried or still coming down at some
        // moments, and that is when to go in. The rest is keeping out of the way.
        bool Duel(in Foe f, int index, float gap, float strike, bool facing)
        {
            Point d = f.At - Here;
            if (Parted(f.At))
            {
                // Stone between them. Go round it.
                int bay = plan.Maze.Find(f.At);
                Tick(Steer(bay >= 0 ? plan.Maze.Bays[bay].At : f.At).Unit * Walking.Sprint, d);
                return true;
            }
            bool away = f.Y > Self.Y + 1.6f || f.State == FoeState.Sunk;
            Point round = Free((d.Unit.Right * ((index + Run.Ticks / 240) % 2 == 0 ? 1 : -1) - d.Unit * (gap < 4.5f ? .7f : -.2f)).Unit);
            if (away && f.State != FoeState.Swoop)
            {
                // Nothing to hit. Keep moving, and quietly if it listens.
                Tick(round * (f.Kind == FoeKind.BlindKing ? .7f : f.State == FoeState.Sunk ? Walking.Sprint : 1), d);
                return true;
            }
            var arm = Wares.Card(Me.Weapon);
            bool open = f.State == FoeState.Exposed || f.State == FoeState.Recover && f.Timer > arm.Windup ||
                f.State == FoeState.Cast && f.Kind is FoeKind.Rootmother or FoeKind.PaleMother && f.Timer > arm.Windup ||
                f.State == FoeState.Summon && f.Timer > arm.Windup;
            if (open)
            {
                if (gap < strike && facing && Me.Ready == 0 && Me.Swing == 0) { Tick(d.Unit * .3f, d, Verb.Attack); return true; }
                Tick(gap > strike - .3f ? (gap > 7 ? Steer(f.At).Unit : d.Unit) * (gap > 3 ? Walking.Sprint : 1) : default, d);
                return true;
            }
            // Hit it on the way past while it is only walking.
            if (f.State == FoeState.Chase && gap < strike && facing && Me.Ready == 0 && Me.Swing == 0 && f.Timer > arm.Windup + 4 && Me.DodgeWait == 0)
            {
                Tick(default, d, Verb.Attack);
                return true;
            }
            if (Attacking(f)) return false;
            // It keeps to its own court and leaves alone whoever stands
            // outside. Waiting for it at the door, both would wait for ever.
            if (index != 1 && f.Home >= 0 && plan.Maze.Find(Here) != f.Home && f.Anchor.Distance(Here) > Maze.Pitch * .5f + 1)
            {
                Tick(Steer(plan.Maze.Bays[f.Home].At).Unit, d);
                return true;
            }
            // Wait a little beyond its arms, where there is time to see what comes.
            float hold = f.Kind == FoeKind.Rootmother ? 5.2f : 4.4f;
            if (gap > 9) Tick(Steer(f.At).Unit * Walking.Sprint, d);
            else Tick(gap > hold + .6f ? d.Unit : gap < hold - .6f ? Free(-d.Unit) : round * .6f, d);
            return true;
        }

        // What to do instead of the usual. Returns whether it did it.
        bool Manage(in Foe f, int index, float gap, float strike, bool facing)
        {
            Point d = f.At - Here;
            if (Foes.Boss(f.Kind) && f.Kind != FoeKind.Warden) return Duel(f, index, gap, strike, facing);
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
