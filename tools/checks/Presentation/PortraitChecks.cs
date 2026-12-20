using System;
using System.Numerics;
using Labyrinth.Audio;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using Labyrinth.Player;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckQuietAttention()
        {
            var input = new BodyInput(default, 0, 0, default, default, default);
            var motion = new BodyMotion(BodyShape.Resident(7, 1.69f));
            var start = motion.Step(input, 0);
            var replay = motion.Copy();
            float lo = 1, hi = -1;
            int closed = 0, last = -2;
            bool different = false;
            int previous = 0;
            for (int frame = 1; frame <= 24 * 60; ++frame)
            {
                var p = motion.Step(input, 1f / 60);
                Require(p.Equals(replay.Step(input, 1f / 60)) && p.Blink >= 0 && p.Blink <= 1,
                        "idle eye movement failed checkpoint replay");
                float drift = MathF.Max(Vector3.Distance(p.LeftFoot.Sole, start.LeftFoot.Sole),
                                        Vector3.Distance(p.RightFoot.Sole, start.RightFoot.Sole));
                Require(drift < 0.000001f, "idle eye movement changed the stance");
                lo = MathF.Min(lo, p.EyeYaw);
                hi = MathF.Max(hi, p.EyeYaw);
                if (p.Blink < 0.9f) continue;
                if (frame != last + 1)
                {
                    if (closed >= 2 && Math.Abs(previous - (frame - last)) > 2) different = true;
                    previous = frame - last;
                    closed++;
                }
                last = frame;
            }
            Require(hi - lo > 0.12f && hi - lo < 0.30f && closed >= 3 && closed <= 10 && different,
                    "fixed stare, excessive gaze or metronomic blink");
        }

        static void CheckObservedTurn()
        {
            // Change the observed bearing at fixed support and replay the
            // same two speakers. No camera state is supplied to the pose.
            float worst = 0, pitchRange = 0;
            for (ulong id = 0; id < 8; ++id)
            {
                var shape = BodyShape.Resident(id, 1.74f);
                var input = new BodyInput(default, 0, 0, default, default, default);
                var a = new BodyMotion(shape);
                a.Step(input, 0);
                var b = a.Copy();
                float lo = 1, hi = -1;
                for (int i = 0; i < 480; ++i)
                {
                    input.Gaze = Point.Forward(0.63f);
                    var right = a.Step(input, 1f / 60);
                    input.Gaze = Point.Forward(-0.63f);
                    var left = b.Step(input, 1f / 60);
                    Require(right.LeftFoot.Sole == left.LeftFoot.Sole && right.RightFoot.Sole == left.RightFoot.Sole &&
                            right.Blink == left.Blink, "turn changed support or blink clock");
                    if (i < 20) continue;
                    float error = MathF.Max(MathF.Abs(left.EyeYaw + 0.63f), MathF.Abs(right.EyeYaw - 0.63f));
                    worst = MathF.Max(worst, error);
                    lo = MathF.Min(lo, right.EyePitch);
                    hi = MathF.Max(hi, right.EyePitch);
                    float pitch = MathF.Sin(right.EyePitch - right.HeadPitch);
                    float open = FaceRig.Opening(pitch, right.Blink);
                    var iris = FaceRig.Glance(1, MathF.Sin(right.EyeYaw - right.HeadYaw), pitch, open);
                    Require(MathF.Abs(iris.X) < 2.35f && MathF.Abs(iris.Y) <= open * 0.731f &&
                            open >= 0.025f && open < 1.04f, "iris escaped the aperture");
                }
                Require(hi - lo > 0.035f, "fixed stare at observed point");
                pitchRange = MathF.Max(pitchRange, hi - lo);
            }
            Require(worst < 0.12f && pitchRange < 0.2f && FaceRig.Opening(-0.23f, 0) < FaceRig.Opening(0, 0) &&
                    FaceRig.Opening(0.5f, 1) == FaceRig.Opening(-0.5f, 1), "gaze or lid drift");
        }

        // Sample the centre of each opening in eye space. When the lid
        // closes, the lash must still have thickness in front of the iris.
        static void CheckClosure(BodyShape shape, Tailor cut, int side)
        {
            float unit = shape.Height * 0.001f;
            var eye = side < 0 ? Bone.EyeL : Bone.EyeR;
            var center = new FaceRig(shape.Identity).Eye(side);
            Require(Vector3.Distance(SkinBinding.Origin(shape, eye) - SkinBinding.Origin(shape, Bone.Head),
                                     center * unit) < 1e-6f && FaceRig.Closure(1) == Vector3.Zero,
                    "eyelids detached from the head");
            float open = FaceRig.Opening(0, 1);
            var shift = FaceRig.Closure(open);
            float iris = float.MinValue, top = float.MinValue, bottom = float.MaxValue, edge = float.MinValue;
            foreach (var sample in cut.Vertices)
            {
                if (sample.Joint != eye && sample.Joint != eye + 1) continue;
                var p = sample.At / unit;
                if (MathF.Abs(p.X) > 0.1f) continue;
                var shut = new Vector3(p.X, p.Y * open, p.Z) + shift;
                if (sample.Joint == eye + 1)
                {
                    iris = MathF.Max(iris, shut.Z);
                    continue;
                }
                float weight = SkinBinding.Share(shape, eye, sample.At, false, out var joint);
                if (weight > 0) Require(joint == Bone.Head, "unsupported lash");
                shut = Vector3.Lerp(shut, p, weight);
                top = MathF.Max(top, shut.Y);
                bottom = MathF.Min(bottom, shut.Y);
                edge = MathF.Max(edge, shut.Z);
            }
            Require(iris > -0.3f && iris < 0 && edge > iris + 0.8f &&
                    bottom < -0.6f && top - bottom > 0.55f && top - bottom < 1.34f,
                    "bright or missing lash at full blink");
        }

        static float CheckJaw(BodyShape shape, Tailor cut)
        {
            float h = shape.Height;
            float center = 0, chin = 0, corner = 0;
            int joined = 0;
            float half = FaceRig.LipWidth(shape.Identity) * h * 0.001f;
            Vector3 At(int index, float call)
            {
                var v = cut.Vertices[index];
                var p = v.At + SkinBinding.Origin(shape, v.Joint);
                float weight = SkinBinding.Share(shape, v.Joint, v.At, false, out var other);
                if (v.Joint != Bone.Mouth && other != Bone.Mouth) return p;
                var pivot = SkinBinding.Origin(shape, Bone.Mouth);
                var tip = pivot + Vector3.Transform(p - pivot, Matrix4x4.CreateRotationX(FaceRig.LowerLip(call)));
                return Vector3.Lerp(p, tip, v.Joint == Bone.Mouth ? 1 - weight : weight);
            }
            for (int i = 0; i < cut.Vertices.Count; ++i)
            {
                var v = cut.Vertices[i];
                if (v.Joint != Bone.Mouth && v.Joint != Bone.Head) continue;
                float drop = At(i, 0).Y - At(i, 1).Y;
                if (v.Joint == Bone.Mouth)
                {
                    if (MathF.Abs(v.At.X) < half * 0.1f) center = MathF.Max(center, drop);
                    if (MathF.Abs(v.At.X) > half * 0.99f) corner = MathF.Max(corner, drop);
                }
                else if (v.At.Y < -h * 0.05f && MathF.Abs(v.At.X) < half)
                    chin = MathF.Max(chin, drop);
                else if (v.At.Y > -h * 0.03f || v.At.Y < -h * 0.08f)
                    Require(drop == 0, "speech moved the nose, eyes or long hair");
            }
            for (int i = 0; i < cut.Indices.Count; i += 3)
            {
                int x = cut.Indices[i], y = cut.Indices[i + 1], z = cut.Indices[i + 2];
                if (cut.Vertices[x].Joint != Bone.Mouth || cut.Vertices[z].Joint != Bone.Head) continue;
                ++joined;
                for (int j = 0; j <= 4; ++j)
                {
                    var a = At(x, j * 0.25f); var b = At(y, j * 0.25f); var c = At(z, j * 0.25f);
                    Require(Vector3.Cross(b - a, c - a).LengthSquared() > 1e-20f &&
                            Vector3.Distance(a, c) < 0.009f * h, "detached speaking lip");
                }
            }
            Require(joined > 18 && center > 0.003f * h && center < 0.005f * h &&
                    chin > center * 0.24f && chin < center && corner < center * 0.08f, "jaw arc or anchor");
            return center;
        }

        static void CheckGreeting()
        {
            var source = new Point(42, 31);
            var other = new Point(43, 33);
            var view = new PlaySnapshot
            {
                Run = 7, Tick = Rules.Hz, Crew = new[] { new Sailor { Online = true, Position = other } }
            };
            var person = new ActorPose(0, ActorKind.Resident, new PropPose(source, 0), default, other);
            var greeting = new PlayContact(view.Tick, 793, ContactKind.Voice, 0, source, 1.4f, 0.55f);
            var contacts = new[]
            {
                new PlayContact(view.Tick, 790, ContactKind.Voice, 1, source, 1.4f, 1),
                new PlayContact(view.Tick, 791, ContactKind.Voice, 0, other, 1.5f, 1),
                new PlayContact(view.Tick, 792, ContactKind.Foot, 0, source, 0, 1)
            };
            var pose = new VoiceObservation();
            Require(pose.Observe(view, person, 1.1, contacts) == 0, "answered another actor's call");
            contacts[0] = greeting;
            Require(pose.Observe(view, person, 1.1, contacts) == 0.55f, "missed the resident's greeting");
            var checkpoint = pose;
            var silent = Array.Empty<PlayContact>();
            var replying = new BodyMotion(BodyShape.Resident(7, 1.69f));
            var walking = replying.Copy();
            float nod = 0;
            for (int i = 0; i < 90; ++i)
            {
                float t = i / 60f;
                float mouth = pose.Observe(view, person, 1.1 + t, silent);
                Require(mouth == checkpoint.Observe(view, person, 1.1 + t, contacts) &&
                        MathF.Abs(mouth - 0.55f * CallShape.At(0.1f + t)) < 0.00001f,
                        "repeat packet or checkpoint changed the greeting");
                var travel = Point.Forward(0);
                var at = source + travel * t;
                var input = new BodyInput(at, 0, 0, travel, default, default) { Gaze = other - at };
                var a = walking.Step(input, 1f / 60);
                input.Speaking = mouth;
                var b = replying.Step(input, 1f / 60);
                nod = MathF.Max(nod, MathF.Abs(b.HeadPitch - a.HeadPitch));
                Require(a.Mouth == 0 && b.Mouth == mouth && a.Blink == b.Blink &&
                        a.LeftFoot.Sole == b.LeftFoot.Sole && a.RightFoot.Sole == b.RightFoot.Sole,
                        "reply moved the feet, reset the blink or lost the spoken accent");
            }
            Require(nod > 0.008f && nod < 0.04f, "missing or excessive speaking nod");
            Require(CallShape.At(0.37f) < 0.01f && CallShape.At(0.5f) == 1 && CallShape.At(0.88f) == 0,
                    "two-syllable greeting lost its rest, release or second accent");
            ++view.Run;
            Require(pose.Observe(view, person, 1.5, silent) == 0, "old voice followed into a new landing");
        }

        // Check the back silhouette below the brim, including the parts
        // hidden from a front portrait. Cast from behind along local +Z.
        static void CheckNape(Tailor cut, float height)
        {
            for (int side = -1; side <= 1; ++side)
            for (int row = -1; row <= 1; ++row)
            {
                float x = 0.031f * side * height, y = (0.006f + row * 0.018f) * height;
                float skin = 0, hair = 0;
                for (int i = 0; i < cut.Indices.Count; i += 3)
                {
                    var p = cut.Vertices[cut.Indices[i]];
                    if (p.Joint != Bone.Head || p.Surface != 1 && p.Surface != 3) continue;
                    var a = p.At;
                    var b = cut.Vertices[cut.Indices[i + 1]].At - a;
                    var c = cut.Vertices[cut.Indices[i + 2]].At - a;
                    float area = b.X * c.Y - b.Y * c.X;
                    if (MathF.Abs(area) < 1e-14f) continue;
                    float u = ((x - a.X) * c.Y - (y - a.Y) * c.X) / area;
                    float v = ((y - a.Y) * b.X - (x - a.X) * b.Y) / area;
                    if (u < -1e-5f || v < -1e-5f || u + v > 1.00001f) continue;
                    float z = a.Z + b.Z * u + c.Z * v;
                    if (p.Surface == 3) hair = MathF.Min(hair, z);
                    else skin = MathF.Min(skin, z);
                }
                Require(skin < 0 && hair < skin, "uncovered scalp at the nape");
            }
        }

        static void CheckPortraits()
        {
            CheckGreeting();
            CheckQuietAttention();
            CheckObservedTurn();
            int worst = 0;
            float jaw = 0;
            float min = float.MaxValue, max = 0;
            // Include the ends of the resident height and age ranges. Hold the
            // individual, ancestry, age and occupation fixed across each pair.
            for (ulong id = 0; id < 64; ++id)
            {
                int age = id % 2 == 0 ? 18 : 75;
                float height = (id & 2) == 0 ? 1.49f : 1.92f;
                var shape = BodyShape.Resident(id, height);
                var rig = new FaceRig(id);
                var trade = (Trade)(id % 6);
                var light = Wardrobe.For(id, 47, age, 0.08f, trade);
                var dark = Wardrobe.For(id, 47, age, 0.93f, trade);
                var mill = Wardrobe.For(id, 47, age, 0.08f, Trade.Mill);
                var fishing = Wardrobe.For(id, 47, age, 0.08f, Trade.Fish);
                Require(mill.Cut != fishing.Cut && mill.Coat == fishing.Coat && mill.Hair == fishing.Hair &&
                        mill.Skin == fishing.Skin, "working cut lost or changed personal pigment");
                var a = new Tailor(shape, light);
                var b = new Tailor(shape, dark);
                CheckNape(a, height);
                CheckClosure(shape, a, -1);
                CheckClosure(shape, a, 1);
                jaw = MathF.Max(jaw, CheckJaw(shape, a));
                float spacing = Vector3.Distance(rig.Eye(-1), rig.Eye(1)) * height;
                min = MathF.Min(min, spacing);
                max = MathF.Max(max, spacing);
                Require(a.Vertices.Count == b.Vertices.Count && a.Indices.Count == b.Indices.Count &&
                        a.Indices.Count < 9000 * 3 && spacing > 50 && spacing < 76,
                        "complexion changed tailoring, or face scale or budget exceeded");
                worst = Math.Max(worst, a.Indices.Count / 3);
                int skin = 0, affected = 0, materials = 0;
                float tip = 0, lid = 0, iris = 0, finger = 0;
                for (int i = 0; i < a.Vertices.Count; ++i)
                {
                    var p = a.Vertices[i];
                    var q = b.Vertices[i];
                    Require(p.Joint == q.Joint && p.At == q.At && p.Normal == q.Normal &&
                            p.Kind == q.Kind && p.Texture(shape) == q.Texture(shape) &&
                            MathF.Abs(p.Normal.LengthSquared() - 1) < 0.0001f,
                            "changing complexion moved a fitting or produced an invalid normal");
                    materials |= 1 << p.Surface;
                    Require(p.Texture(shape).Z == -p.Surface && p.Family <= 3 &&
                            (p.Surface < 3 || p.Dye == q.Dye),
                            "skin pigmentation affected the garment, metal, hair or texture binding");
                    if (p.Surface == 1 && p.Joint == Bone.Head)
                    {
                        skin++;
                        if (p.Dye != q.Dye) affected++;
                        if (MathF.Abs(p.At.X) < 0.006f && p.At.Y < 0)
                            tip = MathF.Max(tip, p.At.Z);
                    }
                    if (p.Joint == Bone.EyeR) lid = MathF.Max(lid, MathF.Abs(p.At.X));
                    if (p.Joint == Bone.IrisR) iris = MathF.Max(iris, MathF.Abs(p.At.X));
                    if (p.Joint != Bone.HandL) continue;
                    Fingers.Relax(p, height, out var rest, out var normal);
                    Require(MathF.Abs((p.Normal + normal).LengthSquared() - 1) < 0.0001f &&
                            Rules.Finite(rest.LengthSquared()), "resting finger invalid");
                    finger = MathF.Max(finger, rest.Length());
                }
                const int skinEyeHairCloth = (1 << 1) | (1 << 2) | (1 << 3) | (1 << 4);
                Require(materials == skinEyeHairCloth && skin > 400 && affected > skin / 2 && finger > 0.03f &&
                        tip / height > rig.Eye(1).Z * 0.001f + 0.008f &&
                        iris > 0.003f * height && lid > 2 * iris && lid < 0.01f * height,
                        "missing surface, nose relief, iris clearance or released hand");
            }
            Console.WriteLine($"64 complexion pairs, eye spacing {min:F1}–{max:F1} mm, " +
                              $"up to {worst} triangles, {jaw * 1000:F1} mm peak lip travel, " +
                              "identical contacts and wardrobe");
        }
    }
}
