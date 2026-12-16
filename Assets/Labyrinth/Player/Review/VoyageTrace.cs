#if LABYRINTH_VALIDATION && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Labyrinth.Contracts;
using Unity.Profiling;
using UnityEngine;

namespace Labyrinth.Player.Review
{
    // Fixed width, little endian. The launcher expands these into CSV after the
    // player exits. No text formatting, percentiles or screenshots in a timing run.
    internal sealed class VoyageTrace : IDisposable
    {
        readonly BinaryWriter frames, inputs, contacts;
        readonly FrameTiming[] latest = new FrameTiming[1];
        readonly bool timing = FrameTimingManager.IsFeatureEnabled();
        ProfilerRecorder resident, allocations, collection;
        ulong lastTiming;
        public int Frames { get; private set; }
        public int Inputs { get; private set; }
        public int Contacts { get; private set; }

        internal VoyageTrace(string directory)
        {
            BinaryWriter Create(string name) => new BinaryWriter(new FileStream(
                Path.Combine(directory, name), FileMode.CreateNew, FileAccess.Write, FileShare.Read, 65536));
            try
            {
                frames = Create("frames.bin");
                inputs = Create("inputs.bin");
                contacts = Create("contacts.bin");
                resident = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "System Used Memory");
                allocations = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
                collection = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC.Collect");
            }
            catch { Dispose(); throw; }
        }

        internal void Input(PlaySnapshot snapshot, Command sent)
        {
            inputs.Write(snapshot.Run);
            inputs.Write(snapshot.Tick);
            inputs.Write(sent.Sequence);
            inputs.Write(sent.Walk.X);
            inputs.Write(sent.Walk.Z);
            inputs.Write(sent.Yaw);
            inputs.Write(sent.Pitch);
            inputs.Write((byte)sent.Action);
            inputs.Write(sent.Slot);
            inputs.Write(sent.Loud);
            ++Inputs;
        }

        // TimingManager samples can arrive several frames late. Preserve each
        // timer stamp once. Do not assign its cost to the current camera pose.
        FrameTiming Latest()
        {
            if (!timing) return default;
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, latest) == 0 ||
                latest[0].frameStartTimestamp <= lastTiming) return default;
            lastTiming = latest[0].frameStartTimestamp;
            return latest[0];
        }

        static long Sample(ProfilerRecorder recorder) =>
            recorder.Valid && recorder.Count > 0 ? recorder.LastValue : -1;

        internal void Rendered(long microseconds, ViewFrame view, Camera camera,
                               IReadOnlyList<PlayContact> sounds, bool captured)
        {
            var snapshot = view.Current;
            var costs = Latest();
            frames.Write(Time.frameCount);
            frames.Write(microseconds);
            frames.Write(snapshot.Run);
            frames.Write(snapshot.Tick);
            frames.Write(snapshot.Clock);
            frames.Write(snapshot.Phase);
            frames.Write(snapshot.Gate);
            frames.Write(snapshot.Shortcut);
            frames.Write((byte)snapshot.Grip);
            frames.Write(snapshot.Won);
            frames.Write((int)view.EyeSeat);
            frames.Write(view.Eye.X);
            frames.Write((float)view.Height);
            frames.Write(view.Eye.Z);
            frames.Write((float)view.Yaw);
            frames.Write((float)view.Pitch);
            frames.Write((float)view.Roll);
            frames.Write(camera.scaledPixelWidth);
            frames.Write(camera.scaledPixelHeight);
            frames.Write(costs.frameStartTimestamp);
            frames.Write(costs.cpuMainThreadFrameTime);
            frames.Write(costs.cpuRenderThreadFrameTime);
            frames.Write(costs.gpuFrameTime);
            frames.Write(Sample(resident));
            frames.Write(Sample(allocations));
            frames.Write(Sample(collection));
            frames.Write(captured);
            ++Frames;
            for (int i = 0; i < sounds.Count; ++i)
            {
                var source = sounds[i];
                contacts.Write(Time.frameCount);
                contacts.Write(source.Tick);
                contacts.Write(source.Sequence);
                contacts.Write((byte)source.Kind);
                contacts.Write(source.Source);
                contacts.Write(source.At.X);
                contacts.Write(source.Y);
                contacts.Write(source.At.Z);
                contacts.Write(source.Loudness);
                ++Contacts;
            }
        }

        public void Dispose()
        {
            resident.Dispose();
            allocations.Dispose();
            collection.Dispose();
            frames?.Dispose();
            inputs?.Dispose();
            contacts?.Dispose();
        }
    }
}
#endif
