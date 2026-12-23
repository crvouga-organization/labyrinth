using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // The sheep and the martins, which the authority moves. Only the easing
    // from one thing they do to the next is remembered here.
    public sealed class AnimalHerd
    {
        struct Life
        {
            public int Id;
            public ActorKind Kind;
            public bool Seen, Counted;
            public float Feed, Rest, Heed, Call, Go, Fly, Power, Bank, Yaw, Stride, Own, Last, Look, Open, Turn, Round;
            public Point At;
            public uint Tint;
        }

        Life[] lives = new Life[64];
        int count;
        readonly ulong seed;
        readonly Func<Point, float> ground;
        public AnimalHerd(ulong seed, Func<Point, float> ground) { this.seed = seed; this.ground = ground; }

        // The land under the front and the hind feet of a sheep. It stands on
        // that wherever it goes or stops, unless a floor carries it.
        internal static bool Land(Func<Point, float> ground, Point at, float y, float yaw, float size, out float level, out float slope)
        {
            Point half = Point.Forward(yaw) * (.29f * size);
            float front = ground(at + half), hind = ground(at - half);
            level = (front + hind) * .5f; slope = (front - hind) / (.58f * size);
            return Abs(ground(at) - y) < .1f && Abs(slope) < .8f;
        }

        // What a body that is down lies on: the plane through the land under its four corners, so that no end of
        // it hangs over a bank that falls away, and how far the middle of it bulges above that, as a curve that its
        // back can follow. What is more than a back can do presses into the coat, but only so far.
        internal static float Bed(Func<Point, float> ground, Point at, float yaw, float size, out float slope, out float side, out float arch)
        {
            const float along = .27f, across = .10f;
            Point front = Point.Forward(yaw) * (along * size), right = Point.Forward(yaw + PI / 2) * (across * size);
            float a = ground(at + front - right), b = ground(at + front + right), c = ground(at - front - right), d = ground(at - front + right);
            slope = (a + b - c - d) / (4 * along * size); side = (b + d - a - c) / (4 * across * size);
            float mean = (a + b + c + d) * .25f, bulge = ground(at) - mean, half = .5f * along * along * size;
            arch = Rules.Clamp(bulge / half, -1.5f, 3);
            return mean + Max(0, bulge - arch * half - .04f * size);
        }

        // The same for one on its way down or up: how far it is down goes from 0 to 1. Returns where it is.
        internal static float Settle(Func<Point, float> ground, Point at, float yaw, float size, float down, float y, ref Mood mood)
        {
            if (down < .01f) return y;
            float bed = Bed(ground, at, yaw, size, out float rise, out mood.Side, out float arch);
            // On a bank too steep to keep its place on it stays on its feet.
            float even = 1 - Rules.Clamp((Max(Abs(rise), Abs(mood.Side)) - .55f) * 7, 0, 1);
            mood.Rest *= even; mood.Sit *= even;
            down = Rules.Ease(Min(1, down)) * even;
            mood.Arch = arch * down;
            mood.Slope += (rise - mood.Slope) * down;
            return y + (bed - y) * down;
        }

        // How far round a sheep comes in a second, in radians, at so many of
        // its own metres a second. Running it has to be as quick as the village.
        internal static float Turning(float pace) => 1.7f + 1.1f * pace;

        // Fleeces from white to a warm grey, now and then a brown one.
        static uint Wool(float a, float b)
        {
            float light = .86f + .2f * a;
            return b > .9f ? 0x4e3f34u : (uint)(128 * light) << 16 | (uint)(127 * light) << 8 | (uint)(124 * light - 4 * b);
        }

        // Which way the trunk of the first one is drawn, without the sway of its walk.
        internal float Facing => lives[0].Yaw;

        int Find(in ActorPose actor)
        {
            for (int i = 0; i < count; i++) if (lives[i].Id == actor.Id && lives[i].Kind == actor.Kind) return i;
            if (count == lives.Length) Array.Resize(ref lives, count * 2);
            ulong own = Rules.Stream(seed, (ulong)actor.Id);
            lives[count] = new Life
            {
                Id = actor.Id, Kind = actor.Kind, At = actor.Body.At, Yaw = actor.Body.Yaw, Last = float.NaN, Own = Rules.Unit(own, 1),
                Tint = actor.Kind == ActorKind.Sheep ? Wool(Rules.Unit(own, 2), Rules.Unit(own, 3)) : 0x808080
            };
            return count++;
        }

        public void Show(IReadOnlyList<ActorPose> before, IReadOnlyList<ActorPose> after, float alpha, float seconds, AnimalSheet sheet)
        {
            for (int i = 0; i < count; i++) lives[i].Seen = false;
            int prior = 0;
            for (int i = 0; i < after.Count; i++)
            {
                var actor = after[i];
                if (actor.Kind != ActorKind.Sheep && actor.Kind != ActorKind.Bird) continue;
                ref var life = ref lives[Find(actor)];
                life.Seen = true;
                while (prior < before.Count && before[prior].Id < actor.Id) prior++;
                Point at = actor.Body.At;
                float y = actor.Body.Bottom, yaw = actor.Body.Yaw, phase = actor.Phase;
                if (prior < before.Count && before[prior].Id == actor.Id && before[prior].Kind == actor.Kind)
                {
                    var from = before[prior];
                    if (from.Body.Visible && from.Body.At.Distance(at) <= 1 && Abs(from.Body.Bottom - y) <= 1)
                    {
                        float turn = yaw - from.Body.Yaw, step = phase - from.Phase;
                        at = from.Body.At + (at - from.Body.At) * alpha;
                        y = from.Body.Bottom + (y - from.Body.Bottom) * alpha;
                        yaw = from.Body.Yaw + Atan2(Sin(turn), Cos(turn)) * alpha;
                        phase = from.Phase + (step - Round(step)) * alpha;
                    }
                }
                if (actor.Body.Visible) sheet.Put(Follow(ref life, actor, at, y, yaw, phase, seconds, ground));
            }
            for (int i = 0; i < count; i++) if (!lives[i].Seen) lives[i--] = lives[--count];
        }

        static AnimalSight Follow(ref Life life, in ActorPose actor, Point at, float y, float yaw, float phase, float seconds, Func<Point, float> ground)
        {
            float dt = seconds - life.Last;
            bool fresh = !(dt >= 0 && dt < .25f);
            life.Last = seconds;
            void Ease(ref float value, float to, float rate) => value = fresh ? to : value + (to - value) * (1 - Exp(-rate * dt));
            void Toward(ref float value, bool on, float rate) => Ease(ref value, on ? 1 : 0, rate);
            float size = actor.Size > 0 ? actor.Size : 1, speed = actor.Velocity.Length, moved = at.Distance(life.At);
            bool sheep = actor.Kind == ActorKind.Sheep;
            float slope = 0, facing = yaw, around = 0;
            if (sheep)
            {
                // The village turns a sheep about as quickly as a person. The
                // head goes there at once and the heavy body comes round after.
                float left = fresh || moved > 1 ? 0 : Atan2(Sin(yaw - life.Yaw), Cos(yaw - life.Yaw)), most = Turning(speed / size);
                Ease(ref life.Turn, Rules.Clamp(left * 3.5f, -most, most), 14);
                if (left == 0) life.Turn = 0;
                float turned = life.Turn * dt;
                yaw = left == 0 || turned * left > left * left ? yaw : yaw - left + turned;
                // On the spot it steps round.
                if (left != 0 && speed <= .04f) around = Abs(turned) * .58f / AnimalMotion.Stride(AnimalKind.Sheep);
                Toward(ref life.Open, Land(ground, at, y, yaw, size, out float level, out float own), 5);
                slope = actor.Slope + (own - actor.Slope) * life.Open;
                y += (level - y) * life.Open;
            }
            if (sheep)
            {
                // Stand, walk, graze, drink, rest, alert, bleat.
                Toward(ref life.Feed, actor.Pose is 2 or 3, 4);
                Toward(ref life.Rest, actor.Pose == 4, 1.6f);
                Toward(ref life.Heed, actor.Pose == 5, 9);
                Toward(ref life.Call, actor.Pose == 6, 9);
                Ease(ref life.Go, speed > .04f ? 1 : Min(.5f, Abs(life.Turn)), 6);
                // Some are given a step to keep, the others count their own.
                life.Counted |= actor.Phase != 0;
                life.Round += around - Floor(life.Round);
                if (life.Counted) life.Stride = phase + life.Round;
                else if (!fresh && moved < 1) life.Stride += around + moved / (AnimalMotion.Stride(AnimalKind.Sheep) * size);
            }
            else
            {
                Toward(ref life.Feed, actor.Feeding && !actor.Airborne && Sin(seconds * 5 + life.Own * 40) > .1f, 18);
                Toward(ref life.Call, actor.Singing && !actor.Airborne && Sin(seconds * 31 + life.Own * 9) > -.2f, 40);
                Toward(ref life.Fly, actor.Airborne, 16);
                Toward(ref life.Go, !actor.Airborne && speed > .05f, 16);
                // Three or four beats, and a glide.
                float work = Rules.Clamp(.25f + .3f * actor.Climb + .9f * Sin(seconds * 2.6f + life.Own * 30), 0, 1);
                life.Power = fresh ? work : life.Power + (work - life.Power) * (1 - Exp(-9 * dt));
                if (!fresh && dt > 0)
                {
                    float turn = yaw - life.Yaw;
                    life.Bank += (Rules.Clamp(Atan2(Sin(turn), Cos(turn)) / dt * .35f, -1.1f, 1.1f) - life.Bank) * (1 - Exp(-7 * dt));
                }
                else life.Bank = 0;
                life.Stride = phase;
            }
            life.At = at; life.Yaw = yaw;
            Point gaze = actor.Attention - at;
            float look = gaze.Squared > .001f ? gaze.Yaw - yaw : facing - yaw;
            look = Rules.Clamp(Atan2(Sin(look), Cos(look)), -.9f, .9f);
            if (!sheep || life.Heed < .3f && gaze.Squared <= .001f && Abs(look) < .05f) look = .6f * AnimalMotion.Glance(seconds, life.Own, sheep ? 3.2f : 1.1f);
            life.Look = fresh ? look : life.Look + (look - life.Look) * (1 - Exp(-(sheep ? 5 : 20) * dt));
            var sight = new AnimalSight
            {
                Kind = sheep ? AnimalKind.Sheep : AnimalKind.Martin, At = new Vector3(at.X, y, at.Z), Yaw = yaw, Size = size, Tint = life.Tint, Own = life.Own,
                Mood = new Mood
                {
                    Seconds = seconds, Own = life.Own, Stride = life.Stride, Go = life.Go, Haste = sheep ? Rules.Clamp(speed / size - 1, 0, 1) : 0, Slope = slope,
                    Feed = life.Feed, Rest = life.Rest, Heed = life.Heed, Call = life.Call, Look = life.Look, Fly = life.Fly, Beat = actor.Airborne ? phase : 0,
                    Power = life.Power, Bank = life.Bank, Climb = sheep ? 0 : Rules.Clamp(Atan2(actor.Climb, Max(speed, .9f)), -.9f, .9f)
                }
            };
            if (sheep) sight.At.Y = Settle(ground, at, yaw, size, life.Rest * life.Open, y, ref sight.Mood);
            return sight;
        }
    }
}
