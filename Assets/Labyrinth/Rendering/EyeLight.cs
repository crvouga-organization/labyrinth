using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    // An eye grows used to the shade between high walls. Add up the daylight
    // that comes down to it there, hold that against the light on open ground,
    // and let the eye follow part of the way. Trees and roofs are left out.
    internal sealed class EyeLight
    {
        const int Ways = 16;
        // Metres a wall counts from, and metres walked before the sums are done again.
        const float Reach = 30, Stride = .5f;
        // The most an eye opens, and the share of a stop it opens for each stop lost.
        public const float Most = 1.8f;
        const float Follow = .2f, Least = .04f;
        // Seconds to come two thirds of the way: slowly into shade, quickly into the light.
        const float Opening = 1.5f, Closing = .5f;

        readonly Block[] walls;
        readonly List<Block> near = new List<Block>(64);
        Vector3 stood, sun;
        double last;
        bool begun;

        public float Gain { get; private set; } = 1;
        public float Sky { get; private set; } = 1;      // share of the open sky's light
        public float Lit { get; private set; } = 1;      // share of the ground about the eye in the sun
        public float Wanted { get; private set; } = 1;

        public EyeLight(params Block[] walls) => this.walls = walls;

        public EyeLight(IIsland island)
        {
            var fitted = island.FittedWalls();
            walls = new Block[fitted.Count + island.Plots.Count];
            for (int i = 0; i < fitted.Count; i++) walls[i] = fitted[i];
            for (int i = 0; i < island.Plots.Count; i++) walls[fitted.Count + i] = island.Plots[i].Walls;
        }

        public float Adapt(Vector3 eye, FrameFacts facts, double seconds)
        {
            Vector4 key = facts.Values[FrameFacts.Sun];
            var toward = new Vector3(key.X, key.Y, key.Z);
            bool jumped = !begun || Vector3.DistanceSquared(eye, stood) > 100 || seconds < last;
            if (jumped || Vector3.DistanceSquared(eye, stood) > Stride * Stride || Vector3.DistanceSquared(toward, sun) > 1e-4f)
            {
                Survey(eye, toward);
                stood = eye;
                sun = toward;
            }
            Wanted = Want(facts);
            float past = Rules.Clamp((float)(seconds - last), 0, 1);
            last = seconds;
            begun = true;
            Gain = jumped ? Wanted : Gain + (Wanted - Gain) * (1 - MathF.Exp(-past / (Wanted > Gain ? Opening : Closing)));
            facts.Open(Gain);
            return Gain;
        }

        float Want(FrameFacts facts)
        {
            float sky = Grey(facts.Values[FrameFacts.Up]), key = Grey(facts.Values[FrameFacts.Key]) * MathF.Max(0, sun.Y);
            float open = sky + key;
            if (open <= 0) return 1;
            float share = MathF.Max(Least, (sky * Sky + key * Lit) / open);
            // By night the eye stands open already.
            return 1 + (MathF.Min(Most, MathF.Pow(share, -Follow)) - 1) * (1 - facts.Values[FrameFacts.Wet].W);
        }

        static float Grey(Vector4 v) => .2126f * v.X + .7152f * v.Y + .0722f * v.Z;

        void Survey(Vector3 eye, Vector3 toward)
        {
            var at = new Point(eye.X, eye.Z);
            near.Clear();
            foreach (var wall in walls)
                if (wall.Top > eye.Y && wall.Contains(at, Reach) && !wall.Contains(at)) near.Add(wall);
            Sky = Lit = 1;
            if (near.Count == 0) return;
            float lost = 0;
            for (int i = 0; i < Ways; i++)
            {
                float turn = (i + .5f) * 2 * MathF.PI / Ways, tan = Rise(at, new Point(MathF.Cos(turn), MathF.Sin(turn)), eye.Y);
                // Light on level ground from the band of sky the wall hides.
                lost += tan * tan / (1 + tan * tan);
            }
            Sky = 1 - lost / Ways;
            float flat = MathF.Sqrt(toward.X * toward.X + toward.Z * toward.Z);
            if (flat < .01f) return;
            var way = new Point(toward.X / flat, toward.Z / flat);
            float steep = toward.Y / flat;
            // The ground underfoot and in eight places round about, on this side of the walls.
            int lit = Rise(at, way, eye.Y - 1.2f) < steep ? 1 : 0;
            for (int i = 0; i < 8; i++)
            {
                float turn = i * MathF.PI / 4;
                var aside = new Point(MathF.Cos(turn), MathF.Sin(turn));
                if (Rise(at + aside * MathF.Min(2.5f, .8f * Clear(at, aside)), way, eye.Y - 1.2f) < steep) lit++;
            }
            Lit = lit / 9f;
        }

        // Tangent of the angle at which the sky begins in one direction.
        float Rise(Point from, Point way, float y)
        {
            float best = 0;
            foreach (var wall in near)
            {
                float a = 0, b = Reach;
                Point to = wall.Center - from;
                if (!Cut(to.X, wall.Half.X, way.X, ref a, ref b) || !Cut(to.Z, wall.Half.Z, way.Z, ref a, ref b)) continue;
                best = MathF.Max(best, (wall.Top - y) / MathF.Max(.1f, a));
            }
            return best;
        }

        // Metres to the first wall in one direction.
        float Clear(Point from, Point way)
        {
            float best = Reach;
            foreach (var wall in near)
            {
                float a = 0, b = Reach;
                Point to = wall.Center - from;
                if (Cut(to.X, wall.Half.X, way.X, ref a, ref b) && Cut(to.Z, wall.Half.Z, way.Z, ref a, ref b)) best = MathF.Min(best, a);
            }
            return best;
        }

        static bool Cut(float distance, float half, float along, ref float a, ref float b)
        {
            if (MathF.Abs(along) < 1e-4f) return MathF.Abs(distance) <= half;
            float start = (distance - half) / along, end = (distance + half) / along;
            a = MathF.Max(a, MathF.Min(start, end));
            b = MathF.Min(b, MathF.Max(start, end));
            return a <= b;
        }
    }
}
