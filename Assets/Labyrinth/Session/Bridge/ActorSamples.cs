using System;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Session
{
    // Every frame contains an independently decodable sample for every actor.
    // Stagger distant village motion by ID so the room delta has no burst tick.
    internal sealed class ActorSamples
    {
        internal const byte Present = byte.MaxValue;
        internal const int Period = 3, Range = 6;
        readonly ActorPose[] samples = new ActorPose[SnapshotCodec.Grazer];
        readonly ulong[] times = new ulong[SnapshotCodec.Grazer];
        uint run;

        internal byte Select(in ExpeditionSnapshot state, ref ActorPose pose)
        {
            int id = pose.Id;
            if (id >= samples.Length) return Present;
            if (run != state.Run)
            {
                Array.Clear(samples, 0, samples.Length);
                run = state.Run;
            }
            ref ActorPose last = ref samples[id];
            bool exact = state.Grip == Grip.Resident && state.Carrier == id;
            for (int i = 0; !exact && i < Rules.Crew; i++)
            {
                var sailor = state[i];
                exact = sailor.Online && (sailor.Position - pose.Body.At).Squared <= Range * Range;
            }
            if (exact || !last.Body.Visible || last.Pose != pose.Pose || last.LoadKg != pose.LoadKg ||
                last.Airborne != pose.Airborne || last.Feeding != pose.Feeding || last.Singing != pose.Singing ||
                state.Tick % Period == (ulong)(id % Period) || state.Tick - times[id] >= Period)
            {
                last = pose;
                times[id] = state.Tick;
            }
            else pose = last;
            return exact ? Present : (byte)(times[id] % Present);
        }
    }

    // Draw between confirmed samples two simulation ticks behind the newest
    // view. Crew, cargo, interactive animals and near actors have zero delay.
    internal sealed class ActorMotion
    {
        struct Track
        {
            internal ActorPose Before, Latest;
            internal ulong Start, End;
        }

        readonly Track[] tracks = new Track[SnapshotCodec.Grazer];
        uint run;

        internal ActorPose Show(in ActorPose pose, uint sampleRun, ulong tick, int age, bool exact)
        {
            if (run != sampleRun)
            {
                Array.Clear(tracks, 0, tracks.Length);
                run = sampleRun;
            }
            if (pose.Id >= tracks.Length) return pose;
            ref Track track = ref tracks[pose.Id];
            ulong time = tick - (ulong)age;
            if (exact || !track.Latest.Body.Visible || time < track.End || time - track.End > ActorSamples.Period ||
                track.Latest.Pose != pose.Pose || track.Latest.Airborne != pose.Airborne)
            {
                track = new Track { Latest = pose, End = time };
                return pose;
            }
            if (time > track.End)
            {
                track.Before = track.Latest;
                track.Start = track.End;
                track.Latest = pose;
                track.End = time;
            }
            if (!track.Before.Body.Visible || age == ActorSamples.Period - 1) return pose;

            var a = track.Before;
            float t = Rules.Clamp(((float)(tick - track.Start) - (ActorSamples.Period - 1)) /
                                  (track.End - track.Start), 0, 1);
            Point Mix(Point first, Point second) => first + (second - first) * t;
            float Linear(float first, float second) => first + (second - first) * t;
            float turn = MathF.IEEERemainder(pose.Body.Yaw - a.Body.Yaw, 2 * MathF.PI);
            var body = new PropPose(Mix(a.Body.At, pose.Body.At), Linear(a.Body.Bottom, pose.Body.Bottom),
                                    a.Body.Yaw + turn * t);
            float phase = a.Phase + MathF.IEEERemainder(pose.Phase - a.Phase, 1) * t;
            return new ActorPose(pose.Id, pose.Kind, body, Mix(a.Velocity, pose.Velocity),
                Mix(a.Attention, pose.Attention), pose.LoadKg,
                pose.Kind == ActorKind.Bird ? pose.Phase : phase - MathF.Floor(phase),
                Linear(a.Slope, pose.Slope), Linear(a.Climb, pose.Climb), pose.Pose,
                pose.Airborne, pose.Feeding, pose.Singing, pose.Size, pose.Appearance);
        }
    }
}
