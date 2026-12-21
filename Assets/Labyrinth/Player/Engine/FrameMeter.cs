using System;
using System.Text;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.UIElements;

namespace Labyrinth.Player
{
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

        public bool Shown { get; private set; }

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
            Shown = !Shown;
            label.style.display = Shown ? DisplayStyle.Flex : DisplayStyle.None;
            next = count = 0;
            due = 0;
            if (!Shown) { Dispose(); return; }
            draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            passes = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            used = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory");
            graphics = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Gfx Used Memory");
        }

        public void Show(float seconds, in SceneCount scene)
        {
            if (!Shown || seconds <= 0) return;
            frames[next] = seconds * 1000;
            next = (next + 1) % Window;
            count = Math.Min(count + 1, Window);
            due -= seconds;
            if (due > 0) return;
            due = .5f;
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
