using System;
using System.Globalization;
using System.Security.Cryptography;

namespace Labyrinth.Contracts
{
    public static class Rules
    {
        public const int Hz = 30, Crew = 4, Slots = 4;
        public const byte MaxCredit = 9, HunterHealth = 2, HunterStun = 36, StrikeDuration = Hz;
        public const float Seconds = 1f / Hz;
        public const float FreightRadius = 1.30f; // metres about a carrier turning with the Tideglass
        public const int Day = 16 * 60 * Hz, Dusk = Day * 2 / 3, Night = Dusk + 30 * Hz;
        public const int ChartLimit = 64 * 1024 * 1024, SaveLimit = 1024 * 1024;
        public const int StoragePart = 512 * 1024, InputLimit = 256;
        public const ushort Protocol = 16, Schema = 1;
        public const uint Generator = 2;

        // Decimal text is the interchange type. JSON numbers lose low bits in the lobby.
        public static ulong ParseSeed(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length > 20 ||
                !ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var seed))
                throw new FormatException("Enter an unsigned decimal seed from 0 to 18446744073709551615.");
            foreach (char c in text)
                if (c < '0' || c > '9') throw new FormatException("Use decimal digits only.");
            return seed;
        }

        public static bool ValidHunter(byte health, byte stun) =>
            health <= HunterHealth && stun <= HunterStun && (stun == 0 || health == 1);

        public static ulong DrawSeed()
        {
            var bytes = new byte[8];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            return BitConverter.ToUInt64(bytes, 0);
        }

        public static ulong Successor(ulong seed) => unchecked(seed + 1);

        // Stable namespace streams from the original survey. No process hash, time or frame input.
        public static ulong Stream(ulong seed, ulong tag)
        {
            unchecked
            {
                ulong x = seed ^ tag * 0x9e3779b97f4a7c15UL;
                x = (x ^ (x >> 30)) * 0xbf58476d1ce4e5b9UL;
                x = (x ^ (x >> 27)) * 0x94d049bb133111ebUL;
                return x ^ (x >> 31);
            }
        }

        public static float Unit(ulong seed, ulong tag) => (Stream(seed, tag) >> 40) * (1f / 16777216f);
        public static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        public static float Clamp(float v, float low, float high) => MathF.Max(low, MathF.Min(high, v));
        public static float Ease(float value)
        {
            float t = Clamp(value, 0, 1);
            return t * t * (3 - 2 * t);
        }
    }

    // Metres. +Y up, +Z toward shore, positive yaw turns toward +X. Angles are radians.
    public readonly struct Point : IEquatable<Point>
    {
        public readonly float X, Z;
        public Point(float x, float z) { X = x; Z = z; }
        public float Squared => X * X + Z * Z;
        public float Length => MathF.Sqrt(Squared);
        public Point Unit => this * (1f / MathF.Max(Length, 0.0001f));
        public Point Right => new Point(Z, -X);
        public float Yaw => MathF.Atan2(X, Z);
        public bool Finite => Rules.Finite(X) && Rules.Finite(Z);
        public static Point Forward(float yaw) => new Point(MathF.Sin(yaw), MathF.Cos(yaw));
        public float Dot(Point b) => X * b.X + Z * b.Z;
        public float Distance(Point b) => (this - b).Length;
        public static Point operator +(Point a, Point b) => new Point(a.X + b.X, a.Z + b.Z);
        public static Point operator -(Point a, Point b) => new Point(a.X - b.X, a.Z - b.Z);
        public static Point operator -(Point a) => new Point(-a.X, -a.Z);
        public static Point operator *(Point a, float k) => new Point(a.X * k, a.Z * k);
        public bool Equals(Point other) => X == other.X && Z == other.Z;
        public override bool Equals(object obj) => obj is Point p && Equals(p);
        public override int GetHashCode() => unchecked(X.GetHashCode() * 397 ^ Z.GetHashCode());

        // Rejected addresses are written into the chart. Round the exact binary
        // value before the runtime's float formatter can discard a digit.
        static double ToCentimetrePrecision(float metres)
        {
            double rounded = Math.Round((double)metres, 2, MidpointRounding.ToEven);
            return rounded == 0 ? 0 : rounded;
        }

        public override string ToString() =>
            FormattableString.Invariant($"({ToCentimetrePrecision(X):F2}, {ToCentimetrePrecision(Z):F2})");
    }

    public readonly struct Block : IEquatable<Block>
    {
        public readonly Point Center, Half;
        public readonly float Top;
        public Block(Point center, Point half, float top)
        {
            if (!center.Finite || !half.Finite || half.X <= 0 || half.Z <= 0 || !Rules.Finite(top))
                throw new ArgumentException("Invalid footprint");
            Center = center;
            Half = half;
            Top = top;
        }

        public bool Equals(Block other) => Center.Equals(other.Center) && Half.Equals(other.Half) && Top == other.Top;
        public override bool Equals(object obj) => obj is Block other && Equals(other);
        public override int GetHashCode() =>
            unchecked((Center.GetHashCode() * 397 ^ Half.GetHashCode()) * 397 ^ Top.GetHashCode());

        public bool Contains(Point p, float pad = 0) =>
            MathF.Abs(p.X - Center.X) < Half.X + pad && MathF.Abs(p.Z - Center.Z) < Half.Z + pad;

        // Does a swept square cross this footprint? The two wall
        // axes and the normal to the segment are the separating axes.
        public bool Crosses(Point a, Point b, float pad)
        {
            Point d = (b - a) * .5f;
            Point mid = a + d - Center;
            float x = Half.X + pad, z = Half.Z + pad;
            return MathF.Abs(mid.X) < x + MathF.Abs(d.X) && MathF.Abs(mid.Z) < z + MathF.Abs(d.Z) &&
                   MathF.Abs(mid.X * d.Z - mid.Z * d.X) <= x * MathF.Abs(d.Z) + z * MathF.Abs(d.X);
        }
    }

    public enum Verb : byte { None, Use, Drop, Call, ResetWeight, Sleep, New, Attack, Dodge, Consume, Lamp }
    public enum Condition : byte { Awake, Down, Dead, Asleep }
    public enum Grip : byte { Free, Player, Resident, Stowing, Secured }

    public readonly struct Command
    {
        public readonly ulong Sequence;
        public readonly Point Walk;
        public readonly float Yaw, Pitch;
        public readonly Verb Action;
        public readonly byte Slot, Loud;
        public Command(ulong sequence, Point walk, float yaw, float pitch = 0,
                       Verb action = Verb.None, byte slot = 0, byte loud = 0)
        {
            Sequence = sequence;
            Walk = walk;
            Yaw = yaw;
            Pitch = pitch;
            Action = action;
            Slot = slot;
            Loud = loud;
        }

        // Walk length is pace. One is a walk. Walking.Sprint is a run.
        // Anything longer is a bad packet, not a faster gait.
        public bool Valid => Walk.Length <= Walking.Sprint + 0.02f && MathF.Abs(Yaw) <= 10000 &&
                             MathF.Abs(Pitch) <= 1.55f && Slot < Rules.Slots && Action <= Verb.Lamp;

        public static Point WorldWalk(float strafe, float forward, float yaw)
        {
            var ahead = Point.Forward(yaw);
            var direction = ahead * forward + ahead.Right * strafe;
            return direction.Squared > 1 ? direction.Unit : direction;
        }
    }

    // Distance between opposite plants in metres. Body dimensions are in
    // metres, speed in m/s relative to support and grade in rise per run.
    public static class Walking
    {
        // Held shift lengthens the command. The authority turns that into speed.
        public const float Sprint = 1.62f;

        public static float StepLength(float height, float speed, float load, float rain, float grade, float fatigue = 0)
        {
            float scale = height / 1.72f;
            float cautious = 1 - 0.17f * Rules.Clamp(load, 0, 1.3f) - 0.085f * Rules.Clamp(rain, 0, 1)
                - 0.16f * MathF.Min(MathF.Abs(grade), 1) - 0.10f * Rules.Clamp(fatigue, 0, 1);
            // A walk keeps the old stride. A run opens it, so the feet do not
            // patter at the walking plant rate.
            float opened = 0.17f * scale + speed * 0.27f;
            float cap = 0.76f * scale;
            if (speed > 4.05f)
            {
                float run = Rules.Clamp((speed - 4f) / 2.8f, 0, 1);
                opened += speed * 0.08f * run;
                cap += 0.72f * scale * run;
            }
            return Rules.Clamp(opened, 0.18f * scale, cap) * cautious;
        }

        // A cycle contains two contacts. Truncation keeps the side of
        // each crossing exact. Zero denotes no supported walking cycle.
        public static byte Pack(float cycle) => (byte)(1 + Math.Min(253, (int)(cycle * 254)));
        public static float Unpack(byte sample) => (sample - 1) / 254f;

        // A phase always advances, even when moving backwards. Do not
        // interpolate a restart or an interval missing a whole support.
        public static float Blend(float before, float after, float alpha)
        {
            // A distant sample rounded to the last 1/4096 cycle can equal one.
            if (before == 1) before = 0;
            if (after == 1) after = 0;
            float advance = after - before;
            if (advance < 0) advance++;
            if (advance >= 0.5f || alpha >= 1) return after;
            float cycle = before + advance * alpha;
            return cycle >= 1 ? cycle - 1 : cycle;
        }
    }

    [Flags]
    public enum Gear : byte { None = 0, Spear = 1, Wraps = 2 }
    public enum Commission : byte { None, Accepted, Reported }

    // Selection travels in the ordinary command. Apples still occupy their
    // own inventory bits, independent of the equipment hired for this trip.
    public static class Outfitter
    {
        public const byte FoodSlot = 0, SpearSlot = 1, WrapsSlot = 2, TalkSlot = 3;
        public const float SpearLength = 1.45f; // metres beyond the grip
        public const float HunterShoulder = 1.08f; // strike height above footing in metres
        public const byte BankCredit = 3, JobCredit = 2;

        public static bool ValidKit(in Sailor p) =>
            (p.Gear & ~(Gear.Spear | Gear.Wraps)) == 0 && p.Commission <= Commission.Reported &&
            p.Credit <= Rules.MaxCredit && p.StrikeTicks <= Rules.StrikeDuration &&
            (p.StrikeTicks == 0 || (p.Gear & Gear.Spear) != 0) &&
            (p.Occupied || (p.Gear == Gear.None && p.Commission == Commission.None));

        public static byte Price(byte slot, byte localPrice) => slot switch
        {
            SpearSlot => (byte)(3 + localPrice / 2),
            WrapsSlot => (byte)(1 + localPrice / 2),
            _ => throw new ArgumentOutOfRangeException(nameof(slot))
        };

        public static byte Earn(byte balance, byte fee) => (byte)Math.Min(Rules.MaxCredit, balance + fee);
    }

    public struct Sailor
    {
        public Point Position;
        public float Y, Yaw, Pitch;
        public bool Occupied, Online, Moving;
        public Condition Life;
        public ulong Ack;
        public byte Selected, Voice, Items, Purse, Provisions, WorkTicks;
        public byte FootPhase;
        public Gear Gear;
        public Commission Commission;
        public byte Credit, StrikeTicks;
        public uint Trophies;
        public bool Active => Online && Life == Condition.Awake;
    }
}
