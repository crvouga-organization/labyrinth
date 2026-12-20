using System;
using System.IO;
using System.Text;
using Labyrinth.Art;
using Labyrinth.Audio;
using Labyrinth.Contracts;
using Labyrinth.Player;
using Labyrinth.Session;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static bool GuardianStudy(string[] args)
        {
            if (args.Length < 2) return false;
            switch (args[1])
            {
                case "--guardian-only":
                    GuardianChecks();
                    CheckGuardianSound();
                    return true;
                case "--guardian-survey":
                    GuardianSurvey(args);
                    return true;
                case "--guardian-study":
                    Require(args.Length == 3, "Use --guardian-study NEW_DIRECTORY");
                    GuardianRecord(Path.Combine(args[2], "voices.wav"), args[2]);
                    return true;
                case "--guardian-audio":
                    Require(args.Length == 3, "Use --guardian-audio NEW.wav");
                    GuardianRecord(args[2], null);
                    return true;
                default: return false;
            }
        }

        static void GuardianRecord(string wave, string folder)
        {
            if (folder != null)
            {
                Require(!Directory.Exists(folder), "Use a new directory for the guardian study");
                Directory.CreateDirectory(folder);
            }
            using var output = new FileStream(wave, FileMode.CreateNew, FileAccess.Write);
            var stereo = new float[2 * 6 * 2 * MixRate];
            GuardianTake(GuardianKind.Vey, stereo.AsSpan(0, 12 * MixRate), folder);
            GuardianTake(GuardianKind.Orro, stereo.AsSpan(12 * MixRate), folder);
            StereoWave.Write(output, stereo, MixRate);
        }

        // Six seconds at the source per encounter. The moving sailor is a
        // fixture. Use the player's observation, contact and skin consumers
        // for every frame, and the same emissions for the stereo bus.
        static void GuardianTake(GuardianKind kind, Span<float> stereo, string folder)
        {
            bool vey = kind == GuardianKind.Vey;
            var home = StudyHome(kind);
            var island = new AcousticRoute();
            var actor = new GuardianActor(island, home);
            var mix = new SoundMix(MixRate, 7);
            var none = Array.Empty<PlayContact>();
            var history = none;
            PlaySnapshot previous = null;
            const int samples = MixRate / Rules.Hz;
            using var log = folder == null ? null : new StreamWriter(Path.Combine(folder, kind + ".csv"));
            log?.WriteLine("frame,tick,x,y,z,yaw,pitch,phase,open,watch,intake,voice,offer,body,head,gaze");
            for (int i = 0; i < 6 * Rules.Hz; ++i)
            {
                float x = (vey ? 1 : -1) * (.38f - .76f * Rules.Ease((i - 51) / 50f));
                float z = 2.68f - 1.43f * Rules.Ease(i / 49f) + 1.25f * Rules.Ease((i - 148) / 32f);
                // Start just before a natural crest. A call and its
                // answer arrive together. Talk, then accept the quote.
                ulong tick = (ulong)(i + home.BreathTicks / 2 - 9);
                float pressure = i == 9 ? .38f : i == 29 ? .68f : i == 76 ? .72f : i == 123 ? .94f : 0;
                var hit = new PlayContact(tick, (tick << 10) + 1, ContactKind.Voice, home.Source,
                                          home.At, home.Mouth, pressure);
                var heard = pressure > 0 ? new[] { hit } : none;
                if (pressure > 0) history = heard;
                else if (history.Length != 0 && tick - history[0].Tick >= ContactHistory.Ticks) history = none;
                var walk = new Point(x, z);
                var view = VisitGuardian(island, home, tick, walk, history);
                float focus = home.Height * .5f + .39f * Rules.Ease((2.68f - z) / 1.43f);
                float pitch = MathF.Atan2(focus - view.Crew[0].Y - 1.60f, walk.Length);
                var f = GuardianFrame(previous ?? view, view, pitch: pitch);
                previous = view;
                var scene = new AcousticScene(f.Eye, f.Height, f.Yaw, f.Wind, cover: .61f,
                                              works: vey ? 1 : 0, shelter: vey ? .75f : 0);
                mix.SetScene(scene);
                if (i == 29)
                    Require(mix.Schedule(new SoundContact(Cue.Call, f.Eye, f.Height - .10f, 1, tick << 10), i * samples),
                            "rejected sailor in guardian study");
                if (folder == null) actor.React(f, heard);
                else Require(actor.Show(f, heard, .65f) == actor.Near, "culled a visible guardian");
                var onset = actor.Onset;
                Require((onset.Kind == ContactKind.Voice) == (pressure > 0), "missed guardian phrase");
                if (onset.Kind == ContactKind.Voice)
                {
                    var sound = new SoundContact(Cue.Call, onset.At, onset.Y, onset.Loudness, onset.Sequence,
                                                 guardian: Guardians.KindOf(onset.Source));
                    Require(mix.Schedule(sound.Screened(island, scene), i * samples), "rejected guardian study");
                }
                mix.Render(stereo.Slice(2 * i * samples, 2 * samples), 2, i * samples);
                if (folder == null) continue;
                var skin = actor.Near;
                var a = actor.React(f, none);
                log.WriteLine(FormattableString.Invariant(
                    $"{i},{tick},{f.Eye.X},{f.Height},{f.Eye.Z},{f.Yaw},{f.Pitch},{a.Phase},{a.Open},{a.Watch},{a.Intake},{a.Voice},{a.Offer},{a.BodyYaw},{a.HeadYaw},{a.GazeYaw}"));
                GuardianMesh(Path.Combine(folder, $"{kind}-{i:D3}.ply"), skin);
                if (i != 135) continue;
                actor.Far.Pose(a);
                GuardianMesh(Path.Combine(folder, $"{kind}-far.ply"), actor.Far);
            }
            Require(mix.LimitedSamples == 0 && mix.Discarded == 0, "guardian study headroom");
        }

        // Pose and pigment streams exactly as submitted to the player mesh.
        // Bake neither the sun nor an invented glint into the vertex colours.
        static void GuardianMesh(string file, GuardianSkin body)
        {
            using var output = new BinaryWriter(File.Open(file, FileMode.CreateNew));
            string header = $"ply\nformat binary_little_endian 1.0\nelement vertex {body.Frames.Length}\n" +
                "property float x\nproperty float y\nproperty float z\nproperty float nx\nproperty float ny\n" +
                "property float nz\nproperty uchar red\nproperty uchar green\nproperty uchar blue\nproperty uchar family\n" +
                "property float u\nproperty float v\nproperty float finish\n" +
                $"element face {body.Indices.Length / 3}\nproperty list uchar int vertex_indices\nend_header\n";
            output.Write(Encoding.ASCII.GetBytes(header));
            for (int i = 0; i < body.Frames.Length; i++)
            {
                var p = body.Frames[i];
                var dye = body.Coat[i];
                output.Write(p.At.X); output.Write(p.At.Y); output.Write(p.At.Z);
                output.Write(p.Normal.X); output.Write(p.Normal.Y); output.Write(p.Normal.Z);
                output.Write(dye.R); output.Write(dye.G); output.Write(dye.B); output.Write(dye.Family);
                output.Write(dye.Surface.X); output.Write(dye.Surface.Y); output.Write(dye.Surface.Z);
            }
            for (int i = 0; i < body.Indices.Length; i += 3)
            {
                output.Write((byte)3);
                output.Write(body.Indices[i]); output.Write(body.Indices[i + 1]); output.Write(body.Indices[i + 2]);
            }
        }
    }
}
