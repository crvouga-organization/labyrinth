using System;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    public enum Presence : byte { Crew, Folk, Foe }

    // What there is for an animal to notice: whoever moves about, where, and
    // how fast. Every guest is told the same positions, so every guest sees
    // nearly the same alarm. Set aside once and filled each frame.
    public sealed class AnimalNews
    {
        public const int Most = 224;
        public ulong Tick;
        public double Seconds;
        public float Alpha, Clock, Rain, Night;     // Night from 0 in daylight to 1 in the dark
        public Point Wind;
        public Vector3 Eye;

        public int Count { get; private set; }
        public readonly Point[] At = new Point[Most];
        public readonly float[] Y = new float[Most], Pace = new float[Most];
        public readonly Presence[] Who = new Presence[Most];
        // Out from under the stones, for whoever minds that.
        public readonly bool[] Abroad = new bool[Most];

        readonly Point[] foes = new Point[RunState.MostFoes];
        readonly float[] foePace = new float[RunState.MostFoes];
        ulong foeTick = ulong.MaxValue;

        // From the height of the sun: the same dusk the lamps are lit by.
        public static float Dark(float clock, Point north, Climate climate, float rain) => Dark(new Daylight(clock, north, climate, rain).Sun.Y);
        public static float Dark(float sun) => Rules.Ease(Rules.Clamp((.08f - sun) * 6, 0, 1));

        public void Clear() => Count = 0;

        public void Add(Presence who, Point at, float y, float pace, bool abroad = false)
        {
            if (Count == Most) return;
            At[Count] = at; Y[Count] = y; Pace[Count] = pace; Who[Count] = who; Abroad[Count] = abroad;
            Count++;
        }

        // Whatever is dead, sunk or turned to stone gives nothing away. One
        // that lies in wait does: it breathes, it smells, and nothing sings by it.
        public void Add(RunState run, Maze maze)
        {
            if (run == null) return;
            bool moved = Tick != foeTick;
            for (int i = 0; i < run.FoeCount; i++)
            {
                ref readonly var foe = ref run.Foes[i];
                if (moved)
                {
                    float gap = foe.At.Distance(foes[i]);
                    foePace[i] = gap > 1 ? 0 : foePace[i] * .7f + gap * Rules.Hz * .3f;
                    foes[i] = foe.At;
                }
                if (!foe.Alive || foe.State is FoeState.Sunk or FoeState.Fallen) continue;
                Add(Presence.Foe, foe.At, foe.Y, foePace[i], maze == null || !maze.Contains(foe.At));
            }
            foeTick = Tick;
        }

        // How alarming the worst of them is from here: 1 at the edge of what is
        // borne, more within. Somebody running is minded from farther off.
        public float Alarm(Vector3 at, float people, float foe, out int whom)
        {
            whom = -1;
            float worst = 0;
            for (int i = 0; i < Count; i++)
            {
                float reach = Who[i] == Presence.Foe ? foe : people * (Who[i] == Presence.Folk ? .6f : 1) * (.7f + .22f * Min(3, Pace[i]));
                float x = At[i].X - at.X, z = At[i].Z - at.Z, y = (Y[i] + .9f - at.Y) * .6f, gap = x * x + y * y + z * z;
                if (gap >= reach * reach) continue;
                float alarm = reach / Sqrt(Max(.04f, gap));
                if (alarm > worst) { worst = alarm; whom = i; }
            }
            return worst;
        }

        // Nothing sings within earshot of a foe: 0 undisturbed, 1 silence.
        public float Hush(Vector3 at, float reach = 26)
        {
            float least = reach;
            for (int i = 0; i < Count; i++)
            {
                if (Who[i] != Presence.Foe) continue;
                float x = At[i].X - at.X, z = At[i].Z - at.Z, y = (Y[i] - at.Y) * .7f;
                least = Min(least, Sqrt(x * x + y * y + z * z));
            }
            return Rules.Ease(Rules.Clamp((reach - least) / (reach * .35f), 0, 1));
        }
    }
}
