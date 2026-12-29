using System;
using System.Text;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.UIElements;

namespace Labyrinth.Player
{
    // For the private Web player. Chrome records the whole WebAssembly
    // callback, including waits for the driver. Time the work up to the
    // end of the camera as well, without retaining any game state.
    internal enum FramePart
    {
        Begin, Room, Seat, District, Listener, People, Animals, Hunt, Residents,
        Upload, Contacts, Water, Panel, Before, Camera
    }

    internal static class FrameCosts
    {
#if LABYRINTH_VALIDATION && UNITY_WEBGL && !UNITY_EDITOR
        static readonly double[] total = new double[1 + (int)FramePart.Camera];
        static readonly double[] peak = new double[total.Length];
        static readonly double[] current = new double[total.Length];
        static int frame = -1, count, finished = -2;
        static double last, started;
        static int collection, collected, stalls, collectedStalls, slowest, collectedSlowest;

        // On Web a managed collection can run after the camera callback
        // has returned. Compare whole Update-to-Update intervals with and
        // without a collection. A coincidence does not time the collector.
        static void Interval(double now)
        {
            int serial = GC.CollectionCount(0);
            if (finished == frame - 1)
            {
                int micros = (int)Math.Round((now - started) * 1e6);
                if (serial != collection)
                {
                    ++collected;
                    if (micros > 50000) ++collectedStalls;
                    collectedSlowest = Math.Max(collectedSlowest, micros);
                }
                else
                {
                    if (micros > 50000) ++stalls;
                    slowest = Math.Max(slowest, micros);
                }
            }
            started = now;
            collection = serial;
        }
#endif

        [System.Diagnostics.Conditional("LABYRINTH_VALIDATION")]
        public static void Mark(FramePart part)
        {
#if LABYRINTH_VALIDATION && UNITY_WEBGL && !UNITY_EDITOR
            double now = Time.realtimeSinceStartupAsDouble;
            if (part == FramePart.Begin)
            {
                Array.Clear(current, 0, current.Length);
                frame = Time.frameCount;
                Interval(now);
                last = now;
                return;
            }
            if (frame != Time.frameCount) return;
            current[(int)part] = (now - last) * 1e6;
            last = now;
            if (part != FramePart.Camera) return;
            finished = frame;
            frame = -1;
            for (int i = 1; i < current.Length; ++i)
            {
                total[i] += current[i];
                peak[i] = Math.Max(peak[i], current[i]);
            }
            if (++count < 300) return;
            var line = new StringBuilder("Camera spans us mean/max over 300 frames");
            for (int j = 1; j < total.Length; ++j)
            {
                line.Append(' ').Append((FramePart)j).Append(' ').Append((int)(total[j] / count))
                    .Append('/').Append((int)peak[j]);
                total[j] = peak[j] = 0;
            }
            count = 0;
            Debug.Log(line.ToString());
            long managed = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() / 1024;
            Debug.Log($"Web intervals over 300 frames: collected {collected}, stalls {collectedStalls}/{stalls}, " +
                $"max us {collectedSlowest}/{slowest}, managed KiB {managed}");
            collected = stalls = collectedStalls = slowest = collectedSlowest = 0;
#endif
        }
    }

    // F3 shows what the last second cost. Off by default, and it reads
    // nothing until someone asks. Text changes twice a second at most.
    internal sealed class FrameMeter : IDisposable
    {
        const int Window = 240;
        readonly float[] frames = new float[Window], ranked = new float[Window];
        readonly StringBuilder text = new StringBuilder(256);
        readonly Label label;
        ProfilerRecorder draws, passes, triangles, used, graphics;
        int next, count;
        float due;

        bool shown;

        public FrameMeter(VisualElement root)
        {
            label = DeckUI.Text(root, "", "prompt");
            label.pickingMode = PickingMode.Ignore;
            label.style.position = Position.Absolute;
            label.style.left = label.style.top = 8;
            label.style.whiteSpace = WhiteSpace.Pre;
            label.style.display = DisplayStyle.None;
        }

        public void Toggle()
        {
            shown = !shown;
            label.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            next = count = 0;
            due = 0;
            if (!shown) { Dispose(); return; }
            draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            passes = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            used = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory");
            graphics = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Gfx Used Memory");
        }

        // Record every displayed frame, but only walk the scene when
        // the label is about to use the result.
        public bool Sample()
        {
            if (!shown) return false;
            float seconds = Time.unscaledDeltaTime;
            if (seconds <= 0) return false;
            frames[next] = seconds * 1000;
            next = (next + 1) % Window;
            count = Math.Min(count + 1, Window);
            due -= seconds;
            if (due > 0) return false;
            due = .5f;
            return true;
        }

        public void Show(in SceneCount scene)
        {
            float sum = 0;
            for (int i = 0; i < count; ++i) sum += ranked[i] = frames[i];
            Array.Sort(ranked, 0, count);
            float mean = sum / count;
            text.Clear();
            text.Append((1000 / mean).ToString("F0")).Append(" FPS   ").Append(mean.ToString("F1")).Append(" ms   p95 ")
                .Append(ranked[(int)(.95f * (count - 1))].ToString("F1")).Append("   worst ")
                .Append(ranked[count - 1].ToString("F1")).Append('\n');
            Count("draws ", draws); Count("   passes ", passes); Count("   triangles ", triangles);
            text.Append("\nmeshes ").Append(scene.Shown).Append(" of ").Append(scene.Meshes)
                .Append("   lamps ").Append(scene.Lamps).Append("   actors ").Append(scene.Actors).Append('\n');
            Size("memory ", used); Size("   graphics ", graphics);
            label.text = text.ToString();
        }

        // A release player leaves some of these counters out.
        void Count(string name, ProfilerRecorder value)
        {
            text.Append(name);
            if (value.Valid && value.LastValue > 0) text.Append(value.LastValue.ToString("N0"));
            else text.Append('–');
        }

        void Size(string name, ProfilerRecorder value)
        {
            text.Append(name);
            if (value.Valid && value.LastValue > 0) text.Append((value.LastValue / 1048576f).ToString("F0")).Append(" MB");
            else text.Append('–');
        }

        public void Dispose()
        {
            draws.Dispose(); passes.Dispose(); triangles.Dispose(); used.Dispose(); graphics.Dispose();
        }
    }

    internal readonly struct SceneCount
    {
        public readonly int Meshes, Shown, Lamps, Actors;
        public SceneCount(int meshes, int shown, int lamps, int actors)
        {
            Meshes = meshes; Shown = shown; Lamps = lamps; Actors = actors;
        }
    }
}
