using System;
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
    }
}

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckHabits(HuntTrials trials)
        {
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
    }
}
