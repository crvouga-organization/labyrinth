using System;
using Labyrinth.Contracts;
using static Labyrinth.Contracts.Rules;

namespace Labyrinth.Audio
{
    internal sealed class Atmosphere
    {
        struct Air
        {
            public Noise Gust, Spray;
            public float Low, Mid, Rustle, Foam, Drop;

            public float Sample(Atmosphere room)
            {
                float air = Gust.Next(), spray = Spray.Next();
                Low += room.lowPass * (air - Low);
                Mid += room.midPass * (air - Mid);
                Rustle += room.highPass * (air - Rustle);
                Foam += room.washPass * (spray - Foam);
                // Quiet broadband rain, sparse high droplets under the canopy.
                Drop = MathF.Max(Drop * room.decay, Clamp((spray - 0.998f) * 500, 0, 1));
                return (Low * 0.42f + (Mid - Low) * 0.091f) * room.wind +
                       (Rustle - Mid) * (room.leaves * 0.043f + Drop * room.rain * 0.072f) +
                       (spray - Foam) * 0.009f * room.rain +
                       Foam * (room.shore * 0.12f + room.rain * 0.043f);
            }
        }

        // Four lossy, unequal reflection paths. Orthogonal mixing circulates
        // energy between the two channels without returning a mono slap.
        sealed class Reflection
        {
            readonly float[] line;
            int cursor;
            float filtered;
            public Reflection(int frames) { line = new float[frames]; }
            public float Read() => line[cursor];
            public void Write(float value)
            {
                filtered += 0.45f * (value - filtered);
                line[cursor] = MathF.Abs(filtered) < 1e-12f ? 0 : filtered;
                if (++cursor == line.Length) cursor = 0;
            }
        }

        Air left, right;
        Noise current;
        float body, spray, raceLeft, raceRight, targetLeft, targetRight;
        readonly Reflection a, b, c, d;
        readonly float lowPass, midPass, highPass, washPass, decay, smooth, step;
        float wind, sourceWind, leaves, sourceLeaves, rain, sourceRain, shore, sourceShore;
        float echo, sourceEcho, bias, sourceBias, swell;
        double phase;
        readonly MazeVoice maze;
        readonly MeadowVoice meadow;

        public Atmosphere(int rate, ulong seed)
        {
            maze = new MazeVoice(rate, seed);
            meadow = new MeadowVoice(rate, seed);
            float Cut(float hz) => 1 - MathF.Exp(-2 * MathF.PI * hz / rate);
            lowPass = Cut(128); midPass = Cut(550); highPass = Cut(3900); washPass = Cut(1040);
            decay = MathF.Exp(-138f / rate);
            smooth = 1 - MathF.Exp(-6f / rate);
            step = 1f / rate;
            left.Gust = new Noise(Stream(seed, 0xb0)); right.Gust = new Noise(Stream(seed, 0xb1));
            left.Spray = new Noise(Stream(seed, 0xb2)); right.Spray = new Noise(Stream(seed, 0xb3));
            current = new Noise(Stream(seed, 0xb5));
            phase = Unit(seed, 0xb4) * 6.28f;
            a = new Reflection((int)(rate * 0.0233f));
            b = new Reflection((int)(rate * 0.0311f));
            c = new Reflection((int)(rate * 0.0419f));
            d = new Reflection((int)(rate * 0.0531f));
        }

        public void Listen(in AcousticScene scene)
        {
            maze.Listen(scene);
            meadow.Listen(scene);
            float wash = scene.Race * (1 - .76f * scene.Shelter);
            targetLeft = wash * (1 - .72f * scene.RacePan);
            targetRight = wash * (1 + .72f * scene.RacePan);
            sourceWind = Clamp(scene.Wind.Length / 12, 0, 1.2f) * (1 - 0.78f * scene.Shelter);
            sourceLeaves = sourceWind * scene.Cover;
            sourceRain = MathF.Sqrt(scene.Rain) * (1 - 0.7f * scene.Shelter);
            sourceShore = scene.Surf * (1 - 0.73f * scene.Shelter);
            sourceEcho = MathF.Max(scene.Works, scene.Shelter);
            sourceBias = scene.Wind.Unit.Dot(Point.Forward(scene.Yaw).Right) * 0.18f * sourceWind;
        }

        public void Add(ref float l, ref float r)
        {
            maze.Add(ref l, ref r);
            meadow.Add(ref l, ref r);
            if (targetLeft > 0 || raceLeft + raceRight > .00001f)
            {
                raceLeft += (targetLeft - raceLeft) * smooth;
                raceRight += (targetRight - raceRight) * smooth;
                float water = current.Next();
                body += lowPass * (water - body);
                spray += highPass * (water - spray);
                float wash = body * .16f + (spray - body) * .024f;
                l += wash * raceLeft;
                r += wash * raceRight;
            }
            phase += step;
            // Two different periods avoid a mechanical tide beating against the score.
            if (phase >= 200 * Math.PI) phase -= 200 * Math.PI;
            float wave = MathF.Sin((float)(phase * 1.43)) + 0.54f * MathF.Sin((float)(phase * 0.71));
            swell += (wave - swell) * smooth;
            wind += (sourceWind * (0.83f + 0.14f * swell) - wind) * smooth;
            leaves += (sourceLeaves - leaves) * smooth;
            rain += (sourceRain - rain) * smooth;
            shore += (sourceShore * (0.63f + 0.24f * swell) - shore) * smooth;
            bias += (sourceBias - bias) * smooth;
            echo += (sourceEcho - echo) * smooth;
            float p = a.Read(), q = b.Read(), s = c.Read(), t = d.Read();
            float gain = 0.16f + echo * 0.23f;
            a.Write(l + (p + q + s + t) * gain);
            b.Write(r + (p - q + s - t) * gain);
            c.Write(l + (p + q - s - t) * gain);
            d.Write(r + (p - q - s + t) * gain);
            float wet = 0.045f + 0.108f * echo;
            l += (p + s) * wet + left.Sample(this) * (1 - bias);
            r += (q + t) * wet + right.Sample(this) * (1 + bias);
        }
    }
}
