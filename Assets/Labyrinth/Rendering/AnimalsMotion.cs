using System;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;
using static Labyrinth.Rendering.Rig;
using Bone = Labyrinth.Rendering.Flesh.Bone;

namespace Labyrinth.Rendering
{
    // What an animal is doing this moment. Shares run from 0 to 1.
    public struct Mood
    {
        public float Stride;    // full steps so far; a planted foot stays where it was put
        public float Go;        // walking at all
        public float Haste;     // from a walk to a run
        public float Seconds, Own;
        public float Slope;     // rise of the ground to the front, metres a metre
        public float Side;      // and to the right, for one that lies on it
        public float Arch;      // how that land curves away towards its head and its tail, in parts of a metre
        public float Feed;      // mouth to the ground
        public float Rest;      // down on its belly
        public float Sit;
        public float Heed;      // head up, listening
        public float Call;      // mouth open
        public float Look;      // to one side, radians
        public float Fly;       // wings open
        public float Beat;      // wing beats so far
        public float Power;     // 0 gliding, 1 beating hard
        public float Bank, Climb;
    }

    // Poses. Nothing is remembered, so the same moment always looks the same.
    internal static class AnimalMotion
    {
        const float Turn = 2 * PI;

        // Metres to a full step of a grown animal, walking and running.
        public static float Stride(AnimalKind kind, float haste = 0) => kind switch
        {
            AnimalKind.Sheep => .92f, AnimalKind.Goat => .86f + .5f * haste, AnimalKind.Dog => .66f + .75f * haste,
            AnimalKind.Hen => .17f + .16f * haste, AnimalKind.Crow => .17f, AnimalKind.Gull => .16f, AnimalKind.Martin => .035f, AnimalKind.Heron => .46f,
            AnimalKind.Crab => .075f, AnimalKind.Frog => .22f, _ => 1
        };

        public static void Pose(AnimalKind kind, Vector3[] j, in Mood m, Bone[] b)
        {
            switch (kind)
            {
                case AnimalKind.Sheep: case AnimalKind.Goat: case AnimalKind.Dog: Four(kind, j, m, b); break;
                case AnimalKind.Crab: Crab(j, m, b); break;
                case AnimalKind.Fish: Fish(j, m, b); break;
                case AnimalKind.Butterfly: case AnimalKind.Moth: Flutter(kind, j, m, b); break;
                case AnimalKind.Bat: Bat(j, m, b); break;
                case AnimalKind.Frog: Frog(j, m, b); break;
                default: Bird(kind, j, m, b); break;
            }
        }

        // Which way the whole of it is turned. Whoever lies on a bank leans with it, whoever stands there does not.
        public static Quaternion Stand(float yaw, in Mood m)
        {
            var turn = Quaternion.CreateFromAxisAngle(Y, yaw);
            return m.Side * m.Rest == 0 ? turn : turn * Quaternion.CreateFromAxisAngle(Z, Atan(Rules.Clamp(m.Side, -.7f, .7f)) * Ease(m.Rest));
        }

        static float Mix(float a, float b, float t) => a + (b - a) * t;
        static float Ease(float t) => Rules.Ease(Rules.Clamp(t, 0, 1));
        static float Part(float x) => x - Floor(x);
        static float Roll(float at) { float x = Sin(at * 12.9898f) * 43758.547f; return x - Floor(x); }

        // Looks one way, holds it, and looks another, as a wary animal does.
        public static float Glance(float seconds, float own, float hold)
        {
            float t = seconds / hold + own * 17, i = Floor(t);
            return 2 * Mix(Roll(i - 1 + own), Roll(i + own), Ease((t - i) * hold * 7)) - 1;
        }

        // A short flick now and then.
        static float Flick(float seconds, float own, float every)
        {
            float t = seconds / every + own * 7, i = Floor(t), at = (t - i) * every - Roll(i + own) * (every - .4f);
            return at > 0 && at < .3f ? Sin(at / .3f * PI) : 0;
        }

        // Where a foot is in its cycle. Down, it stays where it was put. It
        // leaves the ground and comes back to it without any way on, so that it
        // never brushes along it, and turns only once it is clear. The heel
        // comes up while the toes still bear.
        static Vector3 Tread(float steps, float length, float duty, float lift, out float turn, out float heel)
        {
            float t = Part(steps), half = length * duty * .5f;
            if (t < duty) { turn = 0; heel = Ease((t / duty - .65f) / .35f); return V(0, 0, half - t * length); }
            float u = (t - duty) / (1 - duty), up = Sin(PI * u);
            turn = up * up; heel = 1 - Ease(u * 2.2f);
            return V(0, lift * up, length * (u * u * u * (10 - 15 * u + 6 * u * u) - (1 - duty) * u) - half);
        }

        // A shoulder blade or a thigh swings along with a long step, so that the
        // foot gets there although the leg is not as long as that.
        static Vector3 Swing(Vector3 from, Vector3 foot, float leg, float most)
        {
            Vector3 way = foot - from;
            float far = way.Length(), over = far - leg;
            return over <= 0 ? from : from + way * (Math.Min(over, most) / far);
        }

        // A piece of leg between two places that are nearer than it is long: it
        // gives way along itself, as a thigh does that is drawn up under the skin.
        static Bone Press(Vector3 from, Vector3 to, Vector3 rest, Vector3 side, float wide = 1, float broad = 1)
        {
            Vector3 way = to - from;
            float deep = rest.Z * broad, tall = Sqrt(Math.Max(.01f, (way.LengthSquared() - rest.X * rest.X * wide * wide - deep * deep) / (rest.Y * rest.Y)));
            Vector3 size = V(wide, tall, broad);
            return new Bone(from, Aim(rest * size, -Z, way, side)) { Size = size };
        }

        // ------------------------------------------------------------ four legs

        // A leg of one that is down. Shoulder and thigh stay on the trunk and are only pressed flat, so the coat over them
        // lies as smoothly as it does when they stand. The joint below comes out under them, onto the ground.
        readonly struct Fold
        {
            public readonly Vector3 Press, Joint, Foot;     // the last two out from the middle, over the ground, and on from the shoulder or hip
            public readonly float Curl, Lean;               // of the foot, and of the thigh with its lower end to the back
            public Fold(Vector3 press, Vector3 joint, Vector3 foot, float curl, float lean = 0) { Press = press; Joint = joint; Foot = foot; Curl = curl; Lean = lean; }
        }

        // Sheep and goats kneel on their forelegs and have the hind ones beside them. A dog has all four paws ahead.
        static readonly Fold
            SheepFore = new Fold(V(1, .55f, 1), V(.095f, .045f, .13f), V(.12f, .035f, -.10f), 2.0f), SheepHind = new Fold(V(1.1f, .5f, 1.15f), V(.135f, .05f, -.02f), V(.20f, .04f, .24f), -.3f),
            GoatFore = new Fold(V(1, .5f, 1.05f), V(.085f, .04f, .13f), V(.10f, .035f, -.09f), 2.0f), GoatHind = new Fold(V(1.15f, .5f, 1.2f), V(.115f, .045f, -.03f), V(.165f, .036f, .25f), -.3f),
            DogFore = new Fold(V(1, .5f, 1.1f), V(.075f, .04f, -.02f), V(.085f, .023f, .17f), 0), DogHind = new Fold(V(1.15f, .54f, 1.2f), V(.12f, .035f, -.05f), V(.135f, .023f, .13f), 0, .35f),
            DogSits = new Fold(V(1.1f, .85f, 1.15f), V(.095f, .034f, -.045f), V(.11f, .023f, .14f), 0, .1f);

        static Bone Blend(in Bone a, in Bone b, float t) =>
            new Bone(Vector3.Lerp(a.At, b.At, t), Quaternion.Slerp(a.Turn, b.Turn, t)) { Size = Vector3.Lerp(a.Size, b.Size, t) };

        static void Four(AnimalKind kind, Vector3[] j, in Mood m, Bone[] b)
        {
            bool sheep = kind == AnimalKind.Sheep, goat = kind == AnimalKind.Goat, dog = kind == AnimalKind.Dog;
            float leg = j[Beast.Chest].Y, go = m.Go, run = m.Haste * go, own = m.Own * 40;
            float length = Stride(kind, m.Haste), t = m.Stride * Turn, duty = .60f - .16f * run, lift = leg * (dog ? .15f + .1f * run : .12f + .08f * run);
            float breath = Sin(m.Seconds * (dog ? 3.4f : 2.1f) + own) * (1 - .5f * go);
            // The back goes down first at one end and then at the other.
            float knees = Ease(m.Rest * 1.7f), haunch = Ease(m.Rest * 1.7f - .7f), sit = m.Sit;
            float belly = sheep ? .235f : goat ? .205f : .125f;
            float hipsY = Mix(j[Beast.Hips].Y, belly, haunch), chestY = Mix(j[Beast.Chest].Y, dog ? .185f : belly - .005f, knees);
            hipsY = Mix(hipsY, .19f, sit);
            float dive = m.Feed * (sheep ? .085f : goat ? .10f : .06f) * (1 - knees);
            float bob = go * leg * (.012f + .03f * run) * Cos(2 * t);
            // Legs that reach out carry it a little lower than legs that stand.
            float low = go * leg * (.055f + .10f * Abs(Rules.Clamp(m.Slope, -.7f, .7f)));
            chestY += -dive - low - bob * .7f + .003f * breath;
            hipsY += bob - low;
            // Everything on the plane of the ground.
            float rise = Rules.Clamp(m.Slope, -.7f, .7f), steep = Sqrt(1 + rise * rise) - 1, toe = dog ? .034f : .038f;
            // Lying on a crest or in a hollow the back gives way to it, half in front and half behind.
            float curve = .5f * m.Arch, arch = Rules.Clamp(m.Arch * .2f, -.2f, .42f) + .2f * sit + (goat ? .13f : .06f) * haunch;
            float Land(float z) => rise * z + curve * (.0729f - Math.Min(z * z, .18f));
            float seat = j[Beast.Hips].Z + .06f * sit;
            Vector3 hips = V(go * .012f * Sin(t), hipsY + Land(seat), seat), chest = V(go * .008f * Sin(t + .8f), chestY + Land(j[Beast.Chest].Z), j[Beast.Chest].Z);
            Vector3 rest = j[Beast.Chest] - j[Beast.Hips], back = chest - hips;
            float pitch = Atan2(rest.Y, rest.Z) - Atan2(back.Y, back.Z);
            chest = hips + Vector3.Normalize(back) * rest.Length();
            float roll = .035f * go * Sin(t) + .05f * m.Rest * (m.Own > .5f ? 1 : -1), sway = .03f * go * Cos(t), bound = dog ? .16f * run * Sin(2 * t) : 0;
            b[Beast.Hips] = new Bone(hips, Q(pitch - .5f * bound - arch, sway, roll)) { Size = V(1 + .05f * haunch, 1 - .05f * haunch, 1) };
            b[Beast.Chest] = new Bone(chest, Q(pitch + .5f * bound + arch, -sway, roll)) { Size = V(1 + .012f * breath + .04f * knees, 1 + .008f * breath - .04f * knees, 1) };
            var body = b[Beast.Chest];

            // The neck finds its own way down until the mouth is in the grass.
            Vector3 root = body.Out(j[Beast.Neck] - j[Beast.Chest]), poll = j[Beast.Head] - j[Beast.Neck];
            float reach = poll.Length(), up = Atan2(poll.Y, poll.Z), level = pitch + .5f * bound + arch;
            float ground = rise * (root.Z + .15f), chew = Sin(m.Seconds * 11 + own), nose = dog ? 1.0f : 1.22f;
            float want = ground + (sheep ? .215f : goat ? .222f : .19f) * Sin(nose) + .008f * chew;
            float stretch = Rules.Clamp((root.Y - want) / (reach * .97f), 1, dog ? 1.12f : 1.28f);
            float down = up - Asin(Rules.Clamp((want - root.Y) / (reach * stretch), -1, 1));
            float idle = (sheep ? .10f : .02f) + .02f * breath + .05f * go * Sin(2 * t + .6f) - (sheep ? .3f : .22f) * m.Heed - (dog ? .1f : .16f) * m.Call + .25f * run * (dog ? 1 : .6f) + .06f * m.Rest - .35f * sit * (dog ? 1 : 0);
            float bent = Mix(idle - level * .5f, down - level, m.Feed);
            float look = m.Look * (1 - .8f * m.Feed);
            b[Beast.Neck] = new Bone(root, body.Turn * Q(bent, .45f * look)) { Size = new Vector3(Mix(1, stretch, m.Feed)) };
            float still = sheep ? .2f : .1f;    // of the muzzle below where it was modelled
            float nod = Mix(still + .02f * breath - .25f * m.Call + .1f * m.Heed, nose - (sheep ? .4f : goat ? .38f : .13f), m.Feed) - bent - level * Mix(.5f, 1, m.Feed);
            b[Beast.Head] = new Bone(b[Beast.Neck].Out(poll), b[Beast.Neck].Turn * Q(nod, .55f * look, .05f * Sin(m.Seconds * .7f + own) + (dog ? .2f * m.Heed * Glance(m.Seconds, m.Own, 3) : 0)));
            var head = b[Beast.Head];
            float jaw = .03f + .06f * m.Feed * (1 + chew) + (dog ? .55f : .3f) * m.Call + (dog ? .16f * run : m.Rest * .04f * (1 + Sin(m.Seconds * 7 + own)));
            b[Beast.Jaw] = new Bone(head.Out(j[Beast.Jaw] - j[Beast.Head]), head.Turn * Q(jaw, 0, m.Rest * .05f * Sin(m.Seconds * 7 + own)));
            for (int k = 0; k < 2; k++)
            {
                float s = k == 0 ? -1 : 1, flick = Flick(m.Seconds, m.Own + k * .37f, sheep ? 2.7f : 3.6f);
                // Sheep and goats turn their ears about, a dog lays them back.
                float raise = (sheep ? -.25f + .5f * m.Heed : goat ? .1f + .3f * m.Heed : .1f * m.Heed) + .4f * flick;
                b[Beast.EarL + k] = new Bone(head.Out(j[Beast.EarL + k] - j[Beast.Head]), dog ? head.Turn * Q(-.25f - .7f * run + .35f * m.Heed + .3f * flick, 0, -s * .1f) : head.Turn * Q(0, s * (.25f * m.Heed + .3f * flick), s * raise));
            }
            float wag = dog ? .55f * Sin(m.Seconds * 13) * Mix(.25f, 1, m.Call > .01f ? 0 : 1) * (1 - m.Rest) * (1 - .8f * m.Heed) : .5f * Sin(m.Seconds * 21) * Flick(m.Seconds, m.Own, 3.1f);
            // A dog that is down lays its tail along the ground behind it, whichever way that slopes.
            Vector3 dock = b[Beast.Hips].Out(j[Beast.Tail] - j[Beast.Hips]);
            float hang = dog ? -.12f + .55f * go + .7f * m.Heed : -.1f * go, laid = dog ? Math.Max(haunch, sit) : 0;
            var tail = b[Beast.Hips].Turn * Q(hang, wag);
            if (laid > 0)
            {
                // To one side, round the haunch, and down until the end of it is on the grass.
                float aside = m.Own > .5f ? 1 : -1;
                Vector3 tip = dock + V(Sin(aside), 0, -Cos(aside)) * .30f;
                tip.Y = Land(tip.Z) + .035f + .12f * m.Heed;
                tail = Quaternion.Slerp(tail, Aim(V(0, -.10f, -.32f), Y, tip - dock, Y), laid);
            }
            b[Beast.Tail] = new Bone(dock, tail);

            for (int i = 0; i < 4; i++)
            {
                bool fore = i < 2;
                int upper = Beast.FrontL + 3 * i, lower = upper + 1, end = upper + 2;
                float side = (i & 1) == 0 ? -1 : 1, trot = Rules.Clamp(run * 2, 0, 1), down_ = fore ? knees : Math.Max(haunch, sit);
                // Each hind foot leads the front one of its side by a quarter; at a trot the diagonals go together.
                float share = (side > 0 ? .5f : 0) - (fore ? .25f + .25f * trot : 0);
                Vector3 from = (fore ? body : b[Beast.Hips]).Out(j[upper] - j[fore ? Beast.Chest : Beast.Hips]), foot = j[end];
                Vector3 step = Tread(Part(m.Stride) + share + 1, length, duty, lift, out float air, out float heel) * go;
                foot += step;
                // Downhill it treads less far ahead of itself, uphill less far behind.
                foot.Z += .26f * rise * go * leg / .62f;
                if (fore) foot.Z += .05f * m.Feed * side + .03f * m.Feed;
                // Over the toes, which stay where they are.
                heel *= .6f * go * (1 - down_);
                foot += V(0, toe * Sin(heel) - j[end].Y * (1 - Cos(heel)), j[end].Y * Sin(heel) + toe * (1 - Cos(heel)));
                foot.Y += rise * foot.Z + steep * j[end].Y;
                Vector3 hold = from;
                from = Swing(from, foot, ((j[lower] - j[upper]).Length() + (j[end] - j[lower]).Length()) * .985f, leg * .19f);
                Vector3 bend = fore && !dog ? Z : -Z, pole = bend;
                Vector3 tip = Reach(b, j, upper, lower, end, from, foot, pole, bend);
                b[end] = new Bone(tip, Q(-Atan(rise) + heel + 1.0f * air * go * (fore ? 1 : .8f)));
                if (down_ <= 0) continue;
                bool sits = !fore && dog && sit > haunch;
                var fold = sheep ? fore ? SheepFore : SheepHind : goat ? fore ? GoatFore : GoatHind : fore ? DogFore : sits ? DogSits : DogHind;
                Vector3 joint = V(side * fold.Joint.X, 0, hold.Z + fold.Joint.Z), laidFoot = V(side * fold.Foot.X, 0, hold.Z + fold.Foot.Z);
                joint.Y = Land(joint.Z) + fold.Joint.Y; laidFoot.Y = Land(laidFoot.Z) + fold.Foot.Y;
                var trunk = fore ? body.Turn : b[Beast.Hips].Turn;
                b[upper] = Blend(b[upper], new Bone(hold + (sits ? V(0, -.005f + .04f * Math.Max(0, rise), .04f) : default), (sits ? Q(-Atan(rise)) : trunk) * Q(fold.Lean)) { Size = fold.Press }, down_);
                b[lower] = Blend(b[lower], Press(joint, laidFoot, j[end] - j[lower], fore && !dog ? Y : -Y), down_);
                b[end] = Blend(b[end], new Bone(laidFoot, Q(-Atan2(Land(laidFoot.Z + .05f) - Land(laidFoot.Z - .05f), .1f) + fold.Curl)), down_);
            }
        }

        // ------------------------------------------------------------ feathers

        static void Bird(AnimalKind kind, Vector3[] j, in Mood m, Bone[] b)
        {
            bool hen = kind == AnimalKind.Hen, gull = kind == AnimalKind.Gull, heron = kind == AnimalKind.Heron, martin = kind == AnimalKind.Martin, crow = kind == AnimalKind.Crow;
            float fly = m.Fly, stand = 1 - fly, high = j[Fowl.Body].Y, go = m.Go * stand, t = m.Stride * Turn, own = m.Own * 40;
            float breath = Sin(m.Seconds * (martin ? 9 : 2.4f) + own);
            float squat = m.Rest * stand;
            // Carried a little up at the breast, level in the air, and down to the food.
            float carry = martin ? -.62f : gull ? -.12f : crow ? -.22f : heron ? -.28f : -.12f;
            float peck = m.Feed * stand, stoop = hen ? .72f : heron ? .45f : .78f;
            float beat = m.Beat * Turn, power = m.Power * fly;
            float pitch = Mix(Mix(carry, stoop + carry * .2f, peck) - .3f * m.Heed * stand * (heron ? .3f : .6f) - .25f * m.Call * stand, -.9f * m.Climb, fly);
            float bob = go * high * .03f * Cos(2 * t) + power * high * (martin ? .10f : .16f) * -Sin(beat);
            float y = Mix(high, high - Min(high * .55f, heron ? .3f : high * .5f), squat) + bob + (stand * .004f * breath * high);
            b[Fowl.Body] = new Bone(V(0, y, go * high * .04f * Sin(2 * t)), Q(pitch, 0, -m.Bank * fly + .06f * go * Sin(t)));
            var body = b[Fowl.Body];

            // The head stays where it is while the body goes on, and then catches up.
            float gait = Part(2 * m.Stride), hold = (gait < .62f ? 1 - 2 * gait / .62f : -1 + 2 * Ease((gait - .62f) / .38f)) * go * (heron ? .35f : martin ? 0 : 1);
            Vector3 neck = j[Fowl.Head] - j[Fowl.Neck];
            float reach = neck.Length(), up = Atan2(neck.Y, neck.Z), bill = (j[Fowl.Bill] - j[Fowl.Head]).Length() * (heron ? 5.6f : 2.9f);
            Vector3 root = body.Out(j[Fowl.Neck] - j[Fowl.Body]);
            float nose = heron ? .95f : 1.3f, want = bill * Sin(nose) + (heron ? -.02f : 0);
            float stretch = Rules.Clamp((root.Y - want) / (reach * .97f), .6f, martin ? 1 : 1.75f);
            float down = up - Asin(Rules.Clamp((want - root.Y) / (reach * stretch), -1, 1));
            float hunch = heron ? Math.Max(.62f * squat, fly) : 0;    // a heron folds its neck to fly and to doze
            float idle = -.10f * hold * (hen ? 2.2f : 2.6f) + .04f * breath * stand + (gull ? .25f : 0) * squat - .25f * m.Heed * stand + .15f * fly + (heron ? .75f * fly : 0);
            float bent = Mix(idle - pitch * (martin ? .55f : .9f) * stand, down - pitch, peck), look = m.Look * (1 - .8f * peck) * (1 - .7f * fly);
            b[Fowl.Neck] = new Bone(root, body.Turn * Q(bent, .4f * look)) { Size = new Vector3(Mix(Mix(1, stretch, peck), .42f, hunch * .9f)) };
            if (hunch > 0) b[Fowl.Neck].Size = Vector3.Lerp(b[Fowl.Neck].Size, V(1.25f, .4f, 1.25f), hunch);
            float nod = Mix(.03f * breath - .35f * m.Call, nose, peck) - bent - pitch;
            b[Fowl.Head] = new Bone(b[Fowl.Neck].Out(neck), b[Fowl.Neck].Turn * Q(nod, .6f * look, m.Bank * .8f * fly + (hen || crow || martin ? .22f * Glance(m.Seconds + 3, m.Own, 1.3f) * stand : 0)));
            var head = b[Fowl.Head];
            b[Fowl.Bill] = new Bone(head.Out(j[Fowl.Bill] - j[Fowl.Head]), head.Turn * Q(.02f + .45f * m.Call + .1f * peck * (1 + Sin(m.Seconds * 13 + own))));
            float fan = Mix(1, 1.25f, fly) + .25f * fly * Abs(m.Bank);
            b[Fowl.Tail] = new Bone(body.Out(j[Fowl.Tail] - j[Fowl.Body]), body.Turn * Q(hen ? .25f + .2f * peck : (crow ? .1f : martin ? .22f : .05f) * stand + .18f * power * Sin(beat + 1) + Flick(m.Seconds, m.Own, 4) * .25f * stand, 0, fly * m.Bank * .5f)) { Size = V(fan, 1, 1) };

            // Wings: the whole arm beats, the hand comes after it and folds a little on the way up.
            float spread = Ease(fly * 1.5f - .3f), shut = 1 - Ease(fly * 3 - .4f), lag = Turn * .14f;
            float amp = power * (martin ? 1.0f : heron ? .62f : crow || hen ? .85f : .68f), glide = (1 - .75f * power) * fly;
            float arm = (gull ? .20f : crow ? .16f : martin ? .02f : .10f) * glide + amp * (Cos(beat) + .16f), hand = (gull ? -.34f : heron ? -.14f : martin ? -.06f : .06f) * glide + .55f * amp * Cos(beat - lag);
            float upward = power * Math.Max(0, Sin(beat)), twist = -.28f * amp * Sin(beat);
            float tuck = martin ? .55f * (1 - power) * (.5f + .5f * Sin(m.Seconds * .9f + own)) : gull ? .12f + .25f * Math.Max(0, -m.Climb) : .1f;
            for (int k = 0; k < 2; k++)
            {
                float s = k == 0 ? -1 : 1;
                int a = Fowl.ArmL + 2 * k, h = a + 1;
                float warp = s * m.Bank * .22f * (1 - power);
                b[a] = new Bone(body.Out(j[a] - j[Fowl.Body]), body.Turn * Q(twist + warp, s * Mix(1.0f, .12f * upward - .35f * tuck, spread), s * arm)) { Size = spread * V(1, 1, Mix(.7f, 1, spread)) };
                b[h] = new Bone(b[a].Out(j[h] - j[a]), b[a].Turn * Q(.4f * twist, s * (Mix(1.1f, .42f * upward + .6f * tuck, spread)), s * hand)) { Size = spread * Vector3.One };
            }
            // A wing half lifted out of the way, or shaken.
            float ruffle = Flick(m.Seconds, m.Own + .21f, 9) * stand;
            b[Fowl.Closed] = new Bone(body.Out(j[Fowl.Closed] - j[Fowl.Body]), body.Turn * Q(.04f * ruffle)) { Size = shut * V(1 + .10f * ruffle, 1 + .05f * ruffle, 1) };

            float length = Stride(kind, m.Haste), lift = high * .22f;
            for (int k = 0; k < 2; k++)
            {
                float s = k == 0 ? -1 : 1;
                int hip = Fowl.LegL + 2 * k, ankle = hip + 1, toes = Fowl.ToeL + k;
                Vector3 from = body.Out(j[hip] - j[Fowl.Body]), sole = V(j[ankle].X, 0, j[ankle].Z * .4f + .1f * high * peck);
                sole += Tread(Part(m.Stride) + k * .5f, length, .62f, lift, out float air, out _) * go;
                Vector3 thigh = j[ankle] - j[hip], shank = j[toes] - j[ankle];
                float u = thigh.Length(), l = shank.Length();
                from = Swing(from, sole, (u + l) * .99f, high * .16f * stand);
                Vector3 d = sole - from; float gap = Rules.Clamp(d.Length(), Abs(u - l) + .002f, (u + l) * .998f);
                Vector3 way = Vector3.Normalize(d), pole = -Z - way * Vector3.Dot(-Z, way); pole = Vector3.Normalize(pole);
                float a = (u * u + gap * gap - l * l) / (2 * gap), h = Sqrt(Math.Max(0, u * u - a * a));
                Vector3 knee = from + way * a + pole * h;
                var one = Aim(thigh, -Z, knee - from, pole); var two = Aim(shank, -Z, sole - knee, pole);
                // In the air they lie along the tail, or hang ready to land on something.
                var trail = body.Turn * Q(heron ? 1.62f : 1.2f); var straight = body.Turn * Q(heron ? 1.6f : 1.75f);
                b[hip] = new Bone(from, Quaternion.Slerp(one, trail, fly));
                b[ankle] = new Bone(Vector3.Lerp(knee, b[hip].Out(thigh), fly), Quaternion.Slerp(two, straight, fly));
                // Flat on the ground whatever the shank does, and limp above it.
                b[toes] = new Bone(b[ankle].Out(shank), Quaternion.Slerp(Q((heron ? .9f : .5f) * air * go), straight, fly));
                if (fly > .9f && !heron) b[ankle].Size = b[toes].Size = new Vector3(.6f);
            }
        }

        // ------------------------------------------------------------ the small ones

        static void Crab(Vector3[] j, in Mood m, Bone[] b)
        {
            float t = m.Stride * Turn, drop = -.012f * m.Rest, rear = .35f * m.Heed;
            b[0] = new Bone(j[0] + V(0, drop + .002f * m.Go * Sin(2 * t), 0), Q(-.1f - rear * .5f, 0, .04f * m.Go * Sin(t)));
            for (int k = 0; k < 2; k++)
            {
                float s = k == 0 ? -1 : 1; int arm = 1 + 2 * k;
                float feed = Math.Max(0, Sin(m.Seconds * 3.1f + k * 2.1f + m.Own * 9)) * m.Feed;
                b[arm] = new Bone(b[0].Out(j[arm] - j[0]), b[0].Turn * Q(-rear * 1.6f - .5f * feed, s * (rear - .3f * feed), s * rear * .8f));
                b[arm + 1] = new Bone(b[arm].Out(j[arm + 1] - j[arm]), b[arm].Turn * Q(-.3f * rear, -s * (.4f * feed + .12f * Sin(m.Seconds * 1.7f + k))));
            }
            for (int i = 0; i < 8; i++)
            {
                float s = i < 4 ? -1 : 1, at = t + (i & 3) * PI * .5f + (i < 4 ? PI : 0), swing = Cos(at), air = Math.Max(0, Sin(at));
                b[5 + i] = new Bone(b[0].Out(j[5 + i] - j[0]) , Q(0, .10f * m.Go * Sin(at + 1), s * (.02f + m.Go * (.28f * air + .16f * swing) + (drop < 0 ? .3f * m.Rest : 0))));
            }
        }

        static void Fish(Vector3[] j, in Mood m, Bone[] b)
        {
            float t = m.Beat * Turn, wide = .10f + .16f * m.Power;
            b[0] = new Bone(j[0] + V(.004f * Sin(t), 0, 0), Q(-.6f * m.Climb, -.3f * wide * Sin(t), -.5f * m.Bank));
            b[1] = new Bone(b[0].Out(j[1] - j[0]), b[0].Turn * Q(0, wide * Sin(t - .7f) - .4f * m.Bank));
            b[2] = new Bone(b[1].Out(j[2] - j[1]), b[1].Turn * Q(0, 2.1f * wide * Sin(t - 1.7f) - .5f * m.Bank));
        }

        static void Flutter(AnimalKind kind, Vector3[] j, in Mood m, Bone[] b)
        {
            bool day = kind == AnimalKind.Butterfly;
            float t = m.Beat * Turn, up = Mix(day ? 1.38f + .12f * Sin(m.Seconds * .8f + m.Own * 9) - Ease(Sin(m.Seconds * .9f + m.Own * 20) * 3 - 1.6f) * 1.1f : -.12f, .25f + 1.05f * Cos(t), m.Fly);
            b[0] = new Bone(V(0, m.Fly * .012f * Sin(t), 0), Q(-.25f * m.Fly - m.Climb, 0, -m.Bank));
            for (int k = 0; k < 2; k++) b[1 + k] = new Bone(b[0].Out(j[1 + k]), b[0].Turn * Q(.12f * m.Fly * Sin(t), 0, (k == 0 ? -1 : 1) * up));
        }

        static void Bat(Vector3[] j, in Mood m, Bone[] b)
        {
            float t = m.Beat * Turn, up = .15f + .95f * Cos(t), fold = Math.Max(0, Sin(t));
            b[0] = new Bone(V(0, -.012f * Sin(t), 0), Q(-.5f * m.Climb, 0, -m.Bank));
            for (int k = 0; k < 2; k++)
            {
                float s = k == 0 ? -1 : 1; int arm = 1 + 2 * k;
                b[arm] = new Bone(b[0].Out(j[arm] - j[0]), b[0].Turn * Q(-.25f * Sin(t), s * .25f * fold, s * up));
                b[arm + 1] = new Bone(b[arm].Out(j[arm + 1] - j[arm]), b[arm].Turn * Q(0, s * .9f * fold, s * .6f * Cos(t - .9f)));
            }
        }

        // Fly is how far it is stretched out in a hop.
        static void Frog(Vector3[] j, in Mood m, Bone[] b)
        {
            float leap = m.Fly, breath = Sin(m.Seconds * 7 + m.Own * 9);
            b[0] = new Bone(j[0] + V(0, .004f * leap, 0), Q(-.25f * (1 - leap) - .7f * m.Climb));
            b[1] = new Bone(b[0].Out(j[1] - j[0]), b[0].Turn * Q(.12f + .1f * m.Look)) { Size = V(1 + .02f * breath + .2f * m.Call, 1 + .035f * breath + .3f * m.Call, 1) };
            for (int k = 0; k < 2; k++)
            {
                float s = k == 0 ? -1 : 1; int thigh = 4 + 3 * k;
                b[2 + k] = new Bone(b[0].Out(j[2 + k] - j[0]), Quaternion.Slerp(Q(0), b[0].Turn * Q(1.5f), leap));
                b[thigh] = new Bone(b[0].Out(j[thigh] - j[0]), Quaternion.Slerp(Q(0), b[0].Turn * Q(.3f, s * 1.9f), leap));
                b[thigh + 1] = new Bone(b[thigh].Out(j[thigh + 1] - j[thigh]), Quaternion.Slerp(b[thigh].Turn, b[0].Turn * Q(.25f, s * -.2f), leap));
                b[thigh + 2] = new Bone(b[thigh + 1].Out(j[thigh + 2] - j[thigh + 1]), Quaternion.Slerp(Q(0), b[0].Turn * Q(.6f, s * 2.9f), leap));
            }
        }
    }
}
