using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Checks.Run;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Checks.Run
{
    // Each kind is supposed to change how somebody plays. These put one of
    // them in front of a hunter who does the right thing, and the wrong one.
    internal sealed partial class HuntTrials
    {
        // Some have to be met on their own ground.
        void Pose(ref Foe f, Point here, Point ahead, float room)
        {
            float gap = f.Kind switch { FoeKind.Lurker => 3.6f, FoeKind.Doorward => 2.6f, FoeKind.FalseCoffer => 1.9f, FoeKind.Crawler => 2.6f, _ => 0 };
            if (gap == 0) return;
            f.At = f.Anchor = here + ahead * gap;
            f.Y = chart.First.Sample(f.At).Y + (f.Kind == FoeKind.Crawler ? FoeRules.Perch : 0);
            f.State = f.Kind switch { FoeKind.Lurker => FoeState.Sunk, FoeKind.Crawler => FoeState.Cling, _ => FoeState.Rest };
            f.Timer = f.Kind == FoeKind.Crawler ? (short)20 : (short)0;
            f.Target = -1;
            f.Woken = f.Kind != FoeKind.Crawler;
        }

        // A blind thing has to be told where somebody is.
        static Verb Noisy(FoeKind kind, int t) => kind == FoeKind.Listener && t % 6 == 0 ? Verb.Call : Verb.None;

        readonly struct Scene : IDisposable
        {
            internal readonly Expedition Game;
            internal readonly int Foe;
            internal readonly Point Ahead;
            internal RunState Run => Game.Hunt;
            internal Vital Me => Game.Hunt.Crew[0];
            internal ref Foe It => ref Game.Hunt.Foes[Foe];
            internal Point Gap => It.At - Game[0].Position;
            internal Scene(Expedition game, int foe, Point ahead) { Game = game; Foe = foe; Ahead = ahead; }
            public void Dispose() => Game.Dispose();
        }

        Scene Stage(FoeKind kind) { var g = Meet(kind, out int i, out var ahead); return new Scene(g, i, ahead); }

        // A second foe, some way behind the first.
        int Friend(in Scene s, FoeKind kind, Point at)
        {
            var run = s.Run;
            int i = s.Foe - 1;
            run.Foes[i] = new Foe
            {
                Kind = kind, At = at, Anchor = at, Y = chart.First.Sample(at).Y, Home = -1, Target = -1, Health = Foes.Card(kind).Health, Woken = true
            };
            run.Minds[i] = default;
            return i;
        }

        // Walk or run past at a distance and count what lands.
        internal int Pass(FoeKind kind, float wide, float pace, out bool roused)
        {
            using var s = Stage(kind);
            Point side = s.Ahead.Right, from = s.Game[0].Position;
            s.It.At = s.It.Anchor = from + s.Ahead * wide;
            s.It.State = FoeState.Rest;
            s.It.Woken = false;
            s.It.Target = -1;
            s.It.Home = -1;
            int hits = 0;
            roused = false;
            for (int t = 0; t < 8 * Rules.Hz; t++)
            {
                // Up and down on the spot is as loud as going somewhere.
                Point way = side * (t / 14 % 2 == 0 ? pace : -pace);
                s.Me.Health = s.Me.Most;
                Tick(s.Game, way, s.Gap);
                foreach (var e in s.Game.Events) if (e.Kind == VoyageEventKind.Struck && e.Seat == 0) hits++;
                roused |= s.It.State is not (FoeState.Rest or FoeState.Prowl or FoeState.Sunk or FoeState.Cling);
            }
            return hits;
        }

        // How far somebody has to stand from a foe that keeps its place.
        internal float Range(FoeKind kind)
        {
            for (float gap = 1.5f; gap < 9; gap += .25f)
            {
                using var s = Stage(kind);
                Point here = s.Game[0].Position;
                s.It.At = s.It.Anchor = here + s.Ahead * gap;
                s.It.Y = chart.First.Sample(s.It.At).Y;
                bool struck = false;
                for (int t = 0; t < 9 * Rules.Hz && !struck; t++)
                {
                    Tick(s.Game, look: s.Gap);
                    foreach (var e in s.Game.Events) struck |= e.Kind == VoyageEventKind.Struck && e.Seat == 0;
                }
                if (!struck) return gap;
            }
            return 99;
        }

        // Does the crier wake somebody twenty metres off, and does a blow in time prevent it?
        internal bool Calls(bool interrupted)
        {
            using var s = Stage(FoeKind.Crier);
            int rat = Friend(s, FoeKind.Hound, s.Game[0].Position + s.Ahead * 3 + s.Ahead.Right * 2);
            s.It.State = FoeState.Notice;
            s.It.Timer = 1;
            s.Run.Foes[rat].Yaw = s.Ahead.Yaw;
            s.Run.Foes[rat].At = s.Run.Foes[rat].Anchor = s.Game[0].Position - s.Ahead * 25;
            s.Run.Foes[rat].Woken = false;
            for (int t = 0; t < 4 * Rules.Hz; t++)
            {
                // Out of arm's reach, so a thrown stone stands in for the blow.
                if (interrupted && t == 30) { s.It.At = s.Game[0].Position + s.Ahead * 1.2f; }
                Tick(s.Game, look: s.Gap, verb: interrupted && t >= 30 && s.Me.Ready == 0 ? Verb.Attack : Verb.None);
                if (s.Run.Foes[rat].State >= FoeState.Chase) return true;
            }
            return false;
        }

        // Blows on a doorward from in front and from behind, and how far it strays.
        internal (int Front, int Back, float Strayed) Shield()
        {
            int Lost(bool behind)
            {
                using var s = Stage(FoeKind.Doorward);
                int had = s.It.Health;
                s.Me.Weapon = Ware.Spear;
                for (int t = 0; t < 26; t++)
                {
                    // Held still in its rest, so that only the side matters.
                    s.It.State = FoeState.Rest;
                    s.It.Yaw = (s.Gap * (behind ? 1f : -1f)).Yaw;
                    Tick(s.Game, look: s.Gap, verb: t == 0 ? Verb.Attack : Verb.None);
                }
                return had - s.It.Health;
            }
            using var walk = Stage(FoeKind.Doorward);
            float strayed = 0;
            Point back = walk.Ahead * -1f;
            for (int t = 0; t < 12 * Rules.Hz; t++)
            {
                walk.Me.Health = walk.Me.Most;
                Tick(walk.Game, t > 90 ? back * .8f : default, walk.Gap);
                strayed = MathF.Max(strayed, walk.It.At.Distance(walk.It.Anchor));
            }
            return (Lost(false), Lost(true), strayed);
        }

        // A leading body keeps its ground. The following two must get room
        // beside it by walking there, before a mouth can reach the boot.
        internal float Colony()
        {
            using var scene = Stage(FoeKind.Rat);
            int first = scene.Foe, second = Friend(scene, FoeKind.Rat, scene.It.At + scene.Ahead);
            int last = second - 1;
            scene.Run.Foes[last] = scene.Run.Foes[second];
            scene.Run.Minds[last] = default;
            ref var rear = ref scene.Run.Foes[last];
            rear.At = rear.Anchor = scene.It.At + scene.Ahead * 2;
            rear.Y = chart.First.Sample(rear.At).Y;
            for (int i = last; i <= second; i++)
            {
                ref var f = ref scene.Run.Foes[i];
                f.State = FoeState.Chase;
                f.Timer = 180;
                f.Target = 0;
                f.Yaw = scene.It.Yaw;
            }
            var start = scene.Game.Checkpoint();
            float nearest = float.PositiveInfinity;
            const int stop = 18, witness = 29, end = Rules.Hz * 5;
            foreach (bool interrupt in new[] { false, true })
            {
                using var g = Mount(start);
                byte[] saved = null;
                Point fixedAt = default;
                int strikes = 0, hit = 0;
                for (int t = 0; t < end; t++)
                {
                    if (interrupt && t == stop)
                    {
                        ref var lead = ref g.Hunt.Foes[first];
                        fixedAt = lead.At;
                        lead.State = FoeState.Stunned;
                        lead.Timer = 30;
                    }
                    if (t == witness) saved = g.Checkpoint();
                    Tick(g);
                    if (interrupt && t >= stop && t < stop + 29 && !g.Hunt.Foes[first].At.Equals(fixedAt))
                        throw new InvalidOperationException("A follower pushed through the stunned rat");
                    for (int i = last; i <= first; i++)
                    {
                        ref var f = ref g.Hunt.Foes[i];
                        if (f.State == FoeState.Strike) strikes |= 1 << (i - last);
                        if (f.Hits != 0) hit |= 1 << (i - last);
                        for (int j = i + 1; j <= first; j++)
                            nearest = MathF.Min(nearest, f.At.Distance(g.Hunt.Foes[j].At));
                    }
                }
                if (strikes != 7 || hit == 0)
                    throw new InvalidOperationException($"Rats stalled or never reached a boot. Interrupt {interrupt}, strikes {strikes}, hit {hit}.");
                using var restored = Mount(saved);
                for (int t = witness; t < end; t++) Tick(restored);
                if (!restored.Checkpoint().AsSpan().SequenceEqual(g.Checkpoint()))
                    throw new InvalidOperationException("The colony changed its approach on reload");
            }
            return nearest;
        }

        // Give both members of a pair the same quarry, one directly
        // behind the other, and let them choose their own approach.
        internal float SideBySide()
        {
            using var s = Stage(FoeKind.Tethered);
            int mate = Friend(s, FoeKind.Tethered, s.It.At + s.Ahead * 1.2f);
            s.Run.Minds[s.Foe].Mate = (byte)mate;
            s.Run.Minds[mate].Mate = (byte)s.Foe;
            ref var other = ref s.Run.Foes[mate];
            other.Target = 0;
            other.Timer = 180;
            other.State = FoeState.Chase;
            other.Yaw = s.It.Yaw;
            var start = s.Game.Checkpoint();
            float least = 2 * Foes.Card(FoeKind.Tethered).Radius + 1;
            foreach (bool interrupt in new[] { false, true })
            {
                using var g = Mount(start);
                ref var left = ref g.Hunt.Foes[s.Foe];
                ref var right = ref g.Hunt.Foes[mate];
                bool a = false, b = false, hurt = false;
                Point stopped = default;
                const int witness = 22, end = 5 * Rules.Hz;
                byte[] saved = null;
                void Wait(Expedition visit)
                {
                    visit.Hunt.Crew[0].Health = visit.Hunt.Crew[0].Most;
                    Tick(visit);
                }
                for (int t = 0; t < end; t++)
                {
                    if (interrupt && t == 12)
                    {
                        stopped = left.At;
                        left.State = FoeState.Stunned;
                        left.Timer = 24;
                    }
                    if (t == witness) saved = g.Checkpoint();
                    Wait(g);
                    if (interrupt && t >= 12 && t < 35 && !left.At.Equals(stopped))
                        throw new InvalidOperationException("Tethered pushed their stationary partner");
                    a |= left.State == FoeState.Strike;
                    b |= right.State == FoeState.Strike;
                    hurt |= g.Hunt.Crew[0].Health < g.Hunt.Crew[0].Most;
                    least = MathF.Min(least, left.At.Distance(right.At));
                }
                if (!a || !b || !hurt) throw new InvalidOperationException($"Tethered stalled. Struck {a} and {b}, reached crew {hurt}");
                using var restored = Mount(saved);
                for (int t = witness; t < end; t++) Wait(restored);
                if (!restored.Checkpoint().AsSpan().SequenceEqual(g.Checkpoint()))
                    throw new InvalidOperationException("Tethered changed their approach after reload");
            }
            return least;
        }

        // Fell one of a pair. Is it up again later? Fell both. Do they stay down?
        internal (bool Alone, bool Both) Raised()
        {
            bool Run(bool both)
            {
                using var s = Stage(FoeKind.Tethered);
                int mate = Friend(s, FoeKind.Tethered, s.It.At + s.Ahead.Right * 1.8f);
                s.Run.Minds[s.Foe].Mate = (byte)mate;
                s.Run.Minds[mate].Mate = (byte)s.Foe;
                s.It.Health = 1;
                s.It.State = FoeState.Stunned;
                s.It.Timer = 60;
                s.It.At = s.Game[0].Position + s.Ahead * 1.3f;
                if (both) { s.Run.Foes[mate].Health = 1; s.Run.Foes[mate].At = s.It.At + s.Ahead.Right * .5f; s.Run.Foes[mate].State = FoeState.Stunned; s.Run.Foes[mate].Timer = 90; }
                s.Me.Weapon = Ware.Axe;
                bool fell = false;
                for (int t = 0; t < 12 * Rules.Hz; t++)
                {
                    s.Me.Health = s.Me.Most;
                    Tick(s.Game, look: s.Gap, verb: t < 60 && s.Me.Ready == 0 && !fell ? Verb.Attack : Verb.None);
                    fell |= s.It.State == FoeState.Fallen || !s.It.Alive;
                    if (fell && s.It.Alive && s.It.State != FoeState.Fallen) return true;
                }
                if (!fell) throw new InvalidOperationException("nobody felled the tethered");
                return false;
            }
            return (Run(false), Run(true));
        }

        // What it took, and whether a blow brings it back.
        internal (bool Taken, bool Back, bool Home) Theft()
        {
            bool taken = false, back = false, home = false;
            foreach (bool hit in new[] { true, false })
            {
                using var s = Stage(FoeKind.Pilferer);
                for (int k = 0; k < RunRules.Pockets; k++) { s.Me.Pocket[k] = Ware.None; s.Me.Count[k] = 0; }
                s.Me.Pocket[0] = Ware.Bandage;
                s.Me.Count[0] = 1;
                s.It.Anchor = s.It.At + s.Ahead * 1.5f;
                for (int t = 0; t < 20 * Rules.Hz; t++)
                {
                    s.Me.Health = s.Me.Most;
                    if (s.Run.Minds[s.Foe].Laden && !taken) taken = s.Me.Count[0] == 0;
                    if (hit && s.Run.Minds[s.Foe].Laden) { s.It.At = s.Game[0].Position + Point.Forward(s.Game[0].Yaw) * 1.1f; }
                    Tick(s.Game, look: s.Gap, verb: hit && s.Run.Minds[s.Foe].Laden && s.Me.Ready == 0 ? Verb.Attack : Verb.None);
                    foreach (var pile in s.Run.Piles) if (pile.Ware == Ware.Bandage) { if (hit) back = true; else home = true; }
                }
            }
            return (taken, back, home);
        }

        // Whether a knife can touch a crawler on its wall, and what a firepot does to it.
        internal (bool Cut, bool Down) Perched()
        {
            bool Try(bool thrown)
            {
                using var s = Stage(FoeKind.Crawler);
                s.It.Timer = 300;
                s.It.At = s.It.Anchor = s.Game[0].Position + s.Ahead * (thrown ? 4 : 1);
                s.It.Y = chart.First.Sample(s.It.At).Y + FoeRules.Perch;
                s.Me.Pocket[0] = Ware.Firepot;
                s.Me.Count[0] = 1;
                int had = s.It.Health;
                for (int t = 0; t < 60; t++)
                {
                    Tick(s.Game, look: s.Gap, verb: t < 12 ? Verb.None : t % 25 == 12 ? thrown ? Verb.Consume : Verb.Attack : Verb.None);
                    if (thrown && s.It.Y < chart.First.Sample(s.It.At).Y + .5f) return true;
                }
                return s.It.Health < had;
            }
            return (Try(false), Try(true));
        }

        // Every change of mind, for somebody tuning it.
        internal void Watch(FoeKind kind)
        {
            using var s = Stage(kind);
            var was = FoeState.Count;
            for (int t = 0; t < 20 * Rules.Hz; t++)
            {
                s.Me.Health = s.Me.Most;
                Tick(s.Game, look: s.Gap, verb: Noisy(kind, t));
                foreach (var e in s.Game.Events)
                    if (e.Kind is VoyageEventKind.Struck or VoyageEventKind.Tell or VoyageEventKind.Growl) Console.WriteLine($"{t,4} {e.Kind}");
                if (s.It.State != was) Console.WriteLine($"{t,4} {was = s.It.State} for {s.It.Timer} at {s.Gap.Length:F2} m, {s.It.Y - s.Game[0].Y:F2} up, facing {s.Gap.Unit.Dot(Point.Forward(s.It.Yaw)) * -1:F2}, aim {s.Run.Minds[s.Foe].Aim.Distance(s.Game[0].Position):F1} m off");
            }
        }

        // The cloud a fever sac leaves, and a hound that follows through it.
        internal (int Hunter, int Hound) Cloud()
        {
            using var s = Stage(FoeKind.FeverSac);
            Point here = s.Game[0].Position;
            int hound = Friend(s, FoeKind.Rival, here + s.Ahead * 2.6f);
            int hurt = 0, had = s.Run.Foes[hound].Health;
            s.It.At = here + s.Ahead * 1.4f;
            for (int t = 0; t < 6 * Rules.Hz; t++)
            {
                s.Me.Health = s.Me.Most;
                ref Foe rival = ref s.Run.Foes[hound];
                if (rival.Alive) { rival.State = FoeState.Chase; rival.Timer = 30; rival.At = here + s.Ahead * 2.6f; rival.Target = 0; }
                Tick(s.Game, look: s.Gap);
                hurt += s.Me.Most - s.Me.Health;
            }
            return (hurt, had - s.Run.Foes[hound].Health);
        }

        // ------------------------------------------------------------ the Hunter

        // Choose a pair of occupied courts joined by real openings. The
        // generation route may itself cross a gate still shut at this hour.
        Expedition Hunted(int apart, out Point here, out Point there)
        {
            var g = Mount(start);
            var maze = g.HuntPlan.Maze;
            var way = g.HuntPlan.Way;
            bool Open(int a, int b)
            {
                for (int d = 0; d < 4; d++)
                    if (maze.Open(a, d) && maze.Beside(a, d) == b) return g.Lets(a, d);
                return false;
            }
            for (int i = 0; i + apart < way.Count; i++)
            {
                int a = way[i], b = way[i + apart];
                if (maze.Bays[a].Ring != Ring.Stone || maze.Bays[b].Ring != Ring.Stone ||
                    g.Lit(a) || g.Lit(b) || !Open(a, way[i + 1]) || apart == 2 && !Open(way[i + 1], b)) continue;
                here = maze.Bays[a].At;
                there = maze.Bays[b].At;
                Point d = there - here;
                if (apart == 2 && (MathF.Abs(d.X) < 1 || MathF.Abs(d.Z) < 1 || g.Glimpse(there, here))) continue;
                if (apart == 1 && !g.Glimpse(here, there)) continue;
                if (!g.Room(here) || !g.Fits(there)) continue;
                g.Place(0, here, chart.First.Sample(here).Y);
                g.Loose(there, b);
                return g;
            }
            g.Dispose();
            throw new InvalidOperationException($"No open stone courts {apart} apart on {chart.First.Seed}");
        }

        // Move only a silent, concealed person. With no sight, noises
        // or memory there is nothing new for the Hunter to act on.
        void CheckPatrol()
        {
            using var g = Hunted(2, out Point here, out Point there);
            int before = g.PatrolFrom(there);
            int comparisons = 0;
            foreach (var bay in g.HuntPlan.Maze.Bays)
            {
                if (bay.At.Equals(here) || g.Glimpse(there, bay.At) || !g.Room(bay.At)) continue;
                Put(g, 0, bay.At, bay.Y + .02f);
                if (g.PatrolFrom(there) != before)
                    throw new InvalidOperationException("A hidden player steered the patrol");
                if (++comparisons >= 16) break;
            }
            if (comparisons == 0) throw new InvalidOperationException("No concealed second location");
        }

        internal readonly struct Chase
        {
            internal readonly bool Heard, Quiet, Burned, Learned;
            internal readonly int Before, After; // its strength before it was driven off, and when it returned
            internal Chase(bool heard, bool quiet, bool burned, bool learned, int before, int after)
            { Heard = heard; Quiet = quiet; Burned = burned; Learned = learned; Before = before; After = after; }
        }

        internal Chase Hunter()
        {
            CheckPatrol();
            bool Comes(bool loud)
            {
                using var g = Hunted(2, out Point here, out _);
                for (int t = 0; t < 5 * Rules.Hz; t++)
                {
                    g.Hunt.Crew[0].Health = g.Hunt.Crew[0].Most;
                    // Up and down on the spot, at a run or not at all.
                    Tick(g, loud ? Point.Forward(t / 12 % 2 * MathF.PI) * Walking.Sprint : default, verb: loud && t % 20 == 0 ? Verb.Call : Verb.None);
                    if (g.Hunt.Minds[0].Step != 0 || g.Hunt.Foes[0].State != FoeState.Prowl) return true;
                }
                return false;
            }
            using var burn = Hunted(1, out Point me, out Point beyond);
            var run = burn.Hunt;
            Vital v = run.Crew[0];
            int before = run.Foes[0].Health;
            bool burned = false;
            v.Pocket[0] = Ware.Firepot;
            v.Count[0] = 6;
            // Face down an unobstructed lane. Wait until the person has
            // actually turned before throwing, as yaw is rate limited.
            var cat = run.Foes[0];
            cat.At = cat.Anchor = me + (beyond - me).Unit * 9;
            cat.Y = chart.First.Sample(cat.At).Y;
            cat.Yaw = (me - beyond).Yaw;
            burn.Loose(0, cat);
            for (int t = 0; t < 20 * Rules.Hz && !burned; t++)
            {
                v.Health = v.Most;
                Point aim = run.Foes[0].At - burn[0].Position;
                bool ready = aim.Unit.Dot(Point.Forward(burn[0].Yaw)) > .998f;
                // Allow for the rise of the ground, gravity and the
                // upward component of the throw. Aim a little above its feet.
                float flight = MathF.Max(.1f, (aim.Length - .5f) / 11.5f);
                float rise = (run.Foes[0].Y - burn[0].Y - .8f) / flight + 4.9f * flight;
                float pitch = MathF.Asin(Rules.Clamp((rise - 3.2f) / 11.5f, -.75f, .75f));
                Tick(burn, look: aim, verb: ready && t % 6 == 1 ? Verb.Consume : Verb.None, pitch: pitch);
                burned = run.Foes[0].State == FoeState.Flee;
            }
            int after = run.Foes[0].Health;
            // It loses somebody it was running after, and remembers where.
            using var lost = Hunted(1, out Point hid, out Point other);
            ref Foe f = ref lost.Hunt.Foes[0];
            f.State = FoeState.Chase;
            f.Target = 0;
            f.Timer = 30;
            lost.Hunt.Minds[0].Aim = hid;
            Point far = chart.First.Port.Exit;
            Put(lost, 0, far, chart.First.Sample(far).Y + .02f);
            bool learned = false;
            for (int t = 0; t < 20 * Rules.Hz && !learned; t++) { Tick(lost); learned = lost.Hunt.Haunts[0] == lost.HuntPlan.Maze.Find(hid) + 1; }
            return new Chase(Comes(true), !Comes(false), burned, learned, before, after);
        }

        // ------------------------------------------------------------ the six at the heart

        // Puts somebody down wherever a trial wants them. Nothing in play can do this.
        internal static void Put(Expedition game, int seat, Point at, float y)
        {
            const System.Reflection.BindingFlags own = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var people = typeof(Expedition).GetField("crew", own).GetValue(game);
            var seats = (Sailor[])people.GetType().GetField("seats", own).GetValue(people);
            seats[seat].Position = at;
            seats[seat].Y = y;
        }

        Expedition Audience(FoeKind boss, out Point stand)
        {
            var g = Mount(start);
            var run = g.Hunt;
            for (int i = 2; i < run.FoeCount; i++) run.Foes[i].State = FoeState.Dead;
            ref Foe f = ref run.Foes[1];
            f.Kind = boss;
            f.State = FoeState.Rest;
            f.Target = -1;
            f.Health = (short)RunState.Whole(boss, run.Threat, 1, true);
            run.Minds[1] = default;
            stand = f.Anchor + (chart.First.Works.Sluice.Along(4) - f.Anchor).Unit * 4;
            Put(g, 0, stand, chart.First.Sample(stand).Y + .02f);
            return g;
        }

        internal readonly struct Reign
        {
            internal readonly int First, Blows, Warned, Phases; // ticks, blows, the shortest warning, phases seen
            internal readonly bool Stopped, Mended;
            internal readonly string Ways;                     // the states it went through
            internal Reign(int first, int blows, int warned, int phases, bool stopped, bool mended, string ways)
            { First = first; Blows = blows; Warned = warned; Phases = phases; Stopped = stopped; Mended = mended; Ways = ways; }
        }

        // Somebody stands before it for a minute while it is worn down. Then
        // they use what it cannot bear, and then they leave.
        internal Reign Rule(FoeKind boss)
        {
            int first = -1, blows = 0, warned = int.MaxValue, told = -1000, phases = 0;
            var ways = new SortedSet<string>();
            bool stopped = false;
            int dither = 0;
            Point where = default;
            using (var g = Audience(boss, out _))
            {
                Vital v = g.Hunt.Crew[0];
                int full = g.Hunt.Foes[1].Health, busy = -1, idle = 0;
                var was = FoeState.Rest;
                for (int t = 0; t < 60 * Rules.Hz; t++)
                {
                    v.Health = v.Most;
                    ref Foe f = ref g.Hunt.Foes[1];
                    f.Health = (short)(full * (t < 600 ? 10 : t < 1200 ? 5 : 2) / 10);
                    Tick(g, look: f.At - g[0].Position);
                    // The longest it went without making up its mind, and where.
                    idle = f.State == FoeState.Chase ? idle + 1 : 0;
                    if (idle > dither) { dither = idle; where = f.At; }
                    if (f.State != was) { was = f.State; if (was is not (FoeState.Swoop or FoeState.Leap or FoeState.Strike)) busy = t; ways.Add(was.ToString()); }
                    phases = Math.Max(phases, (int)g.Hunt.Minds[1].Phase);
                    // Whatever began a warning: the state it is in, or something on the ground.
                    foreach (var e in g.Events) if (e.Kind == VoyageEventKind.Tell) told = t;
                    foreach (var e in g.Events)
                        if (e.Kind == VoyageEventKind.Struck && e.Seat == 0 && e.Target == (int)boss)
                        {
                            blows++;
                            if (first < 0) first = t;
                            int notice = t - Math.Min(told, busy);
                            foreach (var h in g.Hunt.Perils) if (h.Kind != PerilKind.None && h.By == boss && (h.Hits & 1) != 0) notice = Math.Max(notice, h.Age);
                            warned = Math.Min(warned, notice);
                        }
                }
                // The thing itself. Thrown or rung, it has to work from five metres.
                v.Pocket[0] = g.HuntPlan.Bane;
                v.Count[0] = 6;
                for (int t = 0; t < 40 * Rules.Hz && !stopped; t++)
                {
                    v.Health = v.Most;
                    Tick(g, look: g.Hunt.Foes[1].At - g[0].Position, verb: g[0].Selected == 0 && t % 40 == 0 ? Verb.Consume : Verb.None);
                    stopped = g.Hunt.Foes[1].State == FoeState.Exposed;
                }
            }
            using var left = Audience(boss, out _);
            for (int t = 0; t < 10 * Rules.Hz; t++) { left.Hunt.Crew[0].Health = left.Hunt.Crew[0].Most; Tick(left); }
            left.Hunt.Foes[1].Health /= 2;
            int hurt = left.Hunt.Foes[1].Health;
            Point outside = chart.First.Port.Exit;
            Put(left, 0, outside, chart.First.Sample(outside).Y + .02f);
            for (int t = 0; t < 30 * Rules.Hz; t++) Tick(left);
            ref Foe calm = ref left.Hunt.Foes[1];
            return new Reign(first, blows, warned, phases, stopped, calm.Health > hurt && calm.State is FoeState.Rest or FoeState.Prowl && calm.At.Distance(calm.Anchor) < 1.6f,
                string.Join(" ", ways) + $", never idle for more than {dither * Rules.Seconds:F1} s, at {where}; left alone it went from {hurt} to {calm.Health} and lay down {calm.At.Distance(calm.Anchor):F1} m from its seat ({calm.State})");
        }
    }
}

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckHabits(HuntTrials trials)
        {
            trials.Company();
            trials.Retreat();
            trials.Pursuit();
            trials.Departure();
            float nearest = trials.Colony();
            Require(nearest >= 2 * Foes.Card(FoeKind.Rat).Radius, $"Cellar rats overlapped at {nearest:F4} m");
            float apart = trials.SideBySide();
            Require(apart >= 2 * Foes.Card(FoeKind.Tethered).Radius, $"Tethered passed through each other at {apart:F3} m");
            foreach (var (kind, least) in new[] { (FoeKind.Pilferer, 1), (FoeKind.Tethered, 3), (FoeKind.Listener, 3), (FoeKind.Lurker, 2),
                                                  (FoeKind.Crawler, 3), (FoeKind.Doorward, 3), (FoeKind.FeverSac, 1), (FoeKind.FalseCoffer, 3) })
            {
                var r = trials.Try(kind);
                string name = Foes.Card(kind).Name;
                Console.WriteLine($"{name}: first blow after {r.First * Rules.Seconds:F1} s, {r.Still} in twenty seconds, a roll {r.Late} to {r.Early} ticks before it lands avoids it, trading blows with a spear costs {r.Trade}");
                Require(r.Still >= least, $"{name} cannot hit somebody who stands still");
                Require(r.First * Rules.Seconds >= .5f, $"{name} strikes before anybody could see it coming");
                Require(kind == FoeKind.FeverSac || r.Late <= 2 && r.Early >= 8, $"a roll avoids {name} only {r.Late} to {r.Early} ticks before it lands");
            }
            int quiet = trials.Pass(FoeKind.Listener, 5, 1, out bool woke), loud = trials.Pass(FoeKind.Listener, 5, Walking.Sprint, out bool ran);
            Require(quiet == 0 && !woke && ran, $"a listener struck a walker {quiet} times (roused {woke}) and a runner {loud} times (roused {ran})");
            float eel = trials.Range(FoeKind.Lurker), door = trials.Range(FoeKind.Doorward), coffer = trials.Range(FoeKind.FalseCoffer);
            Require(eel < 4.7f, $"there is no way round an eel, {eel:F1} m");
            Require(coffer < 3 && door < 9, $"a coffer bites from {coffer:F1} m and a doorward from {door:F1} m");
            Require(trials.Calls(false) && !trials.Calls(true), "a crier calls nobody, or a blow does not stop it");
            var shield = trials.Shield();
            Require(shield.Front == 0 && shield.Back > 0 && shield.Strayed < FoeRules.Leash + 1.6f,
                $"a doorward lost {shield.Front} from in front and {shield.Back} from behind, and went {shield.Strayed:F1} m from its door");
            var pair = trials.Raised();
            Require(pair.Alone && !pair.Both, $"one of a pair got up: {pair.Alone}, both: {pair.Both}");
            var theft = trials.Theft();
            Require(theft.Taken && theft.Back && theft.Home, $"a pilferer took {theft.Taken}, gave it back when hurt {theft.Back} and left it at home {theft.Home}");
            var perch = trials.Perched();
            Require(!perch.Cut && perch.Down, $"a knife reached a crawler {perch.Cut} and a firepot brought it down {perch.Down}");
            var cloud = trials.Cloud();
            Require(cloud.Hunter > 0 && cloud.Hound > 0, $"a fever cloud cost a hunter {cloud.Hunter} and a rival {cloud.Hound}");
            Console.WriteLine($"habits: a listener let a walker by and went for a runner; an eel is safe from {eel:F1} m, a doorward from {door:F1} m and a false coffer from {coffer:F1} m; " +
                $"a doorward stayed within {shield.Strayed:F1} m of its door; the tethered raise each other; a cloud cost {cloud.Hunter} to a hunter and {cloud.Hound} to a rival");
        }

        static void CheckHunter(HuntTrials trials)
        {
            var h = trials.Hunter();
            Console.WriteLine($"the Hunter: comes to a noise two courts away {h.Heard}, passes by somebody who stands still {h.Quiet}, runs from fire {h.Burned} and returns with {h.After} instead of {h.Before}, remembers where it lost somebody {h.Learned}");
            Require(h.Heard && h.Quiet && h.Burned && h.Learned && h.After > h.Before, "the Hunter does not hunt");
        }

        // Six, and each of them fair, stoppable and possible to walk away from.
        static void CheckBosses(HuntTrials trials)
        {
            foreach (var boss in Enum.GetValues<FoeKind>().Where(Foes.Boss))
            {
                var r = trials.Rule(boss);
                string name = Foes.Card(boss).Name;
                Console.WriteLine($"{name}: first blow after {r.First * Rules.Seconds:F1} s, {r.Blows} in a minute, never with less than {r.Warned * Rules.Seconds:F2} s of warning; {r.Phases} phases, {r.Ways}");
                if (r.Blows < 6 || !r.Stopped || !r.Mended || r.Warned < 12) Console.WriteLine($"  unfair: stopped {r.Stopped}, mended {r.Mended}");
                Require(r.Blows >= 6, $"{name} cannot hit somebody who stands still");
                Require(r.First >= 2 * Rules.Hz && r.Warned >= 12, $"{name} struck after {r.First} ticks, with {r.Warned} ticks of warning");
                Require(r.Stopped, $"{name} does not mind what it is said to fear");
                Require(r.Mended, $"{name} does not go home and mend when it is left");
            }
        }

        // The clues are written once, with gaps for whoever sits at the heart.
        static void CheckLegends(RunPlan plan)
        {
            var lines = Enumerable.Range(1, (int)Talk.Count - 1).Select(t => RunStory.Read((Talk)t)).SelectMany(p => (p.Choices?.Select(c => c.Text) ?? Enumerable.Empty<string>()).Append(p.Line))
                .Concat(RunStory.Stones.Select(s => s.Text)).Where(l => l != null).ToList();
            foreach (var boss in Enum.GetValues<FoeKind>().Where(Foes.Boss))
            {
                var it = FoeStory.Of(boss);
                foreach (string text in new[] { it.Past, it.Tale, it.Cure, it.Seen, it.Mural, it.Known }) Require(!string.IsNullOrWhiteSpace(text), $"nobody remembers {boss}");
                Require(it.Cure.Contains("{weak}") && it.Mural.Contains("{weak}") && it.Known.Contains("{weak}"), $"nobody says what {boss} fears");
            }
            foreach (string line in lines) Require(RunStory.Fill(line, plan).IndexOf('{') < 0, $"a gap was left in \"{line}\"");
            foreach (string gap in new[] { "{boss-past}", "{boss-cure}", "{boss-mural}" }) Require(lines.Any(l => l.Contains(gap)), $"nobody on the island says {gap}");
        }
    }
}
