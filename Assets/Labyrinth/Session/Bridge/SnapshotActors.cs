using System;
using System.Collections.Generic;
using System.IO;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Simulation;

namespace Labyrinth.Session
{
    internal static partial class SnapshotCodec
    {
        // Village IDs are species-local. Reserve disjoint ranges so a carried
        // Tideglass can refer to a resident by that resident's original ID.
        const int SheepStart = 64, BirdStart = 128, Hunter = 193;
        internal const int Grazer = 192;

        // The distant sample stays a fixed-width record like a close pose.
        // Powers of two bound position error to 1/1024 m per axis. Fold signs
        // so a small velocity crossing zero changes only the low bytes.
        static uint Encode(float value, bool exact, int scale = 512)
        {
            if (exact) return unchecked((uint)BitConverter.SingleToInt32Bits(value));
            int n = checked((int)MathF.Round(value * scale));
            return unchecked((uint)((n << 1) ^ (n >> 31)));
        }

        static float Decode(uint n, bool exact, float bound, int scale = 512)
        {
            float value = exact ? BitConverter.Int32BitsToSingle(unchecked((int)n))
                : ((int)(n >> 1) ^ -(int)(n & 1)) / (float)scale;
            Check(MathF.Abs(value) <= bound);
            return value;
        }

        static bool HasGaze(ActorKind kind) => kind == ActorKind.Resident || kind == ActorKind.Sheep;

        internal static int SourceId(Source source, int id) => source switch
        {
            Source.Sheep => SheepStart + id, Source.Bird => BirdStart + id,
            Source.Wheel => -1, _ => id
        };

        static void WriteActors(BinaryWriter w, Village village, ExpeditionSnapshot state, ActorSamples samples)
        {
            var people = village.Residents;
            var sheep = village.Sheep;
            var birds = village.Birds;
            int count = people.Length + sheep.Length + birds.Length +
                (state.Grazer.Active ? 1 : 0) + (state.Hunter.Active ? 1 : 0);
            Check(people.Length <= SheepStart && sheep.Length <= BirdStart - SheepStart &&
                  birds.Length <= Grazer - BirdStart);
            w.Write((byte)count);

            // Keep the stable roster together. The room delta can skip it in
            // one span, then cover adjacent samples due on the same tick.
            foreach (ref readonly var p in people)
            {
                w.Write(checked((byte)p.Id));
                var who = p.Identity;
                w.Write(who.Face); w.Write(who.People); w.Write(who.Age);
                w.Write(who.Height); w.Write(who.Complexion); w.Write((byte)p.Occupation);
            }
            foreach (ref readonly var s in sheep) w.Write(checked((byte)(SheepStart + s.Id)));
            foreach (ref readonly var b in birds) w.Write(checked((byte)(BirdStart + b.Id)));
            var g = state.Grazer;
            var h = state.Hunter;
            if (g.Active) w.Write((byte)Grazer);
            if (h.Active) w.Write((byte)Hunter);

            void Actor(int id, Point position, float y, float yaw, Point velocity, Point gaze,
                       float load = 0, float phase = 0, float slope = 0, float climb = 0, byte pose = 0,
                       bool airborne = false, bool feeding = false, bool singing = false, float size = 1)
            {
                var actor = new ActorPose(id, Species(id), new PropPose(position, y, yaw), velocity, gaze,
                    load, phase, slope, climb, pose, airborne, feeding, singing, size);
                byte sample = samples == null ? ActorSamples.Present : samples.Select(state, ref actor);
                bool exact = sample == ActorSamples.Present;
                w.Write(sample);
                Span<uint> motion = stackalloc uint[11];
                motion[0] = Encode(actor.Body.At.X, exact);
                motion[1] = Encode(actor.Body.At.Z, exact);
                motion[2] = Encode(actor.Body.Bottom, exact);
                motion[3] = Encode(actor.Body.Yaw, exact, 4096);
                motion[4] = Encode(actor.Velocity.X, exact);
                motion[5] = Encode(actor.Velocity.Z, exact);
                int n = 6;
                if (HasGaze(actor.Kind))
                {
                    motion[n++] = Encode(actor.Attention.X, exact);
                    motion[n++] = Encode(actor.Attention.Z, exact);
                }
                // Martin wingbeats exceed the Nyquist limit of a 10 Hz stream.
                motion[n++] = Encode(actor.Kind == ActorKind.Bird ? phase : actor.Phase, exact, 4096);
                motion[n++] = Encode(actor.Slope, exact);
                // Ground height and pose are authoritative. Differencing two
                // close heights at 30 Hz fills the low bits of the derived
                // rise rate with noise. Bound the nearby walking rate error
                // to 1/8192 m/s, leaving flight and the distant grid alone.
                float climbRate = exact && actor.Kind == ActorKind.Resident
                    ? MathF.Round(actor.Climb * 4096) / 4096 : actor.Climb;
                motion[n++] = Encode(climbRate, exact);
                // Group the low words that change together for the room delta.
                for (int i = 0; i < n; i++) w.Write(unchecked((ushort)motion[i]));
                for (int i = 0; i < n; i++) w.Write((ushort)(motion[i] >> 16));
                w.Write(actor.LoadKg); w.Write(actor.Pose);
                w.Write((byte)((airborne ? 1 : 0) | (feeding ? 2 : 0) | (singing ? 4 : 0)));
                w.Write(actor.Size);
            }

            for (int group = 0; group < ActorSamples.Period; group++)
            {
                foreach (ref readonly var p in people)
                    if (p.Id % ActorSamples.Period == group)
                        Actor(p.Id, p.Position, p.Y, p.Yaw, p.Velocity, p.Gaze, p.LoadKg, p.Phase, p.Slope,
                              p.Motion.RiseSpeed, (byte)p.Posture);
                foreach (ref readonly var s in sheep)
                    if ((SheepStart + s.Id) % ActorSamples.Period == group)
                        Actor(SheepStart + s.Id, s.Position, s.Y, s.Yaw, s.Velocity, s.Motion.Gaze, phase: s.Phase,
                              slope: s.Motion.Slope, climb: s.Motion.RiseSpeed, pose: (byte)s.Pose, size: s.Size);
                foreach (ref readonly var b in birds)
                    if ((BirdStart + b.Id) % ActorSamples.Period == group)
                        Actor(BirdStart + b.Id, b.Position, b.Y, b.Yaw, b.Velocity, default,
                              phase: b.Phase, climb: b.Climb, airborne: b.Airborne, feeding: b.Feeding, singing: b.Singing);
                if (g.Active && Grazer % ActorSamples.Period == group)
                    Actor(Grazer, g.Position, g.Y, g.Yaw, g.Velocity,
                          state.Feeding && state.Fruit.HasValue ? state.Fruit.Value : g.Position + Point.Forward(g.Yaw),
                          climb: g.Vertical, pose: (byte)(state.Feeding ? SheepPose.Graze : state.Scared ? SheepPose.Alert :
                              g.Moving ? SheepPose.Walk : SheepPose.Stand), feeding: state.Feeding);
                if (h.Active && Hunter % ActorSamples.Period == group)
                    Actor(Hunter, h.Position, h.Y, h.Yaw, h.Velocity, default, climb: h.Vertical);
            }
        }

        static ActorKind Species(int id) => id < SheepStart ? ActorKind.Resident :
            id < BirdStart || id == Grazer ? ActorKind.Sheep : id < Grazer ? ActorKind.Bird : ActorKind.Hunter;

        internal static IReadOnlyList<ActorPose> ReadActors(BinaryReader r, PlaySnapshot view, ActorMotion motion)
        {
            int count = r.ReadByte();
            Check(count <= Hunter + 1);
            var actors = new ActorPose[count];
            Span<byte> ids = stackalloc byte[count];
            Span<ResidentAppearance> residents = stackalloc ResidentAppearance[Math.Min(count, SheepStart)];
            int previous = -1;
            for (int i = 0; i < actors.Length; i++)
            {
                byte id = r.ReadByte();
                Check(id > previous && id <= Hunter);
                ids[i] = id;
                previous = id;
                if (id >= SheepStart) continue;
                Check(id == i);
                ulong face = r.ReadUInt64(), people = r.ReadUInt64();
                int age = r.ReadInt32();
                float height = Scalar(r, 0.5f, 3), complexion = Scalar(r, 0, 1);
                Trade occupation = (Trade)r.ReadByte();
                Check((uint)age <= 130 && occupation <= Trade.Grain);
                residents[i] = new ResidentAppearance(face, people, age, height, complexion, occupation);
            }

            // Restore roster order directly, including sparse wildlife IDs.
            // Exact and out-of-turn samples still carry their own stamps.
            Span<uint> words = stackalloc uint[11];
            for (int group = 0; group < ActorSamples.Period; group++)
            for (int i = 0; i < actors.Length; i++)
            {
                int id = ids[i];
                if (id % ActorSamples.Period != group) continue;
                var kind = Species(id);
                int stamp = r.ReadByte();
                bool exact = stamp == ActorSamples.Present;
                int n = HasGaze(kind) ? 11 : 9;
                for (int j = 0; j < n; j++) words[j] = r.ReadUInt16();
                for (int j = 0; j < n; j++) words[j] |= (uint)r.ReadUInt16() << 16;
                var body = new PropPose(new Point(Decode(words[0], exact, 1e6f), Decode(words[1], exact, 1e6f)),
                                        Decode(words[2], exact, 4096), Decode(words[3], exact, 10000, 4096));
                var velocity = new Point(Decode(words[4], exact, 256), Decode(words[5], exact, 256));
                var attention = HasGaze(kind)
                    ? new Point(Decode(words[6], exact, 1e6f), Decode(words[7], exact, 1e6f))
                    : body.At + Point.Forward(body.Yaw);
                float load = Scalar(r, 0, 1024), phase = Decode(words[n - 3], exact, 1, 4096);
                float slope = Decode(words[n - 2], exact, 256), climb = Decode(words[n - 1], exact, 256);
                byte pose = r.ReadByte();
                int flags = r.ReadByte();
                bool airborne = (flags & 1) != 0, feeding = (flags & 2) != 0, singing = (flags & 4) != 0;
                int elapsed = exact ? 0 : ((int)(view.Tick % ActorSamples.Present) + ActorSamples.Present - stamp)
                    % ActorSamples.Present;
                Check(flags < 8 && phase >= 0 && elapsed < ActorSamples.Period && (ulong)elapsed <= view.Tick &&
                      (exact || id < Grazer && !(view.Grip == Grip.Resident && view.Holder == id)));
                Check(velocity.Length < 256 && (kind == ActorKind.Bird || (!airborne && !singing)));
                Check(kind switch
                {
                    ActorKind.Resident => pose <= (byte)Job.Angle,
                    ActorKind.Sheep => pose <= (byte)SheepPose.Bleat,
                    _ => pose == 0
                });
                float size = Scalar(r, 0.1f, 4);
                ResidentAppearance? appearance = kind == ActorKind.Resident ? residents[i] : null;
                var actor = new ActorPose(id, kind, body, velocity, attention, load, phase, slope, climb, pose,
                                          airborne, feeding, singing, size, appearance);
                actors[i] = motion == null ? actor : motion.Show(actor, view.Run, view.Tick, elapsed, exact);
            }
            return Array.AsReadOnly(actors);
        }
    }
}
