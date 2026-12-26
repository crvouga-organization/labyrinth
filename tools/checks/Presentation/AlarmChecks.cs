using System;
using Labyrinth.Art;
using Labyrinth.Audio;
using Labyrinth.Contracts;
using Labyrinth.Player;
using Labyrinth.Simulation;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckWaking()
        {
            var field = new TrailIsland(GuideForm(Creature.Boar), population: 2, shade: 128);
            var routes = WildlifeRoutes.For(field);
            var range = routes.Ranges[0];
            var batch = new WildBatch(field.Frame, routes);
            int time = 0;
            Require(range.Slots >= 2, "fewer than two bed occupants");
            bool Asleep(int i) => range.ObserveSlot(time, i, out _, out var p) &&
                p.Action == WildAction.Rest && p.Effort == 1 && p.Speed == 0;
            while (time < Rules.Day && !(Asleep(0) && Asleep(1))) ++time;
            Require(time < Rules.Day, "no shared bed to hear a call");

            // A single heard impulse and a repeated voice in the same
            // direction should leave the same bearing after the lift.
            int turn = 0, longer = 0;
            for (int i = 0; i < 12; ++i)
            {
                int Next(int bend, int held) =>
                    Expedition.AttendTurn(new WildEncounter(0, 0, turn: bend, lift: Math.Min(31, 4 * i)),
                        Creature.Boar, true, -28, held == 0, WildRecords.Memory - held);
                turn = Next(turn, i);
                longer = Next(longer, 0);
                Require(turn == -28 && turn == longer, "a brief call left only the first tracking increment");
            }
            var old = new WildEncounter(0, 0, turn: -3, lift: 12, hold: 21);
            Require(Expedition.AttendTurn(old, Creature.Boar, true, 0, false, 20) == -3 &&
                    Expedition.AttendTurn(default, Creature.Boar, false, 28, true, WildRecords.Memory) == 3 &&
                    Expedition.AttendTurn(default, Creature.Turtle, true, 28, true, WildRecords.Memory) == 3,
                    "a saved glance grew or a moving animal changed its tracking rate");

            // A repeated frame, a long jump, another animal, a step, and
            // another sailor calling to an already raised head stay quiet.
            WildEncounter At(int slot, int lift, int hold = 18) =>
                new WildEncounter(0, slot, turn: -28, lift: lift, hold: hold);
            var before = new[] { At(0, 24), At(1, 24) };
            var after = new[] { At(0, 28), At(1, 28) };
            var step = new[] { At(0, 28, 0) };
            var again = new[] { At(0, 31, 24) };
            SoundContact breath = default;
            int calls = 0;
            void Hear(SoundContact sound) { ++calls; breath = sound; }
            var wake = new BoarVoice(batch, Hear);
            wake.Observe(86, Array.Empty<WildEncounter>(), 87, time, after);
            wake.Observe(88, before, 97, time, after);
            wake.Observe(97, before, 98, time, step);
            wake.Observe(98, before, 98, time, after);
            int feeding = 0;
            for (; feeding < Rules.Day; ++feeding)
                if (range.ObserveSlot(feeding, 0, out _, out var meal) && meal.Action == WildAction.Feed)
                    break;
            Require(feeding < Rules.Day && !batch.WakingBoar(after[0], feeding, 1, out _),
                    "a feeding boar gave a waking grunt");
            var other = new TrailIsland(GuideForm(Creature.Deer), population: 2, shade: 128);
            var deer = new BoarVoice(new WildBatch(other.Frame, WildlifeRoutes.For(other)), Hear);
            deer.Observe(99, before, 100, time, after);
            Require(calls == 0, "a stale or unrelated event woke a boar");
            wake.Observe(99, before, 100, time, after);
            wake.Observe(99, before, 100, time, after);
            wake.Observe(100, after, 101, time, again);
            Require(calls == 1 && breath.Kind == Cue.Beast && breath.Tone == SoundContact.Bristle,
                    "a waking sounder lost or repeated its first breath");

            // Locate the contact on the actual moving snout independently.
            var body = new WildBody(range.Species, true);
            var skin = new AnimalSkin.Frame[body.Coat.Length];
            range.ObserveSlot(time, 0, out int member, out var asleep);
            body.Pose(after[0].Adjust(asleep), 100 * Rules.Seconds, member, skin);
            float nearest = float.MaxValue;
            foreach (var v in skin)
                nearest = Min(nearest, (breath.At - new Point(v.At.X, v.At.Z)).Squared + Pow(breath.Y - v.At.Y, 2));
            Require(nearest < .0005f * .0005f, "a grunt missed the skinned snout");
            Require(breath.Gain(9) == .5f && breath.Gain(18) < .25f,
                    "a grunt carried as far as a gull");
            var voice = new ContactVoice(48000);
            voice.Begin(breath, 7, new AcousticScene(breath.At, breath.Y, 0));
            float peak = 0;
            int frames = 0;
            while (voice.Playing)
            {
                float l = 0, r = 0;
                voice.Add(ref l, ref r);
                peak = Max(peak, Max(Abs(l), Abs(r)));
                ++frames;
            }
            Require(frames > 4800 && frames < 24000 && peak > .01f && peak < 1,
                    $"wake breath {frames} frames at {peak}");
        }
    }
}
